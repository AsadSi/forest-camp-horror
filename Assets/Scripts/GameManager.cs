using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Unity.Scripting.LifecycleManagement;

namespace ForestCamp
{
    public enum GameState { Playing, Won, Lost }

    /// <summary>
    /// Owns the round: key count, win/lose and restart. Everything else listens to its events.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [AutoStaticsCleanup] // resets Instance when entering play mode without a domain reload
    public partial class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [SerializeField] int totalKeys = 4;

        public int KeysCollected { get; private set; }
        public int TotalKeys => totalKeys;
        public bool HasAllKeys => KeysCollected >= totalKeys;
        public GameState State { get; private set; } = GameState.Playing;
        /// <summary>Name of the creature that caught the player, if any.</summary>
        public string CaughtBy { get; private set; }

        public event Action<int> KeyCollected;   // new key count
        public event Action AllKeysCollected;
        public event Action<GameState> GameEnded;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
        }

        void Start() => LockCursor(true);

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (State != GameState.Playing)
            {
                if (kb.rKey.wasPressedThisFrame) Restart();
                return;
            }

            if (kb.escapeKey.wasPressedThisFrame) LockCursor(false);
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
                LockCursor(true);
        }

        public void CollectKey()
        {
            if (State != GameState.Playing) return;
            KeysCollected++;
            KeyCollected?.Invoke(KeysCollected);
            if (HasAllKeys) AllKeysCollected?.Invoke();
        }

        public void Win() => End(GameState.Won);
        public void Lose(string caughtBy)
        {
            if (State != GameState.Playing) return;
            CaughtBy = caughtBy;
            End(GameState.Lost);
        }

        void End(GameState result)
        {
            if (State != GameState.Playing) return;
            State = result;
            LockCursor(false);
            GameEnded?.Invoke(result);
        }

        public void Restart()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
