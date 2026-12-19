using UnityEngine;

namespace ForestCamp.Audio
{
    /// <summary>
    /// 3D sounds of one creature: its steps (each one sounds different), a presence loop
    /// for some, and a howl when it wakes. Hearing them before seeing them is the point.
    /// </summary>
    [RequireComponent(typeof(MonsterAI))]
    public class CreatureAudio : MonoBehaviour
    {
        public enum Voice { Counselor, Drowned, Rootback, Antler }

        [SerializeField] Voice voice;
        [Tooltip("Metres between step sounds.")]
        [SerializeField] float stride = 1.1f;
        [SerializeField] float hearingDistance = 40f;

        MonsterAI ai;
        AudioSource steps, loop, calls;
        Vector3 lastPos;
        float distance, clickTimer;
        int variant;

        void Awake()
        {
            ai = GetComponent<MonsterAI>();
            steps = MakeSource("Steps", hearingDistance);
            calls = MakeSource("Calls", hearingDistance * 1.8f);
            loop = MakeSource("Presence", hearingDistance * 0.6f);
            loop.loop = true;
            loop.clip = voice switch
            {
                Voice.Counselor => SoundSynth.Drone,
                Voice.Drowned => SoundSynth.Gurgle,
                _ => null,
            };
            lastPos = transform.position;
        }

        AudioSource MakeSource(string label, float maxDistance)
        {
            var go = new GameObject(label + " Audio");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 1.5f;
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 2f;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0f;
            return s;
        }

        void Start()
        {
            ai.Woke += OnWoke;
            var gm = GameManager.Instance;
            if (gm != null) gm.GameEnded += OnGameEnded;
            if (ai.IsAwake) StartLoop();
        }

        void OnDestroy()
        {
            if (ai != null) ai.Woke -= OnWoke;
            var gm = GameManager.Instance;
            if (gm != null) gm.GameEnded -= OnGameEnded;
        }

        void OnWoke(MonsterAI _)
        {
            calls.pitch = voice switch { Voice.Drowned => 0.75f, Voice.Rootback => 0.6f, Voice.Antler => 1.25f, _ => 1f };
            calls.PlayOneShot(SoundSynth.Howl, 1f);
            if (voice == Voice.Drowned) calls.PlayOneShot(SoundSynth.WetStep, 1f); // the splash as it climbs out
            if (voice == Voice.Rootback) calls.PlayOneShot(SoundSynth.Crack(0), 1f);
            StartLoop();
        }

        void StartLoop()
        {
            if (loop.clip == null || loop.isPlaying) return;
            loop.volume = 0.5f;
            loop.Play();
        }

        void OnGameEnded(GameState _)
        {
            loop.Stop();
            steps.Stop();
        }

        void Update()
        {
            Vector3 pos = transform.position;
            Vector3 delta = pos - lastPos;
            delta.y = 0f;
            lastPos = pos;
            if (!ai.IsAwake || !ai.enabled) return;

            // Louder and more urgent while it is chasing.
            bool chasing = ai.State == MonsterState.Chase;
            if (loop.isPlaying) loop.volume = Mathf.MoveTowards(loop.volume, chasing ? 0.9f : 0.45f, Time.deltaTime);

            if (delta.magnitude < 2f) distance += delta.magnitude;
            if (distance >= stride)
            {
                distance = 0f;
                PlayStep(chasing ? 1f : 0.6f);
            }

            // Antler Hollow clicks and rattles in its jerky bursts, even between steps.
            if (voice == Voice.Antler && ai.CurrentSpeed > 0.3f)
            {
                clickTimer -= Time.deltaTime;
                if (clickTimer <= 0f)
                {
                    clickTimer = Random.Range(0.08f, 0.35f);
                    steps.PlayOneShot(SoundSynth.BoneClick(variant++ % 3), 0.5f);
                }
            }
        }

        void PlayStep(float volume)
        {
            steps.pitch = Random.Range(0.9f, 1.1f);
            switch (voice)
            {
                case Voice.Counselor:
                    steps.pitch *= 0.65f; // heavy and slow
                    steps.PlayOneShot(SoundSynth.Footstep(variant++ % 4), volume);
                    break;
                case Voice.Drowned:
                    steps.PlayOneShot(SoundSynth.WetStep, volume);
                    break;
                case Voice.Rootback:
                    steps.PlayOneShot(SoundSynth.Crack(variant++ % 3), volume * 0.8f);
                    break;
                case Voice.Antler:
                    steps.PlayOneShot(SoundSynth.BoneClick(variant++ % 3), volume);
                    break;
            }
        }
    }
}
