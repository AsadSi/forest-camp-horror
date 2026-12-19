using UnityEngine;

namespace ForestCamp.Audio
{
    /// <summary>
    /// Everything the player hears from themselves and the game: footsteps, breathing when
    /// out of stamina, the flashlight switch, key chime, gate creak, chase stinger, death and escape.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerAudio : MonoBehaviour
    {
        [SerializeField] Flashlight flashlight;
        [SerializeField, Range(0f, 1f)] float stepVolume = 0.35f;
        [SerializeField] float stingerCooldown = 10f;

        PlayerController player;
        AudioSource steps, breath, sfx;
        Vector3 lastPos;
        float stepDistance, breathTimer, lastStinger = -999f;
        int stepVariant;
        MonsterAI[] monsters;

        void Awake()
        {
            player = GetComponent<PlayerController>();
            if (flashlight == null) flashlight = GetComponentInChildren<Flashlight>();
            steps = MakeSource("Steps");
            breath = MakeSource("Breath");
            sfx = MakeSource("Sfx");
            lastPos = transform.position;
        }

        AudioSource MakeSource(string label)
        {
            var go = new GameObject(label + " Audio");
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            return s;
        }

        void Start()
        {
            if (flashlight != null) flashlight.Toggled += OnFlashlight;
            player.SwimmingChanged += OnSwimming;
            var gm = GameManager.Instance;
            if (gm != null)
            {
                gm.KeyCollected += OnKey;
                gm.AllKeysCollected += OnGateOpens;
                gm.GameEnded += OnGameEnded;
            }
            monsters = FindObjectsByType<MonsterAI>();
            foreach (var m in monsters) m.StateChanged += OnMonsterState;
        }

        void OnDestroy()
        {
            if (flashlight != null) flashlight.Toggled -= OnFlashlight;
            if (player != null) player.SwimmingChanged -= OnSwimming;
            var gm = GameManager.Instance;
            if (gm != null)
            {
                gm.KeyCollected -= OnKey;
                gm.AllKeysCollected -= OnGateOpens;
                gm.GameEnded -= OnGameEnded;
            }
            if (monsters != null)
                foreach (var m in monsters) if (m != null) m.StateChanged -= OnMonsterState;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing) return;

            // Footsteps by distance walked: longer strides and louder steps when sprinting.
            Vector3 pos = transform.position;
            Vector3 delta = pos - lastPos;
            delta.y = 0f;
            lastPos = pos;
            if (player.IsMoving && delta.magnitude < 2f) stepDistance += delta.magnitude;
            float stride = player.IsSwimming ? 1.1f : player.IsCrouching ? 0.55f : player.IsSprinting ? 1.0f : 0.75f;
            if (stepDistance >= stride)
            {
                stepDistance = 0f;
                if (player.IsSwimming)
                {
                    // Swim stroke: a soft splash.
                    steps.pitch = Random.Range(0.7f, 0.85f);
                    steps.PlayOneShot(SoundSynth.WetStep, player.IsSprinting ? 0.6f : 0.4f);
                    return;
                }
                float vol = player.IsCrouching ? 0.12f : player.IsSprinting ? 0.65f : 0.35f;
                steps.pitch = Random.Range(0.9f, 1.1f);
                steps.PlayOneShot(SoundSynth.Footstep(stepVariant++ % 4), vol * stepVolume / 0.35f);
            }

            // Ragged breathing when stamina runs low.
            float low = Mathf.InverseLerp(0.35f, 0f, player.Stamina01);
            breathTimer -= Time.deltaTime;
            if (low > 0f && breathTimer <= 0f)
            {
                breathTimer = Mathf.Lerp(1.4f, 0.9f, low);
                breath.pitch = Random.Range(0.95f, 1.1f);
                breath.PlayOneShot(SoundSynth.Breath, Mathf.Lerp(0.15f, 0.6f, low));
            }
        }

        void OnSwimming(bool inWater)
        {
            // Splash going in, dripping coming out.
            steps.pitch = inWater ? 0.6f : 1.1f;
            steps.PlayOneShot(SoundSynth.WetStep, inWater ? 0.9f : 0.5f);
        }

        void OnFlashlight(bool on) => sfx.PlayOneShot(SoundSynth.Click, 0.5f);

        void OnKey(int count) => sfx.PlayOneShot(SoundSynth.KeyChime, 0.5f);

        void OnGateOpens() => sfx.PlayOneShot(SoundSynth.GateCreak, 0.55f);

        void OnMonsterState(MonsterAI monster, MonsterState state)
        {
            // A hit of music the moment something starts running at you.
            if (state != MonsterState.Chase || Time.time - lastStinger < stingerCooldown) return;
            lastStinger = Time.time;
            sfx.PlayOneShot(SoundSynth.ChaseStinger, 0.55f);
        }

        void OnGameEnded(GameState state)
        {
            steps.Stop();
            breath.Stop();
            sfx.Stop();
            sfx.PlayOneShot(state == GameState.Lost ? SoundSynth.Death : SoundSynth.Escape, state == GameState.Lost ? 0.9f : 0.6f);
        }
    }
}
