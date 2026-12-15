using System.IO;
using System.Linq;
using UnityEngine;

/// IMGUI overlay in three views, cycled with H:
///   Full:         controls, the world-state record and the event log (for development and the evals);
///   Presentation: only what an audience needs: which robot it is, where it thinks the cup is and where it really is;
///   Hidden:       nothing but the labels in the scene.
/// The labels above the robot and the cup, the robot's speech bubble and the eval results show in every view but Hidden.
/// Start the app with -present to open in the presentation view.
public class DemoHUD : MonoBehaviour
{
    public enum View { Full, Presentation, Hidden }

    public DemoController dc;
    public EvalRunner eval;
    public CommandEvalRunner commandEval;
    public bool showHelp = true;
    public View view = View.Full;
    public static bool Suppress;   // used by the capture tool for clean screenshots

    public bool Hidden => view == View.Hidden;
    public bool Presenting => view == View.Presentation;

    RoommateConsole _console;

    bool CleanupEvalShown => eval != null && (eval.Running || eval.Results.Count > 0);
    bool CommandEvalShown => commandEval != null &&
        (commandEval.Running || commandEval.Results.Count > 0 || (commandEval.ParseOnly && commandEval.ParseRows.Count > 0));
    /// While an eval panel is up it takes the command box's place at the bottom of the screen.
    public bool EvalPanelShown => !Suppress && !Hidden && (CleanupEvalShown || CommandEvalShown);

    const float SpeechSeconds = 4.5f;

    void Awake()
    {
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-present") >= 0) view = View.Presentation;
    }

    void Start()
    {
        _console = GetComponent<RoommateConsole>();
        if (dc != null && dc.cup != null && dc.cup.GetComponent<CupHighlight>() == null)
            dc.cup.gameObject.AddComponent<CupHighlight>();
    }

    /// "Claude (LLM)" or "keyword", for the panels.
    string ParserLabel => _console == null ? "keyword" : _console.ParserLabel;
    /// Button-sized parser names: keyword, Claude, local LLM.
    string Short(LookAtThat.ICommandParser p) =>
        _console == null || p == _console.Keyword ? "keyword" : p == _console.Llm ? "Claude" : "local LLM";

    void Update()
    {
        if (In.Down(KeyCode.H)) view = (View)(((int)view + 1) % 3);
    }

    // ------------------------------------------------------------------ styles
    GUIStyle _panel, _title, _titleSmall, _section, _sub, _label, _big, _small, _log, _mono, _evalHead, _btn, _btnSmall;
    GUIStyle _banner, _tag, _cupTag, _bubble, _pillState, _pillScript;
    Texture2D _bubbleTail, _cupTail;
    float _scale = 1f;

    void InitStyles()
    {
        if (_panel != null) return;
        _panel = HudStyle.Panel();
        _title = HudStyle.Text(18, HudStyle.Accent, FontStyle.Bold, false);
        _titleSmall = HudStyle.Text(13, HudStyle.Accent, FontStyle.Bold, false);
        _section = HudStyle.Text(11, HudStyle.Muted, FontStyle.Bold, false);
        _sub = HudStyle.Text(12, HudStyle.Muted);
        _label = HudStyle.Text(14, HudStyle.Ink);
        _big = HudStyle.Text(18, Color.white, FontStyle.Bold);
        _small = HudStyle.Text(12, HudStyle.Muted);
        _log = HudStyle.Text(13, new Color(0.84f, 0.88f, 0.93f));
        _mono = HudStyle.Text(13, HudStyle.Hex("#f8b56b"), FontStyle.Normal, false, HudStyle.Mono);
        _evalHead = HudStyle.Text(15, Color.white, FontStyle.Bold, false);
        _btn = HudStyle.Button();
        _btnSmall = HudStyle.Button(); _btnSmall.fontSize = 12; _btnSmall.fixedHeight = 26;

        _banner = Boxed(HudStyle.Panel(10, new Color(0.05f, 0.27f, 0.38f, 0.95f)), 15, Color.white, FontStyle.Normal, true);
        _banner.alignment = TextAnchor.UpperLeft;
        _tag = Boxed(HudStyle.Panel(9, new Color(0.03f, 0.05f, 0.08f, 0.82f)), 13, Color.white, FontStyle.Bold, false);
        _tag.padding = new RectOffset(10, 10, 4, 5);
        _cupTag = Boxed(HudStyle.Panel(9, HudStyle.Accent), 14, HudStyle.Dark, FontStyle.Bold, false);
        _cupTag.padding = new RectOffset(10, 10, 4, 5);
        _bubble = Boxed(HudStyle.Panel(12, Color.white), 15, HudStyle.Dark, FontStyle.Normal, true);
        _bubble.padding = new RectOffset(14, 14, 9, 10);
        _pillState = Boxed(HudStyle.Panel(9, new Color(0.10f, 0.33f, 0.20f, 0.95f)), 13, HudStyle.Good, FontStyle.Bold, false);
        _pillState.padding = new RectOffset(10, 10, 4, 5);
        _pillScript = Boxed(HudStyle.Panel(9, new Color(0.42f, 0.26f, 0.07f, 0.95f)), 13, HudStyle.Warn, FontStyle.Bold, false);
        _pillScript.padding = new RectOffset(10, 10, 4, 5);
        _bubbleTail = HudStyle.Tail(Color.white);
        _cupTail = HudStyle.Tail(HudStyle.Accent);
    }

    static GUIStyle Boxed(GUIStyle s, int size, Color text, FontStyle style, bool wrap)
    {
        s.font = HudStyle.UI; s.fontSize = size; s.fontStyle = style; s.wordWrap = wrap; s.richText = true;
        s.normal.textColor = text; s.alignment = TextAnchor.MiddleCenter; s.clipping = TextClipping.Overflow;
        return s;
    }

    // ------------------------------------------------------------------ drawing
    void OnGUI()
    {
        if (Suppress) return;
        InitStyles();
        _scale = HudStyle.Scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
        float W = Screen.width / _scale, H = Screen.height / _scale;

        SceneLabels();
        switch (view)
        {
            case View.Hidden:
                GUI.Label(new Rect(14, 10, 400, 20), "H: show the panels", _small);
                return;
            case View.Presentation:
                PresentationCard();
                break;
            default:
                LeftPanel(H);
                RightPanel(W, H);
                break;
        }
        AwayBanner(W);
        if (EvalPanelShown) EvalPanel(W, H);
    }

    void LeftPanel(float H)
    {
        var b = dc.Active; var ws = WorldState.I;
        GUILayout.BeginArea(new Rect(12, 12, 316, H - 24));
        GUILayout.BeginVertical(_panel);
        GUILayout.Label("DIGITAL ROOMMATE", _title);
        GUILayout.Label("Language commands · persistent world state", _sub);
        GUILayout.Space(8);
        RobotPill();
        GUILayout.Space(4);
        GUILayout.Label($"<b>Doing:</b> {Esc(Plain.Capital(b.CurrentAction))}", _label);
        GUILayout.Label($"<b>You:</b> {(ws.PlayerHome ? "home" : Col(HudStyle.WarnHex, "out (the robot can't see you)"))}", _label);
        GUILayout.Label($"<b>Cleanup:</b> {(dc.autonomousCleanup ? "on its own while you're out, or when asked" : "only when you ask")}", _label);
        GUILayout.Label($"failed pickups {b.FailedPickups} · re-plans {b.Replans} · collisions {dc.body.Collisions} · {b.Elapsed:0}s", _small);
        if (b.Finished)
            GUILayout.Label(dc.SceneSuccess ? Col(HudStyle.GoodHex, "<b>Done ✓ the cup is clean in the sink</b>")
                                            : Col(HudStyle.BadHex, "<b>Failed ✗ the cup is not clean in the sink</b>"), _label);
        GUILayout.Label($"World-state record matches the scene: {(dc.StateMatches ? Col(HudStyle.GoodHex, "yes") : Col(HudStyle.BadHex, "<b>no</b>"))}", _small);

        GUILayout.Space(10);
        GUI.enabled = !dc.EvalRunning;
        if (Btn(ws.PlayerHome ? "Step out" : "Come home", "O")) dc.ToggleOut();
        if (Btn("Ask: \"clean up your cup\"", "C")) dc.AskCleanup();
        if (Btn("Someone else moves the cup", "P")) dc.PerturbCup(null);
        GUILayout.BeginHorizontal();
        if (Btn("Reset", "R")) dc.ResetEpisode();
        GUILayout.Space(6);
        if (Btn("New layout", "L")) dc.RandomizeLayout(Random.Range(0, 100000));
        GUILayout.EndHorizontal();
        if (Btn(dc.useBaseline ? "Switch to state-driven" : "Switch to scripted baseline", "B")) { dc.useBaseline = !dc.useBaseline; dc.ResetEpisode(); }
        if (Btn(dc.autonomousCleanup ? "Only clean up when asked" : "Clean up on its own", "M")) dc.autonomousCleanup = !dc.autonomousCleanup;
        if (Btn("Switch camera", "Tab")) dc.ObserverOverride = !dc.ObserverOverride;
        if (_console != null)
        {
            if (Btn($"Parser: {Short(_console.Parser)} → {Short(_console.NextParser)}", "F8"))
                _console.CycleParser();
            if (_console.UsingLlm && !RoommateLlmParser.HasKey)
                GUILayout.Label(Col(HudStyle.WarnHex, $"No API key: set ANTHROPIC_API_KEY or add {RoommateLlmParser.KeyFile}. The keyword parser answers meanwhile."), _small);
            var local = _console.Local;
            if (_console.UsingLocal && local.ServerUp == false)
                GUILayout.Label(Col(HudStyle.WarnHex, $"Ollama isn't running ({RoommateOllamaParser.BaseUrl}). Start it; the keyword parser answers meanwhile."), _small);
            else if (_console.UsingLocal && local.ModelReady == false)
                GUILayout.Label(Col(HudStyle.WarnHex, $"Ollama doesn't have {local.model}: run ollama pull {local.model}. The keyword parser answers meanwhile."), _small);
        }

        GUILayout.Space(8);
        GUILayout.Label("EVALUATION", _section);
        GUILayout.BeginHorizontal();
        if (Btn("Cleanup ×10", null)) eval.Run(10);
        GUILayout.Space(6);
        if (Btn("Cleanup ×30", null)) eval.Run(30);
        GUILayout.EndHorizontal();
        if (commandEval != null)
        {
            if (Btn($"Language commands ×16 · {commandEval.SetName}", null)) commandEval.Run(16);
            if (Btn(commandEval.useParaphrases ? "Commands: paraphrases → use canonical" : "Commands: canonical → use paraphrases", null))
                commandEval.useParaphrases = !commandEval.useParaphrases;
        }
        if (commandEval != null && Btn($"Parse test: {RoommateCommandTestSet.Cases.Length} sentences · {ParserLabel}", null)) commandEval.RunParseOnly();
        GUI.enabled = true;
        if (eval.Running && Btn("Stop the evaluation", null)) eval.Stop();
        if (commandEval != null && commandEval.Running && Btn("Stop the evaluation", null)) commandEval.Stop();

        if (showHelp)
        {
            GUILayout.Space(6);
            GUILayout.Label("Enter talk · WASD walk · right mouse look · H presentation view", _small);
        }
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    void RightPanel(float W, float H)
    {
        var ws = WorldState.I;
        GUILayout.BeginArea(new Rect(W - 348, 12, 336, H - 24));
        GUILayout.BeginVertical(_panel);
        GUILayout.Label("WORLD STATE", _title);
        GUILayout.Label("The robot's record of the cup, saved to world_state.json", _sub);
        GUILayout.Space(4);
        GUILayout.Label(ws.ToJson(ws.Get("cup")), _mono);
        GUILayout.Space(10);
        GUILayout.Label("WHAT HAPPENED", _title);
        foreach (var line in ws.Log.Skip(Mathf.Max(0, ws.Log.Count - 10)))
            GUILayout.Label(LogLine(line), _log);
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    /// Presentation view: one card in the corner instead of the two panels.
    void PresentationCard()
    {
        var b = dc.Active; var cup = dc.cup;
        string believed = b.BelievedCupLocation, actual = cup.ActualLocation;
        bool right = believed == actual;

        GUILayout.BeginArea(new Rect(14, 14, 340, 640));
        GUILayout.BeginVertical(_panel);
        GUILayout.Label("DIGITAL ROOMMATE", _titleSmall);
        GUILayout.Space(2);
        RobotPill();
        GUILayout.Label($"Understands you with: {ParserLabel} parser", _small);
        GUILayout.Space(8);
        GUILayout.Label("WHERE THE ROBOT THINKS YOUR CUP IS", _section);
        GUILayout.Label($"{Plain.Capital(Plain.At(believed))}{Status(b.BelievedCupState)}", _big);
        GUILayout.Space(6);
        GUILayout.Label("WHERE IT REALLY IS", _section);
        GUILayout.Label($"{Plain.Capital(Plain.At(actual))}{Status(cup.StatusString)}", _big);
        GUILayout.Space(4);
        GUILayout.Label(right ? Col(HudStyle.GoodHex, "✓ The robot is right") : Col(HudStyle.BadHex, "<b>✗ The robot's belief is out of date</b>"), _label);
        if (!WorldState.I.PlayerHome) GUILayout.Label(Col(HudStyle.WarnHex, "You are out: the robot can't see you"), _label);
        GUILayout.Space(8);
        GUILayout.Label("Enter talk · P someone moves the cup · B switch robot · Tab camera · H panels", _small);
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    static string Status(string s) => string.IsNullOrEmpty(s) ? "" : $"<color={HudStyle.MutedHex}> · {s}</color>";

    void RobotPill()
    {
        bool scripted = dc.useBaseline;
        var c = new GUIContent(scripted ? "Scripted baseline" : "State-driven roommate");
        var st = scripted ? _pillScript : _pillState;
        var size = st.CalcSize(c);
        var r = GUILayoutUtility.GetRect(size.x, size.y, GUILayout.ExpandWidth(false));
        GUI.Box(r, c, st);
    }

    void AwayBanner(float W)
    {
        var ws = WorldState.I;
        if (!ws.PlayerHome || Time.time - ws.LastReturnTime > 10f) return;
        string body = ws.LastAwaySummary.Count == 0
            ? "Nothing changed while you were out."
            : "<b>While you were out:</b>\n• " + string.Join("\n• ", ws.LastAwaySummary.Select(s => Esc(Plain.Capital(s))));
        var r = new Rect(W * 0.5f - 240, 14, 480, 0);
        r.height = _banner.CalcHeight(new GUIContent(body), r.width);
        GUI.Box(r, body, _banner);
    }

    /// Eval results, at the bottom in the command box's place, with the CSV's file name (not its full path).
    void EvalPanel(float W, float H)
    {
        bool cleanup = CleanupEvalShown;
        bool running = cleanup ? eval.Running : commandEval.Running;
        bool parseOnly = !cleanup && commandEval.ParseOnly;
        string name = cleanup ? "Cleanup evaluation" : parseOnly ? "Parse test" : "Language evaluation";
        string head = parseOnly
            ? (running ? $"{name}: {commandEval.Done}/{commandEval.Total} sentences ({ParserLabel} parser)" : $"{name}: {commandEval.ParseRows.Count} sentences")
            : running
            ? $"{name}: running {(cleanup ? eval.Done : commandEval.Done)}/{(cleanup ? eval.Total : commandEval.Total)} episodes (×{(cleanup ? eval.timeScale : commandEval.timeScale)} speed)"
            : $"{name}: {(cleanup ? eval.Results.Count : commandEval.Results.Count)} episodes";
        string body = (cleanup ? eval.Summary() : commandEval.Summary()).Trim('\n', '\r');
        string csv = cleanup ? eval.LastCsv : commandEval.LastCsv;
        string foot = running || string.IsNullOrEmpty(csv) ? "" : $"Saved as {Path.GetFileName(csv)}";

        var bodySize = body.Length > 0 ? _mono.CalcSize(new GUIContent(body)) : Vector2.zero;
        float w = Mathf.Clamp(bodySize.x + 56f, 520f, W - 40f);
        float h = 12 + 26 + 8 + bodySize.y + (foot.Length > 0 ? 26 : 0) + 12;
        var r = new Rect(W * 0.5f - w * 0.5f, H - 12 - h, w, h);
        GUI.Box(r, GUIContent.none, _panel);
        GUI.Label(new Rect(r.x + 16, r.y + 12, w - 120, 26), head, _evalHead);
        if (body.Length > 0) GUI.Label(new Rect(r.x + 16, r.y + 46, w - 32, bodySize.y), body, _mono);
        if (foot.Length > 0) GUI.Label(new Rect(r.x + 16, r.yMax - 12 - 22, w - 32, 22), foot, _small);
        if (!running && GUI.Button(new Rect(r.xMax - 86, r.y + 10, 72, 26), "Close", _btnSmall))
        {
            if (cleanup) eval.Results.Clear(); else commandEval.Clear();
        }
    }

    // ------------------------------------------------------------------ labels in the scene
    /// The robot's label (what it's doing) with its speech bubble above, and an accent pin on the cup.
    /// The robot's labels move out of the way when they would cover the cup's.
    void SceneLabels()
    {
        var cam = dc.observerCam.enabled ? dc.observerCam : dc.playerCam;
        if (cam == null) return;
        var b = dc.Active;

        Rect cupRect = default;
        GUIContent cupText = null;
        if (dc.cup.HeldBy == null && Project(cam, dc.cup.transform.position + Vector3.up * 0.14f, out var cp))
        {
            cupText = new GUIContent($"Cup · {dc.cup.StatusString}");
            var sz = _cupTag.CalcSize(cupText);
            cupRect = new Rect(cp.x - sz.x * 0.5f, cp.y - 10f - sz.y, sz.x, sz.y);
        }

        if (Project(cam, dc.body.transform.position + Vector3.up * 1.95f, out var rp))
        {
            var tagText = new GUIContent(Plain.Capital(b.CurrentAction));
            var tsz = _tag.CalcSize(tagText);
            var tagRect = new Rect(rp.x - tsz.x * 0.5f, rp.y - tsz.y, tsz.x, tsz.y);

            float age = Time.time - b.SpeechTime;
            bool speaking = !string.IsNullOrEmpty(b.Speech) && age < SpeechSeconds;
            Rect bubbleRect = default;
            GUIContent bubbleText = null;
            if (speaking)
            {
                bubbleText = new GUIContent(b.Speech);
                float w = Mathf.Min(_bubble.CalcSize(bubbleText).x + 6f, 300f);   // slack so a one-liner doesn't wrap
                float h = _bubble.CalcHeight(bubbleText, w);
                bubbleRect = new Rect(rp.x - w * 0.5f, tagRect.y - 12f - h, w, h);
            }

            if (cupText != null)
            {
                var group = speaking ? Union(tagRect, bubbleRect) : tagRect;
                var keepOut = new Rect(cupRect.x - 4, cupRect.y - 4, cupRect.width + 8, cupRect.height + 18);
                if (group.Overlaps(keepOut))
                {
                    float dy = group.center.y <= keepOut.center.y ? keepOut.yMin - group.yMax : keepOut.yMax - group.yMin;
                    tagRect.y += dy; bubbleRect.y += dy;
                }
            }

            GUI.Box(tagRect, tagText, _tag);
            if (speaking)
            {
                var prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((SpeechSeconds - age) / 0.5f));
                GUI.Box(bubbleRect, bubbleText, _bubble);
                GUI.DrawTexture(new Rect(bubbleRect.center.x - 9f, bubbleRect.yMax - 1f, 18f, 10f), _bubbleTail);
                GUI.color = prev;
            }
        }

        if (cupText != null)
        {
            GUI.Box(cupRect, cupText, _cupTag);
            GUI.DrawTexture(new Rect(cupRect.center.x - 9f, cupRect.yMax - 1f, 18f, 10f), _cupTail);
        }
    }

    bool Project(Camera cam, Vector3 world, out Vector2 gui)
    {
        var s = cam.WorldToScreenPoint(world);
        gui = new Vector2(s.x / _scale, (Screen.height - s.y) / _scale);
        return s.z > 0f;
    }

    static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
                                                         Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    // ------------------------------------------------------------------ helpers
    bool Btn(string text, string key) =>
        GUILayout.Button(key == null ? text : $"{text}   <color={HudStyle.MutedHex}>{key}</color>", _btn);

    static string LogLine(string line)
    {
        int i = line.IndexOf("  ");
        return i < 0 ? Esc(line) : $"<color=#8392a8>{line.Substring(0, i)}</color>  {Esc(line.Substring(i + 2))}";
    }

    static string Col(string hex, string s) => $"<color={hex}>{s}</color>";
    static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "‹").Replace(">", "›");
}
