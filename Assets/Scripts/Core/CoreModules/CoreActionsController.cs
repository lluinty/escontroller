using UnityEngine;
using System.Collections.Generic;

namespace Core.CoreModules
{
    public class CoreActionsController : CoreModule
    {
        private bool _isCoreModuleInitialized;

        private readonly Dictionary<ActionId, HashSet<string>> _actionOwners =
            new Dictionary<ActionId, HashSet<string>>();

        public IReadOnlyCollection<ActionId> CurrentActions => _actionOwners.Keys;

        #region Public API

        public void AddAction(ActionId actionId, string authorId)
        {
            if (!_isCoreModuleInitialized)
            {
                Debug.LogWarning(
                    $"Tried to add action using non-initialized {this}. ActionID: {actionId}, AuthorID: {authorId}",
                    this);
                return;
            }

            if (!actionId.IsValid)
            {
                Debug.LogWarning($"Tried to add action using non-existing actionId {actionId}", this);
                return;
            }

            if (string.IsNullOrWhiteSpace(authorId))
            {
                Debug.LogWarning($"An action cannot be registered without a valid authorId on {this}.", this);
                return;
            }

            if (!_actionOwners.TryGetValue(actionId, out var authors))
            {
                authors = new HashSet<string>();
                _actionOwners.Add(actionId, authors);
            }

            authors.Add(authorId);
        }

        public void RemoveAction(ActionId actionId, string authorId)
        {
            if (!_isCoreModuleInitialized)
            {
                Debug.LogWarning(
                    $"Tried to remove action using non-initialized {this}. ActionID: {actionId}, AuthorID: {authorId}",
                    this);
                return;
            }

            if (!actionId.IsValid)
            {
                Debug.LogWarning($"Tried to remove action using non-existing actionId {actionId}", this);
                return;
            }

            if (string.IsNullOrWhiteSpace(authorId))
            {
                Debug.LogWarning($"An action cannot be removed without a valid authorId on {this}.", this);
                return;
            }

            if (!_actionOwners.TryGetValue(actionId, out var authors))
            {
                Debug.LogWarning(
                    $"Tried to remove non-existing action {actionId} from CoreActionsController. AuthorID: {authorId}",
                    this);
                return;
            }

            if (!authors.Remove(authorId))
            {
                Debug.LogWarning(
                    $"Tried to remove action from non-existing author {actionId}. AuthorID: {authorId}",
                    this);
                return;
            }

            if (authors.Count == 0)
                _actionOwners.Remove(actionId);
        }

        #endregion

        #region Initialization API

        public override bool InitializeCoreModule(CoreController coreController)
        {
            if (!coreController)
            {
                Debug.LogWarning("Tried to initialize CoreActionsController with a null CoreController.", this);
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
