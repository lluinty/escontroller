using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Core
{
    public class CoreController : MonoBehaviour
    {
        [SerializeField] private List<CoreModule> coreModules = new List<CoreModule>();
        [SerializeField] private Rigidbody rigidbody;

        private readonly List<CoreModule> _initializedCoreModules = new List<CoreModule>();
        private ReadOnlyCollection<CoreModule> _coreModulesView;
        private ReadOnlyCollection<CoreModule> _initializedCoreModulesView;

        private readonly Queue<ModuleOperation> _moduleOperations = new Queue<ModuleOperation>();
        private readonly Dictionary<CoreModule, bool> _enabledBeforeSuspend =
            new Dictionary<CoreModule, bool>(CoreModuleReferenceComparer.Instance);

        private ControllerState _state = ControllerState.Uninitialized;
        private bool _isPrepared;
        private bool _isSynchronizing;
        private bool _isInitializingCoreModules;
        private bool _initialInitializationCompleted;
        private int _lifecycleVersion;

        public Rigidbody CoreRigidbody => rigidbody;

        // Modules may only activate their user hooks while the owning controller is running.
        // This global gate closes the interval before every module has received its
        // per-module suspension flag.
        internal bool CanActivateModules => _state == ControllerState.Running;

        /// <summary>
        /// Registered modules. This is a live read-only view: controller changes are visible,
        /// but callers cannot modify the underlying collection.
        /// </summary>
        public IReadOnlyCollection<CoreModule> CoreModules
        {
            get
            {
                if (_coreModulesView == null)
                    _coreModulesView = coreModules.AsReadOnly();

                return _coreModulesView;
            }
        }

        /// <summary>
        /// Modules whose Initialize method completed successfully. This is a live read-only view.
        /// </summary>
        public IReadOnlyCollection<CoreModule> InitializedCoreModules
        {
            get
            {
                if (_initializedCoreModulesView == null)
                    _initializedCoreModulesView = _initializedCoreModules.AsReadOnly();

                return _initializedCoreModulesView;
            }
        }

        #region Unity Methods

        private void Awake()
        {
            _isPrepared = GetComponents();

            // Do not enter the first OnEnable transition without required dependencies.
            // If the user assigns the missing component later, re-enabling this
            // controller will retry preparation.
            if (!_isPrepared)
                enabled = false;
        }

        private void OnEnable()
        {
            if (_state == ControllerState.Destroying)
                return;

            if (_state == ControllerState.Uninitialized)
            {
                if (!_isPrepared)
                {
                    _isPrepared = GetComponents();
                    if (!_isPrepared)
                    {
                        enabled = false;
                        return;
                    }
                }

                _state = ControllerState.Running;
                InitializeCoreModules();
                return;
            }

            if (_state != ControllerState.Suspended)
                return;

            ResumeModules();

            // A first initialization pass can be interrupted if a callback suspends the core.
            // Resume only modules that have not completed initialization yet.
            if (_state == ControllerState.Running && !_initialInitializationCompleted)
                InitializeCoreModules();
        }

        private void OnDisable()
        {
            if (_state != ControllerState.Running)
                return;

            SuspendModules();
        }

        private void OnDestroy()
        {
            if (_state == ControllerState.Destroying)
                return;

            _state = ControllerState.Destroying;
            _lifecycleVersion++;
            _moduleOperations.Clear();
            _enabledBeforeSuspend.Clear();

            bool wasSynchronizing = _isSynchronizing;
            _isSynchronizing = true;

            try
            {
                // Deinitialize a stable snapshot. User callbacks may destroy or request
                // changes to other modules while this pass is in progress.
                var initializedModules = _initializedCoreModules.ToArray();
                foreach (var module in initializedModules)
                    DeinitializeAndDetach(module);

                // Also detach registered modules whose initialization never succeeded.
                var registeredModules = coreModules.ToArray();
                foreach (var module in registeredModules)
                    DeinitializeAndDetach(module);

                // Only internal destruction notifications are accepted while Destroying.
                while (_moduleOperations.Count > 0)
                {
                    var operation = _moduleOperations.Dequeue();
                    if (operation.Type == ModuleOperationType.Destroyed)
                        ProcessDestroyedModule(operation.Module);
                }
            }
            finally
            {
                _initializedCoreModules.Clear();
                coreModules.Clear();
                _enabledBeforeSuspend.Clear();
                _moduleOperations.Clear();
                _isSynchronizing = wasSynchronizing;
            }
        }

        private void OnValidate()
        {
            if (coreModules == null)
                return;

            var processedModules = new HashSet<CoreModule>(CoreModuleReferenceComparer.Instance);

            foreach (var module in coreModules)
            {
                if (!module)
                {
                    Debug.LogWarning(
                        "CoreController contains a missing or null CoreModule reference. Remove it from the Inspector.",
                        this);
                    continue;
                }

                if (!processedModules.Add(module))
                {
                    Debug.LogWarning(
                        $"CoreController contains duplicate reference to module {module}.",
                        this);
                }
            }
        }

        #endregion

        #region Controller Lifecycle

        private void SuspendModules()
        {
            _state = ControllerState.Suspended;
            int lifecycleVersion = ++_lifecycleVersion;

            bool wasSynchronizing = _isSynchronizing;
            _isSynchronizing = true;

            try
            {
                var modules = coreModules.ToArray();

                // Snapshot every component state before invoking any user hook.
                // A hook from one module must not change the value we save for another.
                foreach (var module in modules)
                {
                    if (!module)
                        continue;

                    if (!_enabledBeforeSuspend.ContainsKey(module))
                    {
                        _enabledBeforeSuspend.Add(module, module.enabled);
                    }
                    else if (!module.IsBlockedByCore)
                    {
                        // During a re-entrant suspend from ResumeModules, preserve the
                        // original enabled value for modules not yet restored, but update
                        // the value of modules that have already been unblocked.
                        _enabledBeforeSuspend[module] = module.enabled;
                    }
                }

                // Only after the complete snapshot is captured may module callbacks run.
                foreach (var module in modules)
                {
                    if (_state != ControllerState.Suspended || _lifecycleVersion != lifecycleVersion)
                        break;

                    if (module)
                        module.SetCoreBlocked(true);
                }
            }
            finally
            {
                _isSynchronizing = wasSynchronizing;
            }

            if (!wasSynchronizing)
                ProcessPendingModuleOperations();
        }

        private void ResumeModules()
        {
            bool wasSynchronizing = _isSynchronizing;
            _isSynchronizing = true;

            _state = ControllerState.Running;
            int lifecycleVersion = ++_lifecycleVersion;

            try
            {
                // Use the saved snapshot rather than the current registry. A module may
                // have failed initialization during a re-entrant suspension and been
                // detached; it still needs its original enabled value restored.
                var suspendedModules =
                    new List<KeyValuePair<CoreModule, bool>>(_enabledBeforeSuspend);

                foreach (var entry in suspendedModules)
                {
                    if (_state != ControllerState.Running || _lifecycleVersion != lifecycleVersion)
                        break;

                    var module = entry.Key;
                    if (!module)
                        continue;

                    // Remove the core block before restoring Behaviour.enabled. If the
                    // component was previously enabled, Unity will invoke its OnEnable.
                    module.SetCoreBlocked(false);
                    if (_state != ControllerState.Running || _lifecycleVersion != lifecycleVersion)
                        break;

                    module.enabled = entry.Value;
                }

                if (_state == ControllerState.Running && _lifecycleVersion == lifecycleVersion)
                    _enabledBeforeSuspend.Clear();
            }
            finally
            {
                _isSynchronizing = wasSynchronizing;
            }

            if (!wasSynchronizing)
                ProcessPendingModuleOperations();
        }

        private bool GetComponents()
        {
            if (!rigidbody)
                rigidbody = GetComponent<Rigidbody>();

            if (rigidbody)
                return true;

            Debug.LogError(
                "Rigidbody component not found on CoreController. Add it to the same GameObject.",
                this);
            return false;
        }

        #endregion

        #region Module Initialization

        private void InitializeCoreModules()
        {
            if (_isInitializingCoreModules || _state != ControllerState.Running)
            {
                return;
            }

            bool wasSynchronizing = _isSynchronizing;
            _isSynchronizing = true;
            _isInitializingCoreModules = true;

            bool completed = false;

            try
            {
                SanitizeRegisteredModules();

                // Work on a snapshot so callbacks cannot invalidate this enumeration.
                var modules = coreModules.ToArray();

                foreach (var module in modules)
                {
                    if (_state != ControllerState.Running)
                        break;

                    if (!module || ContainsReference(_initializedCoreModules, module))
                        continue;

                    if (!module.TryInitialize(this))
                    {
                        Debug.LogWarning(
                            $"Module {module} could not be initialized and will be removed from CoreController.",
                            this);
                        RemoveReference(coreModules, module);
                        module.DetachFromCore(this);
                        continue;
                    }

                    // The controller can be destroyed from inside Initialize.
                    if (_state == ControllerState.Destroying || !module)
                    {
                        RemoveReference(coreModules, module);
                        DeinitializeAndDetach(module);
                        break;
                    }

                    AddReference(_initializedCoreModules, module);
                    module.OnCoreInitializationCompleted();
                }

                completed = _state == ControllerState.Running;
            }
            finally
            {
                if (completed)
                    _initialInitializationCompleted = true;

                _isInitializingCoreModules = false;
                _isSynchronizing = wasSynchronizing;
            }

            if (!wasSynchronizing)
                ProcessPendingModuleOperations();
        }

        private void SanitizeRegisteredModules()
        {
            var uniqueModules = new List<CoreModule>();
            var seenModules = new HashSet<CoreModule>(CoreModuleReferenceComparer.Instance);

            foreach (var module in coreModules)
            {
                if (!module)
                {
                    Debug.LogWarning(
                        "A missing or null CoreModule reference was removed from CoreController.",
                        this);
                    continue;
                }

                if (!seenModules.Add(module))
                {
                    Debug.LogWarning(
                        $"Duplicate CoreModule reference {module} was removed from CoreController.",
                        this);
                    continue;
                }

                uniqueModules.Add(module);
            }

            coreModules.Clear();
            coreModules.AddRange(uniqueModules);
        }

        #endregion

        #region Public Modules API

        /// <summary>
        /// Requests registration of a module. True means the request was accepted,
        /// not that the module has already initialized successfully.
        /// </summary>
        public bool AddCoreModule(CoreModule module)
        {
            if (_state != ControllerState.Running)
            {
                Debug.LogWarning("CoreModule cannot be added unless CoreController is Running.", this);
                return false;
            }

            if (!module)
            {
                Debug.LogWarning("A null or destroyed CoreModule cannot be added.", this);
                return false;
            }

            bool hasPendingOperation = TryGetLastPendingPublicOperation(module, out var lastOperation);

            if ((hasPendingOperation && lastOperation == ModuleOperationType.Add) ||
                (!hasPendingOperation && ContainsReference(coreModules, module)))
            {
                Debug.LogWarning($"Module {module} is already registered or already queued for addition.", module);
                return false;
            }

            _moduleOperations.Enqueue(new ModuleOperation(ModuleOperationType.Add, module));

            if (!_isSynchronizing)
                ProcessPendingModuleOperations();

            return true;
        }

        /// <summary>
        /// Requests removal of a registered module. True means the request was accepted;
        /// removal may be deferred until the current module callback/pass has completed.
        /// </summary>
        public bool RemoveCoreModule(CoreModule module)
        {
            if (_state != ControllerState.Running)
            {
                Debug.LogWarning("CoreModule cannot be removed unless CoreController is Running.", this);
                return false;
            }

            if (!module)
            {
                Debug.LogWarning("A null or destroyed CoreModule cannot be removed.", this);
                return false;
            }

            bool hasPendingOperation = TryGetLastPendingPublicOperation(module, out var lastOperation);

            if ((hasPendingOperation && lastOperation == ModuleOperationType.Remove) ||
                (!hasPendingOperation && !ContainsReference(coreModules, module)))
            {
                Debug.LogWarning($"Module {module} is not registered or its removal is already queued.", module);
                return false;
            }

            _moduleOperations.Enqueue(new ModuleOperation(ModuleOperationType.Remove, module));

            if (!_isSynchronizing)
                ProcessPendingModuleOperations();

            return true;
        }

        #endregion

        #region Internal Module Notifications

        // This path is deliberately separate from RemoveCoreModule:
        // Unity destruction must be processed even while the core is Suspended.
        internal void NotifyModuleDestroyed(CoreModule module)
        {
            if (ReferenceEquals(module, null))
                return;

            if (_state == ControllerState.Destroying && !_isSynchronizing)
            {
                _isSynchronizing = true;
                try
                {
                    ProcessDestroyedModule(module);
                }
                finally
                {
                    _isSynchronizing = false;
                }

                return;
            }

            if (_isSynchronizing)
            {
                if (!IsOperationQueued(ModuleOperationType.Destroyed, module))
                    _moduleOperations.Enqueue(new ModuleOperation(ModuleOperationType.Destroyed, module));

                return;
            }

            _isSynchronizing = true;
            try
            {
                ProcessDestroyedModule(module);
            }
            finally
            {
                _isSynchronizing = false;
            }

            ProcessPendingModuleOperations();
        }

        private void ProcessPendingModuleOperations()
        {
            if (_isSynchronizing || _state == ControllerState.Destroying)
                return;

            _isSynchronizing = true;

            try
            {
                while (_moduleOperations.Count > 0)
                {
                    var operation = _moduleOperations.Dequeue();

                    if (operation.Type == ModuleOperationType.Destroyed)
                    {
                        ProcessDestroyedModule(operation.Module);
                        continue;
                    }

                    // Public requests are cancelled if the core was suspended after
                    // accepting them but before the queue reached them.
                    if (_state != ControllerState.Running)
                        continue;

                    if (operation.Type == ModuleOperationType.Add)
                        ProcessAddModule(operation.Module);
                    else if (operation.Type == ModuleOperationType.Remove)
                        ProcessRemoveModule(operation.Module);
                }
            }
            finally
            {
                _isSynchronizing = false;
            }
        }

        private void ProcessAddModule(CoreModule module)
        {
            if (!module || ContainsReference(coreModules, module))
                return;

            coreModules.Add(module);

            if (!module.TryInitialize(this))
            {
                RemoveReference(coreModules, module);
                module.DetachFromCore(this);
                Debug.LogWarning($"Module {module} was not registered because initialization failed.", this);
                return;
            }

            if (_state == ControllerState.Destroying || !module)
            {
                RemoveReference(coreModules, module);
                DeinitializeAndDetach(module);
                return;
            }

            AddReference(_initializedCoreModules, module);
            module.OnCoreInitializationCompleted();
        }

        private void ProcessRemoveModule(CoreModule module)
        {
            if (ReferenceEquals(module, null))
                return;

            bool wasRegistered = RemoveReference(coreModules, module);
            bool wasInitialized = RemoveReference(_initializedCoreModules, module);
            _enabledBeforeSuspend.Remove(module);

            if (!wasRegistered && !wasInitialized)
                return;

            if (wasInitialized)
                DeinitializeAndDetach(module);
            else
                module.DetachFromCore(this);
        }

        private void ProcessDestroyedModule(CoreModule module)
        {
            if (ReferenceEquals(module, null))
                return;

            RemoveReference(coreModules, module);
            RemoveReference(_initializedCoreModules, module);
            _enabledBeforeSuspend.Remove(module);

            // TryDeinitializeOnce is idempotent and also covers the narrow case where
            // destruction is reported while Initialize is unwinding.
            DeinitializeAndDetach(module);
        }

        private void DeinitializeAndDetach(CoreModule module)
        {
            if (ReferenceEquals(module, null))
                return;

            try
            {
                module.TryDeinitializeOnce();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, module);
            }
            finally
            {
                module.DetachFromCore(this);
                _enabledBeforeSuspend.Remove(module);
            }
        }

        #endregion

        #region Collection Helpers

        private bool IsOperationQueued(ModuleOperationType type, CoreModule module)
        {
            foreach (var operation in _moduleOperations)
            {
                if (operation.Type == type && ReferenceEquals(operation.Module, module))
                    return true;
            }

            return false;
        }

        private bool TryGetLastPendingPublicOperation(
            CoreModule module,
            out ModuleOperationType lastOperation)
        {
            bool found = false;
            lastOperation = default(ModuleOperationType);

            foreach (var operation in _moduleOperations)
            {
                if (!ReferenceEquals(operation.Module, module))
                    continue;

                if (operation.Type != ModuleOperationType.Add &&
                    operation.Type != ModuleOperationType.Remove)
                {
                    continue;
                }

                lastOperation = operation.Type;
                found = true;
            }

            return found;
        }

        private static bool ContainsReference(List<CoreModule> modules, CoreModule target)
        {
            for (int i = 0; i < modules.Count; i++)
            {
                if (ReferenceEquals(modules[i], target))
                    return true;
            }

            return false;
        }

        private static bool RemoveReference(List<CoreModule> modules, CoreModule target)
        {
            for (int i = 0; i < modules.Count; i++)
            {
                if (!ReferenceEquals(modules[i], target))
                    continue;

                modules.RemoveAt(i);
                return true;
            }

            return false;
        }

        private static void AddReference(List<CoreModule> modules, CoreModule module)
        {
            if (!ContainsReference(modules, module))
                modules.Add(module);
        }

        #endregion

        #region Internal Types

        private enum ControllerState
        {
            Uninitialized,
            Running,
            Suspended,
            Destroying
        }

        private enum ModuleOperationType
        {
            Add,
            Remove,
            Destroyed
        }

        private struct ModuleOperation
        {
            public readonly ModuleOperationType Type;
            public readonly CoreModule Module;

            public ModuleOperation(ModuleOperationType type, CoreModule module)
            {
                Type = type;
                Module = module;
            }
        }

        private sealed class CoreModuleReferenceComparer : IEqualityComparer<CoreModule>
        {
            public static readonly CoreModuleReferenceComparer Instance =
                new CoreModuleReferenceComparer();

            public bool Equals(CoreModule x, CoreModule y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(CoreModule obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        #endregion
    }
}
