// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Automated evaluation of the full pipeline (parse -> resolve -> IK) on the 30-command test set.
    /// For each command: reset pose, submit the text, wait until the body settles, then record
    /// parse correctness, parse latency, settle time, gaze angular error, pointing error, reach error.
    /// Uses whichever parser the console is set to (F8): keyword -> baseline_eval.csv + baseline_summary.md,
    /// cloud LLM -> llm_eval.csv + llm_summary.md. Same 30 commands, so the two compare directly.
    ///
    /// Start with F5 in the app, or from the command line:
    ///   LookAtThat.exe -runEval "C:\out"         (keyword parser; runs, writes results, quits)
    ///   LookAtThat.exe -runEval "C:\out" -llm    (cloud LLM parser; needs ANTHROPIC_API_KEY)
    ///   LookAtThat.exe -showcase "C:\out"   (captures presentation screenshots, quits)
    /// </summary>
    public class EvaluationRunner : MonoBehaviour
    {
        public DigitalHumanController human;
        public CommandConsole console;
        public OrbitCamera orbit;
        public GazeController gaze;

        public bool Running { get; private set; }
        public string Progress { get; private set; } = string.Empty;

        string outDir;
        bool quitWhenDone;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-runEval") { outDir = ArgAfter(args, i); quitWhenDone = true; StartCoroutine(RunEval()); }
                else if (args[i] == "-showcase") { outDir = ArgAfter(args, i); quitWhenDone = true; StartCoroutine(RunShowcase()); }
            }
        }

        static string ArgAfter(string[] a, int i) => i + 1 < a.Length && !a[i + 1].StartsWith("-") ? a[i + 1] : DefaultDir();
        public static string DefaultDir() => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "EvalResults"));

        public void StartEvaluation()
        {
            if (Running) return;
            outDir = DefaultDir();
            quitWhenDone = false;
            StartCoroutine(RunEval());
        }

        // ------------------------------------------------------------------ evaluation
        class Row
        {
            public TestCase tc;
            public bool ok;
            public string parsed, error;
            public double ms;
            public float settle = float.NaN, gaze = float.NaN, point = float.NaN, reach = float.NaN;
            public bool outOfReach, fallback;
        }

        bool llm;
        string Prefix => llm ? "llm" : "baseline";

        IEnumerator RunEval()
        {
            Running = true;
            Directory.CreateDirectory(outDir);
            var parser = new KeywordCommandParser();
            var rows = new List<Row>();
            llm = console.UsingLlm;
            yield return new WaitForSeconds(1f); // let the rig build and settle

            TestCase[] cases = CommandTestSet.Cases;
            for (int i = 0; i < cases.Length; i++)
            {
                TestCase tc = cases[i];
                Progress = $"evaluation {i + 1}/{cases.Length}:  \"{tc.Text}\"";

                foreach (SceneTarget t in SceneTarget.All) t.ResetToHome();
                human.Execute(parser.ParseNow("reset", SceneTarget.All));
                yield return new WaitForSeconds(1.1f);

                console.Submit(tc.Text);
                while (console.Waiting) yield return null;   // the LLM answers after a network round trip
                ParseResult res = console.LastResult;
                var row = new Row
                {
                    tc = tc,
                    parsed = res.Commands.Count > 0 ? res.ToJson() : "",
                    error = res.Errors.Count > 0 ? string.Join(" | ", res.Errors) : "",
                    ok = Matches(res, tc.Expected),
                    // keyword: mean of 300 local runs; LLM: the measured network round trip
                    ms = llm ? res.ParseMilliseconds : MeasureParseMs(parser, tc.Text, 300),
                    fallback = res.UsedFallback,
                };

                float t0 = Time.time;
                while (human.Moving && Time.time - t0 < 4f) yield return null;
                yield return new WaitForSeconds(0.2f);

                if (res.Commands.Count > 0)
                {
                    row.settle = human.SettleTime;
                    if (gaze.Focus != null) row.gaze = gaze.GazeErrorDegrees;
                    foreach (ArmController a in new[] { human.leftArm, human.rightArm })
                    {
                        if (a.Mode == ArmMode.Point) row.point = a.PointErrorDegrees;
                        if (a.Mode == ArmMode.Reach) { row.reach = a.ReachErrorCm; row.outOfReach = a.OutOfReach; }
                    }
                }
                rows.Add(row);
            }

            human.Execute(parser.ParseNow("reset", SceneTarget.All));
            WriteCsv(rows);
            WriteSummary(rows);
            Progress = $"evaluation done -> {outDir}";
            Debug.Log("[Eval] " + Progress);
            yield return new WaitForSeconds(1.5f);
            Running = false;
            if (quitWhenDone) Quit();
        }

        static bool Matches(ParseResult r, ActionCommand[] expected)
        {
            if (!r.Success || r.Commands.Count != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
                if (r.Commands[i].Action != expected[i].Action || r.Commands[i].Target != expected[i].Target) return false;
            return true;
        }

        static double MeasureParseMs(KeywordCommandParser p, string text, int reps)
        {
            p.ParseNow(text, SceneTarget.All); // warm-up (JIT, regex cache)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < reps; i++) p.ParseNow(text, SceneTarget.All);
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds / reps;
        }

        static string F(float v, string fmt = "0.00") => float.IsNaN(v) ? "" : v.ToString(fmt, Inv);
        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        static string Expected(TestCase tc) => string.Join(" + ", tc.Expected.Select(e => e.Action.ToString().ToLowerInvariant() + ":" + e.Target));

        void WriteCsv(List<Row> rows)
        {
            var sb = new StringBuilder("id,category,text,expected,parsed,parse_correct,parse_ms,settle_s,gaze_err_deg,point_err_deg,reach_err_cm,out_of_reach,used_fallback,parser_error\n");
            foreach (Row r in rows)
                sb.Append(r.tc.Id).Append(',').Append(Q(r.tc.Category)).Append(',').Append(Q(r.tc.Text)).Append(',')
                  .Append(Q(Expected(r.tc))).Append(',').Append(Q(r.parsed)).Append(',').Append(r.ok ? 1 : 0).Append(',')
                  .Append(r.ms.ToString("0.0000", Inv)).Append(',').Append(F(r.settle)).Append(',').Append(F(r.gaze)).Append(',')
                  .Append(F(r.point)).Append(',').Append(F(r.reach)).Append(',').Append(r.outOfReach ? 1 : 0).Append(',').Append(r.fallback ? 1 : 0).Append(',')
                  .Append(Q(r.error)).Append('\n');
            File.WriteAllText(Path.Combine(outDir, Prefix + "_eval.csv"), sb.ToString());
        }

        void WriteSummary(List<Row> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine(llm ? "# Evaluation — " + console.Parser.Name : "# Baseline evaluation — local keyword parser");
            sb.AppendLine();
            sb.AppendLine($"Run: {System.DateTime.Now:yyyy-MM-dd HH:mm} · Unity {Application.unityVersion} · {rows.Count} commands");
            sb.AppendLine();
            sb.AppendLine("## Parse success (exact action + target)");
            sb.AppendLine();
            sb.AppendLine("| Category | Correct |");
            sb.AppendLine("|---|---|");
            foreach (string cat in new[] { CommandTestSet.Canonical, CommandTestSet.Paraphrase, CommandTestSet.Ambiguous })
            {
                var c = rows.Where(r => r.tc.Category == cat).ToList();
                sb.AppendLine($"| {cat} | {c.Count(r => r.ok)} / {c.Count} |");
            }
            sb.AppendLine($"| **all** | **{rows.Count(r => r.ok)} / {rows.Count}** ({100f * rows.Count(r => r.ok) / rows.Count:0}%) |");
            sb.AppendLine();

            var good = rows.Where(r => r.ok).ToList();
            sb.AppendLine("## Kinematic accuracy (correctly parsed commands, after settling)");
            sb.AppendLine();
            sb.AppendLine("| Metric | n | mean | max |");
            sb.AppendLine("|---|---|---|---|");
            Stat(sb, "Gaze angular error (deg), look commands", good.Where(r => r.tc.Expected.Any(e => e.Action == ActionType.Look)).Select(r => r.gaze));
            Stat(sb, "Gaze angular error (deg), all commands", good.Select(r => r.gaze));
            Stat(sb, "Pointing error (deg)", good.Select(r => r.point));
            Stat(sb, "Reach: fingertip-to-surface (cm)", good.Select(r => r.reach));
            Stat(sb, "Settle time (s)", good.Select(r => r.settle));
            sb.AppendLine();
            var ms = rows.Select(r => r.ms).ToList();
            if (llm)
            {
                var sorted = ms.OrderBy(v => v).ToList();
                sb.AppendLine($"Parse latency (network round trip to Claude): mean {ms.Average():0} ms, median {sorted[sorted.Count / 2]:0} ms, max {ms.Max():0} ms");
                sb.AppendLine();
                sb.AppendLine($"Keyword fallbacks (LLM unavailable or unusable): {rows.Count(r => r.fallback)} / {rows.Count}");
            }
            else
                sb.AppendLine($"Parse latency (keyword parser, mean of 300 runs per command): mean {ms.Average():0.0000} ms, max {ms.Max():0.0000} ms");
            sb.AppendLine();
            sb.AppendLine("## Failures");
            sb.AppendLine();
            foreach (Row r in rows.Where(r => !r.ok))
                sb.AppendLine($"- {r.tc.Id} \"{r.tc.Text}\" — expected {Expected(r.tc)}; got {(string.IsNullOrEmpty(r.parsed) ? "nothing" : r.parsed)}{(string.IsNullOrEmpty(r.error) ? "" : " (" + r.error + ")")}");
            File.WriteAllText(Path.Combine(outDir, Prefix + "_summary.md"), sb.ToString());
        }

        static void Stat(StringBuilder sb, string name, IEnumerable<float> values)
        {
            var v = values.Where(x => !float.IsNaN(x)).ToList();
            if (v.Count == 0) { sb.AppendLine($"| {name} | 0 | - | - |"); return; }
            sb.AppendLine($"| {name} | {v.Count} | {v.Average():0.00} | {v.Max():0.00} |");
        }

        // ------------------------------------------------------------------ screenshots
        struct Shot
        {
            public string name, command;
            public Vector3 pivot;
            public float yaw, pitch, dist;
        }

        IEnumerator RunShowcase()
        {
            Running = true;
            Directory.CreateDirectory(outDir);
            gaze.blinkEnabled = false;
            console.showSidePanels = false;
            var parser = new KeywordCommandParser();
            yield return new WaitForSeconds(1.2f);

            Shot[] shots =
            {
                new Shot { name = "hero", command = "point at the purple cone and reach for the blue cube", pivot = new Vector3(0.0f, 0.95f, 0.75f), yaw = 200f, pitch = 19f, dist = 4.7f },
                new Shot { name = "gaze", command = "look at the green pyramid", pivot = new Vector3(-0.12f, 1.42f, 0.1f), yaw = 152f, pitch = 4f, dist = 1.75f },
                new Shot { name = "point", command = "point at the purple cone", pivot = new Vector3(0.55f, 1.4f, 0.55f), yaw = 160f, pitch = 8f, dist = 3.1f },
                new Shot { name = "reach", command = "reach for the yellow cylinder", pivot = new Vector3(0.05f, 1.15f, 0.25f), yaw = 222f, pitch = 16f, dist = 2.0f },
                new Shot { name = "compound", command = "look at the green pyramid and point at the orange torus", pivot = new Vector3(-0.35f, 0.85f, 0.8f), yaw = 192f, pitch = 20f, dist = 4.6f },
                new Shot { name = "baseline_fail", command = "glance at the thing on your left", pivot = new Vector3(0.0f, 0.95f, 0.75f), yaw = 200f, pitch = 19f, dist = 4.7f },
            };

            foreach (Shot s in shots)
            {
                Progress = "";
                human.Execute(parser.ParseNow("reset", SceneTarget.All));
                yield return new WaitForSeconds(0.9f);
                orbit.SetView(s.pivot, s.yaw, s.pitch, s.dist, true);
                console.Submit(s.command);
                yield return new WaitForSeconds(3.0f);
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, s.name + ".png"));
                yield return null;
                yield return new WaitForSeconds(0.4f);
            }

            orbit.ResetView(true);
            human.Execute(parser.ParseNow("reset", SceneTarget.All));
            gaze.blinkEnabled = true;
            console.showSidePanels = true;
            Running = false;
            yield return new WaitForSeconds(0.5f);
            if (quitWhenDone) Quit();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
