using UnityEngine;

namespace ForestCamp
{
    /// <summary>
    /// Animation for the rigged (downloaded) creatures: plays their looping clip at a rate that
    /// follows how fast the NavMeshAgent moves, and can make a creature that stands still slowly
    /// turn to keep facing the player (The Watcher).
    /// </summary>
    [RequireComponent(typeof(MonsterAI))]
    public class RiggedCreatureAnimator : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [Tooltip("Agent speed (m/s) at which the clip plays at normal rate.")]
        [SerializeField] float normalPlaybackSpeed = 1.4f;
        [Tooltip("Clip rate while standing still: a slow sway instead of a frozen pose.")]
        [SerializeField] float idlePlayback = 0.15f;
        [SerializeField] bool facePlayerWhenStill;
        [SerializeField] float turnDegreesPerSecond = 25f;

        MonsterAI ai;
        Transform player;

        void Awake() => ai = GetComponent<MonsterAI>();

        void Start()
        {
            var pc = FindAnyObjectByType<PlayerController>();
            if (pc != null) player = pc.transform;
        }

        void Update()
        {
            if (animator != null)
            {
                float speed = ai.IsFrozenByLight ? 0f : ai.CurrentSpeed;
                animator.speed = speed < 0.1f ? idlePlayback : Mathf.Clamp(speed / normalPlaybackSpeed, 0.5f, 2.5f);
            }

            if (facePlayerWhenStill && player != null && ai.State == MonsterState.Rooted)
            {
                Vector3 to = player.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f && to.sqrMagnitude < 30f * 30f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to),
                        turnDegreesPerSecond * Time.deltaTime);
            }
        }
    }
}
