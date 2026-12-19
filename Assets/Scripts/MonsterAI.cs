using UnityEngine;
using UnityEngine.AI;

namespace ForestCamp
{
    public enum MonsterState { Patrol, Investigate, Chase, Search }

    /// <summary>
    /// The creature. It walks the NavMesh (it never teleports):
    /// Patrol → hears something → Investigate → sees the player → Chase →
    /// loses sight → Search around the last known position → back to Patrol.
    /// Every key the player collects makes it faster and sharper of hearing.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class MonsterAI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] PlayerController player;
        [SerializeField] Flashlight flashlight;
        [SerializeField] Transform eyes;
        [SerializeField] Transform[] patrolPoints;

        [Header("Speed (m/s), + per key")]
        [SerializeField] float patrolSpeed = 1.8f;
        [SerializeField] float investigateSpeed = 3f;
        [SerializeField] float chaseSpeed = 4.4f;
        [SerializeField] float speedPerKey = 0.35f;

        [Header("Senses, + per key")]
        [SerializeField] float sightRange = 22f;
        [SerializeField] float sightAngle = 120f;
        [SerializeField] float sprintHearRange = 14f;
        [SerializeField] float walkHearRange = 4f;
        [SerializeField] float flashlightNoticeRange = 18f;
        [SerializeField] float sensesPerKey = 3f;

        [Header("Behaviour")]
        [Tooltip("Seconds the chase continues after line of sight is lost.")]
        [SerializeField] float loseSightGrace = 2.5f;
        [SerializeField] float searchDuration = 12f;
        [SerializeField] float searchRadius = 8f;
        [SerializeField] float catchDistance = 1.4f;

        NavMeshAgent agent;
        int patrolIndex;
        float stateTimer;
        float lastSeenTime = -999f;
        Vector3 lastKnownPosition;

        public MonsterState State { get; private set; } = MonsterState.Patrol;
        public float DistanceToPlayer { get; private set; } = float.MaxValue;
        public bool CanSeePlayer { get; private set; }

        int Keys => GameManager.Instance != null ? GameManager.Instance.KeysCollected : 0;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (flashlight == null) flashlight = FindAnyObjectByType<Flashlight>();
            if (eyes == null) eyes = transform;
        }

        void Start()
        {
            if (patrolPoints.Length > 0) patrolIndex = Random.Range(0, patrolPoints.Length);
            EnterState(MonsterState.Patrol);
            if (GameManager.Instance != null) GameManager.Instance.GameEnded += OnGameEnded;
        }

        void OnDestroy()
        {
            if (GameManager.Instance != null) GameManager.Instance.GameEnded -= OnGameEnded;
        }

        void OnGameEnded(GameState _)
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
            enabled = false;
        }

        void Update()
        {
            if (player == null || !agent.isOnNavMesh) return;

            Vector3 playerPos = player.transform.position;
            DistanceToPlayer = Vector3.Distance(Flat(transform.position), Flat(playerPos));
            CanSeePlayer = SeesPlayer();

            if (DistanceToPlayer <= catchDistance && Mathf.Abs(transform.position.y - playerPos.y) < 2.5f)
            {
                GameManager.Instance?.Lose();
                return;
            }

            if (CanSeePlayer)
            {
                lastSeenTime = Time.time;
                lastKnownPosition = playerPos;
                if (State != MonsterState.Chase) EnterState(MonsterState.Chase);
            }
            else if (State != MonsterState.Chase && HearsPlayer())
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
                case MonsterState.Chase: TickChase(playerPos); break;
                case MonsterState.Search: TickSearch(); break;
            }
        }

        void EnterState(MonsterState next)
        {
            State = next;
            stateTimer = 0f;
            if (!agent.isOnNavMesh) return;
            switch (next)
            {
                case MonsterState.Patrol:
                    GoToNextPatrolPoint();
                    break;
                case MonsterState.Investigate:
                case MonsterState.Search:
                    agent.SetDestination(lastKnownPosition);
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

        void TickPatrol()
        {
            if (!agent.pathPending && agent.remainingDistance < 1.5f) GoToNextPatrolPoint();
        }

        void TickInvestigate()
        {
            if (!agent.pathPending && agent.remainingDistance < 1.5f) EnterState(MonsterState.Search);
        }

        void TickChase(Vector3 playerPos)
        {
            // While it can see you (or only just lost you) it runs straight at you.
            if (Time.time - lastSeenTime <= loseSightGrace)
            {
                if (Time.time - lastSeenTime < 0.5f) lastKnownPosition = playerPos;
                agent.SetDestination(lastKnownPosition);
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
                EnterState(MonsterState.Patrol);
                return;
            }

            if (!agent.pathPending && agent.remainingDistance < 1f)
            {
                // Sniff around random spots near where it last saw or heard you.
                Vector3 random = lastKnownPosition + Random.insideUnitSphere * searchRadius;
                if (NavMesh.SamplePosition(random, out NavMeshHit hit, searchRadius, NavMesh.AllAreas))
                    agent.SetDestination(hit.position);
            }
        }

        void GoToNextPatrolPoint()
        {
            if (patrolPoints == null || patrolPoints.Length == 0) return;
            // Mostly walk the route, sometimes cut across the forest to a random point.
            patrolIndex = Random.value < 0.3f ? Random.Range(0, patrolPoints.Length) : (patrolIndex + 1) % patrolPoints.Length;
            agent.SetDestination(patrolPoints[patrolIndex].position);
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
            // Shining the flashlight on it gets its attention.
            return flashlight != null && flashlight.IsIlluminating(eyes.position, transform, flashlightNoticeRange + bonus);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, sprintHearRange);
        }
    }
}
