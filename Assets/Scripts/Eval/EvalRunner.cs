using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

/// Runs the evaluation plan: N randomized layouts × {scripted baseline, state-driven},
/// half of them with the cup moved while you are away. Writes a CSV next to the project.
public class EvalRunner : MonoBehaviour
{
    public float timeScale = 6f;
    public float episodeTimeout = 90f;
    [HideInInspector] public bool quitWhenDone;

    public class Result
    {
        public int trial, seed; public string agent; public bool perturbed, success, stateMatch;
        public int failedPickups, collisions, replans; public float time;
    }

    public readonly List<Result> Results = new List<Result>();
    public bool Running { get; private set; }
    public int Done { get; private set; }
    public int Total { get; private set; }
    public string LastCsv { get; private set; }

    Coroutine _co;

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

    IEnumerator RunCo(int layouts)
    {
        var dc = DemoController.I;
        Running = true; dc.EvalRunning = true;
        Results.Clear(); Done = 0; Total = layouts * 2;
        bool prevAuto = dc.autonomousCleanup, prevBase = dc.useBaseline;
        dc.autonomousCleanup = true;
        Time.timeScale = timeScale;
        WorldState.I.QuietLog = true;

        for (int i = 0; i < layouts; i++)
        {
            int seed = 1000 + i;
            bool perturb = i % 2 == 1;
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
                // both controllers relax by the couch before you leave (fair comparison)
                yield return new WaitForSeconds(4f);

                dc.StepOut();
                bool moved = false;
                if (perturb)
                {
                    yield return new WaitForSeconds((float)rng.NextDouble() * 0.5f);
                    moved = dc.PerturbCup(rng);
                }

                while (!brain.Finished && Time.time - t0 < episodeTimeout) yield return null;

                Results.Add(new Result
                {
                    trial = i, seed = seed, agent = a == 0 ? "scripted" : "state_driven",
                    perturbed = moved, success = dc.SceneSuccess, stateMatch = dc.StateMatches,
                    failedPickups = brain.FailedPickups, collisions = dc.body.Collisions, replans = brain.Replans,
                    time = brain.Finished ? brain.Elapsed : episodeTimeout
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
        var sb = new StringBuilder("trial,seed,agent,cup_moved,success,failed_pickups,collisions,time_s,state_match,replans\n");
        foreach (var r in Results)
            sb.AppendLine($"{r.trial},{r.seed},{r.agent},{r.perturbed},{r.success},{r.failedPickups},{r.collisions},{r.time:0.00},{r.stateMatch},{r.replans}");
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "EvalResults"));
        Directory.CreateDirectory(dir);
        LastCsv = Path.Combine(dir, $"eval_{System.DateTime.Now:yyyyMMdd_HHmmss}.csv");
        File.WriteAllText(LastCsv, sb.ToString());
        Debug.Log($"[Eval] wrote {LastCsv}\n{Summary()}");
    }

    public string Summary()
    {
        if (Results.Count == 0) return "";
        var sb = new StringBuilder();
        sb.AppendLine("agent         cup   n  success  fail.pick  collis  time(s)  state=");
        foreach (var agent in new[] { "scripted", "state_driven" })
        foreach (var moved in new[] { false, true })
        {
            var g = Results.Where(r => r.agent == agent && r.perturbed == moved).ToList();
            if (g.Count == 0) continue;
            sb.AppendLine(string.Format("{0,-13} {1,-5} {2,2}  {3,6:0}%  {4,9:0.00}  {5,6:0.00}  {6,7:0.0}  {7,5:0}%",
                agent == "scripted" ? "scripted" : "state-driven", moved ? "moved" : "same", g.Count,
                100f * g.Count(r => r.success) / g.Count,
                g.Average(r => r.failedPickups), g.Average(r => r.collisions), g.Average(r => r.time),
                100f * g.Count(r => r.stateMatch) / g.Count));
        }
        return sb.ToString();
    }
}
