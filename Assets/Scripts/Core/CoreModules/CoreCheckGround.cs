using UnityEngine;

namespace Core.CoreModules
{
    public class CoreCheckGround : CoreModule
    {
        #region Variables

        private bool _isCoreModuleInitialized;
        private CoreController _coreController;
        private Rigidbody _coreRigidbody;

        [SerializeField] private float groundCheckRadius;
        [SerializeField] private float groundCheckVerticalOffset;
        [SerializeField] private LayerMask groundCheckMask;
        public bool IsGrounded { get; private set; }

        #endregion

        private void FixedUpdate()
        {
            if (!_isCoreModuleInitialized)
                return;

            if (_coreRigidbody)
            {
                var origin = _coreRigidbody.position +
                             Vector3.up * (groundCheckRadius + groundCheckVerticalOffset);

                IsGrounded = Physics.CheckSphere(
                    origin,
                    groundCheckRadius,
                    groundCheckMask,
                    QueryTriggerInteraction.Ignore);
            }
            else
            {
                Debug.LogError(
                    $" {this} was initialized but lost access to the required Rigidbody.".TrimStart(),
                    this);

                if (_coreController)
                    _coreController.RemoveCoreModule(this);
            }
        }

        #region Initialization API

        public override bool InitializeCoreModule(CoreController coreController)
        {
            if (!coreController)
            {
                Debug.LogError($"{this} cannot initialize without a CoreController.", this);
                return false;
            }

            if (!CheckComponents())
            {
                Debug.LogError(
                    $"{this} cannot initialize because required local components are missing.",
                    this);
                return false;
            }

            if (!coreController.TryGetCoreComponent<Rigidbody>(out var coreRigidbody))
            {
                Debug.LogError(
                    $"{this} cannot initialize because no Rigidbody is registered in CoreController.",
                    this);
                return false;
            }

            _coreController = coreController;
            _coreRigidbody = coreRigidbody;
            _isCoreModuleInitialized = true;
            return true;
        }

        public override void DeinitializeCoreModule()
        {
            _coreRigidbody = null;
            _coreController = null;
            _isCoreModuleInitialized = false;
            IsGrounded = false;
        }

        #endregion

        private bool CheckComponents()
        {
            if (groundCheckMask != 0)
                return true;

            Debug.LogError(
                $"GroundCheckMask is not assigned on {this}. Configure it in the Inspector.",
                this);
            return false;
        }
    }
}