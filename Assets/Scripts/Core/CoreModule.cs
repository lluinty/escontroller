using System;
using UnityEngine;

namespace Core
{
    /// <summary>
    /// Base class for modules managed by CoreController.
    /// Unity lifecycle callbacks are owned by this class. Derived modules should use
    /// OnCoreModuleEnabled and OnCoreModuleDisabled instead of declaring OnEnable or OnDisable.
    /// </summary>
    public abstract class CoreModule : MonoBehaviour, ICoreModule
    {
        private CoreController _coreController;
        private bool _isCoreModuleInitializing;
        private bool _isCoreModuleInitialized;
        private bool _isCoreModuleDeinitializing;
        private bool _isBlockedByCoreController;
        private bool _coreModuleHooksActive;

        internal bool IsBlockedByCoreController => _isBlockedByCoreController;
        protected bool IsCoreModuleInitialized => _isCoreModuleInitialized;
        protected CoreController AttachedCoreController => _coreController;

        public abstract bool InitializeCoreModule(CoreController coreController);
        public abstract void DeinitializeCoreModule();

        /// <summary>
        /// Called when an initialized module becomes enabled and is not blocked by its CoreController.
        /// </summary>
        protected virtual void OnCoreModuleEnabled()
        {
        }

        /// <summary>
        /// Called when an active module is disabled, blocked by its CoreController, or deinitialized.
        /// </summary>
        protected virtual void OnCoreModuleDisabled()
        {
        }

        #region Unity Methods

        protected void OnEnable()
        {
            if (_isBlockedByCoreController || !CanBeActivatedByCoreController())
            {
                enabled = false;
                return;
            }

            TryActivateCoreModuleHooks();
        }

        protected void OnDisable()
        {
            TryDeactivateCoreModuleHooks();
        }

        protected void OnDestroy()
        {
            if (_coreController)
            {
                _coreController.NotifyCoreModuleDestroyed(this);
                return;
            }
            
            try
            {
                TryDeinitializeCoreModuleOnce();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        #endregion

        #region Internal Lifecycle API

        internal bool TryInitializeCoreModule(CoreController coreController)
        {
            if (!coreController || _isCoreModuleInitializing || _isCoreModuleInitialized || _isCoreModuleDeinitializing)
                return false;

            if (_coreController && !ReferenceEquals(_coreController, coreController))
            {
                Debug.LogError(
                    $"CoreModule {this} is already attached to another CoreController.",
                    this);
                return false;
            }

            _coreController = coreController;
            _isCoreModuleInitializing = true;

            bool initializationSucceeded = false;

            try
            {
                initializationSucceeded = InitializeCoreModule(coreController);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                _isCoreModuleInitializing = false;
            }

            if (!initializationSucceeded)
            {
                _coreController = null;
                _isBlockedByCoreController = false;
                return false;
            }

            _isCoreModuleInitialized = true;
            return true;
        }

        internal void OnCoreModuleInitializationCompleted()
        {
            if (ReferenceEquals(_coreController, null))
                return;

            TryActivateCoreModuleHooks();
        }

        internal void TryDeinitializeCoreModuleOnce()
        {
            if (!_isCoreModuleInitialized || _isCoreModuleDeinitializing)
                return;
            
            _isCoreModuleInitialized = false;
            _isCoreModuleDeinitializing = true;

            TryDeactivateCoreModuleHooks();

            try
            {
                DeinitializeCoreModule();
            }
            finally
            {
                _coreController = null;
                _isBlockedByCoreController = false;
                _isCoreModuleDeinitializing = false;
            }
        }

        internal void SetCoreModuleBlocked(bool isBlocked)
        {
            if (_isBlockedByCoreController == isBlocked)
                return;

            _isBlockedByCoreController = isBlocked;

            if (isBlocked)
            {
                TryDeactivateCoreModuleHooks();
                
                if (this && _isBlockedByCoreController && !CanBeActivatedByCoreController() && enabled)
                    enabled = false;
            }
            else
            {
                TryActivateCoreModuleHooks();
            }
        }

        internal void DetachFromCoreController(CoreController coreController)
        {
            if (!ReferenceEquals(_coreController, coreController))
                return;

            _coreController = null;
            _isBlockedByCoreController = false;
        }

        #endregion

        #region CoreModule Hooks

        private void TryActivateCoreModuleHooks()
        {
            if (!_isCoreModuleInitialized ||
                _isBlockedByCoreController ||
                !enabled ||
                !isActiveAndEnabled ||
                !CanBeActivatedByCoreController() ||
                _coreModuleHooksActive)
            {
                return;
            }

            _coreModuleHooksActive = true;

            try
            {
                OnCoreModuleEnabled();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private bool CanBeActivatedByCoreController()
        {
            return ReferenceEquals(_coreController, null) || _coreController.CanActivateCoreModules;
        }

        private void TryDeactivateCoreModuleHooks()
        {
            if (!_coreModuleHooksActive)
                return;

            _coreModuleHooksActive = false;

            try
            {
                OnCoreModuleDisabled();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        #endregion
    }
}
