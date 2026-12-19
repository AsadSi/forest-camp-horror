using System.Collections;
using UnityEngine;

namespace ForestCamp
{
    /// <summary>When a creature catches the player, the view is wrenched round to face it and shakes.</summary>
    public class DeathCamera : MonoBehaviour
    {
        [SerializeField] Transform cameraTransform;
        [SerializeField] float turnSeconds = 0.18f;
        [SerializeField] float shakeSeconds = 1.1f;
        [SerializeField] float shakeStrength = 0.08f;

        void Start()
        {
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (GameManager.Instance != null) GameManager.Instance.GameEnded += OnGameEnded;
        }

        void OnDestroy()
        {
            if (GameManager.Instance != null) GameManager.Instance.GameEnded -= OnGameEnded;
        }

        void OnGameEnded(GameState state)
        {
            var creature = GameManager.Instance.CaughtByTransform;
            if (state == GameState.Lost && creature != null && cameraTransform != null)
                StartCoroutine(Jolt(creature));
        }

        IEnumerator Jolt(Transform creature)
        {
            // Look up at its head: most of them are much taller than you.
            Vector3 target = creature.position + Vector3.up * 2.2f;
            Quaternion from = cameraTransform.rotation;
            Quaternion to = Quaternion.LookRotation(target - cameraTransform.position);
            Vector3 basePos = cameraTransform.localPosition;

            for (float t = 0f; t < turnSeconds; t += Time.unscaledDeltaTime)
            {
                cameraTransform.rotation = Quaternion.Slerp(from, to, t / turnSeconds);
                yield return null;
            }

            for (float t = 0f; t < shakeSeconds; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / shakeSeconds;
                cameraTransform.localPosition = basePos + Random.insideUnitSphere * shakeStrength * k;
                cameraTransform.rotation = to * Quaternion.Euler(Random.Range(-3f, 3f) * k, Random.Range(-3f, 3f) * k, Random.Range(-6f, 6f) * k);
                yield return null;
            }
            cameraTransform.localPosition = basePos;
        }
    }
}
