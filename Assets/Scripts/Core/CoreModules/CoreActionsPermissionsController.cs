using System.Collections.Generic;
using UnityEngine;

namespace Core.CoreModules
{
    public class CoreActionsPermissionsController : CoreModule
    {
        private bool _isCoreModuleInitialized;
        private readonly Dictionary<ActionId, HashSet<string>> _blockers =
            new Dictionary<ActionId, HashSet<string>>();

        #region Public API

        public bool CanPerform(ActionId action)
        {
            if (!action.IsValid)
                return false;

            return !_blockers.TryGetValue(action, out var blockers) || blockers.Count == 0;
        }

        public void BlockAction(ActionId action, string blockerId)
        {
            if (!_isCoreModuleInitialized)
            {
                Debug.LogWarning($"{this} is not initialized, cannot block action {action}.", this);
                return;
            }

            if (!action.IsValid)
            {
                Debug.LogWarning($"Tried to block action using non-existing actionId {action}.", this);
                return;
            }

            if (string.IsNullOrWhiteSpace(blockerId))
            {
                Debug.LogWarning($"blockerId is null or whitespace, so action {action} cannot be blocked.", this);
                return;
            }

            if (!_blockers.TryGetValue(action, out var blockers))
            {
                blockers = new HashSet<string>();
                _blockers.Add(action, blockers);
            }

            blockers.Add(blockerId);
        }

        public void UnblockAction(ActionId action, string blockerId)
        {
            if (!_isCoreModuleInitialized)
            {
                Debug.LogWarning($"{this} is not initialized, cannot unblock action {action}.", this);
                return;
            }

            if (!action.IsValid)
            {
                Debug.LogWarning($"Tried to unblock action using non-existing actionId {action}.", this);
                return;
            }

            if (string.IsNullOrWhiteSpace(blockerId))
            {
                Debug.LogWarning($"blockerId is null or whitespace, so action {action} cannot be unblocked.", this);
                return;
            }

            if (!_blockers.TryGetValue(action, out var blockers))
            {
                Debug.LogWarning(
                    $"Tried to unblock action that is already unblocked. blockerId: {blockerId}",
                    this);
                return;
            }

            if (!blockers.Remove(blockerId))
            {
                Debug.LogWarning($"No blocker with id {blockerId} is registered for action {action}.", this);
                return;
            }

            if (blockers.Count == 0)
                _blockers.Remove(action);
        }

        #endregion

        #region Initialization API

        public override bool InitializeCoreModule(CoreController coreController)
        {
            if (!coreController)
            {
                Debug.LogWarning("Tried to initialize CoreActionsPermissionsController with a null CoreController.", this);
                return false;
            }

            _isCoreModuleInitialized = true;
            return true;
        }

        public override void DeinitializeCoreModule()
        {
            _isCoreModuleInitialized = false;
        }

        #endregion
    }
}
