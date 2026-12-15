using System.Collections.Generic;
using System.Linq;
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
    public string LastText { get; private set; }
    public bool Typing { get; private set; }

    /// Capture tool only: text drawn in the box as if someone were typing it (null = the normal hint).
    /// Display only; Submit still does the work.
    public string DemoTyping { get; set; }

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
        WorldState.I.AddLog($"you: “{text}”");
        LastText = text;
        ParseResult result = null;
        Parser.Parse(text, SceneTarget.All, r =>
        {
            result = r; Last = r;
            if (r.Commands.Count > 0) dc.Active.Enqueue(r.Commands);
            if (r.Errors.Count > 0)
            {
                WorldState.I.AddLog($"roommate: sorry, I didn't get that ({r.Errors[0]})");
                if (r.Commands.Count == 0) dc.Active.Speak("sorry, I didn't get that");
            }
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
    GUIStyle _panel, _box, _text, _hint, _typed;
    float _scale = 1f;

    void InitStyles()
    {
        if (_panel != null) return;
        _panel = HudStyle.Panel();
        _box = new GUIStyle(GUI.skin.textField)
        {
            font = HudStyle.Mono, fontSize = 16, alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(36, 12, 0, 0), border = HudStyle.Border(10),
        };
        _box.normal.background = _box.hover.background = HudStyle.Rounded(new Color(0.02f, 0.04f, 0.07f, 0.95f), 10, new Color(0.16f, 0.24f, 0.33f), 1);
        _box.focused.background = HudStyle.Rounded(new Color(0.02f, 0.04f, 0.07f, 0.97f), 10, HudStyle.Accent, 2);
        _box.normal.textColor = _box.focused.textColor = _box.hover.textColor = Color.white;
        _text = HudStyle.Text(15, HudStyle.Ink, FontStyle.Normal, false);
        _text.clipping = TextClipping.Clip;
        _hint = HudStyle.Text(15, new Color(0.55f, 0.62f, 0.72f), FontStyle.Normal, false);
        _hint.alignment = TextAnchor.MiddleLeft; _hint.clipping = TextClipping.Clip;
        GUI.skin.settings.cursorColor = HudStyle.Accent;
    }

    void OnGUI()
    {
        // hidden with the panels, and while an eval panel has the bottom of the screen
        if (DemoHUD.Suppress || (hud != null && (hud.Hidden || hud.EvalPanelShown))) return;
        InitStyles();
        _scale = HudStyle.Scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
        float W = Screen.width / _scale, H = Screen.height / _scale;

        bool present = hud != null && hud.Presenting;
        float w = present ? Mathf.Min(860f, W - 48f) : Mathf.Max(320f, W - 340f - 360f);
        float x = present ? (W - w) * 0.5f : 340f;
        var bar = new Rect(x, H - 12 - 44, w, 44);
        var info = new Rect(x, bar.y - 6 - 68, w, 68);

        HandleKeys();

        // what it heard, and what it is doing or did
        GUI.Box(info, GUIContent.none, _panel);
        GUI.Label(new Rect(info.x + 16, info.y + 11, info.width - 32, 22), Heard(present), _text);
        GUI.Label(new Rect(info.x + 16, info.y + 37, info.width - 32, 22), Status(present), _text);

        // the box
        GUI.enabled = !dc.EvalRunning;
        if (Typing)
        {
            GUI.SetNextControlName("rm_cmd");
            _input = GUI.TextField(bar, _input, 160, _box);
            if (_focusNext && Event.current.type == EventType.Repaint) { GUI.FocusControl("rm_cmd"); _focusNext = false; }
        }
        else if (DemoTyping != null)
        {
            if (_typed == null)
            {
                _typed = new GUIStyle(_box);
                _typed.normal.background = _box.focused.background;
            }
            GUI.Box(bar, DemoTyping + "▏", _typed);
        }
        else
        {
            GUI.Box(bar, GUIContent.none, _box);
            GUI.Label(new Rect(bar.x + 36, bar.y, bar.width - 44, bar.height),
                "Press Enter to talk.   Try: where's my cup?  ·  bring me my cup  ·  put my cup in the sink  ·  clean up your cup", _hint);
        }
        GUI.enabled = true;
        GUI.Label(new Rect(bar.x + 14, bar.y, 20, bar.height), $"<color={HudStyle.AccentHex}><b>›</b></color>", _hint);
    }

    /// Line 1: "You said “where's my cup?” → find your cup", plus the parser's JSON in the full view.
    string Heard(bool present)
    {
        if (Last == null) return Col(HudStyle.MutedHex, "Press Enter and tell the roommate what to do.");
        string said = $"You said <b>“{Esc(LastText)}”</b>";
        if (Last.Commands.Count == 0)
            return $"{said}  →  {Col(HudStyle.BadHex, "didn't understand" + (Last.Errors.Count > 0 ? $" ({Esc(Last.Errors[0])})" : ""))}";
        string plain = string.Join(", then ", Last.Commands.Select(RoommateBrain.Describe));
        string json = present ? "" : "   " + Col("#7c8ba1", Esc(Last.ToJson()));
        return $"{said}  →  {Col(HudStyle.GoodHex, plain)}{json}";
    }

    /// Line 2: what the robot is doing now, what is waiting, or how the last request went.
    string Status(bool present)
    {
        var b = dc.Active;
        var o = b.LastOutcome;
        if (b.CommandRunning)
            return $"{Col(HudStyle.WarnHex, "Working on it:")} {Esc(Plain.Capital(b.CurrentAction))}" +
                   (b.QueuedCount > 0 ? $"   {Col(HudStyle.WarnHex, "Next:")} {Esc(RoommateBrain.Describe(b.NextQueued))}" : "");
        if (b.QueuedCount > 0)
            return $"{Col(HudStyle.WarnHex, "Queued:")} {Esc(RoommateBrain.Describe(b.NextQueued))}  " +
                   Col(HudStyle.MutedHex, $"(after: {Esc(b.CurrentAction)})");
        if (o == null)
            return Col(HudStyle.MutedHex, present ? "Try: where's my cup? · bring me my cup · put my cup in the sink"
                                                  : $"{Parser.Name} · {b.AgentName}");
        string mark = o.Deferred ? Col(HudStyle.WarnHex, "…") : o.Success ? Col(HudStyle.GoodHex, "✓") : Col(HudStyle.BadHex, "✗");
        return $"{mark} {Esc(Plain.Capital(o.Detail))}{(present ? "" : Metric(o))}";
    }

    static string Col(string hex, string s) => $"<color={hex}>{s}</color>";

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
        if (o.AimErrorDeg >= 0) return $"   <color={HudStyle.MutedHex}>aim error {o.AimErrorDeg:0.0}°</color>";
        if (o.ReachErrorM >= 0) return $"   <color={HudStyle.MutedHex}>reach error {o.ReachErrorM * 100f:0} cm</color>";
        return "";
    }

    static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
