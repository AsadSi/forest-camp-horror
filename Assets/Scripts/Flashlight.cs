using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace ForestCamp
{
    /// <summary>
    /// Spot light toggled with F. The battery drains while it is on, and the beam
    /// dims and flickers when the battery is low.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class Flashlight : MonoBehaviour
    {
        [SerializeField] float maxBattery = 100f;
        [Tooltip("Battery percent lost per second while on.")]
        [SerializeField] float drainPerSecond = 0.35f;
        [SerializeField] float lowBatteryThreshold = 20f;
        [SerializeField] bool startOn = true;

        Light beam;
        float baseIntensity;
        float baseRange;
        float flickerTimer;

        public float Battery { get; private set; }
        public float Battery01 => Battery / maxBattery;
        public bool IsOn { get; private set; }
        /// <summary>Raised when the light is switched on or off (or the battery dies).</summary>
        public event Action<bool> Toggled;
        public float Range => beam.range;
        public float SpotAngle => beam.spotAngle;

        void Awake()
        {
            beam = GetComponent<Light>();
            baseIntensity = beam.intensity;
            baseRange = beam.range;
            Battery = maxBattery;
            SetOn(startOn);
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm != null && (gm.State != GameState.Playing || gm.IsPaused)) return;

            var kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame) SetOn(!IsOn && Battery > 0f);

            if (!IsOn) return;

            Battery = Mathf.Max(0f, Battery - drainPerSecond * Time.deltaTime);
            if (Battery <= 0f)
            {
                SetOn(false);
                return;
            }

            float strength = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(Battery / lowBatteryThreshold));
            if (Battery < lowBatteryThreshold)
            {
                // Short random dropouts get more frequent as the battery dies.
                flickerTimer -= Time.deltaTime;
                if (flickerTimer <= 0f)
                {
                    flickerTimer = Random.Range(0.05f, Mathf.Lerp(0.4f, 3f, Battery / lowBatteryThreshold));
                    if (Random.value < 0.5f) strength *= Random.Range(0f, 0.4f);
                }
            }
            beam.intensity = baseIntensity * strength;
            beam.range = baseRange * Mathf.Lerp(0.6f, 1f, strength);
        }

        void SetOn(bool on)
        {
            bool changed = on != IsOn;
            IsOn = on;
            beam.enabled = on;
            if (changed) Toggled?.Invoke(on);
        }

        /// <summary>Adds battery charge in percent (battery pickups). Returns false if already full.</summary>
        public bool AddBattery(float percent)
        {
            if (Battery >= maxBattery - 0.5f) return false;
            Battery = Mathf.Min(maxBattery, Battery + percent);
            return true;
        }

        /// <summary>True when the beam is on and the point is inside the cone, within range and not blocked.</summary>
        public bool IsIlluminating(Vector3 point, Transform target, float maxDistance)
        {
            if (!IsOn) return false;
            Vector3 toPoint = point - transform.position;
            float dist = toPoint.magnitude;
            if (dist > Mathf.Min(maxDistance, Range)) return false;
            if (Vector3.Angle(transform.forward, toPoint) > SpotAngle * 0.5f) return false;
            if (!Physics.Raycast(transform.position, toPoint / dist, out RaycastHit hit, dist + 1f, ~0, QueryTriggerInteraction.Ignore))
                return true;
            return hit.transform == target || hit.transform.IsChildOf(target);
        }
    }
}
