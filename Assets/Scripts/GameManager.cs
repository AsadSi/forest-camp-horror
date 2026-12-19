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
        static bool titleSeen; // restarts skip the title screen

        [SerializeField] int totalKeys = 4;

        public int KeysCollected { get; private set; }
        public int TotalKeys => totalKeys;
        public bool HasAllKeys => KeysCollected >= totalKeys;
        public GameState State { get; private set; } = GameState.Playing;
        /// <summary>Name of the creature that caught the player, if any.</summary>
        public string CaughtBy { get; private set; }
        /// <summary>The creature that caught the player (the death camera turns to it).</summary>
        public Transform CaughtByTransform { get; private set; }

        public event Action<int> KeyCollected;   // new key count
        public event Action AllKeysCollected;
        public event Action<GameState> GameEnded;
        public event Action<bool> PauseChanged;
        public event Action TitleClosed;

        bool paused;
        /// <summary>True on the title screen and in the pause menu: gameplay input and time are frozen.</summary>
        public bool IsPaused => paused || ShowingTitle;
        public bool ShowingTitle { get; private set; }

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        void Start()
        {
            if (titleSeen)
            {
                LockCursor(true);
                return;
            }
            ShowingTitle = true;
            Time.timeScale = 0f;
            LockCursor(false);
        }

        /// <summary>Closes the title screen and starts the round.</summary>
        public void StartGame()
        {
            if (!ShowingTitle) return;
            titleSeen = true;
            ShowingTitle = false;
            Time.timeScale = 1f;
            LockCursor(true);
            TitleClosed?.Invoke();
        }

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

            if (ShowingTitle)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) StartGame();
                return;
            }
            if (kb.escapeKey.wasPressedThisFrame) SetPaused(!paused);
        }

        /// <summary>Esc menu: freezes time and sound, frees the cursor.</summary>
        public void SetPaused(bool paused)
        {
            if (State != GameState.Playing || ShowingTitle || paused == this.paused) return;
            this.paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            LockCursor(!paused);
            PauseChanged?.Invoke(paused);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void CollectKey()
        {
            if (State != GameState.Playing) return;
            KeysCollected++;
            KeyCollected?.Invoke(KeysCollected);
            if (HasAllKeys) AllKeysCollected?.Invoke();
        }

        public void Win() => End(GameState.Won);
        public void Lose(string caughtBy, Transform creature = null)
        {
            if (State != GameState.Playing) return;
            CaughtBy = caughtBy;
            CaughtByTransform = creature;
            End(GameState.Lost);
        }

        void End(GameState result)
        {
            if (State != GameState.Playing) return;
            State = result;
            paused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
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
