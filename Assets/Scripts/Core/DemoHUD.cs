using System.Linq;
using UnityEngine;

/// IMGUI overlay: controls, live world-state record, event log, and "while you were away" summary.
public class DemoHUD : MonoBehaviour
{
    public DemoController dc;
    public EvalRunner eval;
    public CommandEvalRunner commandEval;
    public bool showHelp = true;
    public bool hidden;
    public static bool Suppress;   // used by the capture tool for clean screenshots

    void Update() { if (In.Down(KeyCode.H)) hidden = !hidden; }

    GUIStyle _panel, _title, _label, _mono, _small, _btn, _banner, _tag;
    Font _monoFont;
    float _scale = 1f;

    static Texture2D Tex(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

    void InitStyles()
    {
        if (_panel != null) return;
        _monoFont = Font.CreateDynamicFontFromOSFont(new[] { "Menlo", "Consolas", "Courier New" }, 14);
        var cyan = new Color(0.22f, 0.74f, 0.97f);
        _panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(12, 12, 10, 10), alignment = TextAnchor.UpperLeft };
        _panel.normal.background = Tex(new Color(0.03f, 0.06f, 0.1f, 0.86f));
        _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold }; _title.normal.textColor = cyan;
        _label = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true }; _label.normal.textColor = new Color(0.9f, 0.93f, 0.97f);
        _small = new GUIStyle(_label) { fontSize = 11 }; _small.normal.textColor = new Color(0.62f, 0.68f, 0.76f);
        _mono = new GUIStyle(_label) { font = _monoFont, fontSize = 13, wordWrap = false }; _mono.normal.textColor = new Color(0.98f, 0.72f, 0.42f);
        _btn = new GUIStyle(GUI.skin.button) { fontSize = 12, fixedHeight = 26 };
        _banner = new GUIStyle(_panel) { fontSize = 15, wordWrap = true }; _banner.normal.textColor = Color.white;
        _banner.normal.background = Tex(new Color(0.05f, 0.25f, 0.35f, 0.92f));
        _tag = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        _tag.normal.textColor = Color.white; _tag.normal.background = Tex(new Color(0f, 0f, 0f, 0.6f));
    }

    void OnGUI()
    {
        if (Suppress) return;
        InitStyles();
        _scale = Mathf.Clamp(Mathf.Min(Screen.height / 900f, Screen.width / 1500f), 0.6f, 2f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
        float W = Screen.width / _scale, H = Screen.height / _scale;

        WorldTags();
        if (hidden)
        {
            GUI.Label(new Rect(12, 8, 300, 22), "press H to show the panels", _small);
            return;
        }
        LeftPanel(H);
        RightPanel(W, H);
        AwayBanner(W);
        if (eval.Running || eval.Results.Count > 0) EvalPanel(W, H);
        else if (commandEval != null && (commandEval.Running || commandEval.Results.Count > 0)) CommandEvalPanel(W, H);
    }

    void LeftPanel(float H)
    {
        var b = dc.Active; var ws = WorldState.I;
        GUILayout.BeginArea(new Rect(12, 12, 310, H - 24));
        GUILayout.BeginVertical(_panel);
        GUILayout.Label("DIGITAL ROOMMATE", _title);
        GUILayout.Label("Language commands · persistent world state", _small);
        GUILayout.Space(6);
        GUILayout.Label($"<b>Controller:</b> {b.AgentName}", Rich(_label));
        GUILayout.Label($"<b>Doing:</b> {b.CurrentAction}", Rich(_label));
        GUILayout.Label($"<b>You:</b> {(ws.PlayerHome ? "home" : "<color=#f6b26b>away (out of view)</color>")}", Rich(_label));
        GUILayout.Label($"<b>Cleanup:</b> {(dc.autonomousCleanup ? "on its own while you're away (or when asked)" : "only when you ask")}", Rich(_label));
        GUILayout.Label($"pickups failed {b.FailedPickups} · re-plans {b.Replans} · collisions {dc.body.Collisions} · t {b.Elapsed:0.0}s", _small);
        if (b.Finished)
            GUILayout.Label(dc.SceneSuccess ? "<color=#7ee787><b>Loop complete ✓ cup is clean in the sink</b></color>"
                                            : "<color=#ff7b72><b>Loop FAILED ✗ cup is not clean in the sink</b></color>", Rich(_label));
        GUILayout.Label($"state record matches scene: {(dc.StateMatches ? "<color=#7ee787>yes</color>" : "<color=#ff7b72>NO</color>")}", Rich(_small));

        GUILayout.Space(8);
        GUI.enabled = !dc.EvalRunning;
        if (GUILayout.Button(ws.PlayerHome ? "Step out   [O]" : "Come home   [O]", _btn)) dc.ToggleOut();
        if (GUILayout.Button("Ask: \"clean up your cup\"   [C]", _btn)) dc.AskCleanup();
        if (GUILayout.Button("Move the cup (someone else)   [P]", _btn)) dc.PerturbCup(null);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Reset   [R]", _btn)) dc.ResetEpisode();
        if (GUILayout.Button("Random layout   [L]", _btn)) dc.RandomizeLayout(Random.Range(0, 100000));
        GUILayout.EndHorizontal();
        if (GUILayout.Button(dc.useBaseline ? "Switch to state-driven   [B]" : "Switch to scripted baseline   [B]", _btn)) { dc.useBaseline = !dc.useBaseline; dc.ResetEpisode(); }
        if (GUILayout.Button(dc.autonomousCleanup ? "Mode: ask-only   [M]" : "Mode: autonomous   [M]", _btn)) dc.autonomousCleanup = !dc.autonomousCleanup;
        if (GUILayout.Button("Toggle camera   [Tab]", _btn)) dc.ObserverOverride = !dc.ObserverOverride;
        GUILayout.Space(6);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Run eval ×10", _btn)) eval.Run(10);
        if (GUILayout.Button("Run eval ×30", _btn)) eval.Run(30);
        GUILayout.EndHorizontal();
        if (commandEval != null && GUILayout.Button("Run language eval ×16", _btn)) commandEval.Run(16);
        GUI.enabled = true;
        if (eval.Running && GUILayout.Button("Stop eval", _btn)) eval.Stop();
        if (commandEval != null && commandEval.Running && GUILayout.Button("Stop language eval", _btn)) commandEval.Stop();

        if (showHelp) GUILayout.Label("Enter type a request · WASD walk · right-mouse look · Tab overhead · H hide panels", _small);
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    void RightPanel(float W, float H)
    {
        var ws = WorldState.I;
        GUILayout.BeginArea(new Rect(W - 342, 12, 330, H - 24));
        GUILayout.BeginVertical(_panel);
        GUILayout.Label("WORLD STATE", _title);
        GUILayout.Label("updated after every action · saved to world_state.json", _small);
        GUILayout.Label(ws.ToJson(ws.Get("cup")), _mono);
        GUILayout.Space(8);
        GUILayout.Label("EVENT LOG", _title);
        foreach (var line in ws.Log.Skip(Mathf.Max(0, ws.Log.Count - 9)))
            GUILayout.Label(line, _small);
        GUILayout.EndVertical();
        GUILayout.EndArea();
    }

    void AwayBanner(float W)
    {
        var ws = WorldState.I;
        if (!ws.PlayerHome || Time.time - ws.LastReturnTime > 10f) return;
        string body = ws.LastAwaySummary.Count == 0
            ? "Nothing changed while you were away."
            : "While you were away:\n• " + string.Join("\n• ", ws.LastAwaySummary);
        var r = new Rect(W * 0.5f - 230, 14, 460, 0);
        r.height = _banner.CalcHeight(new GUIContent(body), r.width) + 6;
        GUI.Box(r, body, _banner);
    }

    void EvalPanel(float W, float H)
    {
        string txt = eval.Running
            ? $"Running evaluation… {eval.Done}/{eval.Total} episodes (×{eval.timeScale} speed)\n\n{eval.Summary()}"
            : $"Evaluation results ({eval.Results.Count} episodes)\n\n{eval.Summary()}\nCSV: {eval.LastCsv}";
        var r = new Rect(W * 0.5f - 320, H - 330, 640, 196); // above the command box
        GUI.Box(r, "", _panel);
        GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 16), txt, _mono);
        if (!eval.Running && GUI.Button(new Rect(r.xMax - 70, r.y + 6, 60, 22), "close")) eval.Results.Clear();
    }

    void CommandEvalPanel(float W, float H)
    {
        var ce = commandEval;
        string txt = ce.Running
            ? $"Running language evaluation… {ce.Done}/{ce.Total} episodes (×{ce.timeScale} speed)\n\n{ce.Summary()}"
            : $"Language evaluation ({ce.Results.Count} episodes)\n\n{ce.Summary()}\nCSV: {ce.LastCsv}";
        var r = new Rect(W * 0.5f - 340, H - 330, 680, 196);
        GUI.Box(r, "", _panel);
        GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 16), txt, _mono);
        if (!ce.Running && GUI.Button(new Rect(r.xMax - 70, r.y + 6, 60, 22), "close")) ce.Results.Clear();
    }

    void WorldTags()
    {
        var cam = dc.observerCam.enabled ? dc.observerCam : dc.playerCam;
        Tag(cam, dc.body.transform.position + Vector3.up * 2.15f, dc.Active.CurrentAction);
        if (dc.cup.HeldBy == null) Tag(cam, dc.cup.transform.position + Vector3.up * 0.75f, $"cup · {dc.cup.StatusString}");
    }

    void Tag(Camera cam, Vector3 world, string text)
    {
        var s = cam.WorldToScreenPoint(world);
        if (s.z <= 0) return;
        var c = new GUIContent(" " + text + " ");
        var size = _tag.CalcSize(c);
        float x = s.x / _scale, y = (Screen.height - s.y) / _scale;
        GUI.Label(new Rect(x - size.x / 2, y - size.y / 2, size.x, size.y), c, _tag);
    }

    static GUIStyle Rich(GUIStyle s) { s.richText = true; return s; }
}
