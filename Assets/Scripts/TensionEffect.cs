using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ForestCamp
{
    /// <summary>
    /// Fear feedback: the closer the monster is, the louder and faster the heartbeat
    /// and the stronger the film grain, vignette and colour fringing.
    /// The heartbeat sound is generated in code, so no audio asset is needed yet.
    /// </summary>
    public class TensionEffect : MonoBehaviour
    {
        [SerializeField] Volume volume;
        [Tooltip("At this distance (or further) there is no tension.")]
        [SerializeField] float farDistance = 32f;
        [Tooltip("At this distance (or closer) tension is at its maximum.")]
        [SerializeField] float nearDistance = 4f;

        MonsterAI[] monsters;
        AudioSource heartbeat;
        Vignette vignette;
        FilmGrain grain;
        ChromaticAberration aberration;
        float beatTimer;

        /// <summary>0 = calm, 1 = something is right behind you.</summary>
        public float Tension { get; private set; }

        void Awake()
        {
            monsters = FindObjectsByType<MonsterAI>();

            heartbeat = gameObject.AddComponent<AudioSource>();
            heartbeat.clip = CreateHeartbeatClip();
            heartbeat.playOnAwake = false;
            heartbeat.spatialBlend = 0f;

            if (volume != null)
            {
                // Work on a runtime copy so play mode never edits the profile asset.
                var profile = volume.profile;
                profile.TryGet(out vignette);
                profile.TryGet(out grain);
                profile.TryGet(out aberration);
            }
        }

        void Update()
        {
            float target = 0f;
            // The scariest creature counts: closest one, and any chase keeps it high.
            foreach (var monster in monsters)
            {
                if (monster == null || !monster.isActiveAndEnabled || !monster.IsAwake) continue;
                float t = Mathf.InverseLerp(farDistance, nearDistance, monster.DistanceToPlayer);
                if (monster.State == MonsterState.Chase) t = Mathf.Max(t, 0.45f);
                target = Mathf.Max(target, t);
            }
            target = target * target * (3f - 2f * target); // smoothstep
            Tension = Mathf.MoveTowards(Tension, target, Time.deltaTime * (target > Tension ? 1.5f : 0.4f));

            UpdateHeartbeat();
            UpdatePostFx();
        }

        void UpdateHeartbeat()
        {
            if (Tension < 0.03f) return;
            beatTimer -= Time.deltaTime;
            if (beatTimer > 0f) return;

            beatTimer = Mathf.Lerp(1.3f, 0.38f, Tension);
            heartbeat.volume = Mathf.Lerp(0.15f, 1f, Tension);
            heartbeat.pitch = Mathf.Lerp(0.9f, 1.15f, Tension);
            heartbeat.Play();
        }

        void UpdatePostFx()
        {
            float pulse = 1f + Mathf.Sin(Time.time * Mathf.Lerp(4f, 16f, Tension)) * 0.08f * Tension;
            if (vignette != null) vignette.intensity.value = Mathf.Lerp(0.32f, 0.6f, Tension) * pulse;
            if (grain != null) grain.intensity.value = Mathf.Lerp(0.15f, 1f, Tension);
            if (aberration != null) aberration.intensity.value = Mathf.Lerp(0f, 0.8f, Tension);
        }

        /// <summary>"lub-dub": two short low thumps.</summary>
        static AudioClip CreateHeartbeatClip()
        {
            const int sampleRate = 44100;
            const float length = 0.45f;
            int samples = Mathf.CeilToInt(sampleRate * length);
            var data = new float[samples];
            AddThump(data, sampleRate, 0f, 55f, 1f);
            AddThump(data, sampleRate, 0.2f, 48f, 0.7f);
            var clip = AudioClip.Create("Heartbeat", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void AddThump(float[] data, int sampleRate, float start, float freq, float gain)
        {
            int offset = Mathf.RoundToInt(start * sampleRate);
            int len = Mathf.RoundToInt(0.16f * sampleRate);
            for (int i = 0; i < len && offset + i < data.Length; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 28f) * Mathf.Clamp01(t * 400f);
                float f = freq * (1f + 0.6f * Mathf.Exp(-t * 40f)); // slight pitch drop = punchier
                data[offset + i] += Mathf.Sin(2f * Mathf.PI * f * t) * env * gain;
            }
        }
    }
}
