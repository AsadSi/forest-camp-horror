using UnityEngine;
using UnityEngine.AI;

namespace ForestCamp
{
    /// <summary>
    /// A friend who follows the player around the camp. She walks or runs to keep up, turns to
    /// face you when you stop, now and then tells you where a key might be, and shouts a warning
    /// when something starts chasing you. Creatures ignore her. She can't swim or climb, so she
    /// waits nearby and catches up afterwards.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class Companion : MonoBehaviour
    {
        [SerializeField] string displayName = "Alleyana";
        [SerializeField] Animator animator;
        [SerializeField] float followDistance = 2.5f;
        [SerializeField] float walkSpeed = 3.2f;
        [SerializeField] float runSpeed = 6f;
        [Tooltip("Agent speed at which her clip plays at normal rate.")]
        [SerializeField] float normalPlaybackSpeed = 1.6f;
        [SerializeField] float keyHintInterval = 45f;
        [SerializeField] float warnCooldown = 15f;
        [Tooltip("Further than this (and out of view) she catches up by slipping in behind you.")]
        [SerializeField] float catchUpDistance = 35f;

        NavMeshAgent agent;
        PlayerController player;
        GameUI ui;
        MonsterAI[] monsters;
        float hintTimer, lastWarning = -999f;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
        }

        void Start()
        {
            // Enabled here, after the NavMesh is loaded (same reason as MonsterAI).
            if (!agent.enabled) agent.enabled = true;
            player = FindAnyObjectByType<PlayerController>();
            ui = FindAnyObjectByType<GameUI>();
            monsters = FindObjectsByType<MonsterAI>();
            foreach (var m in monsters) m.StateChanged += OnMonsterState;
            hintTimer = keyHintInterval * 0.5f;
        }

        void OnDestroy()
        {
            if (monsters == null) return;
            foreach (var m in monsters) if (m != null) m.StateChanged -= OnMonsterState;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (player == null || !agent.isOnNavMesh) return;
            if (gm != null && gm.State != GameState.Playing)
            {
                agent.isStopped = true;
                SetAnimation(0f);
                return;
            }

            Vector3 target = player.transform.position - player.transform.forward * followDistance + player.transform.right * 0.8f;
            float distance = Vector3.Distance(transform.position, player.transform.position);

            if (distance > catchUpDistance && !InView(transform.position)) CatchUp();

            agent.isStopped = false;
            agent.speed = distance > 8f ? runSpeed : walkSpeed;
            if (distance > followDistance + 0.5f) agent.SetDestination(target);
            else
            {
                agent.ResetPath();
                FacePlayer();
            }

            SetAnimation(agent.velocity.magnitude);
            TickHints();
        }

        void SetAnimation(float speed)
        {
            if (animator == null) return;
            animator.speed = speed < 0.1f ? 0.25f : Mathf.Clamp(speed / normalPlaybackSpeed, 0.6f, 2.2f);
        }

        void FacePlayer()
        {
            Vector3 to = player.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 180f * Time.deltaTime);
        }

        bool InView(Vector3 point)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            Vector3 v = cam.WorldToViewportPoint(point + Vector3.up);
            return v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
        }

        /// <summary>Left far behind (e.g. you swam across the lake): reappear just behind you, out of sight.</summary>
        void CatchUp()
        {
            Vector3 behind = player.transform.position - player.transform.forward * 6f;
            if (NavMesh.SamplePosition(behind, out NavMeshHit hit, 4f, NavMesh.AllAreas) && !InView(hit.position))
                agent.Warp(hit.position);
        }

        void TickHints()
        {
            hintTimer -= Time.deltaTime;
            if (hintTimer > 0f) return;
            hintTimer = keyHintInterval;

            // Point toward the nearest key still out there.
            KeyPickup nearest = null;
            float best = float.MaxValue;
            foreach (var key in FindObjectsByType<KeyPickup>())
            {
                float d = Vector3.Distance(player.transform.position, key.transform.position);
                if (d < best) { best = d; nearest = key; }
            }
            if (nearest == null) return;
            string where = nearest.Landmark switch
            {
                "Cabin" => "on one of the cabin porches",
                "Dock" => "at the end of the pier",
                "Bus" => "by the old bus",
                "Watchtower" => "up in the watchtower",
                _ => "somewhere close",
            };
            Say($"I think I saw a key {where}.");
        }

        void OnMonsterState(MonsterAI monster, MonsterState state)
        {
            if (state != MonsterState.Chase || Time.time - lastWarning < warnCooldown) return;
            lastWarning = Time.time;
            Say($"{monster.DisplayName}! Run!");
        }

        void Say(string line)
        {
            if (ui != null) ui.ShowHint($"{displayName}: {line}", 4f);
        }
    }
}
