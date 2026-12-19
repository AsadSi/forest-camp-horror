using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using ForestCamp.Audio;

namespace ForestCamp
{
    /// <summary>
    /// A ladder up the watchtower. Hold W at the bottom to climb up through the hatch;
    /// stand by the hatch at the top and press S to climb down. Creatures can't climb,
    /// so the top is a refuge, but they can be waiting when you come down.
    /// </summary>
    public class LadderClimb : MonoBehaviour
    {
        [Tooltip("Where the player stands to start climbing (at the foot of the ladder).")]
        [SerializeField] Transform bottom;
        [Tooltip("Where the player steps off at the top.")]
        [SerializeField] Transform top;
        [Tooltip("The hatch at the top: stand here and press S to climb down.")]
        [SerializeField] Transform hatch;
        [SerializeField] float climbSpeed = 2.2f;
        [SerializeField] float reach = 1.1f;

        PlayerController player;
        AudioSource rungs;
        bool busy, bottomHintShown, topHintShown;

        void Start()
        {
            player = FindAnyObjectByType<PlayerController>();
            rungs = gameObject.AddComponent<AudioSource>();
            rungs.spatialBlend = 0f;
            rungs.playOnAwake = false;
        }

        void Update()
        {
            if (busy || player == null) return;
            var gm = GameManager.Instance;
            if (gm != null && (gm.State != GameState.Playing || gm.IsPaused)) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            Vector3 p = player.transform.position;
            if (Near(p, bottom.position, reach))
            {
                Hint(ref bottomHintShown, "Hold W to climb the ladder.");
                if (kb.wKey.isPressed) StartCoroutine(Climb(true));
            }
            else if (Near(p, hatch.position, 0.9f))
            {
                Hint(ref topHintShown, "Press S at the hatch to climb down.");
                if (kb.sKey.isPressed) StartCoroutine(Climb(false));
            }
        }

        static bool Near(Vector3 p, Vector3 target, float radius) =>
            Mathf.Abs(p.y - target.y) < 1.2f && Vector2.Distance(new Vector2(p.x, p.z), new Vector2(target.x, target.z)) < radius;

        static void Hint(ref bool shown, string text)
        {
            if (shown) return;
            shown = true;
            FindAnyObjectByType<GameUI>()?.ShowHint(text, 3f);
        }

        IEnumerator Climb(bool up)
        {
            busy = true;
            var cc = player.GetComponent<CharacterController>();
            player.enabled = false; // no walking or looking while on the ladder
            cc.enabled = false;

            Vector3 foot = bottom.position;
            Vector3 head = new Vector3(foot.x, top.position.y, foot.z);
            Vector3[] path = up
                ? new[] { foot, head, top.position }
                : new[] { hatch.position, head, foot };

            float sinceRung = 0f;
            foreach (var target in path)
            {
                while ((player.transform.position - target).sqrMagnitude > 0.0004f)
                {
                    var gm = GameManager.Instance;
                    if (gm != null && gm.State != GameState.Playing) yield break; // caught at the bottom
                    Vector3 before = player.transform.position;
                    player.transform.position = Vector3.MoveTowards(before, target, climbSpeed * Time.deltaTime);
                    sinceRung += Mathf.Abs(player.transform.position.y - before.y);
                    if (sinceRung > 0.45f)
                    {
                        sinceRung = 0f;
                        rungs.pitch = Random.Range(1.4f, 1.7f);
                        rungs.PlayOneShot(SoundSynth.Footstep(Random.Range(0, 4)), 0.35f);
                    }
                    yield return null;
                }
            }

            cc.enabled = true;
            player.enabled = true;
            busy = false;
        }
    }
}
