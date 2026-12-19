using UnityEngine;

namespace ForestCamp
{
    /// <summary>A spare battery: recharges the flashlight when walked into. Stays put if the light is already full.</summary>
    [RequireComponent(typeof(Collider))]
    public class BatteryPickup : MonoBehaviour
    {
        [SerializeField] float charge = 45f;

        void Awake() => GetComponent<Collider>().isTrigger = true;

        void OnTriggerEnter(Collider other)
        {
            if (!other.TryGetComponent<PlayerController>(out _)) return;
            var flashlight = other.GetComponentInChildren<Flashlight>();
            if (flashlight == null || !flashlight.AddBattery(charge)) return;
            FindAnyObjectByType<GameUI>()?.ShowHint($"Battery +{charge:0}%", 2f);
            Destroy(gameObject);
        }
    }
}
