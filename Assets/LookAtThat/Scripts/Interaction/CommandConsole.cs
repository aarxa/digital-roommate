// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Collections.Generic;
using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Immediate-mode (IMGUI) HUD: command box, parsed JSON payload, live metrics, command log,
    /// object labels and help. IMGUI keeps the prototype dependency-free (no TextMeshPro/EventSystem).
    /// Layout is authored for a 1080-px-tall virtual screen and scaled to the real resolution.
    /// Keys: Enter submit · Up/Down recall · F1 help · F2 labels · F3 rays · F4 move red sphere
    ///       F5 run evaluation · F6 reset camera
    /// </summary>
    public class CommandConsole : MonoBehaviour
    {
        [Header("Wiring")]
        public DigitalHumanController human;
        public ObjectDragger dragger;
        public OrbitCamera orbit;
        public TargetMover demoMover;
        public DebugRays rays;
        public EvaluationRunner evaluator;
        public Camera cam;

        public static bool PointerOverUI { get; private set; }
        public ParseResult LastResult => last;
        public ICommandParser Parser => parser;

        readonly KeywordCommandParser keywordParser = new KeywordCommandParser();
        LlmCommandParser llmParser;
        ICommandParser parser;
        bool waiting;   // an LLM request is in flight

        /// <summary>True while the cloud parser is waiting for its reply.</summary>
        public bool Waiting => waiting;
        public bool UsingLlm => parser == llmParser;

        /// <summary>Switch between the local keyword baseline and the cloud LLM parser (F8).</summary>
        public void UseLlm(bool on) { parser = on ? (ICommandParser)llmParser : keywordParser; }
        readonly List<string> sent = new List<string>();
        readonly List<LogLine> log = new List<LogLine>();
        readonly List<Rect> uiRects = new List<Rect>();
        string input = "";
        ParseResult last;
        int recall = -1;
        bool showLabels = true, focusNext = true;

        /// <summary>Help + command log panels (F1). The showcase turns them off for clean screenshots.</summary>
        public bool showSidePanels = true;
        float fps = 60f;

        struct LogLine { public string text; public bool ok; public string detail; }

        // ------------------------------------------------------------------ API
        public void Submit(string text)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0 || waiting) return;
            sent.Insert(0, text);
            recall = -1;
            pendingText = text;
            waiting = true;
            parser.Parse(text, SceneTarget.All, r =>
            {
                waiting = false;
                last = r;
                human.Execute(r);
                log.Insert(0, new LogLine { text = text, ok = r.Success, detail = r.Success ? r.ToJson() : (r.Errors.Count > 0 ? r.Errors[0] : "no command") });
                if (log.Count > 6) log.RemoveAt(log.Count - 1);
            });
        }

        string pendingText;

        void Awake()
        {
            llmParser = new LlmCommandParser(human != null ? human.character : null);
            // Start on the LLM when a key is available (or -llm is passed); otherwise the keyword baseline.
            bool llmArg = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-llm") >= 0;
            UseLlm(LlmCommandParser.HasKey || llmArg);
        }

        void Start()
        {
            // Warm-up: the first call pays one-off JIT/regex compilation (~3 ms); later calls take ~0.02 ms.
            keywordParser.ParseNow("look at the red sphere", SceneTarget.All);
        }

        // ------------------------------------------------------------------ input
        void Update()
        {
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1)) focusNext = true;
        }

        /// <summary>
        /// Hotkeys are read from IMGUI key events (window messages) at the top of OnGUI, before the
        /// text field sees them, so they work while the command box has focus.
        /// </summary>
        bool HandleHotkey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.F1: showSidePanels = !showSidePanels; return true;
                case KeyCode.F2: showLabels = !showLabels; return true;
                case KeyCode.F3: if (rays) rays.show = !rays.show; return true;
                case KeyCode.F4: if (demoMover) demoMover.Toggle(); return true;
                case KeyCode.F5: if (evaluator) evaluator.StartEvaluation(); return true;
                case KeyCode.F6: if (orbit) orbit.ResetView(); return true;
                case KeyCode.F8: if (!waiting) UseLlm(!UsingLlm); return true;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ look
        static readonly Color CText = new Color(0.91f, 0.94f, 0.98f);
        static readonly Color CMuted = new Color(0.56f, 0.63f, 0.74f);
        static readonly Color CAccent = new Color(0.48f, 0.69f, 1f);
        static readonly Color CGood = new Color(0.42f, 0.88f, 0.56f);
        static readonly Color CBad = new Color(1f, 0.5f, 0.44f);
        static readonly Color CWarn = new Color(1f, 0.72f, 0.35f);
        const string HexAccent = "#7BB0FF", HexMuted = "#8FA1BC", HexGood = "#6BE08F", HexBad = "#FF7F70", HexWarn = "#FFB85A", HexText = "#E8EFF9";

        bool ready;
        Font mono, sans;
        Texture2D dot;
        GUIStyle panel, inputBox, chip, chipActive;
        GUIStyle title, small, label, value, monoLine, monoBig, header, placeholder, prompt, chipText, banner;

        void InitStyles()
        {
            // Consolas is a static TTF; variable fonts (e.g. Cascadia Mono on Windows 11) break IMGUI text caching.
            mono = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Courier New" }, 16);
            sans = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial" }, 16);
            dot = Rounded(Color.white, Color.white, 16, 8, 0);

            panel = Box(Rounded(new Color(0.05f, 0.065f, 0.095f, 0.86f), new Color(0.27f, 0.45f, 0.78f, 0.85f), 32, 9, 1), 10, new RectOffset(18, 18, 14, 14));
            Texture2D inputTex = Rounded(new Color(0.035f, 0.05f, 0.075f, 0.95f), CAccent, 32, 10, 2);
            inputBox = Box(inputTex, 11, new RectOffset(52, 18, 0, 0));
            inputBox.font = mono; inputBox.fontSize = 22; inputBox.alignment = TextAnchor.MiddleLeft;
            inputBox.normal.textColor = inputBox.focused.textColor = inputBox.hover.textColor = inputBox.active.textColor = CText;
            inputBox.focused.background = inputBox.hover.background = inputBox.active.background = inputTex;
            inputBox.clipping = TextClipping.Clip;
            chip = Box(Rounded(new Color(0.04f, 0.055f, 0.08f, 0.82f), new Color(1f, 1f, 1f, 0.22f), 16, 5, 1), 5, new RectOffset(0, 0, 0, 0));
            chipActive = Box(Rounded(new Color(0.06f, 0.1f, 0.18f, 0.92f), CAccent, 16, 5, 2), 5, new RectOffset(0, 0, 0, 0));

            title = Txt(sans, 30, CText, FontStyle.Bold);
            small = Txt(mono, 13, CMuted);
            header = Txt(mono, 13, CAccent);
            label = Txt(sans, 17, CMuted);
            value = Txt(sans, 17, CText);
            monoLine = Txt(mono, 16, CText);
            monoBig = Txt(mono, 18, CText);
            placeholder = Txt(mono, 20, new Color(0.45f, 0.52f, 0.62f));
            placeholder.alignment = TextAnchor.MiddleLeft;
            prompt = Txt(mono, 24, CAccent, FontStyle.Bold);
            prompt.alignment = TextAnchor.MiddleLeft;
            chipText = Txt(mono, 14, CText);
            banner = Txt(sans, 18, CText, FontStyle.Bold);
            banner.alignment = TextAnchor.MiddleCenter;

            GUI.skin.settings.cursorColor = CAccent;
            GUI.skin.settings.selectionColor = new Color(0.3f, 0.5f, 0.9f, 0.45f);
            ready = true;
        }

        static GUIStyle Txt(Font f, int size, Color c, FontStyle fs = FontStyle.Normal)
        {
            var s = new GUIStyle { font = f, fontSize = size, fontStyle = fs, richText = true, wordWrap = false, clipping = TextClipping.Clip };
            s.normal.textColor = c;
            return s;
        }

        static GUIStyle Box(Texture2D tex, int border, RectOffset padding)
        {
            var s = new GUIStyle { border = new RectOffset(border, border, border, border), padding = padding };
            s.normal.background = tex;
            return s;
        }

        /// <summary>9-sliceable rounded rectangle with an antialiased outline.</summary>
        static Texture2D Rounded(Color fill, Color border, int size, int radius, int borderPx)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float cx = Mathf.Clamp(px, radius, size - radius), cy = Mathf.Clamp(py, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));
                    float inside = Mathf.Min(Mathf.Min(px, size - px), Mathf.Min(py, size - py));
                    float dist = d > 0f ? radius - d : inside; // distance to the outer edge
                    Color c = dist < borderPx ? border : fill;
                    c.a *= Mathf.Clamp01(dist + 0.5f);
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            return tex;
        }

        // ------------------------------------------------------------------ draw
        void OnGUI()
        {
            if (!ready) InitStyles();
            if (Event.current.type == EventType.KeyDown && HandleHotkey(Event.current.keyCode)) Event.current.Use();
            float s = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float W = Screen.width / s, H = 1080f;
            if (Event.current.type == EventType.Layout) uiRects.Clear();

            if (showLabels) DrawLabels(s);
            DrawTitle();
            DrawMetrics(W);
            if (showSidePanels) { DrawLog(); DrawHelp(W); }
            DrawPayload(W, H);
            DrawInput(W, H);
            if (evaluator != null && evaluator.Running && !string.IsNullOrEmpty(evaluator.Progress)) DrawBanner(W, evaluator.Progress);

            if (Event.current.type == EventType.Repaint)
            {
                Vector2 m = Event.current.mousePosition;
                bool over = false;
                foreach (Rect r in uiRects) if (r.Contains(m)) { over = true; break; }
                PointerOverUI = over;
            }
        }

        Rect Panel(Rect r)
        {
            GUI.Box(r, GUIContent.none, panel);
            if (Event.current.type == EventType.Layout || !uiRects.Contains(r)) uiRects.Add(r);
            return r;
        }

        void DrawTitle()
        {
            Rect r = Panel(new Rect(24, 20, 640, 60));
            GUI.Label(new Rect(r.x + 20, r.y + 10, 600, 40), "LOOK AT THAT", title);
        }

        void DrawMetrics(float W)
        {
            Rect r = Panel(new Rect(W - 24 - 440, 20, 440, 250));
            float x = r.x + 20, y = r.y + 14;
            GUI.Label(new Rect(x, y, 400, 20), "LIVE METRICS", header);
            y += 28;

            GazeController g = human.gaze;
            string gazeVal = g.Focus != null ? g.Focus.DisplayName : "idle (straight ahead)";
            string gazeErr = g.Focus != null ? Deg(g.GazeErrorDegrees) : "";
            Row(x, ref y, "gaze", gazeVal, gazeErr);
            ArmRow(x, ref y, "left hand", human.leftArm);
            ArmRow(x, ref y, "right hand", human.rightArm);

            string settle = human.LastCommandTime < 0f ? "-" : human.Moving ? $"<color={HexWarn}>moving ({human.MovingParts})</color>" : $"{human.SettleTime:0.00} s";
            Row(x, ref y, "settle time", settle, "");
            string parserLabel = UsingLlm ? (LlmCommandParser.HasKey ? $"<color={HexAccent}>cloud LLM</color>" : $"<color={HexWarn}>LLM (no key)</color>") : "keyword";
            Row(x, ref y, "parser", parserLabel, $"<color={HexMuted}>F8</color>");
            string parse = last != null ? Ms(last.ParseMilliseconds) : "-";
            Row(x, ref y, "parse latency", parse, $"<color={HexMuted}>{fps:0} fps</color>");
        }

        void ArmRow(float x, ref float y, string name, ArmController a)
        {
            if (a.Mode == ArmMode.Rest || a.Target == null) { Row(x, ref y, name, $"<color={HexMuted}>rest</color>", ""); return; }
            string v = (a.Mode == ArmMode.Point ? "point · " : "reach · ") + a.Target.DisplayName;
            string e;
            if (a.Mode == ArmMode.Point) e = Deg(a.PointErrorDegrees);
            else if (a.OutOfReach) e = $"<color={HexWarn}>out of reach</color>";
            else e = Cm(a.ReachErrorCm);
            Row(x, ref y, name, v, e);
        }

        void Row(float x, ref float y, string key, string val, string err)
        {
            GUI.Label(new Rect(x, y, 120, 26), key, label);
            GUI.Label(new Rect(x + 122, y, 210, 26), val, value);
            GUI.Label(new Rect(x + 322, y, 88, 26), err, value);
            y += 30;
        }

        static string Ms(double v) => v >= 100 ? $"{v:0} ms" : v >= 1 ? $"{v:0.0} ms" : $"{v:0.000} ms";
        static string Deg(float v) => float.IsNaN(v) ? "" : $"<color={(v < 2f ? HexGood : v < 6f ? HexWarn : HexBad)}>{v:0.0}°</color>";
        static string Cm(float v) => float.IsNaN(v) ? "" : $"<color={(v < 1.5f ? HexGood : v < 4f ? HexWarn : HexBad)}>{v:0.0} cm</color>";

        void DrawLog()
        {
            float h = 44 + Mathf.Max(1, log.Count) * 46;
            Rect r = Panel(new Rect(24, 94, 640, h));
            float x = r.x + 20, y = r.y + 14;
            GUI.Label(new Rect(x, y, 400, 20), "COMMAND LOG", header);
            y += 30;
            if (log.Count == 0) { GUI.Label(new Rect(x, y, 600, 24), "no commands yet — type below", small); return; }
            foreach (LogLine l in log)
            {
                GUI.color = l.ok ? CGood : CBad;
                GUI.DrawTexture(new Rect(x, y + 7, 10, 10), dot);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 20, y, 590, 24), l.text, monoLine);
                GUI.Label(new Rect(x + 20, y + 21, 590, 20), $"<color={(l.ok ? HexMuted : HexBad)}>{Escape(l.detail)}</color>", small);
                y += 46;
            }
        }

        void DrawHelp(float W)
        {
            Rect r = Panel(new Rect(W - 24 - 440, 284, 440, 179));
            float x = r.x + 20, y = r.y + 14;
            GUI.Label(new Rect(x, y, 400, 20), "CONTROLS", header);
            y += 24;
            string[] keys =
            {
                "left-drag object   move it (avatar re-targets)",
                "right-drag / wheel orbit / zoom camera",
                "Up / Down          recall previous commands",
                "F1 panels  F2 labels  F3 rays  F4 move sphere",
                "F5 run 30-command eval  F6 reset camera",
                "F8 switch parser: keyword <-> cloud LLM",
            };
            foreach (string k in keys) { GUI.Label(new Rect(x, y, 410, 22), k, small); y += 21; }
        }

        void DrawPayload(float W, float H)
        {
            Rect r = Panel(new Rect(24, H - 24 - 66 - 12 - 100, W - 48, 100));
            float x = r.x + 20, y = r.y + 12;
            if (waiting)
            {
                string dots = new string('.', 1 + (int)(Time.unscaledTime * 3f) % 3);
                GUI.Label(new Rect(x, y, 300, 20), "PARSING", header);
                GUI.Label(new Rect(x + 190, y, r.width - 230, 20), $"\"{Escape(pendingText)}\"   ·   {parser.Name}", small);
                GUI.Label(new Rect(x, y + 26, r.width - 40, 26), $"<color={HexWarn}>asking Claude{dots}</color>", monoBig);
                return;
            }
            if (last == null)
            {
                GUI.Label(new Rect(x, y, 300, 20), "PAYLOAD", header);
                GUI.Label(new Rect(x, y + 26, r.width - 40, 26), "waiting for a command…", monoBig);
                return;
            }
            string head = last.Success ? "PAYLOAD" : (last.Commands.Count > 0 ? "PARTIAL PAYLOAD" : "PARSE FAILED");
            GUI.Label(new Rect(x, y, 300, 20), head, header);
            string parserName = last.UsedFallback ? $"<color={HexWarn}>{Escape(last.ParserName)}</color>" : Escape(last.ParserName);
            GUI.Label(new Rect(x + 190, y, r.width - 230, 20),
                $"\"{Escape(last.Input)}\"   ·   {parserName}   ·   {Ms(last.ParseMilliseconds)}", small);
            string body = last.Commands.Count > 0 ? $"<color={HexGood}>{Escape(last.ToJson())}</color>" : "";
            if (last.Errors.Count > 0) body += (body.Length > 0 ? "   " : "") + $"<color={HexBad}>{Escape(last.Errors[0])}</color>";
            GUI.Label(new Rect(x, y + 26, r.width - 40, 26), body, monoBig);
            if (last.Commands.Count > 0)
                GUI.Label(new Rect(x, y + 56, r.width - 40, 22), $"<color={HexMuted}>executed: {Escape(human.LastStatus)}</color>", small);
        }

        void DrawInput(float W, float H)
        {
            Rect bar = new Rect(24, H - 24 - 66, W - 48, 66);
            if (!uiRects.Contains(bar)) uiRects.Add(bar);

            Event e = Event.current;
            if (e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "cmd")
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    Submit(input);
                    input = string.Empty;
                    e.Use();
                }
                else if (e.keyCode == KeyCode.UpArrow && sent.Count > 0)
                {
                    recall = Mathf.Min(recall + 1, sent.Count - 1);
                    input = sent[recall];
                    e.Use();
                }
                else if (e.keyCode == KeyCode.DownArrow)
                {
                    recall = Mathf.Max(recall - 1, -1);
                    input = recall >= 0 ? sent[recall] : string.Empty;
                    e.Use();
                }
            }

            GUI.SetNextControlName("cmd");
            input = GUI.TextField(bar, input, 160, inputBox);
            GUI.Label(new Rect(bar.x + 20, bar.y, 30, bar.height), ">", prompt);
            if (string.IsNullOrEmpty(input))
                GUI.Label(new Rect(bar.x + 52, bar.y, bar.width - 70, bar.height),
                    "type a command… e.g. look at the red sphere · point at the purple cone · reach for the blue cube", placeholder);
            if (focusNext && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl("cmd");
                focusNext = false;
            }
        }

        void DrawBanner(float W, string text)
        {
            Rect r = Panel(new Rect(W * 0.5f - 360, 20, 720, 48));
            GUI.Label(r, Escape(text), banner);
        }

        void DrawLabels(float s)
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            foreach (SceneTarget t in SceneTarget.All)
            {
                Vector3 sp = cam.WorldToScreenPoint(t.Center + Vector3.up * (t.HalfHeight + 0.06f));
                if (sp.z <= 0f) continue;
                float x = sp.x / s, y = (Screen.height - sp.y) / s;
                var content = new GUIContent(t.DisplayName);
                Vector2 size = chipText.CalcSize(content);
                Rect r = new Rect(x - (size.x + 28) * 0.5f, y - size.y - 10, size.x + 28, size.y + 8);
                bool active = (human.gaze.Focus == t) || human.leftArm.Target == t || human.rightArm.Target == t || (dragger && (dragger.Hovered == t || dragger.Dragging == t));
                GUI.Box(r, GUIContent.none, active ? chipActive : chip);
                GUI.color = t.labelColor;
                GUI.DrawTexture(new Rect(r.x + 8, r.y + r.height * 0.5f - 4, 8, 8), dot);
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x + 21, r.y + 4, size.x + 4, size.y), content, chipText);
            }
        }

        static string Escape(string s) => string.IsNullOrEmpty(s) ? string.Empty : s.Replace("<", "‹").Replace(">", "›");
    }
}
