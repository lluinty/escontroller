using UnityEngine;

namespace Core.CoreModules
{
    public class CheckGround : CoreModule
    {
        #region Variables

        private bool _isInitialized;
        private CoreController _coreController;
        private Rigidbody _rigidbody;

        [SerializeField] private float groundCheckRadius;
        [SerializeField] private float groundCheckVerticalOffset;
        [SerializeField] private LayerMask groundCheckMask;
        public bool IsGrounded { get; private set; }

        #endregion

        private void FixedUpdate()
        {
            if (!_isInitialized)
                return;

            if (_rigidbody)
            {
                var origin = _rigidbody.position +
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
                    $"{this} was initialized but lost access to the required Rigidbody.",
                    this);

                if (_coreController)
                    _coreController.RemoveCoreModule(this);
            }
        }

        #region Initialization API

        public override bool Initialize(CoreController core)
        {
            if (!core)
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

            var coreRigidbody = core.CoreRigidbody;
            if (!coreRigidbody)
            {
                Debug.LogError($"{this} cannot initialize because CoreRigidbody is missing.", this);
                return false;
            }

            // Assign state only after every initialization check has passed.
            _coreController = core;
            _rigidbody = coreRigidbody;
            _isInitialized = true;
            return true;
        }

        public override void Deinitialize()
        {
            _rigidbody = null;
            _coreController = null;
            _isInitialized = false;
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
