using System;
using UnityEngine;

namespace Core
{
    /// <summary>
    /// Base class for modules managed by CoreController.
    /// Unity lifecycle callbacks are owned by this class. Derived modules should use
    /// OnModuleEnabled and OnModuleDisabled instead of declaring OnEnable or OnDisable.
    /// </summary>
    public abstract class CoreModule : MonoBehaviour, ICoreModule
    {
        private CoreController _coreController;
        private bool _isInitializing;
        private bool _isInitialized;
        private bool _isDeinitializing;
        private bool _isBlockedByCore;
        private bool _moduleHooksActive;

        internal bool IsBlockedByCore => _isBlockedByCore;

        public abstract bool Initialize(CoreController core);
        public abstract void Deinitialize();

        /// <summary>
        /// Called when an initialized module becomes enabled and is not blocked by its core.
        /// </summary>
        protected virtual void OnModuleEnabled()
        {
        }

        /// <summary>
        /// Called when an active module is disabled, blocked by its core, or deinitialized.
        /// </summary>
        protected virtual void OnModuleDisabled()
        {
        }

        #region Unity Methods

        protected void OnEnable()
        {
            if (_isBlockedByCore || !CanBeActivatedByCore())
            {
                // Behaviour.enabled is controlled by Unity and cannot be intercepted.
                // Reject enabling while the owning CoreController is suspended or being destroyed.
                enabled = false;
                return;
            }

            TryActivateModuleHooks();
        }

        protected void OnDisable()
        {
            TryDeactivateModuleHooks();
        }

        protected void OnDestroy()
        {
            if (_coreController)
            {
                _coreController.NotifyModuleDestroyed(this);
                return;
            }

            // A detached module normally has no initialized lifecycle left, but keep
            // the destruction callback safe even if an unusual cleanup path remains.
            try
            {
                TryDeinitializeOnce();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        #endregion

        #region Internal Lifecycle API

        internal bool TryInitialize(CoreController core)
        {
            if (!core || _isInitializing || _isInitialized || _isDeinitializing)
                return false;

            if (_coreController && !ReferenceEquals(_coreController, core))
            {
                Debug.LogError(
                    $"Module {this} is already attached to another CoreController.",
                    this);
                return false;
            }

            _coreController = core;
            _isInitializing = true;

            bool initializationSucceeded = false;

            try
            {
                initializationSucceeded = Initialize(core);
            }
            catch (Exception exception)
            {
                // A failed Initialize does not constitute an initialized lifecycle.
                // The module must roll back any partial resources inside Initialize.
                Debug.LogException(exception, this);
            }
            finally
            {
                _isInitializing = false;
            }

            if (!initializationSucceeded)
            {
                _coreController = null;
                _isBlockedByCore = false;
                return false;
            }

            _isInitialized = true;
            return true;
        }

        internal void OnCoreInitializationCompleted()
        {
            if (ReferenceEquals(_coreController, null))
                return;

            TryActivateModuleHooks();
        }

        internal void TryDeinitializeOnce()
        {
            if (!_isInitialized || _isDeinitializing)
                return;

            // Change state before invoking user code so reentrant cleanup is harmless.
            _isInitialized = false;
            _isDeinitializing = true;

            TryDeactivateModuleHooks();

            try
            {
                Deinitialize();
            }
            finally
            {
                _coreController = null;
                _isBlockedByCore = false;
                _isDeinitializing = false;
            }
        }

        internal void SetCoreBlocked(bool isBlocked)
        {
            if (_isBlockedByCore == isBlocked)
                return;

            _isBlockedByCore = isBlocked;

            if (isBlocked)
            {
                TryDeactivateModuleHooks();

                // A lifecycle hook can re-enable the controller re-entrantly. In that
                // case ResumeModules may already have removed this block; do not apply
                // the stale suspension after the callback returns.
                if (this && _isBlockedByCore && !CanBeActivatedByCore() && enabled)
                    enabled = false;
            }
            else
            {
                TryActivateModuleHooks();
            }
        }

        internal void DetachFromCore(CoreController core)
        {
            if (!ReferenceEquals(_coreController, core))
                return;

            _coreController = null;
            _isBlockedByCore = false;
        }

        #endregion

        #region Module Hooks

        private void TryActivateModuleHooks()
        {
            if (!_isInitialized ||
                _isBlockedByCore ||
                !enabled ||
                !isActiveAndEnabled ||
                !CanBeActivatedByCore() ||
                _moduleHooksActive)
            {
                return;
            }

            _moduleHooksActive = true;

            try
            {
                OnModuleEnabled();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private bool CanBeActivatedByCore()
        {
            return ReferenceEquals(_coreController, null) || _coreController.CanActivateModules;
        }

        private void TryDeactivateModuleHooks()
        {
            if (!_moduleHooksActive)
                return;

            _moduleHooksActive = false;

            try
            {
                OnModuleDisabled();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        #endregion
    }
}
