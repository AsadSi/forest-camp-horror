using System;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace ForestCamp
{
    public enum MonsterState { Dormant, Patrol, Investigate, Chase, Search, Rooted }

    /// <summary>
    /// One of the camp's creatures. They all walk the NavMesh (none of them teleport):
    /// Patrol → hears something → Investigate → sees the player → Chase →
    /// loses sight → Search around the last known position → back to Patrol.
    ///
    /// Per-creature twists, switched on in the inspector:
    /// - wakeAtKeys: sleeps until the player has collected that many keys.
    /// - ambush (Rootback): stands still as a dead stump; lunges when you come close.
    /// - freezesWhenLit (Antler Hollow): cannot move while the flashlight is on it.
    /// - territory (The Drowned): never leaves the area around its home.
    /// Every key the player collects makes all of them faster and sharper of hearing.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class MonsterAI : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] string displayName = "The Counselor";
        [Tooltip("Shown when it wakes up.")]
        [SerializeField, TextArea] string wakeMessage = "";
        [Tooltip("Sleeps until the player has this many keys. 0 = awake from the start.")]
        [SerializeField] int wakeAtKeys;
        [Tooltip("Where it may climb out when it wakes (e.g. lake shore). It picks the one furthest from the player by path, so it never wakes up blocking you in.")]
        [SerializeField] Transform[] emergePoints;
        [Tooltip("Seconds after waking (while it rises) before it can sense or chase.")]
        [SerializeField] float wakeGrace = 3.5f;

        [Header("References")]
        [SerializeField] PlayerController player;
        [SerializeField] Flashlight flashlight;
        [SerializeField] Transform eyes;
        [SerializeField] Transform[] patrolPoints;

        [Header("Speed (m/s), + per key")]
        [SerializeField] float patrolSpeed = 1.8f;
        [SerializeField] float investigateSpeed = 3f;
        [SerializeField] float chaseSpeed = 4.2f;
        [SerializeField] float speedPerKey = 0.15f;

        [Header("Senses, + per key")]
        [SerializeField] float sightRange = 22f;
        [SerializeField] float sightAngle = 120f;
        [SerializeField] float sprintHearRange = 14f;
        [SerializeField] float walkHearRange = 4f;
        [SerializeField] float flashlightNoticeRange = 18f;
        [SerializeField] float sensesPerKey = 1.5f;

        [Header("Behaviour")]
        [Tooltip("Seconds the chase continues after line of sight is lost.")]
        [SerializeField] float loseSightGrace = 1.5f;
        [SerializeField] float searchDuration = 12f;
        [SerializeField] float searchRadius = 8f;
        [SerializeField] float catchDistance = 1.25f;

        [Header("Ambush (Rootback)")]
        [SerializeField] bool ambush;
        [Tooltip("Lunges when the player comes this close while it is rooted.")]
        [SerializeField] float ambushTriggerRange = 9f;
        [Tooltip("Seconds rooted in one place before it creeps somewhere else.")]
        [SerializeField] float rootedRelocateTime = 40f;

        [Header("Light-shy (Antler Hollow)")]
        [SerializeField] bool freezesWhenLit;

        [Header("Territory (The Drowned)")]
        [SerializeField] Transform territoryCenter;
        [Tooltip("0 = goes anywhere.")]
        [SerializeField] float territoryRadius;

        NavMeshAgent agent;
        int patrolIndex;
        float stateTimer;
        float lastSeenTime = -999f;
        float wokeAt = -999f;
        Vector3 lastKnownPosition;

        public MonsterState State { get; private set; } = MonsterState.Patrol;
        public string DisplayName => displayName;
        public string WakeMessage => wakeMessage;
        public float DistanceToPlayer { get; private set; } = float.MaxValue;
        public bool CanSeePlayer { get; private set; }
        public bool IsAwake => State != MonsterState.Dormant;
        public bool IsFrozenByLight { get; private set; }
        public float CurrentSpeed => agent == null ? 0f : agent.velocity.magnitude;

        /// <summary>Raised when a dormant creature wakes up (the HUD shows its message).</summary>
        public event Action<MonsterAI> Woke;
        /// <summary>Raised on every state change (PlayerAudio plays a stinger when a chase starts).</summary>
        public event Action<MonsterAI, MonsterState> StateChanged;

        int Keys => GameManager.Instance != null ? GameManager.Instance.KeysCollected : 0;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (flashlight == null) flashlight = FindAnyObjectByType<Flashlight>();
            if (eyes == null) eyes = transform;
            // Decide the starting state here (not in Start) so MonsterAnimator already sees it in its Start.
            State = wakeAtKeys > 0 ? MonsterState.Dormant : ambush ? MonsterState.Rooted : MonsterState.Patrol;
        }

        void Start()
        {
            // The agent is saved disabled: enabling it here, after every OnEnable has run, guarantees the
            // NavMeshSurface has already loaded its data (in a player build the order of OnEnable calls is not fixed).
            if (!agent.enabled) agent.enabled = true;
            if (patrolPoints.Length > 0) patrolIndex = Random.Range(0, patrolPoints.Length);
            var gm = GameManager.Instance;
            if (gm != null)
            {
                gm.GameEnded += OnGameEnded;
                gm.KeyCollected += OnKeyCollected;
            }

            if (wakeAtKeys > Keys) EnterState(MonsterState.Dormant);
            else EnterState(ambush ? MonsterState.Rooted : MonsterState.Patrol);
        }

        void OnDestroy()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            gm.GameEnded -= OnGameEnded;
            gm.KeyCollected -= OnKeyCollected;
        }

        void OnKeyCollected(int keys)
        {
            if (State == MonsterState.Dormant && keys >= wakeAtKeys) WakeUp();
        }

        void WakeUp()
        {
            MoveToEmergePoint();
            wokeAt = Time.time;
            EnterState(ambush ? MonsterState.Rooted : MonsterState.Patrol);
            Woke?.Invoke(this);
        }

        /// <summary>Starts from the hidden spot furthest (by walking distance) from the player.</summary>
        void MoveToEmergePoint()
        {
            if (emergePoints == null || emergePoints.Length == 0 || player == null) return;
            if (!NavMesh.SamplePosition(player.transform.position, out NavMeshHit playerHit, 3f, NavMesh.AllAreas)) return;
            var path = new NavMeshPath();
            Vector3? best = null;
            float bestLength = -1f;
            foreach (var p in emergePoints)
            {
                if (p == null || !NavMesh.SamplePosition(p.position, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
                if (!NavMesh.CalculatePath(hit.position, playerHit.position, NavMesh.AllAreas, path)) continue;
                float length = 0f;
                for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                if (length > bestLength) { bestLength = length; best = hit.position; }
            }
            // Still hidden at this point (it rises after waking), so it isn't seen to move.
            if (best.HasValue) agent.Warp(best.Value);
        }

        void OnGameEnded(GameState _)
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
            enabled = false;
        }

        void Update()
        {
            if (player == null || !agent.isOnNavMesh || State == MonsterState.Dormant) return;

            Vector3 playerPos = player.transform.position;
            DistanceToPlayer = Vector3.Distance(Flat(transform.position), Flat(playerPos));
            if (Time.time - wokeAt < wakeGrace) return; // still rising out of the lake / ground
            CanSeePlayer = SeesPlayer();

            // Antler Hollow: the beam pins it in place.
            IsFrozenByLight = freezesWhenLit && flashlight != null &&
                              flashlight.IsIlluminating(eyes.position, transform, flashlight.Range);
            if (freezesWhenLit) agent.isStopped = IsFrozenByLight;
            if (IsFrozenByLight) return;

            if (DistanceToPlayer <= catchDistance && Mathf.Abs(transform.position.y - playerPos.y) < 2.5f)
            {
                GameManager.Instance?.Lose(displayName, transform);
                return;
            }

            bool inTerritory = territoryRadius <= 0f || territoryCenter == null ||
                               Vector3.Distance(Flat(playerPos), Flat(territoryCenter.position)) <= territoryRadius;

            if (State == MonsterState.Rooted)
            {
                TickRooted(playerPos);
            }
            else if (CanSeePlayer && inTerritory)
            {
                lastSeenTime = Time.time;
                lastKnownPosition = playerPos;
                if (State != MonsterState.Chase) EnterState(MonsterState.Chase);
            }
            else if (State != MonsterState.Chase && inTerritory && HearsPlayer())
            {
                lastKnownPosition = playerPos;
                if (State != MonsterState.Investigate) EnterState(MonsterState.Investigate);
                else agent.SetDestination(lastKnownPosition);
            }

            UpdateSpeed();

            switch (State)
            {
                case MonsterState.Patrol: TickPatrol(); break;
                case MonsterState.Investigate: TickInvestigate(); break;
                case MonsterState.Chase: TickChase(playerPos, inTerritory); break;
                case MonsterState.Search: TickSearch(); break;
            }
        }

        void EnterState(MonsterState next)
        {
            bool changed = next != State;
            State = next;
            stateTimer = 0f;
            if (changed) StateChanged?.Invoke(this, next);
            if (!agent.isOnNavMesh) return;
            agent.isStopped = next == MonsterState.Dormant || next == MonsterState.Rooted;
            switch (next)
            {
                case MonsterState.Patrol:
                    GoToNextPatrolPoint();
                    break;
                case MonsterState.Investigate:
                case MonsterState.Search:
                    agent.SetDestination(ClampToTerritory(lastKnownPosition));
                    break;
                case MonsterState.Dormant:
                case MonsterState.Rooted:
                    agent.ResetPath();
                    break;
            }
        }

        void UpdateSpeed()
        {
            float bonus = speedPerKey * Keys;
            agent.speed = State switch
            {
                MonsterState.Chase => chaseSpeed + bonus,
                MonsterState.Investigate => investigateSpeed + bonus,
                MonsterState.Search => investigateSpeed * 0.8f + bonus,
                _ => patrolSpeed + bonus * 0.5f,
            };
        }

        void TickRooted(Vector3 playerPos)
        {
            stateTimer += Time.deltaTime;
            float trigger = ambushTriggerRange + sensesPerKey * Keys * 0.3f;
            // It feels footsteps through its roots: walking past is enough, crouching lets you sneak by.
            bool close = DistanceToPlayer <= trigger;
            bool felt = close && player.IsMoving && !player.IsCrouching;
            bool spotted = close && CanSeePlayer;
            if (spotted || felt || (player.IsSprinting && DistanceToPlayer <= trigger * 1.5f))
            {
                lastSeenTime = Time.time;
                lastKnownPosition = playerPos;
                EnterState(MonsterState.Chase);
            }
            else if (stateTimer > rootedRelocateTime)
            {
                EnterState(MonsterState.Patrol); // creep to another spot, then root again
            }
        }

        void TickPatrol()
        {
            if (agent.pathPending || agent.remainingDistance > 1.5f) return;
            if (ambush) EnterState(MonsterState.Rooted);
            else GoToNextPatrolPoint();
        }

        void TickInvestigate()
        {
            if (!agent.pathPending && agent.remainingDistance < 1.5f) EnterState(MonsterState.Search);
        }

        void TickChase(Vector3 playerPos, bool inTerritory)
        {
            // While it can see you (or only just lost you) it runs straight at you.
            if (inTerritory && Time.time - lastSeenTime <= loseSightGrace)
            {
                if (Time.time - lastSeenTime < 0.5f) lastKnownPosition = playerPos;
                agent.SetDestination(ClampToTerritory(lastKnownPosition));
            }
            else
            {
                EnterState(MonsterState.Search);
            }
        }

        void TickSearch()
        {
            stateTimer += Time.deltaTime;
            if (stateTimer >= searchDuration)
            {
                EnterState(ambush ? MonsterState.Rooted : MonsterState.Patrol);
                return;
            }

            if (!agent.pathPending && agent.remainingDistance < 1f)
            {
                // Sniff around random spots near where it last saw or heard you.
                Vector3 random = lastKnownPosition + Random.insideUnitSphere * searchRadius;
                if (NavMesh.SamplePosition(ClampToTerritory(random), out NavMeshHit hit, searchRadius, NavMesh.AllAreas))
                    agent.SetDestination(hit.position);
            }
        }

        void GoToNextPatrolPoint()
        {
            if (patrolPoints == null || patrolPoints.Length == 0) return;
            // Mostly walk the route, sometimes cut across to a random point.
            patrolIndex = Random.value < 0.3f ? Random.Range(0, patrolPoints.Length) : (patrolIndex + 1) % patrolPoints.Length;
            agent.SetDestination(patrolPoints[patrolIndex].position);
        }

        Vector3 ClampToTerritory(Vector3 p)
        {
            if (territoryRadius <= 0f || territoryCenter == null) return p;
            Vector3 c = territoryCenter.position;
            Vector3 offset = Flat(p) - Flat(c);
            if (offset.magnitude <= territoryRadius) return p;
            Vector3 clamped = c + offset.normalized * territoryRadius;
            return NavMesh.SamplePosition(clamped, out NavMeshHit hit, 4f, NavMesh.AllAreas) ? hit.position : p;
        }

        bool SeesPlayer()
        {
            float range = sightRange + sensesPerKey * Keys * 0.5f;
            Vector3 target = player.Eyes.position;
            Vector3 toPlayer = target - eyes.position;
            float dist = toPlayer.magnitude;
            if (dist > range) return false;

            // Wide cone in front; once chasing it keeps track all around.
            if (State != MonsterState.Chase && Vector3.Angle(eyes.forward, toPlayer) > sightAngle * 0.5f) return false;

            // A crouching player in the dark is harder to spot from far away.
            if (player.IsCrouching && !flashlight.IsOn && dist > range * 0.5f) return false;

            // The first thing the ray hits must be the player, not a tree or a wall.
            if (!Physics.Raycast(eyes.position, toPlayer / dist, out RaycastHit hit, dist + 1f, ~0, QueryTriggerInteraction.Ignore))
                return true;
            return hit.collider.GetComponentInParent<PlayerController>() == player;
        }

        bool HearsPlayer()
        {
            float bonus = sensesPerKey * Keys;
            if (player.IsSprinting && DistanceToPlayer <= sprintHearRange + bonus) return true;
            if (player.IsMoving && !player.IsCrouching && DistanceToPlayer <= walkHearRange + bonus * 0.5f) return true;
            // Shining the flashlight on it gets its attention (Antler Hollow just freezes instead).
            return !freezesWhenLit && flashlight != null &&
                   flashlight.IsIlluminating(eyes.position, transform, flashlightNoticeRange + bonus);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, sprintHearRange);
            if (territoryCenter != null && territoryRadius > 0f)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(territoryCenter.position, territoryRadius);
            }
        }
    }
}
