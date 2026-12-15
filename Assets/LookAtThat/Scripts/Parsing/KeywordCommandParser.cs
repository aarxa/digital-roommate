// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LookAtThat
{
    /// <summary>
    /// BASELINE parser from the proposal: local, offline, keyword matching only.
    ///   action = first verb found in a small fixed table
    ///   target = object whose colour word and/or shape word appear in the clause (best unique score)
    ///   hand   = "left hand" / "right arm" / "with your left" ...
    /// Clauses are split on "and" / "then" / commas, so "look at X and point at Y" gives two commands.
    /// There are NO shape synonyms and NO spatial reasoning ("the thing on your left") by design:
    /// that is exactly the gap the cloud LLM parser is supposed to close.
    /// </summary>
    public class KeywordCommandParser : ICommandParser
    {
        public string Name => "local keyword parser";

        static readonly Dictionary<string, ActionType> Verbs = new Dictionary<string, ActionType>
        {
            { "look", ActionType.Look }, { "gaze", ActionType.Look }, { "glance", ActionType.Look },
            { "stare", ActionType.Look }, { "watch", ActionType.Look },
            { "point", ActionType.Point }, { "indicate", ActionType.Point },
            { "reach", ActionType.Reach }, { "touch", ActionType.Reach }, { "grab", ActionType.Reach },
            { "reset", ActionType.Reset }, { "relax", ActionType.Reset }, { "rest", ActionType.Reset },
            { "stop", ActionType.Reset },
        };

        static readonly Regex ClauseSplit = new Regex(@"\b(?:and then|then|and)\b|[,;]", RegexOptions.Compiled);
        static readonly Regex NonWord = new Regex(@"[^a-z0-9_\s]", RegexOptions.Compiled);
        static readonly Regex LeftHand = new Regex(@"\bleft (?:hand|arm)\b|\b(?:with|using) (?:your |the )?left\b", RegexOptions.Compiled);
        static readonly Regex RightHand = new Regex(@"\bright (?:hand|arm)\b|\b(?:with|using) (?:your |the )?right\b", RegexOptions.Compiled);

        public void Parse(string text, IReadOnlyList<SceneTarget> targets, Action<ParseResult> onDone)
        {
            onDone?.Invoke(ParseNow(text, targets));
        }

        public ParseResult ParseNow(string text, IReadOnlyList<SceneTarget> targets)
        {
            var sw = Stopwatch.StartNew();
            var result = new ParseResult { Input = text, ParserName = Name };
            string norm = NonWord.Replace((text ?? string.Empty).ToLowerInvariant(), " ");
            ActionType? lastAction = null;

            foreach (string raw in ClauseSplit.Split(norm))
            {
                string clause = raw.Trim();
                if (clause.Length == 0) continue;
                string[] words = clause.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                var wordSet = new HashSet<string>(words);

                // 1) action verb (first match wins); a clause without a verb reuses the previous one
                ActionType? action = null;
                foreach (string w in words)
                    if (Verbs.TryGetValue(w, out ActionType a)) { action = a; break; }
                bool hasOwnVerb = action.HasValue;
                if (!action.HasValue) action = lastAction;

                if (action == ActionType.Reset)
                {
                    result.Commands.Add(new ActionCommand(ActionType.Reset, null));
                    lastAction = null;
                    continue;
                }

                // 2) target: +1 colour word, +1 shape word, +2 exact id; must be a unique best score
                SceneTarget best = null;
                int bestScore = 0;
                bool tie = false;
                string tieName = null;
                if (targets != null)
                {
                    foreach (SceneTarget t in targets)
                    {
                        int s = 0;
                        if (wordSet.Contains(t.colorWord)) s += 1;
                        if (wordSet.Contains(t.shapeWord)) s += 1;
                        if (wordSet.Contains(t.id)) s += 2;
                        if (s > bestScore) { best = t; bestScore = s; tie = false; }
                        else if (s == bestScore && s > 0) { tie = true; tieName = t.DisplayName; }
                    }
                }

                if (!action.HasValue)
                {
                    if (best != null) result.Errors.Add($"no action verb in \"{clause}\"");
                    continue; // filler words ("please") are ignored silently
                }
                if (best == null)
                {
                    result.Errors.Add($"no known object in \"{clause}\"");
                    if (hasOwnVerb) lastAction = action;
                    continue;
                }
                if (tie)
                {
                    result.Errors.Add($"ambiguous: \"{clause}\" matches {best.DisplayName} and {tieName}");
                    continue;
                }

                // 3) optional explicit hand
                HandSide hand = HandSide.Auto;
                if (LeftHand.IsMatch(clause)) hand = HandSide.Left;
                else if (RightHand.IsMatch(clause)) hand = HandSide.Right;

                result.Commands.Add(new ActionCommand(action.Value, best.id, action == ActionType.Look ? HandSide.Auto : hand));
                lastAction = action;
            }

            if (result.Commands.Count == 0 && result.Errors.Count == 0)
                result.Errors.Add("no action verb or known object found");

            sw.Stop();
            result.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
            return result;
        }
    }
}
