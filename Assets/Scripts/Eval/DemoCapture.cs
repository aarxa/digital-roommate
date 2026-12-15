using System.Collections;
using System.IO;
using UnityEngine;

/// Records progress media: run the app with  -capture <folder>
/// Pass A takes stills (clean renders + HUD shots + eval table); pass B records a captioned demo video as JPG frames.
/// With -language it records the final language demo instead (typed requests, cup moved, both controllers) into
/// <folder>/frames_language, plus final_*.jpg stills. Encode the frames at 30 fps (see README).
[DefaultExecutionOrder(-100)]
public class DemoCapture : MonoBehaviour
{
    string _dir;
    Camera _cam;
    bool? _wantObserver;
    string _caption;
    bool _recording;
    bool _skipFrame;      // one frame left out of the video while a clean still is taken
    bool _language;
    string _frameDir;
    int _frame;

    DemoController DC => DemoController.I;

    void Start()
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-capture");
        if (i < 0) { enabled = false; return; }
        _dir = i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Capture");
        _language = System.Array.IndexOf(args, "-language") >= 0;
        _frameDir = Path.Combine(_dir, _language ? "frames_language" : "frames");
        Directory.CreateDirectory(_frameDir);
        bool video = System.Array.IndexOf(args, "-novideo") < 0;
        bool stills = System.Array.IndexOf(args, "-nostills") < 0;

        _cam = new GameObject("Capture Camera").AddComponent<Camera>();
        _cam.depth = 50; _cam.fieldOfView = 45f; _cam.nearClipPlane = 0.05f;
        _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = new Color(0.043f, 0.059f, 0.09f);
        _cam.cullingMask = ~((1 << 1) | (1 << 2));
        _cam.enabled = false;
        StartCoroutine(Run(stills, video));
    }

    void Update()
    {
        if (_wantObserver.HasValue) DC.ObserverOverride = _wantObserver.Value ^ !WorldState.I.PlayerHome;
    }

    // ------------------------------------------------------------------ script
    IEnumerator Run(bool stills, bool video)
    {
        yield return new WaitForSeconds(1.5f);
        if (_language) yield return LanguageVideo();
        else
        {
            if (stills) yield return Stills();
            if (video) yield return Video();
        }
        Debug.Log("[Capture] done → " + _dir);
        Application.Quit();
    }

    IEnumerator Stills()
    {
        var hud = FindFirstObjectByType<DemoHUD>();
        DC.useBaseline = false; DC.DefaultLayout();
        _wantObserver = true;
        yield return new WaitForSeconds(0.6f);

        DemoHUD.Suppress = true;
        yield return Shot("01_apartment_overview");
        yield return CamShot("02_apartment_perspective", new Vector3(5.4f, 2.15f, -3.7f), new Vector3(-1.5f, 0.55f, 1.8f), 64f, true);
        yield return CamShot("03_living_room", new Vector3(-0.4f, 1.6f, 0.3f), new Vector3(-4.0f, 0.55f, -3.0f), 60f, true);
        yield return CamShot("03b_kitchen", new Vector3(1.2f, 1.6f, 0.6f), new Vector3(4.0f, 0.9f, 3.6f), 58f, true);
        DemoHUD.Suppress = false;
        yield return Shot("04_overview_with_hud");

        // first-person view while it drinks
        var b = DC.Active;
        yield return Until(() => b.CurrentAction.StartsWith("drinking"), 30f);
        yield return new WaitForSeconds(0.9f);
        DemoHUD.Suppress = true;
        _wantObserver = false;
        yield return null;
        yield return Shot("05_first_person_view");

        // front close-up once it relaxes by the couch
        yield return Until(() => b.CurrentAction.StartsWith("relaxing") && DC.body.Arrived, 30f);
        DC.body.Stop();
        var rt = DC.body.transform;
        var toCenter = Vector3.ProjectOnPlane(new Vector3(0.5f, 0f, 1.2f) - rt.position, Vector3.up).normalized;
        toCenter = Quaternion.Euler(0, 25f, 0) * toCenter;
        rt.rotation = Quaternion.LookRotation(toCenter);
        yield return new WaitForSeconds(0.6f);
        yield return CamShot("06_robot_closeup", rt.position + toCenter * 2.0f + Vector3.up * 1.35f, rt.position + Vector3.up * 1.05f, 40f, true);
        DemoHUD.Suppress = false;
        _wantObserver = true;

        // you step out, someone moves the cup → re-plan
        yield return Until(() => b.DrinkDone, 30f);
        DC.StepOut();
        yield return new WaitForSeconds(0.5f);
        DC.PerturbCup(new System.Random(4));
        yield return Until(() => b.Replans > 0 || b.Finished, 10f);
        yield return new WaitForSeconds(1.2f);
        yield return Shot("07_replan_cup_moved");
        yield return Until(() => DC.body.Held != null || b.Finished, 20f);
        yield return new WaitForSeconds(0.4f);
        DemoHUD.Suppress = true;
        rt = DC.body.transform;
        var cp = rt.position + rt.forward * 1.9f + rt.right * 0.8f + Vector3.up * 1.5f;
        cp.x = Mathf.Clamp(cp.x, -5.6f, 5.6f); cp.z = Mathf.Clamp(cp.z, -3.7f, 3.7f);
        yield return CamShot("08_robot_carrying_cup", cp, rt.position + Vector3.up * 1.0f, 44f, true);
        DemoHUD.Suppress = false;
        yield return Until(() => b.Finished, 40f);
        yield return new WaitForSeconds(0.6f);
        DC.ComeHome();
        _wantObserver = false;
        yield return new WaitForSeconds(1.2f);
        yield return Shot("09_while_you_were_away");

        // scripted baseline in the same situation
        _wantObserver = true;
        DC.useBaseline = true; DC.ResetEpisode();
        b = DC.Active;
        yield return Until(() => b.DrinkDone, 30f);
        yield return new WaitForSeconds(2f);
        DC.StepOut();
        yield return new WaitForSeconds(0.5f);
        DC.PerturbCup(new System.Random(4));
        yield return Until(() => b.FailedPickups > 0 || b.Finished, 30f);
        yield return new WaitForSeconds(0.25f);
        yield return Shot("10_baseline_failed_pickup");
        yield return Until(() => b.Finished, 40f);
        yield return new WaitForSeconds(0.6f);
        yield return Shot("11_baseline_wrong_belief");

        // automated evaluation
        DC.useBaseline = false; DC.ComeHome();
        var ev = FindFirstObjectByType<EvalRunner>();
        ev.Run(10);
        yield return Until(() => !ev.Running, 600f);
        _wantObserver = true;
        yield return new WaitForSeconds(0.8f);
        yield return Shot("12_eval_results");
        ev.Results.Clear();
    }

    IEnumerator Video()
    {
        DemoHUD.Suppress = false;
        DC.useBaseline = false; DC.DefaultLayout();
        _wantObserver = true;
        yield return new WaitForSeconds(0.5f);
        Time.captureFramerate = 30; Time.timeScale = 1.5f;
        _recording = true; _frame = 0;
        StartCoroutine(Recorder());

        _caption = "Digital Roommate · a robot roommate that keeps a persistent world state";
        DC.ResetEpisode();
        var b = DC.Active;
        yield return new WaitForSeconds(2.5f);
        _caption = "1 · It drinks, leaves the cup, and cleans up when you ask";
        yield return Until(() => b.DrinkDone, 40f);
        yield return new WaitForSeconds(1.5f);
        DC.AskCleanup();
        yield return Until(() => b.Finished, 40f);
        yield return new WaitForSeconds(1.2f);

        _caption = "2 · You step out, someone moves the cup, and it re-plans from the world state";
        DC.ResetEpisode(); b = DC.Active;
        yield return Until(() => b.DrinkDone, 40f);
        yield return new WaitForSeconds(1.2f);
        DC.StepOut();
        yield return new WaitForSeconds(0.6f);
        DC.PerturbCup(new System.Random(4));
        yield return Until(() => b.Finished, 40f);
        yield return new WaitForSeconds(0.8f);
        _caption = "You come home: it tells you what happened while you were away";
        DC.ComeHome(); _wantObserver = false;
        yield return new WaitForSeconds(4f);
        _wantObserver = true;

        _caption = "3 · Scripted baseline, same situation: grabs at an empty spot, then believes it cleaned up";
        DC.useBaseline = true; DC.ResetEpisode(); b = DC.Active;
        yield return Until(() => b.DrinkDone, 40f);
        yield return new WaitForSeconds(1.2f);
        DC.StepOut();
        yield return new WaitForSeconds(0.6f);
        DC.PerturbCup(new System.Random(4));
        yield return Until(() => b.Finished, 40f);
        yield return new WaitForSeconds(2.5f);
        _caption = "30 layouts, cup moved: state-driven 100% success · scripted baseline 0%";
        yield return new WaitForSeconds(3.5f);

        _recording = false;
        yield return null; yield return null;
        Time.captureFramerate = 0; Time.timeScale = 1f;
        DC.useBaseline = false;
    }

    // ------------------------------------------------------------------ final language demo (-language)
    /// Storyboard from issue #5: the state-driven roommate answers and carries correctly after the cup is moved;
    /// the scripted baseline, in the same situation, points at the old spot, reaches for nothing and gives up.
    IEnumerator LanguageVideo()
    {
        var hud = FindFirstObjectByType<DemoHUD>();
        var con = FindFirstObjectByType<RoommateConsole>();
        hud.view = DemoHUD.View.Presentation;
        DemoHUD.Suppress = false;
        DC.useBaseline = false; DC.DefaultLayout();
        _wantObserver = true;
        yield return new WaitForSeconds(0.5f);

        Time.captureFramerate = 30; Time.timeScale = 1f;
        _recording = true; _frame = 0;
        StartCoroutine(Recorder());

        // 1 · state-driven: drink, leave the cup on the table
        _caption = "Digital Roommate: typed requests + a persistent world state";
        DC.ResetEpisode();
        var b = DC.Active;
        yield return new WaitForSeconds(3.0f);
        _caption = "State-driven roommate: it drinks and leaves the cup on the table";
        Time.timeScale = 2f;                                     // fast-forward the walk and the drink
        yield return Until(() => b.DrinkDone, 60f);
        Time.timeScale = 1f;
        yield return new WaitForSeconds(1.0f);

        // 2 · where's my cup? → the table
        _caption = "You ask where your cup is";
        yield return Ask(con, b, "where's my cup?", 3.0f);

        // 3 · someone moves the cup; ask again → the desk
        _caption = "Someone else moves the cup to the desk";
        MoveCupTo("desk");
        yield return new WaitForSeconds(2.6f);
        _caption = "Ask again: it reads the world state, so it knows";
        yield return Ask(con, b, "where's my cup?", 1.2f);
        yield return Still("final_state_driven_where_after_move");
        yield return new WaitForSeconds(2.2f);

        // 4 · bring me my cup → it carries the cup over
        _caption = "“Bring me my cup”: it walks to the desk and brings it";
        yield return Ask(con, b, "bring me my cup", 0f, () => DC.body.Held != null, "final_state_driven_carrying", 0.35f);
        yield return new WaitForSeconds(3.0f);

        // 5 · scripted baseline, same situation
        _caption = "Same situation, scripted baseline: it only remembers its own actions";
        DC.useBaseline = true; DC.ResetEpisode(); b = DC.Active;
        yield return new WaitForSeconds(1.5f);
        Time.timeScale = 2f;
        yield return Until(() => b.DrinkDone, 60f);
        Time.timeScale = 1f;
        yield return new WaitForSeconds(1.0f);
        _caption = "Someone else moves the cup to the desk";
        MoveCupTo("desk");
        yield return new WaitForSeconds(2.6f);
        _caption = "It still believes the cup is on the table";
        yield return Ask(con, b, "where's my cup?", 1.2f);
        yield return Still("final_scripted_where_after_move");
        yield return new WaitForSeconds(2.6f);
        _caption = "“Bring me my cup”: it reaches for the empty table, finds nothing, and gives up";
        yield return Ask(con, b, "bring me my cup", 3.5f, () => b.FailedPickups > 0, "final_scripted_failed_pickup", 0f);

        // end card
        _caption = "Cup moved: state-driven 40/40 typed requests, scripted baseline 0/40 (80 layouts)";
        yield return new WaitForSeconds(5.5f);

        _recording = false;
        yield return null; yield return null;
        Time.captureFramerate = 0; Time.timeScale = 1f;
        DC.useBaseline = false;
    }

    /// Types a request into the box, sends it, and waits until the robot has finished it.
    /// Optionally takes a clean still the first time `stillWhen` is true while it runs.
    IEnumerator Ask(RoommateConsole con, RoommateBrain b, string text, float hold,
                    System.Func<bool> stillWhen = null, string still = null, float stillDelay = 0.35f)
    {
        for (int k = 1; k <= text.Length; k++)
        {
            con.DemoTyping = text.Substring(0, k);
            yield return new WaitForSeconds(0.06f);
        }
        yield return new WaitForSeconds(0.45f);
        con.DemoTyping = null;
        int before = b.CommandsDone;
        con.Submit(text);
        bool shot = still == null;
        float t0 = Time.time;
        while (b.CommandsDone == before && Time.time - t0 < 40f)
        {
            if (!shot && stillWhen != null && stillWhen())
            {
                shot = true;
                if (stillDelay > 0f) yield return new WaitForSeconds(stillDelay);
                yield return Still(still);
            }
            yield return null;
        }
        yield return new WaitForSeconds(hold);
    }

    /// Someone else moves the cup to a given surface, through the same PerturbCup the evals use:
    /// tries seeds until PerturbCup's own random choice is that surface.
    void MoveCupTo(string place)
    {
        string[] options = { "desk", "coffee_table", "counter", "table" };
        string current = DC.cup.ActualLocation;
        for (int seed = 0; seed < 200; seed++)
        {
            var probe = new System.Random(seed);
            string pick;
            do pick = options[probe.Next(options.Length)]; while (pick == current);
            if (pick != place) continue;
            DC.PerturbCup(new System.Random(seed));
            return;
        }
        DC.PerturbCup(new System.Random(4));
    }

    /// A clean still (no caption) while recording; that one frame is left out of the video.
    IEnumerator Still(string name)
    {
        _skipFrame = true;
        yield return null;
        yield return Shot(name);
        _skipFrame = false;
    }

    // ------------------------------------------------------------------ capture helpers
    IEnumerator Until(System.Func<bool> cond, float timeout)
    {
        float t0 = Time.time;
        while (!cond() && Time.time - t0 < timeout) yield return null;
    }

    IEnumerator CamShot(string name, Vector3 pos, Vector3 lookAt, float fov, bool interior = false)
    {
        _cam.transform.position = pos; _cam.transform.LookAt(lookAt); _cam.fieldOfView = fov;
        _cam.cullingMask = interior ? ~(1 << 2) : ~((1 << 1) | (1 << 2));
        _cam.enabled = true;
        yield return null;
        yield return Shot(name);
        _cam.enabled = false;
    }

    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(_dir, name + ".jpg"), tex.EncodeToJPG(92));
        Destroy(tex);
        Debug.Log("[Capture] " + name);
    }

    IEnumerator Recorder()
    {
        while (_recording)
        {
            yield return new WaitForEndOfFrame();
            var full = ScreenCapture.CaptureScreenshotAsTexture();
            if (!_skipFrame) File.WriteAllBytes(Path.Combine(_frameDir, $"f{_frame++:00000}.jpg"), full.EncodeToJPG(90));
            Destroy(full);
        }
    }

    GUIStyle _cap;
    void OnGUI()
    {
        if (string.IsNullOrEmpty(_caption) || !_recording || _skipFrame) return;
        GUI.depth = -100;
        if (_cap == null)
        {
            _cap = new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(Screen.height / 38f), alignment = TextAnchor.MiddleCenter, wordWrap = true, fontStyle = FontStyle.Bold };
            var bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0.02f, 0.05f, 0.09f, 0.88f)); bg.Apply();
            _cap.normal.background = bg; _cap.normal.textColor = Color.white;
        }
        if (_language)
        {
            float lw = Screen.width * 0.52f, lh = Screen.height * 0.072f;
            GUI.Box(new Rect((Screen.width - lw) / 2, Screen.height * 0.022f, lw, lh), _caption, _cap);
            return;
        }
        float w = Screen.width * 0.8f, h = Screen.height * 0.07f;
        GUI.Box(new Rect((Screen.width - w) / 2, Screen.height - h - Screen.height * 0.03f, w, h), _caption, _cap);
    }
}
