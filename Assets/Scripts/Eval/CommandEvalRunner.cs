using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using LookAtThat;
using UnityEngine;

/// Evaluation for the merged project: does a persistent world state help a language-driven roommate
/// follow typed commands after the world changes?
///   1. Parse accuracy of the current parser on RoommateCommandTestSet (no robot needed).
///   2. N randomized layouts × {scripted baseline, state-driven}: the roommate drinks and leaves the cup,
///      on every other layout someone else moves it, then you type a command. Same layouts, same
///      commands, same moves for both controllers. Writes two CSVs to EvalResults/.
/// Each command is parsed once, before the robot runs, and both controllers get that same payload: with the
/// LLM parser a different reply can't be what separates them, and the network round trip doesn't use up
/// episode time. During an eval the LLM parser never falls back to keywords, so its scores are its own.
/// Two command sets (issue #4): the canonical commands, or the same requests paraphrased. A row only succeeds if
/// the parser read the command as intended AND the robot then did it.
/// Headless: DigitalRoommate -batchmode -autoeval-commands 16 [-parser llm|local] [-ollama-model NAME] [-commands paraphrase]
///           DigitalRoommate -batchmode -autoeval-parse [-parser llm|local]     (parse test set only, no robot)
public class CommandEvalRunner : MonoBehaviour
{
    public RoommateConsole console;
    public float timeScale = 6f;
    public float episodeTimeout = 150f;
    /// Longest wait for one parse, in real seconds, before it counts as "no reply".
    public float parseTimeout = 90f;
    [HideInInspector] public bool quitWhenDone;

    public static readonly string[] Commands =
    {
        "where's my cup?",
        "point at my cup",
        "look at the cup",
        "reach for the cup",
        "put my cup in the sink",
        "put the cup on the desk",
        "bring me my cup",
        "clean up your cup",
    };

    /// The same 8 requests, said the way people say them (issue #4). Paraphrases[i] means the same as Commands[i],
    /// so results line up command by command. Some use words the keyword parser knows ("glance", "set … down"),
    /// some don't ("mug", "drop", "hand me", "your mess"). None of these sentences is in the LLM's prompt.
    public static readonly string[] Paraphrases =
    {
        "where did my mug go?",
        "point out my cup",
        "glance over at the cup",
        "can you touch your mug?",
        "drop the cup in the sink",
        "set the cup down on the desk",
        "hand me my cup",
        "tidy up your mess",
    };

    /// What command i (canonical or paraphrased) should parse to.
    static readonly ActionCommand[] Intended =
    {
        new ActionCommand(ActionType.Find, "cup"),
        new ActionCommand(ActionType.Point, "cup"),
        new ActionCommand(ActionType.Look, "cup"),
        new ActionCommand(ActionType.Reach, "cup"),
        new ActionCommand(ActionType.Put, "cup", "sink"),
        new ActionCommand(ActionType.Put, "cup", "desk"),
        new ActionCommand(ActionType.Bring, "cup", RoommateKeywordParser.PlayerId),
        new ActionCommand(ActionType.Clean, "cup"),
    };

    /// Which set the language eval types: the canonical Commands, or the Paraphrases (HUD button / -commands paraphrase).
    public bool useParaphrases;
    public string SetName => useParaphrases ? "paraphrase" : "canonical";
    string[] ActiveSet => useParaphrases ? Paraphrases : Commands;

    /// Did the parser read command i as intended? Exactly one command, no errors, same action, target and destination.
    static bool AsIntended(int i, ParseResult r) =>
        RoommateCommandTestSet.Matches(new TestCase { Expected = new[] { Intended[i] } }, r);

    public class Result
    {
        public int trial, seed; public string agent, command, payload, parser, set; public bool parsed, intent, moved, success, beliefMatched;
        /// The robot ran a command (it didn't when the parse failed). Belief is only measured when it did.
        public bool acted;
        public float aimErr = -1, gazeErr = -1, pointErr = -1, reachErr = -1, time; public double parseMs;
        public int failedPickups, replans; public string detail;
    }

    public class ParseRow { public string id, category, text, parser, payload; public bool correct; public double ms; }

    public readonly List<Result> Results = new List<Result>();
    public readonly List<ParseRow> ParseRows = new List<ParseRow>();
    public bool Running { get; private set; }
    /// The current (or last) run was the parse test set alone, without the robot.
    public bool ParseOnly { get; private set; }
    public int Done { get; private set; }
    public int Total { get; private set; }
    public string LastCsv { get; private set; }

    Coroutine _co;
    bool _llmHeld, _savedFallback, _savedLocalFallback, _settingsHeld, _prevAuto, _prevBase;

    void Awake() { if (!console) console = GetComponent<RoommateConsole>(); }

    public void Run(int layouts) { if (!Running) _co = StartCoroutine(RunCo(layouts)); }

    /// The parse test set on the active parser, without the robot (HUD button / -autoeval-parse).
    public void RunParseOnly() { if (!Running) _co = StartCoroutine(ParseOnlyCo()); }

    public void Stop()
    {
        if (_co != null) StopCoroutine(_co);
        Finish();
    }

    public void Clear() { Results.Clear(); ParseRows.Clear(); }

    void Begin(bool parseOnly, int total)
    {
        Running = true; ParseOnly = parseOnly; Done = 0; Total = total;
        Clear();
        DemoController.I.EvalRunning = true;
        console.CancelPending();
        console.RegisterTargets();
        if (console.Llm != null && console.Local != null)
        {
            // both LLM parsers: no keyword fallback during an eval
            _savedFallback = console.Llm.fallbackToKeyword; _savedLocalFallback = console.Local.fallbackToKeyword; _llmHeld = true;
            console.Llm.fallbackToKeyword = false; console.Local.fallbackToKeyword = false;
        }
    }

    void Finish()
    {
        Running = false;
        if (_llmHeld) { console.Llm.fallbackToKeyword = _savedFallback; console.Local.fallbackToKeyword = _savedLocalFallback; _llmHeld = false; }
        var dc = DemoController.I;
        dc.EvalRunning = false;
        if (ParseOnly) return;   // the robot wasn't touched
        if (_settingsHeld) { dc.autonomousCleanup = _prevAuto; dc.useBaseline = _prevBase; _settingsHeld = false; }
        Time.timeScale = 1f;
        WorldState.I.QuietLog = false;
        dc.ComeHome();
        dc.DefaultLayout();
    }

    // ------------------------------------------------------------------ 1. parse accuracy
    IEnumerator ParseOnlyCo()
    {
        Begin(true, RoommateCommandTestSet.Cases.Length);
        yield return ParseSetCo();
        WriteParseCsv(Stamp());
        Debug.Log($"[CommandEval] wrote {LastCsv}\n{Summary()}");
        Finish();
        if (quitWhenDone) Application.Quit();
    }

    IEnumerator ParseSetCo()
    {
        var parser = console.Parser;
        // A local model is loaded into memory by its first request: one untimed warm-up parse, so loading neither
        // fails a test sentence nor counts as parse time.
        // (Each request stands alone, and "hi there" is in neither test set.)
        if (console.UsingLocal) yield return ParseOne(parser, "hi there", _ => { });
        foreach (var tc in RoommateCommandTestSet.Cases)
        {
            ParseResult r = null;
            yield return ParseOne(parser, tc.Text, x => r = x);
            ParseRows.Add(new ParseRow
            {
                id = tc.Id, category = tc.Category, text = tc.Text, parser = parser.Name,
                payload = (r.Commands.Count > 0 ? r.ToJson() : "") + (r.Errors.Count > 0 ? " ERR " + r.Errors[0] : ""),
                correct = RoommateCommandTestSet.Matches(tc, r), ms = r.ParseMilliseconds,
            });
            if (ParseOnly) Done++;
        }
    }

    /// One parse, waiting for its callback: the keyword parser answers at once, the LLM after a round trip.
    IEnumerator ParseOne(ICommandParser parser, string text, System.Action<ParseResult> done)
    {
        ParseResult r = null;
        parser.Parse(text, SceneTarget.All, x => r = x);
        float t0 = Time.realtimeSinceStartup;
        while (r == null && Time.realtimeSinceStartup - t0 < parseTimeout) yield return null;
        if (r == null)
        {
            r = new ParseResult { Input = text, ParserName = parser.Name, ParseMilliseconds = parseTimeout * 1000.0 };
            r.Errors.Add("no reply from the parser");
        }
        done(r);
    }

    // ------------------------------------------------------------------ 2. commands on the robot
    IEnumerator RunCo(int layouts)
    {
        var dc = DemoController.I;
        Begin(false, layouts * 2);
        _prevAuto = dc.autonomousCleanup; _prevBase = dc.useBaseline; _settingsHeld = true;
        dc.autonomousCleanup = false;   // only typed commands trigger work
        WorldState.I.QuietLog = true;

        yield return ParseSetCo();

        // every command is parsed once, up front; both controllers get the same payload
        var set = ActiveSet; string setName = SetName;
        var payloads = new Dictionary<string, ParseResult>();
        for (int i = 0; i < layouts; i++)
        {
            string text = set[(i / 2) % set.Length];
            if (!payloads.ContainsKey(text)) yield return ParseOne(console.Parser, text, r => payloads[text] = r);
        }
        string parserName = console.Parser.Name;
        Time.timeScale = timeScale;

        for (int i = 0; i < layouts; i++)
        {
            int seed = 2000 + i;
            bool perturb = i % 2 == 1;
            int k = (i / 2) % set.Length;
            string text = set[k];
            var parsed = payloads[text];
            bool intent = AsIntended(k, parsed);
            for (int a = 0; a < 2; a++)
            {
                dc.useBaseline = a == 0;
                dc.ComeHome();
                dc.RandomizeLayout(seed);
                var rng = new System.Random(seed * 7 + 1);
                yield return null; yield return null;

                var brain = dc.Active;
                float t0 = Time.time;
                while (!brain.DrinkDone && Time.time - t0 < episodeTimeout) yield return null;
                yield return new WaitForSeconds(3f); // heading for the couch, like the cleanup eval

                bool moved = perturb && dc.PerturbCup(rng);
                yield return new WaitForSeconds(0.5f);

                int before = brain.CommandsDone;
                float tc = Time.time;
                WorldState.I.AddLog($"you: “{text}”");
                console.Apply(text, parsed);
                bool ok = parsed.Success;
                while (ok && brain.CommandsDone == before && Time.time - t0 < episodeTimeout) yield return null;

                var o = brain.CommandsDone > before ? brain.LastOutcome : null;
                bool success = o != null && o.Success;
                if (o != null && o.Deferred)
                {
                    while (!brain.Finished && Time.time - t0 < episodeTimeout) yield return null;
                    success = dc.SceneSuccess;
                }
                // a misread command that the robot carries out is still not what you asked for
                success &= intent;

                Results.Add(new Result
                {
                    trial = i, seed = seed, agent = a == 0 ? "scripted" : "state_driven", command = text, set = setName,
                    payload = parsed.ToJson(), parsed = ok, intent = intent, moved = moved, success = success,
                    beliefMatched = o == null || o.BeliefMatched, acted = o != null,
                    aimErr = o != null ? o.AimErrorDeg : -1, reachErr = o != null ? o.ReachErrorM : -1,
                    gazeErr = o != null ? o.GazeErrorDeg : -1, pointErr = o != null ? o.PointErrorDeg : -1,
                    failedPickups = o != null ? o.FailedPickups : 0, replans = o != null ? o.Replans : 0,
                    time = Time.time - tc,
                    detail = o != null ? o.Detail : ok ? "timed out" : "parse failed" + (parsed.Errors.Count > 0 ? ": " + parsed.Errors[0] : ""),
                    parser = parserName, parseMs = parsed.ParseMilliseconds,
                });
                Done++;
            }
        }

        WriteCsv();
        Finish();
        if (quitWhenDone) Application.Quit();
    }

    void WriteCsv()
    {
        string stamp = Stamp();
        var inv = CultureInfo.InvariantCulture;
        // aim_err_deg is the INTENDED aim error (where it meant to aim vs. the object); actual_gaze / actual_point are
        // where the head and the arm really point once settled (issue #10). success = intent_correct AND the robot did it.
        var sb = new StringBuilder("trial,seed,agent,command,payload,parsed,cup_moved,success,aim_err_deg,reach_err_m,belief_matched,failed_pickups,replans,time_s,detail,parser,parse_ms,actual_gaze_err_deg,actual_point_err_deg,command_set,intent_correct\n");
        foreach (var r in Results)
            sb.AppendLine($"{r.trial},{r.seed},{r.agent},{Q(r.command)},{Q(r.payload)},{r.parsed},{r.moved},{r.success}," +
                          $"{(r.aimErr >= 0 ? r.aimErr.ToString("0.0", inv) : "")},{(r.reachErr >= 0 ? r.reachErr.ToString("0.000", inv) : "")}," +
                          $"{(r.acted ? r.beliefMatched.ToString() : "")},{r.failedPickups},{r.replans},{r.time.ToString("0.00", inv)},{Q(r.detail)}," +
                          $"{Q(r.parser)},{r.parseMs.ToString("0.0", inv)}," +
                          $"{(r.gazeErr >= 0 ? r.gazeErr.ToString("0.0", inv) : "")},{(r.pointErr >= 0 ? r.pointErr.ToString("0.0", inv) : "")}," +
                          $"{r.set},{r.intent}");
        LastCsv = Path.Combine(Dir(), $"commands_eval_{Tag()}_{(Results.Count > 0 ? Results[0].set : SetName)}_{stamp}.csv");
        File.WriteAllText(LastCsv, sb.ToString());
        WriteParseCsv(stamp);
        var missed = Results.Where(r => !r.intent).Select(r => $"“{r.command}” → {(r.parsed ? r.payload : r.detail)}").Distinct().ToList();
        Debug.Log($"[CommandEval] wrote {LastCsv}\n{Summary()}" + (missed.Count > 0 ? "not understood as intended:\n  " + string.Join("\n  ", missed) + "\n" : ""));
    }

    void WriteParseCsv(string stamp)
    {
        var ps = new StringBuilder("id,category,text,parser,correct,parse_ms,payload\n");
        foreach (var p in ParseRows)
            ps.AppendLine($"{p.id},{p.category},{Q(p.text)},{Q(p.parser)},{p.correct},{p.ms.ToString("0.000", CultureInfo.InvariantCulture)},{Q(p.payload)}");
        string path = Path.Combine(Dir(), $"parse_eval_{Tag()}_{stamp}.csv");
        File.WriteAllText(path, ps.ToString());
        if (ParseOnly) LastCsv = path;
    }

    string Tag() => console.ParserTag;
    static string Stamp() => System.DateTime.Now.ToString("yyyyMMdd_HHmmss");

    static string Dir()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "EvalResults"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    static string Ms(double v) => v >= 100 ? $"{v:0} ms" : v >= 1 ? $"{v:0.0} ms" : $"{v:0.000} ms";

    public string Summary()
    {
        var sb = new StringBuilder();
        if (ParseRows.Count > 0)
        {
            sb.Append($"parse ({ParseRows[0].parser}): ");
            foreach (var cat in new[] { RoommateCommandTestSet.Canonical, RoommateCommandTestSet.Paraphrase, RoommateCommandTestSet.Ambiguous })
            {
                var g = ParseRows.Where(p => p.category == cat).ToList();
                if (g.Count > 0) sb.Append($"{cat} {g.Count(p => p.correct)}/{g.Count}  ");
            }
            sb.Append($"mean {Ms(ParseRows.Average(p => p.ms))}");
            sb.AppendLine();
        }
        if (Results.Count == 0) return sb.ToString();
        // which commands were typed, and how many of them the parser read as intended
        var distinct = Results.GroupBy(r => r.command).Select(g => g.First()).ToList();
        sb.AppendLine($"commands ({Results[0].set}): {distinct.Count(r => r.intent)}/{distinct.Count} understood as intended");
        // success = understood as intended and done; aim° = where it meant to aim; gaze° / point° = where the head / arm
        // really point (means over the rows that have them)
        sb.AppendLine("agent         cup    n  success  belief=  aim°  gaze°  point°  fail.pick  re-plans");
        foreach (var agent in new[] { "scripted", "state_driven" })
        foreach (var moved in new[] { false, true })
        {
            var g = Results.Where(r => r.agent == agent && r.moved == moved).ToList();
            if (g.Count == 0) continue;
            // belief= counts only the rows where the robot ran a command (a failed parse tests no belief)
            var acted = g.Where(r => r.acted).ToList();
            string belief = acted.Count > 0 ? (100f * acted.Count(r => r.beliefMatched) / acted.Count).ToString("0") + "%" : "–";
            sb.AppendLine(string.Format("{0,-13} {1,-5} {2,2}  {3,6:0}%  {4,7}  {5,5} {6,6} {7,7}  {8,9:0.00}  {9,8:0.00}",
                agent == "scripted" ? "scripted" : "state-driven", moved ? "moved" : "same", g.Count,
                100f * g.Count(r => r.success) / g.Count, belief,
                Mean(g, r => r.aimErr), Mean(g, r => r.gazeErr), Mean(g, r => r.pointErr),
                g.Average(r => r.failedPickups), g.Average(r => r.replans)));
        }
        return sb.ToString();
    }

    static string Mean(List<Result> g, System.Func<Result, float> f)
    {
        var v = g.Select(f).Where(x => x >= 0).ToList();
        return v.Count > 0 ? v.Average().ToString("0.0") : "–";
    }
}
