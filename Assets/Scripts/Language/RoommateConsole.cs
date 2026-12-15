using System.Collections.Generic;
using System.Linq;
using LookAtThat;
using UnityEngine;

/// Look at That's language layer, inside the apartment: you type a request, the parser turns it into
/// the JSON payload, and the active roommate (state-driven or scripted) carries it out.
/// Enter opens the box, Enter sends, Esc closes, Up/Down recall. While you type, the demo's letter
/// hotkeys and WASD are off (In.Blocked). F8 cycles the parser: keyword baseline → Claude (cloud LLM) →
/// local LLM (Ollama).
public class RoommateConsole : MonoBehaviour
{
    public DemoController dc;
    public DemoHUD hud;

    /// The active parser. All of them get the same text and target list and return the same payload.
    /// Start-up choice: -parser keyword|llm|local, otherwise (like Look at That) Claude when there is an API key,
    /// else the local model when Ollama has it. Headless runs stay on the keyword parser unless -parser is given,
    /// so older eval commands mean the same. -ollama-model NAME picks the local model.
    public ICommandParser Parser { get; set; }
    public RoommateKeywordParser Keyword { get; } = new RoommateKeywordParser();
    public RoommateLlmParser Llm { get; private set; }
    public RoommateOllamaParser Local { get; private set; }
    public bool UsingLlm => Llm != null && Parser == Llm;
    public bool UsingLocal => Local != null && Parser == Local;
    /// For labels: keyword, Claude (LLM) or local LLM (model).
    public string ParserLabel => UsingLlm ? "Claude (LLM)" : UsingLocal ? $"local LLM ({Local.model})" : "keyword";
    /// For file names: keyword, llm (Claude) or local-<model>, e.g. local-llama3.1-8b.
    public string ParserTag => UsingLlm ? "llm" : UsingLocal ? "local-" + System.Text.RegularExpressions.Regex.Replace(Local.model, "[^a-zA-Z0-9.]+", "-") : "keyword";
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
    /// How each request of the last line went, per robot, so a two-request line shows both results.
    readonly List<(RoommateBrain who, CommandOutcome o)> _outcomes = new List<(RoommateBrain, CommandOutcome)>();
    (string head, string json, float width) _fitKey;
    string _fitLine;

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
        Local = new RoommateOllamaParser(this);
        string m = Arg("-ollama-model");
        if (!string.IsNullOrEmpty(m)) Local.model = m;
        string choice = Arg("-parser");
        bool llm = choice == "llm" || choice == "claude" || (choice == null && !Application.isBatchMode && RoommateLlmParser.HasKey);
        Parser = choice == "local" || choice == "ollama" ? Local : llm ? (ICommandParser)Llm : Keyword;
    }

    static string Arg(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : null;
    }

    /// Next parser in the F8 / HUD cycle: keyword → Claude → local LLM → keyword.
    public ICommandParser NextParser => UsingLlm ? Local : UsingLocal ? Keyword : (ICommandParser)Llm;
    public void CycleParser() => UseParser(NextParser);

    public void UseParser(ICommandParser p)
    {
        Parser = p;
        if (p == Local) Local.Probe(() =>
        {
            if (Parser != Local) return;
            if (Local.ServerUp != true) WorldState.I.AddLog($"Ollama isn't running at {RoommateOllamaParser.BaseUrl}, so the keyword parser will answer");
            else if (Local.ModelReady != true) WorldState.I.AddLog($"Ollama doesn't have {Local.model} (ollama pull {Local.model}), so the keyword parser will answer");
        });
        string said = p == Keyword ? "parser: keyword (baseline)"
            : p == Local ? $"parser: {Local.Name}"
            : RoommateLlmParser.HasKey ? $"parser: {Llm.Name}"
            : "parser: Claude, but there is no API key, so the keyword parser will answer";
        WorldState.I.AddLog(said);
        Debug.Log("[console] " + said);
    }

    void Start()
    {
        RegisterTargets();
        // No -parser flag and no API key: use the local model if Ollama is running and has it.
        if (Parser == Keyword && Arg("-parser") == null && !Application.isBatchMode && OllamaListening())
            Local.Probe(() => { if (Parser == Keyword && Local.ServerUp == true && Local.ModelReady == true) UseParser(Local); });

        foreach (var b in new RoommateBrain[] { dc.stateDriven, dc.scripted })
            if (b != null) { var who = b; who.CommandFinished += o => Note(who, o); }

        var lines = new List<string>();
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-say") lines.Add(args[i + 1]);
        if (lines.Count > 0) StartCoroutine(SayCo(lines));
    }

    /// -say "line" (repeatable): sends each line at start-up exactly as if it was typed into the box, the next one
    /// once the roommate has done the last. A smoke test of typing with any parser, headless too
    /// (-batchmode -parser local -say "hand me my mug"); Player.log gets a [say] line per reply and per outcome.
    /// In batch mode the app quits after the last line.
    System.Collections.IEnumerator SayCo(List<string> lines)
    {
        yield return new WaitForSeconds(1f);
        Debug.Log($"[say] parser: {Parser.Name}");
        foreach (string line in lines)
        {
            var brain = dc.Active;
            var outcomes = new List<CommandOutcome>();
            System.Action<CommandOutcome> note = o => outcomes.Add(o);
            brain.CommandFinished += note;
            ParseResult r = null;
            Submit(line, x => r = x);
            float t0 = Time.realtimeSinceStartup;
            while (r == null && Time.realtimeSinceStartup - t0 < 120f) yield return null;
            if (r == null) { brain.CommandFinished -= note; Debug.Log($"[say] “{line}” → no reply in 120 s"); continue; }
            Debug.Log($"[say] “{line}” → {r.ParserName}: " +
                      (r.Commands.Count > 0 ? r.ToJson() : "") + (r.Errors.Count > 0 ? " error: " + r.Errors[0] : "") +
                      $" ({r.ParseMilliseconds:0} ms)");
            float t1 = Time.time;
            while (outcomes.Count < r.Commands.Count && Time.time - t1 < 150f) yield return null;
            brain.CommandFinished -= note;
            foreach (var o in outcomes)
                Debug.Log($"[say] roommate: {o.Command.Action} {o.Command.Target}" +
                          (string.IsNullOrEmpty(o.Command.Destination) ? "" : " → " + o.Command.Destination) +
                          $": {(o.Deferred ? "handed to cleanup" : o.Success ? "done" : "failed")} ({o.Detail})");
        }
        if (Application.isBatchMode) Application.Quit();
    }

    /// Gives the cup, every anchor and you a Look at That SceneTarget, so any parser sees the same list.
    public void RegisterTargets()
    {
        Register(dc.cup.gameObject, dc.cup.id);
        foreach (var a in Anchor.All) Register(a.gameObject, a.id);
        Register(dc.player.gameObject, RoommateKeywordParser.PlayerId);
    }

    /// Public so the EditMode parser tests build targets with the same words as the apartment.
    public static SceneTarget Register(GameObject go, string id)
    {
        if (!go.TryGetComponent(out SceneTarget t)) t = go.AddComponent<SceneTarget>();
        t.id = id;
        var w = Words.TryGetValue(id, out var v) ? v : ("", id);
        t.colorWord = w.Item1; t.shapeWord = w.Item2;
        return t;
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
        _outcomes.Clear();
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
        if (!dc.EvalRunning && In.Down(KeyCode.F8)) CycleParser();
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
        GUI.Label(new Rect(info.x + 16, info.y + 11, info.width - 32, 22), Heard(present, info.width - 32), _text);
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
    string Heard(bool present, float width)
    {
        if (Parsing)
            return $"You said <b>“{Esc(PendingText)}”</b>  →  {Col(HudStyle.WarnHex, UsingLlm ? "understanding… (asking Claude)" : UsingLocal ? "understanding… (asking the local model)" : "understanding…")}";
        if (Last == null) return Col(HudStyle.MutedHex, "Press Enter and tell the roommate what to do.");
        string said = $"You said <b>“{Esc(LastText)}”</b>";
        string fallback = Last.UsedFallback ? "  " + Col(HudStyle.WarnHex, "(LLM unavailable: keyword parser)") : "";
        if (Last.Commands.Count == 0)
            return $"{said}  →  {Col(HudStyle.BadHex, "didn't understand" + (Last.Errors.Count > 0 ? $" ({Esc(Last.Errors[0])})" : ""))}{fallback}";
        string plain = string.Join(", then ", Last.Commands.Select(RoommateBrain.Describe));
        string head = $"{said}  →  {Col(HudStyle.GoodHex, plain)}{fallback}";
        return present ? head : FitJson(head, Last.ToJson(), width);
    }

    /// Line 2: what the robot is doing now, what is waiting, or how the last request went.
    string Status(bool present)
    {
        var b = dc.Active;
        var o = b.LastOutcome;
        if (b.CommandRunning)
            return $"{Col(HudStyle.WarnHex, "Working on it:")} {Esc(Plain.Capital(b.CurrentAction))}" +
                   (b.QueuedCount > 0 ? $"   {Col(HudStyle.WarnHex, "Next:")} {Esc(RoommateBrain.Describe(b.NextQueued))}" : "") +
                   (RobotInView(b) ? "" : "   " + Col(HudStyle.MutedHex, "Tab: watch the robot"));
        if (b.QueuedCount > 0)
            return $"{Col(HudStyle.WarnHex, "Queued:")} {Esc(RoommateBrain.Describe(b.NextQueued))}  " +
                   Col(HudStyle.MutedHex, $"(after: {Esc(b.CurrentAction)})");
        if (o == null)
            return Col(HudStyle.MutedHex, present ? "Try: where's my cup? · bring me my cup · put my cup in the sink"
                                                  : $"{Parser.Name} · {b.AgentName}");
        // Several requests in one line: show how each went, in order; the last result alone could hide a failed first step.
        if (Last != null && Last.Commands.Count > 1)
        {
            var parts = new List<string>();
            foreach (var (who, oc) in _outcomes)
                if (who == b) parts.Add($"{Mark(oc)} {Esc(Plain.Capital(oc.Detail))}");
            if (parts.Count > 1) return string.Join("     ", parts);
        }
        return $"{Mark(o)} {Esc(Plain.Capital(o.Detail))}{(present ? "" : Metric(o))}";
    }

    static string Mark(CommandOutcome o) =>
        o.Deferred ? Col(HudStyle.WarnHex, "…") : o.Success ? Col(HudStyle.GoodHex, "✓") : Col(HudStyle.BadHex, "✗");

    void Note(RoommateBrain who, CommandOutcome o)
    {
        if (Last != null && Last.Commands.Contains(o.Command)) _outcomes.Add((who, o));
    }

    /// The parser's JSON after the plain words, cut short with "…" so it never runs past the panel's edge.
    string FitJson(string head, string json, float width)
    {
        if (_fitLine != null && _fitKey == (head, json, width)) return _fitLine;
        string Line(string j) => head + "   " + Col("#7c8ba1", Esc(j));
        bool Fits(string s) => _text.CalcSize(new GUIContent(s)).x <= width;
        string line = Line(json);
        if (!Fits(line))
        {
            int lo = 0, hi = json.Length - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (Fits(Line(json.Substring(0, mid) + "…"))) lo = mid; else hi = mid - 1; }
            line = lo >= 12 ? Line(json.Substring(0, lo) + "…") : head;
        }
        _fitKey = (head, json, width); _fitLine = line;
        return line;
    }

    /// Can you see the robot from your own eyes? Off screen or behind a wall: no. The overhead view always shows it.
    bool RobotInView(RoommateBrain b)
    {
        var cam = dc.playerCam;
        if (cam == null || !cam.enabled || b.body == null) return true;
        var p = b.body.transform.position + Vector3.up;
        var v = cam.WorldToViewportPoint(p);
        if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) return false;
        if (!Physics.Linecast(cam.transform.position, p, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
        return hit.transform == b.body.transform || hit.transform.IsChildOf(b.body.transform);
    }

    /// Is anything listening at Ollama's address? A plain socket check first, because a failed web request
    /// makes Unity log a "Curl error 7" in the Console every time the app starts without Ollama running.
    static bool OllamaListening()
    {
        try
        {
            var u = new System.Uri(RoommateOllamaParser.BaseUrl);
            using (var c = new System.Net.Sockets.TcpClient())
                return c.ConnectAsync(u.Host, u.Port).Wait(300) && c.Connected;
        }
        catch (System.Exception) { return false; }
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
