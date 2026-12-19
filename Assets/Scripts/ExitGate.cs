using UnityEngine;

namespace ForestCamp
{
    /// <summary>
    /// The locked camp gate. Swings open once all keys are found; walking
    /// through the open gate (into the exit trigger) wins the game.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ExitGate : MonoBehaviour
    {
        [SerializeField] Transform leftDoor;
        [SerializeField] Transform rightDoor;
        [SerializeField] float openAngle = 100f;
        [SerializeField] float openSpeed = 60f;
        [SerializeField] Light lockLight;

        bool open;
        float angle;

        public bool IsOpen => open;

        void Awake() => GetComponent<Collider>().isTrigger = true;

        void Start()
        {
            if (GameManager.Instance != null) GameManager.Instance.AllKeysCollected += Open;
        }

        void OnDestroy()
        {
            if (GameManager.Instance != null) GameManager.Instance.AllKeysCollected -= Open;
        }

        public void Open()
        {
            open = true;
            if (lockLight != null) lockLight.color = new Color(0.3f, 1f, 0.4f);
        }

        void Update()
        {
            if (!open || angle >= openAngle) return;
            angle = Mathf.MoveTowards(angle, openAngle, openSpeed * Time.deltaTime);
            // Doors swing outward (away from the camp).
            if (leftDoor != null) leftDoor.localRotation = Quaternion.Euler(0f, angle, 0f);
            if (rightDoor != null) rightDoor.localRotation = Quaternion.Euler(0f, -angle, 0f);
        }

        void OnTriggerEnter(Collider other)
        {
            if (open && other.TryGetComponent<PlayerController>(out _)) GameManager.Instance?.Win();
        }
    }
}
