using System.Collections;
using System.Collections.Generic;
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
/// Headless: DigitalRoommate -batchmode -autoeval-commands 16
public class CommandEvalRunner : MonoBehaviour
{
    public RoommateConsole console;
    public float timeScale = 6f;
    public float episodeTimeout = 150f;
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

    public class Result
    {
        public int trial, seed; public string agent, command, payload; public bool parsed, moved, success, beliefMatched;
        public float aimErr = -1, reachErr = -1, time; public int failedPickups, replans; public string detail;
    }

    public class ParseRow { public string id, category, text, parser, payload; public bool correct; public double ms; }

    public readonly List<Result> Results = new List<Result>();
    public readonly List<ParseRow> ParseRows = new List<ParseRow>();
    public bool Running { get; private set; }
    public int Done { get; private set; }
    public int Total { get; private set; }
    public string LastCsv { get; private set; }

    Coroutine _co;

    void Awake() { if (!console) console = GetComponent<RoommateConsole>(); }

    public void Run(int layouts) { if (!Running) _co = StartCoroutine(RunCo(layouts)); }

    public void Stop()
    {
        if (_co != null) StopCoroutine(_co);
        Finish();
    }

    void Finish()
    {
        Running = false;
        var dc = DemoController.I;
        dc.EvalRunning = false;
        Time.timeScale = 1f;
        WorldState.I.QuietLog = false;
        dc.ComeHome();
        dc.DefaultLayout();
    }

    // ------------------------------------------------------------------ 1. parse accuracy
    public void RunParseSet()
    {
        ParseRows.Clear();
        foreach (var tc in RoommateCommandTestSet.Cases)
        {
            ParseResult r = null;
            console.Parser.Parse(tc.Text, SceneTarget.All, x => r = x);
            ParseRows.Add(new ParseRow
            {
                id = tc.Id, category = tc.Category, text = tc.Text, parser = console.Parser.Name,
                payload = r == null ? "" : (r.Commands.Count > 0 ? r.ToJson() : "") + (r.Errors.Count > 0 ? " ERR " + r.Errors[0] : ""),
                correct = RoommateCommandTestSet.Matches(tc, r), ms = r != null ? r.ParseMilliseconds : 0,
            });
        }
    }

    // ------------------------------------------------------------------ 2. commands on the robot
    IEnumerator RunCo(int layouts)
    {
        var dc = DemoController.I;
        Running = true; dc.EvalRunning = true;
        Results.Clear(); Done = 0; Total = layouts * 2;
        bool prevAuto = dc.autonomousCleanup, prevBase = dc.useBaseline;
        dc.autonomousCleanup = false;   // only typed commands trigger work
        WorldState.I.QuietLog = true;

        console.RegisterTargets();
        RunParseSet();
        Time.timeScale = timeScale;

        for (int i = 0; i < layouts; i++)
        {
            int seed = 2000 + i;
            bool perturb = i % 2 == 1;
            string text = Commands[(i / 2) % Commands.Length];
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
                var parsed = console.Submit(text);
                bool ok = parsed != null && parsed.Success;
                while (ok && brain.CommandsDone == before && Time.time - t0 < episodeTimeout) yield return null;

                var o = brain.CommandsDone > before ? brain.LastOutcome : null;
                bool success = o != null && o.Success;
                if (o != null && o.Deferred)
                {
                    while (!brain.Finished && Time.time - t0 < episodeTimeout) yield return null;
                    success = dc.SceneSuccess;
                }

                Results.Add(new Result
                {
                    trial = i, seed = seed, agent = a == 0 ? "scripted" : "state_driven", command = text,
                    payload = parsed != null ? parsed.ToJson() : "", parsed = ok, moved = moved, success = success,
                    beliefMatched = o == null || o.BeliefMatched,
                    aimErr = o != null ? o.AimErrorDeg : -1, reachErr = o != null ? o.ReachErrorM : -1,
                    failedPickups = o != null ? o.FailedPickups : 0, replans = o != null ? o.Replans : 0,
                    time = Time.time - tc, detail = o != null ? o.Detail : (ok ? "timed out" : "parse failed"),
                });
                Done++;
            }
        }

        WriteCsv();
        dc.autonomousCleanup = prevAuto; dc.useBaseline = prevBase;
        Finish();
        if (quitWhenDone) Application.Quit();
    }

    void WriteCsv()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "EvalResults"));
        Directory.CreateDirectory(dir);
        string stamp = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");

        var sb = new StringBuilder("trial,seed,agent,command,payload,parsed,cup_moved,success,aim_err_deg,reach_err_m,belief_matched,failed_pickups,replans,time_s,detail\n");
        foreach (var r in Results)
            sb.AppendLine($"{r.trial},{r.seed},{r.agent},{Q(r.command)},{Q(r.payload)},{r.parsed},{r.moved},{r.success}," +
                          $"{(r.aimErr >= 0 ? r.aimErr.ToString("0.0") : "")},{(r.reachErr >= 0 ? r.reachErr.ToString("0.000") : "")}," +
                          $"{r.beliefMatched},{r.failedPickups},{r.replans},{r.time:0.00},{Q(r.detail)}");
        LastCsv = Path.Combine(dir, $"commands_eval_{stamp}.csv");
        File.WriteAllText(LastCsv, sb.ToString());

        var ps = new StringBuilder("id,category,text,parser,correct,parse_ms,payload\n");
        foreach (var p in ParseRows)
            ps.AppendLine($"{p.id},{p.category},{Q(p.text)},{Q(p.parser)},{p.correct},{p.ms:0.000},{Q(p.payload)}");
        File.WriteAllText(Path.Combine(dir, $"parse_eval_{stamp}.csv"), ps.ToString());

        Debug.Log($"[CommandEval] wrote {LastCsv}\n{Summary()}");
    }

    static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";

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
            sb.AppendLine();
        }
        if (Results.Count == 0) return sb.ToString();
        sb.AppendLine("agent         cup    n  success  belief=  aim°   fail.pick  re-plans");
        foreach (var agent in new[] { "scripted", "state_driven" })
        foreach (var moved in new[] { false, true })
        {
            var g = Results.Where(r => r.agent == agent && r.moved == moved).ToList();
            if (g.Count == 0) continue;
            var aims = g.Where(r => r.aimErr >= 0).Select(r => r.aimErr).ToList();
            sb.AppendLine(string.Format("{0,-13} {1,-5} {2,2}  {3,6:0}%  {4,6:0}%  {5,5}  {6,9:0.00}  {7,8:0.00}",
                agent == "scripted" ? "scripted" : "state-driven", moved ? "moved" : "same", g.Count,
                100f * g.Count(r => r.success) / g.Count, 100f * g.Count(r => r.beliefMatched) / g.Count,
                aims.Count > 0 ? aims.Average().ToString("0.0") : "–",
                g.Average(r => r.failedPickups), g.Average(r => r.replans)));
        }
        return sb.ToString();
    }
}
