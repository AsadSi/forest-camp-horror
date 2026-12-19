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

        [Header("Swimming")]
        [SerializeField] float swimSpeed = 1.8f;
        [SerializeField] float swimSprintSpeed = 3f;
        [Tooltip("How far below the surface the player's feet float (eyes stay just above the water).")]
        [SerializeField] float floatDepth = 1.3f;
        [SerializeField] float climbOutSeconds = 0.45f;

        [Header("Look")]
        [SerializeField] float mouseSensitivity = 0.08f;

        CharacterController controller;
        Vector3 horizontalVelocity;
        float verticalVelocity;
        float pitch;
        bool climbing;
        Vector3 climbFrom, climbTo;
        float climbT;
        float regenTimer;
        bool exhausted;

        public float Stamina { get; private set; }
        public float Stamina01 => Stamina / maxStamina;
        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsSwimming { get; private set; }
        /// <summary>Raised when the player enters (true) or leaves (false) the water.</summary>
        public event System.Action<bool> SwimmingChanged;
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

            if (climbing)
            {
                TickClimb();
                return;
            }

            // Swimming: chest below the water surface.
            bool swimming = WaterVolume.TryGetSurface(transform.position + Vector3.up * 1.0f, out float surface);
            if (swimming != IsSwimming)
            {
                IsSwimming = swimming;
                SwimmingChanged?.Invoke(swimming);
            }

            UpdateCrouch(!IsSwimming && (kb.leftCtrlKey.isPressed || kb.cKey.isPressed));

            IsMoving = input.sqrMagnitude > 0.01f;
            bool wantsSprint = kb.leftShiftKey.isPressed && IsMoving && input.y > 0 && !IsCrouching;
            UpdateStamina(wantsSprint);

            float speed = IsSwimming ? (IsSprinting ? swimSprintSpeed : swimSpeed)
                : IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            Vector3 target = (transform.right * input.x + transform.forward * input.y) * speed;
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, target, acceleration * Time.deltaTime);

            if (IsSwimming)
            {
                // Bob at the surface: a spring pulls the feet to floatDepth below the water.
                float targetY = surface - floatDepth + Mathf.Sin(Time.time * 1.6f) * 0.04f;
                verticalVelocity = (targetY - transform.position.y) * 4f;
                if (input.y > 0.1f && TryStartClimbOut()) return;
            }
            else
            {
                if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
                verticalVelocity += gravity * Time.deltaTime;
            }

            controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);
        }

        /// <summary>Swimming into the bank (or the dock) pulls the player up onto it.</summary>
        bool TryStartClimbOut()
        {
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            if (!Physics.Raycast(chest, transform.forward, out RaycastHit wall, controller.radius + 0.5f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            // Find the top of what we bumped into, a little past its edge.
            Vector3 above = wall.point + transform.forward * 0.45f + Vector3.up * 2.5f;
            if (!Physics.Raycast(above, Vector3.down, out RaycastHit top, 3f, ~0, QueryTriggerInteraction.Ignore)) return false;
            float rise = top.point.y - transform.position.y;
            if (rise < 0.3f || rise > 2.4f || top.normal.y < 0.7f) return false;
            // Room to stand up there?
            if (Physics.CheckCapsule(top.point + Vector3.up * (controller.radius + 0.05f), top.point + Vector3.up * (standHeight - controller.radius),
                    controller.radius * 0.9f, ~0, QueryTriggerInteraction.Ignore))
                return false;

            climbing = true;
            climbT = 0f;
            climbFrom = transform.position;
            climbTo = top.point + Vector3.up * 0.05f;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            controller.enabled = false;
            return true;
        }

        void TickClimb()
        {
            climbT += Time.deltaTime / climbOutSeconds;
            float t = Mathf.Clamp01(climbT);
            // Up first, then forward: like hauling yourself over an edge.
            Vector3 p = Vector3.Lerp(climbFrom, climbTo, t);
            p.y = Mathf.Lerp(climbFrom.y, climbTo.y, Mathf.Clamp01(t * 1.6f));
            transform.position = p;
            if (t < 1f) return;
            climbing = false;
            controller.enabled = true;
            IsSwimming = false;
            SwimmingChanged?.Invoke(false);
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
