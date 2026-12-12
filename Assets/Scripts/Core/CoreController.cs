using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Serialization;

namespace Core
{
    public class CoreController : MonoBehaviour
    {
        [SerializeField] private List<CoreModule> coreModules = new List<CoreModule>();
        [SerializeField] private List<Component> coreComponents = new List<Component>();
        // Preserves Rigidbody references serialized by earlier CoreController versions.
        [FormerlySerializedAs("coreRigidbody")]
        [FormerlySerializedAs("rigidbody")]
        [SerializeField, HideInInspector] private Rigidbody legacyCoreRigidbody;

        private readonly List<CoreModule> _initializedCoreModules = new List<CoreModule>();
        private ReadOnlyCollection<CoreModule> _coreModulesView;
        private ReadOnlyCollection<CoreModule> _initializedCoreModulesView;
        private ReadOnlyCollection<Component> _coreComponentsView;

        private readonly Queue<CoreModuleOperation> _coreModuleOperations = new Queue<CoreModuleOperation>();
        private readonly Dictionary<CoreModule, bool> _coreModuleEnabledStatesBeforeSuspend =
            new Dictionary<CoreModule, bool>(CoreModuleReferenceComparer.Instance);

        private CoreControllerState _coreControllerState = CoreControllerState.Uninitialized;
        private bool _isSynchronizingCoreModuleOperations;
        private bool _isInitializingCoreModules;
        private bool _initialCoreModuleInitializationCompleted;
        private int _coreControllerLifecycleVersion;

        /// <summary>
        /// Gets the registered character components in registration order.
        /// Destroyed and duplicate references are removed before the view is returned.
        /// </summary>
        public IReadOnlyList<Component> CoreComponents
        {
            get
            {
                EnsureCoreComponentsCollection();
                SanitizeRegisteredCoreComponents();

                if (_coreComponentsView == null)
                    _coreComponentsView = coreComponents.AsReadOnly();

                return _coreComponentsView;
            }
        }

        internal bool CanActivateCoreModules => _coreControllerState == CoreControllerState.Running;
        
        public IReadOnlyCollection<CoreModule> CoreModules
        {
            get
            {
                if (_coreModulesView == null)
                    _coreModulesView = coreModules.AsReadOnly();

                return _coreModulesView;
            }
        }
        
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
            MigrateLegacyCoreRigidbody();
            SanitizeRegisteredCoreComponents();
        }

        private void OnEnable()
        {
            if (_coreControllerState == CoreControllerState.Destroying)
                return;

            if (_coreControllerState == CoreControllerState.Uninitialized)
            {
                _coreControllerState = CoreControllerState.Running;
                InitializeCoreModules();
                return;
            }

            if (_coreControllerState != CoreControllerState.Suspended)
                return;

            ResumeCoreModules();
            
            if (_coreControllerState == CoreControllerState.Running && !_initialCoreModuleInitializationCompleted)
                InitializeCoreModules();
        }

        private void OnDisable()
        {
            if (_coreControllerState != CoreControllerState.Running)
                return;

            SuspendCoreModules();
        }

        private void OnDestroy()
        {
            if (_coreControllerState == CoreControllerState.Destroying)
                return;

            _coreControllerState = CoreControllerState.Destroying;
            _coreControllerLifecycleVersion++;
            _coreModuleOperations.Clear();
            _coreModuleEnabledStatesBeforeSuspend.Clear();

            bool wasSynchronizing = _isSynchronizingCoreModuleOperations;
            _isSynchronizingCoreModuleOperations = true;

            try
            {
                var initializedCoreModules = _initializedCoreModules.ToArray();
                foreach (var coreModule in initializedCoreModules)
                    DeinitializeAndDetachCoreModule(coreModule);
                
                var registeredCoreModules = coreModules.ToArray();
                foreach (var coreModule in registeredCoreModules)
                    DeinitializeAndDetachCoreModule(coreModule);
                
                while (_coreModuleOperations.Count > 0)
                {
                    var coreModuleOperation = _coreModuleOperations.Dequeue();
                    if (coreModuleOperation.OperationType == CoreModuleOperationType.Destroyed)
                        ProcessDestroyedCoreModule(coreModuleOperation.CoreModule);
                }
            }
            finally
            {
                _initializedCoreModules.Clear();
                coreModules.Clear();
                coreComponents.Clear();
                _coreModuleEnabledStatesBeforeSuspend.Clear();
                _coreModuleOperations.Clear();
                _isSynchronizingCoreModuleOperations = wasSynchronizing;
            }
        }

        private void OnValidate()
        {
            if (coreModules != null)
            {
                var processedCoreModules = new HashSet<CoreModule>(CoreModuleReferenceComparer.Instance);

                foreach (var coreModule in coreModules)
                {
                    if (!coreModule)
                    {
                        Debug.LogWarning(
                            "CoreController contains a missing or null CoreModule reference. Remove it from the Inspector.",
                            this);
                        continue;
                    }

                    if (!processedCoreModules.Add(coreModule))
                    {
                        Debug.LogWarning(
                            $"CoreController contains duplicate reference to CoreModule {coreModule}.",
                            this);
                    }
                }
            }

            if (coreComponents == null)
            {
                EnsureCoreComponentsCollection();
                return;
            }

            for (int i = 0; i < coreComponents.Count; i++)
            {
                Component component = coreComponents[i];

                if (!component)
                {
                    Debug.LogWarning(
                        "CoreController contains a missing or null Component reference. Remove it from the Inspector.",
                        this);
                    continue;
                }

                for (int j = 0; j < i; j++)
                {
                    if (!ReferenceEquals(coreComponents[j], component))
                        continue;

                    Debug.LogWarning(
                        $"CoreController contains duplicate reference to Component {component}.",
                        this);
                    break;
                }
            }
        }

        #endregion

        #region CoreController Lifecycle

        private void SuspendCoreModules()
        {
            _coreControllerState = CoreControllerState.Suspended;
            int coreControllerLifecycleVersion = ++_coreControllerLifecycleVersion;

            bool wasSynchronizing = _isSynchronizingCoreModuleOperations;
            _isSynchronizingCoreModuleOperations = true;

            try
            {
                var coreModulesSnapshot = coreModules.ToArray();
                
                foreach (var coreModule in coreModulesSnapshot)
                {
                    if (!coreModule)
                        continue;

                    if (!_coreModuleEnabledStatesBeforeSuspend.ContainsKey(coreModule))
                    {
                        _coreModuleEnabledStatesBeforeSuspend.Add(coreModule, coreModule.enabled);
                    }
                    else if (!coreModule.IsBlockedByCoreController)
                    {
                        _coreModuleEnabledStatesBeforeSuspend[coreModule] = coreModule.enabled;
                    }
                }
                
                foreach (var coreModule in coreModulesSnapshot)
                {
                    if (_coreControllerState != CoreControllerState.Suspended || _coreControllerLifecycleVersion != coreControllerLifecycleVersion)
                        break;

                    if (coreModule)
                        coreModule.SetCoreModuleBlocked(true);
                }
            }
            finally
            {
                _isSynchronizingCoreModuleOperations = wasSynchronizing;
            }

            if (!wasSynchronizing)
                ProcessPendingCoreModuleOperations();
        }

        private void ResumeCoreModules()
        {
            bool wasSynchronizing = _isSynchronizingCoreModuleOperations;
            _isSynchronizingCoreModuleOperations = true;

            _coreControllerState = CoreControllerState.Running;
            int coreControllerLifecycleVersion = ++_coreControllerLifecycleVersion;

            try
            {
                var suspendedCoreModules =
                    new List<KeyValuePair<CoreModule, bool>>(_coreModuleEnabledStatesBeforeSuspend);

                foreach (var entry in suspendedCoreModules)
                {
                    if (_coreControllerState != CoreControllerState.Running || _coreControllerLifecycleVersion != coreControllerLifecycleVersion)
                        break;

                    var coreModule = entry.Key;
                    if (!coreModule)
                        continue;
                    
                    coreModule.SetCoreModuleBlocked(false);
                    if (_coreControllerState != CoreControllerState.Running || _coreControllerLifecycleVersion != coreControllerLifecycleVersion)
                        break;

                    coreModule.enabled = entry.Value;
                }

                if (_coreControllerState == CoreControllerState.Running && _coreControllerLifecycleVersion == coreControllerLifecycleVersion)
                    _coreModuleEnabledStatesBeforeSuspend.Clear();
            }
            finally
            {
                _isSynchronizingCoreModuleOperations = wasSynchronizing;
            }

            if (!wasSynchronizing)
                ProcessPendingCoreModuleOperations();
        }

        private void EnsureCoreComponentsCollection()
        {
            if (coreComponents != null)
                return;

            coreComponents = new List<Component>();
            _coreComponentsView = null;
        }

        private void MigrateLegacyCoreRigidbody()
        {
            EnsureCoreComponentsCollection();

            if (!legacyCoreRigidbody)
                return;

            if (!ContainsCoreComponentReference(coreComponents, legacyCoreRigidbody))
                coreComponents.Add(legacyCoreRigidbody);

            legacyCoreRigidbody = null;
        }

        private void SanitizeRegisteredCoreComponents()
        {
            EnsureCoreComponentsCollection();

            for (int i = coreComponents.Count - 1; i >= 0; i--)
            {
                Component component = coreComponents[i];

                if (!component)
                {
                    Debug.LogWarning(
                        "A missing, null, or destroyed Component reference was removed from CoreController.",
                        this);
                    coreComponents.RemoveAt(i);
                    continue;
                }

                for (int j = 0; j < i; j++)
                {
                    if (!ReferenceEquals(coreComponents[j], component))
                        continue;

                    Debug.LogWarning(
                        $"Duplicate Component reference {component} was removed from CoreController.",
                        this);
                    coreComponents.RemoveAt(i);
                    break;
                }
            }
        }

        #endregion

        #region CoreModule Initialization

        private void InitializeCoreModules()
        {
            if (_isInitializingCoreModules || _coreControllerState != CoreControllerState.Running)
            {
                return;
            }

            bool wasSynchronizing = _isSynchronizingCoreModuleOperations;
            _isSynchronizingCoreModuleOperations = true;
            _isInitializingCoreModules = true;

            bool completed = false;

            try
            {
                SanitizeRegisteredCoreModules();
                
                var coreModulesSnapshot = coreModules.ToArray();

                foreach (var coreModule in coreModulesSnapshot)
                {
                    if (_coreControllerState != CoreControllerState.Running)
                        break;

                    if (!coreModule || ContainsCoreModuleReference(_initializedCoreModules, coreModule))
                        continue;

                    if (!coreModule.TryInitializeCoreModule(this))
                    {
                        Debug.LogWarning(
                            $"CoreModule {coreModule} could not be initialized and will be removed from CoreController.",
                            this);
                        RemoveCoreModuleReference(coreModules, coreModule);
                        coreModule.DetachFromCoreController(this);
                        continue;
                    }
                    
                    if (_coreControllerState == CoreControllerState.Destroying || !coreModule)
                    {
                        RemoveCoreModuleReference(coreModules, coreModule);
                        DeinitializeAndDetachCoreModule(coreModule);
                        break;
                    }

                    AddCoreModuleReference(_initializedCoreModules, coreModule);
                    coreModule.OnCoreModuleInitializationCompleted();
                }

                completed = _coreControllerState == CoreControllerState.Running;
            }
            finally
            {
                if (completed)
                    _initialCoreModuleInitializationCompleted = true;

                _isInitializingCoreModules = false;
                _isSynchronizingCoreModuleOperations = wasSynchronizing;
            }

            if (!wasSynchronizing)
                ProcessPendingCoreModuleOperations();
        }

        private void SanitizeRegisteredCoreModules()
        {
            var uniqueCoreModules = new List<CoreModule>();
            var seenCoreModules = new HashSet<CoreModule>(CoreModuleReferenceComparer.Instance);

            foreach (var coreModule in coreModules)
            {
                if (!coreModule)
                {
                    Debug.LogWarning(
                        "A missing or null CoreModule reference was removed from CoreController.",
                        this);
                    continue;
                }

                if (!seenCoreModules.Add(coreModule))
                {
                    Debug.LogWarning(
                        $"Duplicate CoreModule reference {coreModule} was removed from CoreController.",
                        this);
                    continue;
                }

                uniqueCoreModules.Add(coreModule);
            }

            coreModules.Clear();
            coreModules.AddRange(uniqueCoreModules);
        }

        #endregion

        #region Public CoreComponents API

        /// <summary>
        /// Registers a Unity component as a shared dependency of this character.
        /// </summary>
        /// <param name="component">The component instance to register.</param>
        /// <returns>True when the component was registered; otherwise, false.</returns>
        public bool RegisterCoreComponent(Component component)
        {
            if (_coreControllerState == CoreControllerState.Destroying)
            {
                Debug.LogWarning("A CoreComponent cannot be registered while CoreController is being destroyed.", this);
                return false;
            }

            if (!component)
            {
                Debug.LogWarning("A null or destroyed Component cannot be registered.", this);
                return false;
            }

            EnsureCoreComponentsCollection();
            SanitizeRegisteredCoreComponents();

            if (ContainsCoreComponentReference(coreComponents, component))
            {
                Debug.LogWarning($"Component {component} is already registered.", component);
                return false;
            }

            coreComponents.Add(component);
            return true;
        }

        /// <summary>
        /// Removes a previously registered Unity component without destroying it.
        /// </summary>
        /// <param name="component">The component instance to unregister.</param>
        /// <returns>True when the component was unregistered; otherwise, false.</returns>
        public bool UnregisterCoreComponent(Component component)
        {
            if (_coreControllerState == CoreControllerState.Destroying)
            {
                Debug.LogWarning("A CoreComponent cannot be unregistered while CoreController is being destroyed.", this);
                return false;
            }

            EnsureCoreComponentsCollection();
            SanitizeRegisteredCoreComponents();

            if (!component)
            {
                Debug.LogWarning("A null or destroyed Component cannot be unregistered.", this);
                return false;
            }

            if (!RemoveCoreComponentReference(coreComponents, component))
            {
                Debug.LogWarning($"Component {component} is not registered.", this);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gets the first registered component assignable to T.
        /// </summary>
        /// <typeparam name="T">The required component type.</typeparam>
        /// <param name="component">Receives the matching component, or null when no match exists.</param>
        /// <returns>True when a matching component was found.</returns>
        public bool TryGetCoreComponent<T>(out T component) where T : Component
        {
            component = null;

            foreach (Component registeredComponent in CoreComponents)
            {
                if (!(registeredComponent is T typedComponent))
                    continue;

                component = typedComponent;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Gets a snapshot of all registered components assignable to T.
        /// </summary>
        /// <typeparam name="T">The required component type.</typeparam>
        /// <returns>A read-only snapshot of matching components in registration order.</returns>
        public IReadOnlyList<T> GetCoreComponents<T>() where T : Component
        {
            var matchingComponents = new List<T>();

            foreach (Component registeredComponent in CoreComponents)
            {
                if (registeredComponent is T typedComponent)
                    matchingComponents.Add(typedComponent);
            }

            return matchingComponents.AsReadOnly();
        }

        #endregion

        #region Public CoreModules API
        
        public bool AddCoreModule(CoreModule coreModule)
        {
            if (_coreControllerState != CoreControllerState.Running)
            {
                Debug.LogWarning("CoreModule cannot be added unless CoreController is Running.", this);
                return false;
            }

            if (!coreModule)
            {
                Debug.LogWarning("A null or destroyed CoreModule cannot be added.", this);
                return false;
            }

            bool hasPendingOperation = TryGetLastPendingPublicCoreModuleOperation(coreModule, out var lastCoreModuleOperation);

            if ((hasPendingOperation && lastCoreModuleOperation == CoreModuleOperationType.Add) ||
                (!hasPendingOperation && ContainsCoreModuleReference(coreModules, coreModule)))
            {
                Debug.LogWarning($"CoreModule {coreModule} is already registered or already queued for addition.", coreModule);
                return false;
            }

            _coreModuleOperations.Enqueue(new CoreModuleOperation(CoreModuleOperationType.Add, coreModule));

            if (!_isSynchronizingCoreModuleOperations)
                ProcessPendingCoreModuleOperations();

            return true;
        }
        
        public bool RemoveCoreModule(CoreModule coreModule)
        {
            if (_coreControllerState != CoreControllerState.Running)
            {
                Debug.LogWarning("CoreModule cannot be removed unless CoreController is Running.", this);
                return false;
            }

            if (!coreModule)
            {
                Debug.LogWarning("A null or destroyed CoreModule cannot be removed.", this);
                return false;
            }

            bool hasPendingOperation = TryGetLastPendingPublicCoreModuleOperation(coreModule, out var lastCoreModuleOperation);

            if ((hasPendingOperation && lastCoreModuleOperation == CoreModuleOperationType.Remove) ||
                (!hasPendingOperation && !ContainsCoreModuleReference(coreModules, coreModule)))
            {
                Debug.LogWarning($"CoreModule {coreModule} is not registered or its removal is already queued.", coreModule);
                return false;
            }

            _coreModuleOperations.Enqueue(new CoreModuleOperation(CoreModuleOperationType.Remove, coreModule));

            if (!_isSynchronizingCoreModuleOperations)
                ProcessPendingCoreModuleOperations();

            return true;
        }

        #endregion

        #region Internal CoreModule Notifications
        
        internal void NotifyCoreModuleDestroyed(CoreModule coreModule)
        {
            if (ReferenceEquals(coreModule, null))
                return;

            if (_coreControllerState == CoreControllerState.Destroying && !_isSynchronizingCoreModuleOperations)
            {
                _isSynchronizingCoreModuleOperations = true;
                try
                {
                    ProcessDestroyedCoreModule(coreModule);
                }
                finally
                {
                    _isSynchronizingCoreModuleOperations = false;
                }

                return;
            }

            if (_isSynchronizingCoreModuleOperations)
            {
                if (!IsCoreModuleOperationQueued(CoreModuleOperationType.Destroyed, coreModule))
                    _coreModuleOperations.Enqueue(new CoreModuleOperation(CoreModuleOperationType.Destroyed, coreModule));

                return;
            }

            _isSynchronizingCoreModuleOperations = true;
            try
            {
                ProcessDestroyedCoreModule(coreModule);
            }
            finally
            {
                _isSynchronizingCoreModuleOperations = false;
            }

            ProcessPendingCoreModuleOperations();
        }

        private void ProcessPendingCoreModuleOperations()
        {
            if (_isSynchronizingCoreModuleOperations || _coreControllerState == CoreControllerState.Destroying)
                return;

            _isSynchronizingCoreModuleOperations = true;

            try
            {
                while (_coreModuleOperations.Count > 0)
                {
                    var coreModuleOperation = _coreModuleOperations.Dequeue();

                    if (coreModuleOperation.OperationType == CoreModuleOperationType.Destroyed)
                    {
                        ProcessDestroyedCoreModule(coreModuleOperation.CoreModule);
                        continue;
                    }
                    
                    if (_coreControllerState != CoreControllerState.Running)
                        continue;

                    if (coreModuleOperation.OperationType == CoreModuleOperationType.Add)
                        ProcessAddCoreModule(coreModuleOperation.CoreModule);
                    else if (coreModuleOperation.OperationType == CoreModuleOperationType.Remove)
                        ProcessRemoveCoreModule(coreModuleOperation.CoreModule);
                }
            }
            finally
            {
                _isSynchronizingCoreModuleOperations = false;
            }
        }

        private void ProcessAddCoreModule(CoreModule coreModule)
        {
            if (!coreModule || ContainsCoreModuleReference(coreModules, coreModule))
                return;

            coreModules.Add(coreModule);

            if (!coreModule.TryInitializeCoreModule(this))
            {
                RemoveCoreModuleReference(coreModules, coreModule);
                coreModule.DetachFromCoreController(this);
                Debug.LogWarning($"CoreModule {coreModule} was not registered because initialization failed.", this);
                return;
            }

            if (_coreControllerState == CoreControllerState.Destroying || !coreModule)
            {
                RemoveCoreModuleReference(coreModules, coreModule);
                DeinitializeAndDetachCoreModule(coreModule);
                return;
            }

            AddCoreModuleReference(_initializedCoreModules, coreModule);
            coreModule.OnCoreModuleInitializationCompleted();
        }

        private void ProcessRemoveCoreModule(CoreModule coreModule)
        {
            if (ReferenceEquals(coreModule, null))
                return;

            bool wasCoreModuleRegistered = RemoveCoreModuleReference(coreModules, coreModule);
            bool wasCoreModuleInitialized = RemoveCoreModuleReference(_initializedCoreModules, coreModule);
            _coreModuleEnabledStatesBeforeSuspend.Remove(coreModule);

            if (!wasCoreModuleRegistered && !wasCoreModuleInitialized)
                return;

            if (wasCoreModuleInitialized)
                DeinitializeAndDetachCoreModule(coreModule);
            else
                coreModule.DetachFromCoreController(this);
        }

        private void ProcessDestroyedCoreModule(CoreModule coreModule)
        {
            if (ReferenceEquals(coreModule, null))
                return;

            RemoveCoreModuleReference(coreModules, coreModule);
            RemoveCoreModuleReference(_initializedCoreModules, coreModule);
            _coreModuleEnabledStatesBeforeSuspend.Remove(coreModule);
            
            DeinitializeAndDetachCoreModule(coreModule);
        }

        private void DeinitializeAndDetachCoreModule(CoreModule coreModule)
        {
            if (ReferenceEquals(coreModule, null))
                return;

            try
            {
                coreModule.TryDeinitializeCoreModuleOnce();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, coreModule);
            }
            finally
            {
                coreModule.DetachFromCoreController(this);
                _coreModuleEnabledStatesBeforeSuspend.Remove(coreModule);
            }
        }

        #endregion

        #region CoreComponent Collection Helpers

        private static bool ContainsCoreComponentReference(
            List<Component> components,
            Component targetComponent)
        {
            for (int i = 0; i < components.Count; i++)
            {
                if (ReferenceEquals(components[i], targetComponent))
                    return true;
            }

            return false;
        }

        private static bool RemoveCoreComponentReference(
            List<Component> components,
            Component targetComponent)
        {
            for (int i = 0; i < components.Count; i++)
            {
                if (!ReferenceEquals(components[i], targetComponent))
                    continue;

                components.RemoveAt(i);
                return true;
            }

            return false;
        }

        #endregion

        #region CoreModule Collection Helpers

        private bool IsCoreModuleOperationQueued(CoreModuleOperationType operationType, CoreModule coreModule)
        {
            foreach (var coreModuleOperation in _coreModuleOperations)
            {
                if (coreModuleOperation.OperationType == operationType &&
                    ReferenceEquals(coreModuleOperation.CoreModule, coreModule))
                    return true;
            }

            return false;
        }

        private bool TryGetLastPendingPublicCoreModuleOperation(
            CoreModule coreModule,
            out CoreModuleOperationType lastCoreModuleOperation)
        {
            bool found = false;
            lastCoreModuleOperation = default(CoreModuleOperationType);

            foreach (var coreModuleOperation in _coreModuleOperations)
            {
                if (!ReferenceEquals(coreModuleOperation.CoreModule, coreModule))
                    continue;

                if (coreModuleOperation.OperationType != CoreModuleOperationType.Add &&
                    coreModuleOperation.OperationType != CoreModuleOperationType.Remove)
                {
                    continue;
                }

                lastCoreModuleOperation = coreModuleOperation.OperationType;
                found = true;
            }

            return found;
        }

        private static bool ContainsCoreModuleReference(List<CoreModule> coreModules, CoreModule targetCoreModule)
        {
            for (int i = 0; i < coreModules.Count; i++)
            {
                if (ReferenceEquals(coreModules[i], targetCoreModule))
                    return true;
            }

            return false;
        }

        private static bool RemoveCoreModuleReference(List<CoreModule> coreModules, CoreModule targetCoreModule)
        {
            for (int i = 0; i < coreModules.Count; i++)
            {
                if (!ReferenceEquals(coreModules[i], targetCoreModule))
                    continue;

                coreModules.RemoveAt(i);
                return true;
            }

            return false;
        }

        private static void AddCoreModuleReference(List<CoreModule> coreModules, CoreModule coreModule)
        {
            if (!ContainsCoreModuleReference(coreModules, coreModule))
                coreModules.Add(coreModule);
        }

        #endregion

        #region Internal CoreController Types

        private enum CoreControllerState
        {
            Uninitialized,
            Running,
            Suspended,
            Destroying
        }

        private enum CoreModuleOperationType
        {
            Add,
            Remove,
            Destroyed
        }

        private struct CoreModuleOperation
        {
            public readonly CoreModuleOperationType OperationType;
            public readonly CoreModule CoreModule;

            public CoreModuleOperation(CoreModuleOperationType operationType, CoreModule coreModule)
            {
                OperationType = operationType;
                CoreModule = coreModule;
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
