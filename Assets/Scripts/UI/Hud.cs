using FloorIsLava.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace FloorIsLava.UI
{
    /// <summary>
    /// Builds the in-match HUD at runtime (safe-area aware): fighters-left counter, countdown,
    /// result banner with "Play again", and touch controls (joystick left, Punch + Jump right).
    /// </summary>
    public class Hud : MonoBehaviour
    {
        public Sprite RoundSprite; // optional; a plain circle is generated if missing

        Text _alive, _centre, _sub;
        float _burnedAt = -1;
        GameObject _results, _controls;
        Font _font;

        static readonly Color Ink = new(0.13f, 0.12f, 0.2f);
        static readonly Color Gold = new(0.97f, 0.77f, 0.19f);

        void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (RoundSprite == null) RoundSprite = MakeCircle();
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;

            var safe = Rect("Safe", canvasGo.transform);
            ApplySafeArea(safe);

            _alive = Label(safe, "Alive", 54, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -30), new Vector2(600, 90));
            _centre = Label(safe, "Centre", 160, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(1600, 220));
            _sub = Label(safe, "Sub", 56, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 90));

            // touch controls
            _controls = Rect("Controls", safe).gameObject;
            var stickArea = Rect("StickArea", _controls.transform);
            stickArea.anchorMin = Vector2.zero; stickArea.anchorMax = new Vector2(0.45f, 0.75f); stickArea.offsetMin = stickArea.offsetMax = Vector2.zero;
            stickArea.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            var stickBase = Circle(stickArea, "Base", 220, new Color(1, 1, 1, 0.25f));
            var knob = Circle(stickBase, "Knob", 110, new Color(1, 1, 1, 0.75f));
            var joy = stickArea.gameObject.AddComponent<VirtualJoystick>(); joy.Base = stickBase; joy.Knob = knob;
            stickBase.gameObject.SetActive(false);

            Button(_controls.transform, "PUSH", new Vector2(-300, 230), 220, new Color(0.91f, 0.27f, 0.24f), false);
            Button(_controls.transform, "JUMP", new Vector2(-110, 110), 170, new Color(0.25f, 0.66f, 0.96f), true);

            // results banner
            _results = Rect("Results", safe).gameObject;
            var again = Circle(_results.transform, "PlayAgain", 0, Gold);
            again.anchorMin = again.anchorMax = new Vector2(0.5f, 0.3f); again.sizeDelta = new Vector2(420, 120);
            again.GetComponent<Image>().sprite = null;
            var b = again.gameObject.AddComponent<Button>();
            b.onClick.AddListener(FloorIsLava.Audio.GameAudio.Click);
            b.onClick.AddListener(() => MatchManager.Instance.RequestRestart());
            var t = Label(again, "Label", 56, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 120));
            t.text = "PLAY AGAIN"; t.color = Ink; t.GetComponent<Outline>().enabled = false;
            _results.SetActive(false);

            // leave (top-right): back to the title screen
            var leave = Circle(safe, "Leave", 0, new Color(1, 1, 1, 0.85f));
            leave.anchorMin = leave.anchorMax = new Vector2(1, 1); leave.pivot = new Vector2(1, 1);
            leave.anchoredPosition = new Vector2(-30, -30); leave.sizeDelta = new Vector2(200, 80);
            leave.GetComponent<Image>().sprite = null;
            var lb = leave.gameObject.AddComponent<Button>();
            lb.onClick.AddListener(FloorIsLava.Audio.GameAudio.Click);
            lb.onClick.AddListener(FloorIsLava.Net.NetSession.Leave);
            var lt = Label(leave, "Label", 36, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 80));
            lt.text = "LEAVE"; lt.color = Ink; lt.GetComponent<Outline>().enabled = false;
        }

        void Update()
        {
            var m = MatchManager.Instance;
            if (m == null || _alive == null || !m.IsReady) return;
            _alive.text = m.State == MatchManager.Phase.Waiting ? "" : $"Fighters left: {m.AliveCount}";
            switch (m.State)
            {
                case MatchManager.Phase.Waiting:
                    _centre.text = $"{m.HumanCount}/6";
                    _centre.color = Color.white;
                    _sub.text = $"Waiting for players… starting in {Mathf.CeilToInt(m.CountdownLeft)}  (bots fill empty spots)";
                    _results.SetActive(false); _controls.SetActive(false);
                    break;
                case MatchManager.Phase.Countdown:
                    _centre.text = Mathf.CeilToInt(Mathf.Max(0.01f, m.CountdownLeft)).ToString();
                    _centre.color = Color.white;
                    _sub.text = "The floor is lava! Climb to stay alive.";
                    _results.SetActive(false); _controls.SetActive(true);
                    break;
                case MatchManager.Phase.Playing:
                    bool out_ = m.Player != null && m.Player.IsEliminated;
                    var lava = FloorIsLava.Gameplay.LavaSea.Instance;
                    string warn = "";
                    if (lava != null && !out_)
                    {
                        if (lava.Rising) warn = "LAVA RISING!";
                        else if (lava.NextRiseIn >= 0 && lava.NextRiseIn < 4f) warn = $"LAVA RISES IN {Mathf.CeilToInt(lava.NextRiseIn)}";
                        else if (lava.Stage >= lava.StageCount) warn = "";
                    }
                    if (out_ && _burnedAt < 0) _burnedAt = Time.time;
                    if (!out_) _burnedAt = -1;
                    bool fresh = out_ && Time.time - _burnedAt < 3f;   // big "BURNED!" for 3 s, then get out of the way
                    _centre.text = fresh ? "BURNED!" : out_ ? "" : warn;
                    _centre.color = out_ ? Color.white : new Color(1f, 0.55f, 0.15f);
                    _alive.text = out_ && !fresh ? $"Burned · placed #{m.PlayerPlace} · spectating   |   Fighters left: {m.AliveCount}" : _alive.text;
                    _sub.text = fresh ? $"You placed #{m.PlayerPlace} — spectating" : out_ ? ""
                              : (lava != null && lava.Stage >= lava.StageCount ? $"Final stand! {Mathf.CeilToInt(Mathf.Max(0, m.RoundSeconds - m.Elapsed))} s" : "");
                    _controls.SetActive(!out_);
                    break;
                case MatchManager.Phase.Results:
                    bool won = m.LocalWon;
                    _centre.text = won ? (m.SharedWin ? "YOU SURVIVED!" : "LAST ONE STANDING!")
                                       : (m.Winner != null ? $"{m.Winner.DisplayName} wins" : m.Survivors > 1 ? $"{m.Survivors} survivors" : "Everyone burned!");
                    _centre.color = won ? Gold : Color.white;
                    _sub.text = (won ? (m.SharedWin ? $"{m.Survivors} survivors share the win" : "Nobody else made it") : $"You placed #{Mathf.Max(1, m.PlayerPlace)}")
                        + (m.Runner.IsSinglePlayer ? "" : $"   ·   next round in {Mathf.CeilToInt(m.CountdownLeft)}");
                    _results.SetActive(m.IsHost); _controls.SetActive(false);
                    break;
            }
        }

        RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        Text Label(Transform parent, string name, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box)
        {
            var rt = Rect(name, parent);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x == 0 ? 0 : 0.5f, anchor.y == 1 ? 1 : 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = align; t.fontStyle = FontStyle.Bold; t.color = Color.white;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = rt.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(4, -4);
            return t;
        }

        RectTransform Circle(Transform parent, string name, float size, Color c)
        {
            var rt = Rect(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(size, size);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = RoundSprite; img.color = c;
            return rt;
        }

        void Button(Transform parent, string label, Vector2 pos, float size, Color c, bool jump)
        {
            var rt = Circle(parent, label, size, c);
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0); rt.anchoredPosition = pos;
            rt.gameObject.AddComponent<ActionButton>().IsJump = jump;
            var t = Label(rt, "Label", (int)(size * 0.2f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            t.text = label;
        }

        static void ApplySafeArea(RectTransform rt)
        {
            Rect s = Screen.safeArea;
            rt.anchorMin = new Vector2(s.xMin / Screen.width, s.yMin / Screen.height);
            rt.anchorMax = new Vector2(s.xMax / Screen.width, s.yMax / Screen.height);
        }

        static Sprite MakeCircle()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    byte a = (byte)(Mathf.Clamp01(n / 2f - d) * 255);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
