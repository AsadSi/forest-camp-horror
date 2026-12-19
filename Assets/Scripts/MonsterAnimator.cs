using UnityEngine;

namespace ForestCamp
{
    /// <summary>
    /// Procedural animation for the Blender creatures. Each model is a set of parts with their
    /// pivots at the joints (Body, Head, ArmL/R, LegL/R); this swings them based on how fast
    /// the NavMeshAgent is moving, so no rig or animation clips are needed.
    /// </summary>
    [RequireComponent(typeof(MonsterAI))]
    public class MonsterAnimator : MonoBehaviour
    {
        public enum Gait { Biped, Quadruped }

        [SerializeField] Transform model;
        [Tooltip("Swing the model's jointed parts. Off for rigged creatures, which RiggedCreatureAnimator animates.")]
        [SerializeField] bool animateLimbs = true;
        [SerializeField] Gait gait = Gait.Biped;
        [Tooltip("Degrees each limb swings at full stride.")]
        [SerializeField] float strideAngle = 30f;
        [Tooltip("Steps per metre travelled.")]
        [SerializeField] float stepsPerMetre = 0.7f;
        [Tooltip("Forward lean while running, degrees.")]
        [SerializeField] float runLean = 12f;
        [Tooltip("Head tilted to one side, degrees (the Counselor's broken neck).")]
        [SerializeField] float headTilt;
        [Tooltip("Pose updates in snaps, like stop-motion (Antler Hollow).")]
        [SerializeField] bool jerky;
        [Tooltip("Stands up as a dead stump when rooted or asleep (Rootback).")]
        [SerializeField] bool stumpPose;
        [Tooltip("Hidden underground/underwater until it wakes, then rises.")]
        [SerializeField] bool hideWhileDormant;
        [SerializeField] float riseDepth = 3.2f;
        [SerializeField] float riseSeconds = 3f;

        MonsterAI ai;
        Collider body;
        Transform bodyJoint, head, armL, armR, legL, legR;
        Quaternion bodyRest, headRest, armLRest, armRRest, legLRest, legRRest;
        Vector3 modelRest;
        float phase, stump, jerkTimer, riseT = 1f;
        bool wasDormant;

        void Awake()
        {
            ai = GetComponent<MonsterAI>();
            body = GetComponent<Collider>();
            modelRest = model.localPosition;
            if (!animateLimbs) return;
            bodyJoint = Find("Body");
            head = Find("Head");
            armL = Find("ArmL");
            armR = Find("ArmR");
            legL = Find("LegL");
            legR = Find("LegR");
            bodyRest = bodyJoint.localRotation;
            headRest = head.localRotation;
            armLRest = armL.localRotation;
            armRRest = armR.localRotation;
            legLRest = legL.localRotation;
            legRRest = legR.localRotation;
        }

        void Start()
        {
            ai.Woke += OnWoke;
            stump = stumpPose && !ai.IsAwake ? 1f : 0f;
            ApplyDormantVisibility(!ai.IsAwake);
        }

        void OnDestroy()
        {
            if (ai != null) ai.Woke -= OnWoke;
        }

        Transform Find(string part)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>())
                if (t.name == part) return t;
            Debug.LogError($"[MonsterAnimator] {name}: model has no part '{part}'", this);
            return model;
        }

        void OnWoke(MonsterAI _)
        {
            if (!hideWhileDormant) return;
            ApplyDormantVisibility(false);
            riseT = 0f;
        }

        void ApplyDormantVisibility(bool dormant)
        {
            wasDormant = dormant;
            if (!hideWhileDormant) return;
            model.gameObject.SetActive(!dormant);
            if (body != null) body.enabled = !dormant;
        }

        void LateUpdate()
        {
            if (wasDormant && ai.IsAwake) OnWoke(ai);

            // Rising out of the lake / the ground after waking.
            if (riseT < 1f)
            {
                riseT = Mathf.Min(1f, riseT + Time.deltaTime / riseSeconds);
                float e = 1f - (1f - riseT) * (1f - riseT);
                model.localPosition = modelRest + Vector3.down * (riseDepth * (1f - e));
            }

            if (!animateLimbs) return;

            if (jerky && !ai.IsFrozenByLight)
            {
                // Stop-motion: hold each pose for a few frames, then snap to the next.
                jerkTimer -= Time.deltaTime;
                if (jerkTimer > 0f) return;
                jerkTimer = Random.Range(0.06f, 0.16f);
            }
            if (ai.IsFrozenByLight) return; // pinned by the light: hold the pose exactly

            float speed = ai.CurrentSpeed;
            float move = Mathf.Clamp01(speed / 2.5f);
            phase += speed * stepsPerMetre * Mathf.PI * Time.deltaTime * (jerky ? 6f : 1f);
            float swing = Mathf.Sin(phase) * strideAngle * move;
            float t = Time.time;

            bool rooted = stumpPose && (ai.State == MonsterState.Rooted || ai.State == MonsterState.Dormant);
            stump = Mathf.MoveTowards(stump, rooted ? 1f : 0f, Time.deltaTime * (rooted ? 0.6f : 2.5f));

            Vector3 right = model.right;
            Vector3 fwd = model.forward;

            // Body: bob while moving, lean into a run, or stand up as a stump.
            float lean = runLean * Mathf.Clamp01((speed - 2f) / 3f);
            float stumpPitch = 82f * stump; // tail down, head and root-antlers up
            float bob = Mathf.Abs(Mathf.Sin(phase)) * 3f * move;
            Rotate(bodyJoint, bodyRest, right, lean + bob + stumpPitch, fwd, Mathf.Sin(t * 0.7f) * 2f * (1f - move));

            // Head: tilt, slow searching sway, twitches.
            float twitch = Random.value < 0.01f ? Random.Range(-25f, 25f) : 0f;
            Rotate(head, headRest, right, -lean * 0.5f + Mathf.Sin(t * 1.3f) * 4f, fwd, headTilt + Mathf.Sin(t * 0.5f) * 5f + twitch);

            // Limbs.
            float idle = Mathf.Sin(t * 1.1f) * 4f * (1f - move);
            float fold = 70f * stump; // limbs tuck into "roots" when standing as a stump
            if (gait == Gait.Biped)
            {
                Rotate(legL, legLRest, right, swing, fwd, 0f);
                Rotate(legR, legRRest, right, -swing, fwd, 0f);
                Rotate(armL, armLRest, right, -swing * 0.7f + idle, fwd, -4f - move * 6f);
                Rotate(armR, armRRest, right, swing * 0.7f - idle, fwd, 4f + move * 6f);
            }
            else
            {
                Rotate(armL, armLRest, right, swing + fold, fwd, 0f);
                Rotate(legR, legRRest, right, swing - fold, fwd, 0f);
                Rotate(armR, armRRest, right, -swing + fold, fwd, 0f);
                Rotate(legL, legLRest, right, -swing - fold, fwd, 0f);
            }
        }

        /// <summary>Rotates a joint around world-space axes (pitch about 'right', roll about 'forward') on top of its rest pose.</summary>
        static void Rotate(Transform joint, Quaternion rest, Vector3 right, float pitch, Vector3 fwd, float roll)
        {
            Transform parent = joint.parent;
            Vector3 r = parent.InverseTransformDirection(right);
            Vector3 f = parent.InverseTransformDirection(fwd);
            joint.localRotation = Quaternion.AngleAxis(pitch, r) * Quaternion.AngleAxis(roll, f) * rest;
        }
    }
}
