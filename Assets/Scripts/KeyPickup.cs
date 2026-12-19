using UnityEngine;

namespace ForestCamp
{
    /// <summary>A key that spins in place and is collected when the player walks into it.</summary>
    [RequireComponent(typeof(Collider))]
    public class KeyPickup : MonoBehaviour
    {
        [SerializeField] string landmark = "Landmark";
        [SerializeField] float spinSpeed = 90f;
        [SerializeField] float bobHeight = 0.08f;

        Vector3 startPos;

        public string Landmark => landmark;

        void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            startPos = transform.position;
        }

        void Update()
        {
            transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            transform.position = startPos + Vector3.up * (Mathf.Sin(Time.time * 2f) * bobHeight);
        }

        void OnTriggerEnter(Collider other)
        {
            if (!other.TryGetComponent<PlayerController>(out _)) return;
            GameManager.Instance?.CollectKey();
            Destroy(gameObject);
        }
    }
}
