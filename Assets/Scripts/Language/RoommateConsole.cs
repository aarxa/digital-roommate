using System.Collections.Generic;
using LookAtThat;
using UnityEngine;

/// Look at That's language layer, inside the apartment: you type a request, the parser turns it into
/// the JSON payload, and the active roommate (state-driven or scripted) carries it out.
/// Enter opens the box, Enter sends, Esc closes, Up/Down recall. While you type, the demo's letter
/// hotkeys and WASD are off (In.Blocked).
public class RoommateConsole : MonoBehaviour
{
    public DemoController dc;
    public DemoHUD hud;

    /// Swap in the LLM parser here; it gets the same text and target list and must return the same payload.
    public ICommandParser Parser { get; set; } = new RoommateKeywordParser();
    public ParseResult Last { get; private set; }
    public bool Typing { get; private set; }

    readonly List<string> _sent = new List<string>();
    string _input = "";
    int _recall = -1;
    bool _focusNext;

    /// The words the parser can use for each thing in the apartment: id → (colour/adjective, shape/noun).
    static readonly Dictionary<string, (string color, string shape)> Words = new Dictionary<string, (string, string)>
    {
        { "cup", ("", "cup") },
        { "sink", ("kitchen", "sink") },
        { "counter", ("kitchen", "counter") },
        { "desk", ("", "desk") },
        { "table", ("dining", "table") },
        { "coffee_table", ("coffee", "table") },
        { "couch", ("", "couch") },
        { RoommateKeywordParser.PlayerId, ("", "me") },
    };

    void Awake()
    {
        if (!dc) dc = GetComponent<DemoController>();
        if (!hud) hud = GetComponent<DemoHUD>();
    }

    void Start() { RegisterTargets(); }

    /// Gives the cup, every anchor and you a Look at That SceneTarget, so any parser sees the same list.
    public void RegisterTargets()
    {
        Register(dc.cup.gameObject, dc.cup.id);
        foreach (var a in Anchor.All) Register(a.gameObject, a.id);
        Register(dc.player.gameObject, RoommateKeywordParser.PlayerId);
    }

    static void Register(GameObject go, string id)
    {
        var t = go.GetComponent<SceneTarget>() ?? go.AddComponent<SceneTarget>();
        t.id = id;
        var w = Words.TryGetValue(id, out var v) ? v : ("", id);
        t.colorWord = w.Item1; t.shapeWord = w.Item2;
    }

    /// Parse a line and hand the commands to the active roommate.
    public ParseResult Submit(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        WorldState.I.AddLog($"you: \"{text}\"");
        ParseResult result = null;
        Parser.Parse(text, SceneTarget.All, r =>
        {
            result = r; Last = r;
            if (r.Commands.Count > 0) dc.Active.Enqueue(r.Commands);
            if (r.Errors.Count > 0) WorldState.I.AddLog($"roommate: sorry, I didn't get that ({r.Errors[0]})");
        });
        return result;
    }

    void Update()
    {
        if (dc.EvalRunning && Typing) Close();
        In.Blocked = Typing;
    }

    void Open() { Typing = true; _focusNext = true; In.Blocked = true; }
    void Close() { Typing = false; In.Blocked = false; GUI.FocusControl(null); }

    // ------------------------------------------------------------------ drawing
    GUIStyle _panel, _box, _mono, _small, _hint, _ok, _bad;
    float _scale = 1f;

    static Texture2D Tex(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

    void InitStyles()
    {
        if (_panel != null) return;
        var font = Font.CreateDynamicFontFromOSFont(new[] { "Menlo", "Consolas", "Courier New" }, 14);
        var cyan = new Color(0.22f, 0.74f, 0.97f);
        _panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(12, 12, 8, 8), alignment = TextAnchor.UpperLeft };
        _panel.normal.background = Tex(new Color(0.03f, 0.06f, 0.1f, 0.86f));
        _box = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 16, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(34, 10, 0, 0) };
        _box.normal.background = _box.focused.background = _box.hover.background = Tex(new Color(0.02f, 0.04f, 0.07f, 0.95f));
        _box.normal.textColor = _box.focused.textColor = _box.hover.textColor = Color.white;
        _mono = new GUIStyle(GUI.skin.label) { font = font, fontSize = 13, richText = true, wordWrap = false };
        _mono.normal.textColor = new Color(0.9f, 0.93f, 0.97f);
        _small = new GUIStyle(_mono) { fontSize = 11 }; _small.normal.textColor = new Color(0.62f, 0.68f, 0.76f);
        _hint = new GUIStyle(_mono) { fontSize = 14, alignment = TextAnchor.MiddleLeft }; _hint.normal.textColor = new Color(0.5f, 0.57f, 0.67f);
        _ok = new GUIStyle(_mono); _ok.normal.textColor = new Color(0.49f, 0.9f, 0.53f);
        _bad = new GUIStyle(_mono); _bad.normal.textColor = new Color(1f, 0.48f, 0.45f);
        GUI.skin.settings.cursorColor = cyan;
    }

    void OnGUI()
    {
        if (DemoHUD.Suppress || (hud != null && hud.hidden)) return;
        InitStyles();
        _scale = Mathf.Clamp(Mathf.Min(Screen.height / 900f, Screen.width / 1500f), 0.6f, 2f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
        float W = Screen.width / _scale, H = Screen.height / _scale;

        float x = 334f, w = Mathf.Max(320f, W - 334f - 354f);
        var bar = new Rect(x, H - 12 - 40, w, 40);
        var info = new Rect(x, bar.y - 6 - 62, w, 62);

        HandleKeys();

        // payload + what the roommate did
        GUI.Box(info, GUIContent.none, _panel);
        var line1 = new Rect(info.x + 12, info.y + 7, info.width - 24, 20);
        var line2 = new Rect(info.x + 12, info.y + 33, info.width - 24, 20);
        if (Last == null)
            GUI.Label(line1, "<b>PAYLOAD</b>  type what you want the roommate to do", _mono);
        else
        {
            string payload = Last.Commands.Count > 0 ? Esc(Last.ToJson()) : "";
            string err = Last.Errors.Count > 0 ? $"  <color=#ff7b72>{Esc(Last.Errors[0])}</color>" : "";
            GUI.Label(line1, $"<b>PAYLOAD</b>  <color=#7ee787>{payload}</color>{err}", _mono);
        }
        var o = dc.Active.LastOutcome;
        string status = dc.Active.CommandRunning ? $"<color=#f6b26b>doing:</color> {Esc(dc.Active.CurrentAction)}"
                      : o == null ? $"<color=#8fa1bc>{Parser.Name} · {dc.Active.AgentName}</color>"
                      : $"{(o.Deferred ? "<color=#f6b26b>…</color>" : o.Success ? "<color=#7ee787>✓</color>" : "<color=#ff7b72>✗</color>")} {Esc(o.Detail)}{Metric(o)}";
        GUI.Label(line2, status, _mono);

        // the box
        GUI.enabled = !dc.EvalRunning;
        if (Typing)
        {
            GUI.SetNextControlName("rm_cmd");
            _input = GUI.TextField(bar, _input, 160, _box);
            if (_focusNext && Event.current.type == EventType.Repaint) { GUI.FocusControl("rm_cmd"); _focusNext = false; }
        }
        else
        {
            GUI.Box(bar, GUIContent.none, _box);
            GUI.Label(new Rect(bar.x + 34, bar.y, bar.width - 40, bar.height),
                "press Enter to talk · where's my cup? · put my cup in the sink · bring me my cup · clean up your cup", _hint);
        }
        GUI.enabled = true;
        GUI.Label(new Rect(bar.x + 12, bar.y, 20, bar.height), "<b>›</b>", _hint);
    }

    void HandleKeys()
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown) return;
        bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;

        if (!Typing)
        {
            if (enter && !dc.EvalRunning) { Open(); e.Use(); }
            return;
        }
        if (enter)
        {
            string text = _input.Trim();
            _input = string.Empty;
            if (text.Length > 0) { _sent.Insert(0, text); _recall = -1; Submit(text); }
            Close(); e.Use();
        }
        else if (e.keyCode == KeyCode.Escape) { _input = string.Empty; Close(); e.Use(); }
        else if (e.keyCode == KeyCode.UpArrow && _sent.Count > 0)
        {
            _recall = Mathf.Min(_recall + 1, _sent.Count - 1); _input = _sent[_recall]; e.Use();
        }
        else if (e.keyCode == KeyCode.DownArrow)
        {
            _recall = Mathf.Max(_recall - 1, -1); _input = _recall >= 0 ? _sent[_recall] : string.Empty; e.Use();
        }
    }

    static string Metric(CommandOutcome o)
    {
        if (o.AimErrorDeg >= 0) return $"  <color=#8fa1bc>aim error {o.AimErrorDeg:0.0}°</color>";
        if (o.ReachErrorM >= 0) return $"  <color=#8fa1bc>reach error {o.ReachErrorM * 100f:0} cm</color>";
        return "";
    }

    static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
