using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ForestCamp
{
    /// <summary>
    /// Builds the HUD (keys, stamina, battery, hints) and the win / game-over screens in code,
    /// so the greybox needs no UI prefabs.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        [SerializeField] PlayerController player;
        [SerializeField] Flashlight flashlight;

        Font font;
        Text keysText;
        Text hintText;
        Image staminaFill;
        Image batteryFill;
        GameObject endPanel;
        GameObject pausePanel;
        GameObject titlePanel;
        Text endTitle;
        Text endBody;
        float hintTimer;
        MonsterAI[] monsters;
        int wakeHintFrame = -1;

        static readonly Color Pale = new Color(0.85f, 0.85f, 0.8f, 0.9f);

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (flashlight == null) flashlight = FindAnyObjectByType<Flashlight>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildUI();
        }

        void Start()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            gm.KeyCollected += OnKeyCollected;
            gm.AllKeysCollected += OnAllKeys;
            gm.GameEnded += OnGameEnded;
            gm.PauseChanged += OnPauseChanged;
            gm.TitleClosed += OnTitleClosed;
            OnKeyCollected(gm.KeysCollected);
            if (player != null) player.SwimmingChanged += OnSwimming;
            monsters = FindObjectsByType<MonsterAI>();
            foreach (var m in monsters) m.Woke += OnMonsterWoke;
            titlePanel.SetActive(gm.ShowingTitle);
            if (!gm.ShowingTitle) OnTitleClosed();
        }

        void OnTitleClosed()
        {
            titlePanel.SetActive(false);
            ShowHint("Find the 4 keys hidden around the camp.\nWASD move  ·  Shift sprint  ·  Ctrl crouch  ·  F flashlight  ·  Esc pause", 7f);
        }

        void OnDestroy()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            gm.KeyCollected -= OnKeyCollected;
            gm.AllKeysCollected -= OnAllKeys;
            gm.GameEnded -= OnGameEnded;
            gm.PauseChanged -= OnPauseChanged;
            gm.TitleClosed -= OnTitleClosed;
            if (player != null) player.SwimmingChanged -= OnSwimming;
            if (monsters != null)
                foreach (var m in monsters) if (m != null) m.Woke -= OnMonsterWoke;
        }

        void OnMonsterWoke(MonsterAI monster)
        {
            if (string.IsNullOrEmpty(monster.WakeMessage)) return;
            wakeHintFrame = Time.frameCount; // a creature waking matters more than the key message
            ShowHint(monster.WakeMessage, 6f);
        }

        void Update()
        {
            if (player != null) staminaFill.fillAmount = player.Stamina01;
            if (flashlight != null)
            {
                batteryFill.fillAmount = flashlight.Battery01;
                batteryFill.color = flashlight.Battery01 < 0.2f ? new Color(0.8f, 0.25f, 0.2f) : Pale;
            }

            if (hintTimer > 0f)
            {
                hintTimer -= Time.deltaTime;
                var c = hintText.color;
                c.a = Mathf.Clamp01(hintTimer);
                hintText.color = c;
            }
        }

        void OnKeyCollected(int count)
        {
            keysText.text = $"Keys {count}/{GameManager.Instance.TotalKeys}";
            if (count > 0 && count < GameManager.Instance.TotalKeys && wakeHintFrame != Time.frameCount)
                ShowHint("You found a key. Something heard it.", 3f);
        }

        bool swimHintShown;

        void OnSwimming(bool inWater)
        {
            if (!inWater || swimHintShown) return;
            swimHintShown = true;
            ShowHint("Swimming is slow and splashing is loud. Swim into the bank to climb out.", 5f);
        }

        void OnPauseChanged(bool paused) => pausePanel.SetActive(paused);

        void OnAllKeys() => ShowHint("All keys found. The gate is open. RUN.", 5f);

        void OnGameEnded(GameState state) => StartCoroutine(ShowEndScreen(state));

        IEnumerator ShowEndScreen(GameState state)
        {
            hintText.text = "";
            // Give the death camera a moment before the screen goes dark.
            if (state == GameState.Lost) yield return new WaitForSecondsRealtime(1.4f);
            endPanel.SetActive(true);
            bool won = state == GameState.Won;
            endTitle.text = won ? "YOU ESCAPED" : "IT CAUGHT YOU";
            endTitle.color = won ? new Color(0.75f, 0.9f, 0.75f) : new Color(0.8f, 0.1f, 0.1f);
            string by = GameManager.Instance.CaughtBy;
            endBody.text = won ? "You made it out of the camp alive."
                : string.IsNullOrEmpty(by) ? "The forest keeps another camper." : $"{by} took you. The forest keeps another camper.";
        }

        public void ShowHint(string text, float seconds)
        {
            hintText.text = text;
            hintTimer = seconds;
        }

        // ---------- construction ----------

        void BuildUI()
        {
            var canvasGo = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = canvasGo.transform;

            keysText = MakeText(root, "Keys", "Keys 0/4", 40, TextAnchor.UpperLeft,
                new Vector2(0, 1), new Vector2(40, -30), new Vector2(400, 60));

            staminaFill = MakeBar(root, "Stamina", "STAMINA", new Vector2(40, 70));
            batteryFill = MakeBar(root, "Battery", "BATTERY", new Vector2(40, 30));

            hintText = MakeText(root, "Hint", "", 28, TextAnchor.LowerCenter,
                new Vector2(0.5f, 0), new Vector2(0, 140), new Vector2(1400, 120));

            // Tiny crosshair dot helps aim the flashlight.
            var dot = MakeImage(root, "Crosshair", new Color(1, 1, 1, 0.35f));
            Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4, 4));

            BuildEndPanel(root);
            BuildPausePanel(root);
            BuildTitlePanel(root);
            EnsureEventSystem();
        }

        void BuildEndPanel(Transform root)
        {
            var bg = MakeImage(root, "End Panel", new Color(0, 0, 0, 0.85f));
            var rt = bg.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            endPanel = bg.gameObject;

            endTitle = MakeText(rt, "Title", "", 96, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1600, 140));
            endBody = MakeText(rt, "Body", "", 32, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(1600, 60));

            var button = MakeImage(rt, "Restart Button", new Color(0.18f, 0.18f, 0.18f, 1f));
            Place(button.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -110), new Vector2(320, 80));
            var btn = button.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => GameManager.Instance.Restart());
            MakeText(button.rectTransform, "Label", "Restart (R)", 34, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320, 80));
            MakeButton(rt, "Quit", new Vector2(0, -210), () => GameManager.Instance.Quit());

            endPanel.SetActive(false);
        }

        void BuildPausePanel(Transform root)
        {
            var bg = MakeImage(root, "Pause Panel", new Color(0, 0, 0, 0.75f));
            var rt = bg.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            pausePanel = bg.gameObject;

            MakeText(rt, "Title", "PAUSED", 72, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 170), new Vector2(800, 100));
            MakeButton(rt, "Resume (Esc)", new Vector2(0, 40), () => GameManager.Instance.SetPaused(false));
            MakeButton(rt, "Restart", new Vector2(0, -60), () => GameManager.Instance.Restart());
            MakeButton(rt, "Quit", new Vector2(0, -160), () => GameManager.Instance.Quit());
            MakeSlider(rt, new Vector2(0, -330));
            MakeText(rt, "Controls", "WASD move  ·  Shift sprint  ·  Ctrl crouch  ·  F flashlight  ·  Esc pause", 24,
                TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -260), new Vector2(1400, 40));
            pausePanel.SetActive(false);
        }

        void BuildTitlePanel(Transform root)
        {
            var bg = MakeImage(root, "Title Panel", new Color(0.02f, 0.025f, 0.035f, 0.82f));
            var rt = bg.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            titlePanel = bg.gameObject;

            var title = MakeText(rt, "Title", "FOREST CAMP", 110, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 250), new Vector2(1600, 150));
            title.color = new Color(0.8f, 0.82f, 0.85f);
            MakeText(rt, "Story", "The camp closed years ago. Something stayed.\nFind the 4 keys and get out through the gate.", 30,
                TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1600, 90));
            MakeButton(rt, "Start (Enter)", new Vector2(0, -10), () => GameManager.Instance.StartGame());
            MakeButton(rt, "Quit", new Vector2(0, -110), () => GameManager.Instance.Quit());
            MakeSlider(rt, new Vector2(0, -230));
            MakeText(rt, "Controls", "WASD move  ·  Shift sprint  ·  Ctrl crouch  ·  F flashlight  ·  Esc pause", 24,
                TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -320), new Vector2(1400, 40));
            MakeText(rt, "Tip", "Crouch to move quietly. Your light gets attention.", 22,
                TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -365), new Vector2(1400, 40)).color = new Color(0.6f, 0.6f, 0.58f);
            titlePanel.SetActive(false);
        }

        /// <summary>Mouse sensitivity slider (0.2x to 3x), saved in PlayerPrefs by PlayerController.</summary>
        void MakeSlider(Transform parent, Vector2 pos)
        {
            MakeText(parent, "Sensitivity Label", "Mouse sensitivity", 24, TextAnchor.MiddleRight,
                new Vector2(0.5f, 0.5f), pos + new Vector2(-260, 0), new Vector2(300, 40));
            var bg = MakeImage(parent, "Sensitivity Slider", new Color(1, 1, 1, 0.15f));
            Place(bg.rectTransform, new Vector2(0.5f, 0.5f), pos + new Vector2(60, 0), new Vector2(320, 10));
            var handle = MakeImage(bg.rectTransform, "Handle", Pale);
            handle.rectTransform.sizeDelta = new Vector2(22, 34);
            var slider = bg.gameObject.AddComponent<Slider>();
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = 0.2f;
            slider.maxValue = 3f;
            var value = MakeText(parent, "Sensitivity Value", "", 24, TextAnchor.MiddleLeft,
                new Vector2(0.5f, 0.5f), pos + new Vector2(300, 0), new Vector2(120, 40));
            slider.value = player != null ? player.SensitivityScale : 1f;
            value.text = slider.value.ToString("0.0") + "x";
            slider.onValueChanged.AddListener(v =>
            {
                if (player != null) player.SensitivityScale = v;
                value.text = v.ToString("0.0") + "x";
            });
        }

        void MakeButton(Transform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
        {
            var img = MakeImage(parent, label + " Button", new Color(0.18f, 0.18f, 0.18f, 1f));
            Place(img.rectTransform, new Vector2(0.5f, 0.5f), pos, new Vector2(320, 76));
            img.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
            MakeText(img.rectTransform, "Label", label, 32, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320, 76));
        }

        Image MakeBar(Transform root, string name, string label, Vector2 pos)
        {
            MakeText(root, name + " Label", label, 20, TextAnchor.MiddleLeft,
                new Vector2(0, 0), pos + new Vector2(0, 0), new Vector2(130, 24));
            var back = MakeImage(root, name + " Back", new Color(1, 1, 1, 0.12f));
            Place(back.rectTransform, new Vector2(0, 0), pos + new Vector2(130, 0), new Vector2(260, 14));
            var fill = MakeImage(back.rectTransform, name + " Fill", Pale);
            var frt = fill.rectTransform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = frt.offsetMax = Vector2.zero;
            fill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            return fill;
        }

        Text MakeText(Transform parent, string name, string content, int size, TextAnchor align,
            Vector2 anchor, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font;
            t.text = content;
            t.fontSize = size;
            t.alignment = align;
            t.color = Pale;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(t.rectTransform, anchor, pos, sizeDelta);
            return t;
        }

        static Image MakeImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }
}
