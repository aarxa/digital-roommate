using System.Collections.Generic;
using System.Linq;
using LookAtThat;
using UnityEngine;

/// Look at That's language layer, inside the apartment: you type a request, the parser turns it into
/// the JSON payload, and the active roommate (state-driven or scripted) carries it out.
/// Enter opens the box, Enter sends, Esc closes, Up/Down recall. While you type, the demo's letter
/// hotkeys and WASD are off (In.Blocked). F8 switches parser: keyword baseline ⇄ cloud LLM (Claude).
public class RoommateConsole : MonoBehaviour
{
    public DemoController dc;
    public DemoHUD hud;

    /// The active parser. Both get the same text and target list and return the same payload.
    /// Start-up choice: -parser keyword|llm, otherwise (like Look at That) the LLM when there is an API key.
    /// Headless runs stay on the keyword parser unless -parser llm is given, so older eval commands mean the same.
    public ICommandParser Parser { get; set; }
    public RoommateKeywordParser Keyword { get; } = new RoommateKeywordParser();
    public RoommateLlmParser Llm { get; private set; }
    public bool UsingLlm => Llm != null && Parser == Llm;
    public ParseResult Last { get; private set; }
    public string LastText { get; private set; }
    public bool Typing { get; private set; }
    /// True while a line is out to the parser (the LLM answers after a network round trip).
    public bool Parsing { get; private set; }
    public string PendingText { get; private set; }

    /// Capture tool only: text drawn in the box as if someone were typing it (null = the normal hint).
    /// Display only; Submit still does the work.
    public string DemoTyping { get; set; }

    readonly List<string> _sent = new List<string>();
    readonly Queue<(string text, System.Action<ParseResult> done)> _waiting = new Queue<(string, System.Action<ParseResult>)>();
    int _generation;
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
        Llm = new RoommateLlmParser(this);
        string choice = Arg("-parser");
        bool llm = choice == "llm" || (choice != "keyword" && !Application.isBatchMode && RoommateLlmParser.HasKey);
        Parser = llm ? (ICommandParser)Llm : Keyword;
    }

    static string Arg(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : null;
    }

    /// Switch between the keyword baseline and the LLM parser (F8 or the HUD button).
    public void UseLlm(bool on)
    {
        Parser = on ? (ICommandParser)Llm : Keyword;
        WorldState.I.AddLog(!on ? "parser: keyword (baseline)"
            : RoommateLlmParser.HasKey ? $"parser: {Llm.Name}"
            : "parser: LLM, but there is no API key, so the keyword parser will answer");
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

    /// Parse a line and hand the commands to the active roommate. onParsed gets the result: at once from the
    /// keyword parser, after the round trip from the LLM. A line sent while another is out waits its turn,
    /// so requests are carried out in the order they were typed.
    public void Submit(string text, System.Action<ParseResult> onParsed = null)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0) return;
        WorldState.I.AddLog($"you: “{text}”");
        if (Parsing) _waiting.Enqueue((text, onParsed));
        else Send(text, onParsed);
    }

    void Send(string text, System.Action<ParseResult> onParsed)
    {
        Parsing = true; PendingText = text;
        int generation = _generation;
        try
        {
            Parser.Parse(text, SceneTarget.All, r =>
            {
                if (generation != _generation) return;   // cancelled while it was out (an eval started or stopped)
                Parsing = false; PendingText = null;
                Apply(text, r);
                onParsed?.Invoke(r);
                if (_waiting.Count > 0) { var next = _waiting.Dequeue(); Send(next.text, next.done); }
            });
        }
        catch (System.Exception e)
        {
            // never leave the box stuck on "understanding…"
            Debug.LogException(e);
            Parsing = false; PendingText = null;
            var failed = new ParseResult { Input = text, ParserName = Parser.Name };
            failed.Errors.Add("parser error");
            Apply(text, failed);
            onParsed?.Invoke(failed);
        }
    }

    /// Hand a parsed line to the active roommate. The language eval calls this directly so that both
    /// controllers get the payload of one parse.
    public void Apply(string text, ParseResult r)
    {
        LastText = text; Last = r;
        if (r == null) return;
        if (r.UsedFallback) WorldState.I.AddLog($"parser: {r.ParserName}");
        if (r.Commands.Count > 0) dc.Active.Enqueue(r.Commands);
        if (r.Errors.Count > 0)
        {
            WorldState.I.AddLog($"roommate: sorry, I didn't get that ({r.Errors[0]})");
            if (r.Commands.Count == 0) dc.Active.Speak("sorry, I didn't get that");
        }
    }

    /// Drop lines still out to the parser or waiting for it; their answers are ignored when they arrive.
    public void CancelPending()
    {
        _generation++;
        _waiting.Clear();
        Parsing = false; PendingText = null;
    }

    void Update()
    {
        if (dc.EvalRunning && Typing) Close();
        In.Blocked = Typing;
        if (!dc.EvalRunning && In.Down(KeyCode.F8)) UseLlm(!UsingLlm);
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
        if (Parsing)
            return $"You said <b>“{Esc(PendingText)}”</b>  →  {Col(HudStyle.WarnHex, UsingLlm ? "understanding… (asking Claude)" : "understanding…")}";
        if (Last == null) return Col(HudStyle.MutedHex, "Press Enter and tell the roommate what to do.");
        string said = $"You said <b>“{Esc(LastText)}”</b>";
        string fallback = Last.UsedFallback ? "  " + Col(HudStyle.WarnHex, "(LLM unavailable: keyword parser)") : "";
        if (Last.Commands.Count == 0)
            return $"{said}  →  {Col(HudStyle.BadHex, "didn't understand" + (Last.Errors.Count > 0 ? $" ({Esc(Last.Errors[0])})" : ""))}{fallback}";
        string plain = string.Join(", then ", Last.Commands.Select(RoommateBrain.Describe));
        string json = present ? "" : "   " + Col("#7c8ba1", Esc(Last.ToJson()));
        return $"{said}  →  {Col(HudStyle.GoodHex, plain)}{fallback}{json}";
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
        if (o.AimErrorDeg >= 0)
            return $"   <color={HudStyle.MutedHex}>aim error {o.AimErrorDeg:0.0}°" +
                   (o.GazeErrorDeg >= 0 ? $" · head {o.GazeErrorDeg:0.0}° off" : "") +
                   (o.PointErrorDeg >= 0 ? $" · arm {o.PointErrorDeg:0.0}° off" : "") + "</color>";
        if (o.ReachErrorM >= 0) return $"   <color={HudStyle.MutedHex}>reach error {o.ReachErrorM * 100f:0} cm</color>";
        return "";
    }

    static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
