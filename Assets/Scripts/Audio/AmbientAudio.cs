using UnityEngine;

namespace ForestCamp.Audio
{
    /// <summary>Night wind, plus a branch snapping somewhere in the dark every so often.</summary>
    public class AmbientAudio : MonoBehaviour
    {
        [SerializeField] Transform listener;
        [SerializeField, Range(0f, 1f)] float windVolume = 0.3f;
        [SerializeField] Vector2 crackInterval = new Vector2(12f, 35f);

        AudioSource wind;
        AudioSource distant;
        float timer;

        void Awake()
        {
            wind = gameObject.AddComponent<AudioSource>();
            wind.clip = SoundSynth.Wind;
            wind.loop = true;
            wind.spatialBlend = 0f;
            wind.volume = windVolume;

            var go = new GameObject("Distant Sounds");
            go.transform.SetParent(transform, false);
            distant = go.AddComponent<AudioSource>();
            distant.spatialBlend = 1f;
            distant.rolloffMode = AudioRolloffMode.Linear;
            distant.minDistance = 5f;
            distant.maxDistance = 60f;
            distant.dopplerLevel = 0f;
            distant.playOnAwake = false;

            timer = Random.Range(crackInterval.x, crackInterval.y);
        }

        void Start()
        {
            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            wind.Play();
        }

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f || listener == null) return;
            timer = Random.Range(crackInterval.x, crackInterval.y);

            // Something steps on a branch 20-35 m away, in a random direction.
            Vector2 dir = Random.insideUnitCircle.normalized * Random.Range(20f, 35f);
            distant.transform.position = listener.position + new Vector3(dir.x, 0f, dir.y);
            distant.pitch = Random.Range(0.8f, 1.1f);
            distant.PlayOneShot(SoundSynth.Crack(Random.Range(0, 3)), Random.Range(0.5f, 0.9f));
        }
    }
}
