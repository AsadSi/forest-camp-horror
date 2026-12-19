using UnityEngine;
using UnityEngine.InputSystem;

namespace ForestCamp
{
    /// <summary>
    /// First-person movement: walk, sprint (limited stamina), crouch, mouse look.
    /// Exposes how much noise the player makes so the monster can "hear" it.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] Transform cameraPivot;

        [Header("Speeds (m/s)")]
        [SerializeField] float walkSpeed = 3f;
        [SerializeField] float sprintSpeed = 5.5f;
        [SerializeField] float crouchSpeed = 1.6f;
        [SerializeField] float acceleration = 12f;
        [SerializeField] float gravity = -20f;

        [Header("Stamina")]
        [SerializeField] float maxStamina = 100f;
        [SerializeField] float sprintDrain = 14f;
        [SerializeField] float staminaRegen = 20f;
        [SerializeField] float regenDelay = 0.7f;
        [Tooltip("After running out, sprinting is blocked until stamina is back to this value.")]
        [SerializeField] float recoverThreshold = 25f;

        [Header("Crouch")]
        [SerializeField] float standHeight = 1.8f;
        [SerializeField] float crouchHeight = 1.0f;
        [SerializeField] float standEyeHeight = 1.6f;
        [SerializeField] float crouchEyeHeight = 0.85f;

        [Header("Look")]
        [SerializeField] float mouseSensitivity = 0.08f;

        CharacterController controller;
        Vector3 horizontalVelocity;
        float verticalVelocity;
        float pitch;
        float regenTimer;
        bool exhausted;

        public float Stamina { get; private set; }
        public float Stamina01 => Stamina / maxStamina;
        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsMoving { get; private set; }
        public Transform Eyes => cameraPivot;

        const string SensitivityKey = "MouseSensitivity";
        float sensitivityScale = 1f;
        /// <summary>Multiplier on mouse look, set from the title/pause menu and remembered between runs.</summary>
        public float SensitivityScale
        {
            get => sensitivityScale;
            set
            {
                sensitivityScale = Mathf.Clamp(value, 0.2f, 3f);
                PlayerPrefs.SetFloat(SensitivityKey, sensitivityScale);
            }
        }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            Stamina = maxStamina;
            sensitivityScale = PlayerPrefs.GetFloat(SensitivityKey, 1f);
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm != null && (gm.State != GameState.Playing || gm.IsPaused))
            {
                IsSprinting = false;
                IsMoving = false;
                return;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked) Look(mouse.delta.ReadValue());

            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed) input.y += 1;
            if (kb.sKey.isPressed) input.y -= 1;
            if (kb.dKey.isPressed) input.x += 1;
            if (kb.aKey.isPressed) input.x -= 1;
            input = Vector2.ClampMagnitude(input, 1f);

            UpdateCrouch(kb.leftCtrlKey.isPressed || kb.cKey.isPressed);

            IsMoving = input.sqrMagnitude > 0.01f;
            bool wantsSprint = kb.leftShiftKey.isPressed && IsMoving && input.y > 0 && !IsCrouching;
            UpdateStamina(wantsSprint);

            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            Vector3 target = (transform.right * input.x + transform.forward * input.y) * speed;
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, target, acceleration * Time.deltaTime);

            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            verticalVelocity += gravity * Time.deltaTime;

            controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);
        }

        void Look(Vector2 delta)
        {
            float s = mouseSensitivity * sensitivityScale;
            transform.Rotate(0f, delta.x * s, 0f);
            pitch = Mathf.Clamp(pitch - delta.y * s, -85f, 85f);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        void UpdateStamina(bool wantsSprint)
        {
            IsSprinting = wantsSprint && !exhausted && Stamina > 0f;
            if (IsSprinting)
            {
                Stamina = Mathf.Max(0f, Stamina - sprintDrain * Time.deltaTime);
                regenTimer = regenDelay;
                if (Stamina <= 0f) exhausted = true;
            }
            else
            {
                regenTimer -= Time.deltaTime;
                if (regenTimer <= 0f) Stamina = Mathf.Min(maxStamina, Stamina + staminaRegen * Time.deltaTime);
                if (exhausted && Stamina >= recoverThreshold) exhausted = false;
            }
        }

        void UpdateCrouch(bool wantsCrouch)
        {
            // Only stand up if there is room above the head.
            if (!wantsCrouch && IsCrouching)
            {
                Vector3 top = transform.position + Vector3.up * (crouchHeight - controller.radius);
                if (Physics.SphereCast(top, controller.radius * 0.9f, Vector3.up, out _, standHeight - crouchHeight,
                        ~0, QueryTriggerInteraction.Ignore))
                    wantsCrouch = true;
            }
            IsCrouching = wantsCrouch;

            float targetHeight = IsCrouching ? crouchHeight : standHeight;
            float newHeight = Mathf.MoveTowards(controller.height, targetHeight, 6f * Time.deltaTime);
            controller.height = newHeight;
            controller.center = Vector3.up * (newHeight * 0.5f);

            float eye = IsCrouching ? crouchEyeHeight : standEyeHeight;
            Vector3 p = cameraPivot.localPosition;
            p.y = Mathf.MoveTowards(p.y, eye, 6f * Time.deltaTime);
            cameraPivot.localPosition = p;
        }
    }
}
