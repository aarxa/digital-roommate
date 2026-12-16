using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using LookAtThat;
using UnityEngine;

/// Keyword BASELINE parser for the apartment. It follows Look at That's KeywordCommandParser on purpose:
/// a fixed verb table, clause splitting on "and / then / commas", and colour + shape + id scoring with
/// one synonym (mug for cup) and no pronouns. Those gaps ("my coffee", "put it away") are what the LLM parser should close.
///
/// What it adds for the roommate:
///   - household verbs: find / clean / put / bring (plus Look at That's look / point / reach / reset)
///   - a destination slot: "put the cup in the sink" -> {"action":"put","target":"cup","destination":"sink"}
///   - "me" as a target, so "look at me" and "bring me my cup" work
///   - multi-word ids: "coffee table" is read as the single word coffee_table
public class RoommateKeywordParser : ICommandParser
{
    public string Name => "keyword parser";

    /// Target id for "you" (the person typing).
    public const string PlayerId = "you";

    public enum Kind { Movable, Place, Person }

    /// How the parser tells movable objects from places. Defaults to the apartment's components.
    public Func<SceneTarget, Kind> KindOf = DefaultKind;

    static Kind DefaultKind(SceneTarget t)
    {
        if (t.id == PlayerId) return Kind.Person;
        return t.GetComponent<Cup>() != null ? Kind.Movable : Kind.Place;
    }

    static readonly Dictionary<string, ActionType> Verbs = new Dictionary<string, ActionType>
    {
        // Look at That's verbs, same meanings
        { "look", ActionType.Look }, { "gaze", ActionType.Look }, { "glance", ActionType.Look },
        { "stare", ActionType.Look }, { "watch", ActionType.Look },
        { "point", ActionType.Point }, { "indicate", ActionType.Point }, { "show", ActionType.Point },
        { "reach", ActionType.Reach }, { "touch", ActionType.Reach }, { "grab", ActionType.Reach },
        { "reset", ActionType.Reset }, { "stop", ActionType.Reset }, { "cancel", ActionType.Reset },
        // household tasks
        { "where", ActionType.Find }, { "find", ActionType.Find }, { "locate", ActionType.Find },
        { "clean", ActionType.Clean }, { "wash", ActionType.Clean }, { "tidy", ActionType.Clean },
        { "put", ActionType.Put }, { "place", ActionType.Put }, { "move", ActionType.Put },
        { "carry", ActionType.Put }, { "set", ActionType.Put },
        { "bring", ActionType.Bring }, { "fetch", ActionType.Bring },
    };

    static readonly HashSet<string> DestinationWords = new HashSet<string> { "on", "onto", "in", "into", "to", "at", "by" };

    static readonly Regex ClauseSplit = new Regex(@"\b(?:and then|then|and)\b|[,;]", RegexOptions.Compiled);
    static readonly Regex NonWord = new Regex(@"[^a-z0-9_\s]", RegexOptions.Compiled);

    /// Other words for an object, swapped in before matching: "mug" is the cup.
    static readonly Dictionary<string, string> Synonyms = new Dictionary<string, string> { { "mug", "cup" }, { "mugs", "cup" } };

    public void Parse(string text, IReadOnlyList<SceneTarget> targets, Action<ParseResult> onDone)
    {
        onDone?.Invoke(ParseNow(text, targets));
    }

    public ParseResult ParseNow(string text, IReadOnlyList<SceneTarget> targets)
    {
        var sw = Stopwatch.StartNew();
        var result = new ParseResult { Input = text, ParserName = Name };
        string norm = " " + NonWord.Replace((text ?? string.Empty).ToLowerInvariant(), " ") + " ";
        norm = Regex.Replace(norm, @"\s+", " ");

        // multi-word ids become one word ("coffee table" -> "coffee_table")
        if (targets != null)
            foreach (var t in targets)
                if (t.id.Contains("_")) norm = norm.Replace(" " + t.id.Replace('_', ' ') + " ", " " + t.id + " ");
        foreach (var kv in Synonyms) norm = norm.Replace(" " + kv.Key + " ", " " + kv.Value + " ");

        ActionType? lastAction = null;
        foreach (string raw in ClauseSplit.Split(norm))
        {
            string clause = raw.Trim();
            if (clause.Length == 0) continue;
            string[] words = clause.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

            // 1) verb: first match wins; a clause without one reuses the previous verb
            ActionType? action = null;
            int verbAt = -1;
            for (int i = 0; i < words.Length; i++)
                if (Verbs.TryGetValue(words[i], out ActionType a)) { action = a; verbAt = i; break; }
            if (!action.HasValue) action = lastAction;
            if (!action.HasValue)
            {
                if (Best(words, 0, words.Length, targets, _ => true, out _, out _) != null)
                    result.Errors.Add($"no action verb in \"{clause}\"");
                continue;
            }
            lastAction = action;

            if (action == ActionType.Reset)
            {
                result.Commands.Add(new ActionCommand(ActionType.Reset, null));
                lastAction = null;
                continue;
            }

            int from = verbAt + 1;
            switch (action.Value)
            {
                case ActionType.Put:
                case ActionType.Bring:
                {
                    // object before the first destination word, place after it
                    int prep = -1;
                    for (int i = from; i < words.Length; i++)
                        if (DestinationWords.Contains(words[i])) { prep = i; break; }
                    int objEnd = prep >= 0 ? prep : words.Length;

                    var obj = Best(words, from, objEnd, targets, t => KindOf(t) == Kind.Movable, out bool objTie, out string objTieName);
                    if (obj == null) { result.Errors.Add($"no object to carry in \"{clause}\""); continue; }
                    if (objTie) { result.Errors.Add($"ambiguous: \"{clause}\" matches {Pretty(obj.id)} and {objTieName}"); continue; }

                    string dest = null;
                    if (prep >= 0)
                    {
                        var place = Best(words, prep + 1, words.Length, targets, t => KindOf(t) != Kind.Movable, out bool placeTie, out string placeTieName);
                        if (place == null) { result.Errors.Add($"no known place in \"{clause}\""); continue; }
                        if (placeTie) { result.Errors.Add($"ambiguous: \"{clause}\" matches {Pretty(place.id)} and {placeTieName}"); continue; }
                        dest = place.id;
                    }
                    else if (action == ActionType.Bring) dest = PlayerId;
                    else { result.Errors.Add($"no destination in \"{clause}\" (put it where?)"); continue; }

                    result.Commands.Add(new ActionCommand(action.Value, obj.id, dest));
                    break;
                }

                default:
                {
                    Func<SceneTarget, bool> allowed =
                        action == ActionType.Clean ? (t => KindOf(t) == Kind.Movable) :
                        action == ActionType.Find ? (t => KindOf(t) != Kind.Person) :
                        (Func<SceneTarget, bool>)(_ => true);
                    var target = Best(words, from, words.Length, targets, allowed, out bool tie, out string tieName);
                    if (target == null) { result.Errors.Add($"no known object in \"{clause}\""); continue; }
                    if (tie) { result.Errors.Add($"ambiguous: \"{clause}\" matches {Pretty(target.id)} and {tieName}"); continue; }
                    result.Commands.Add(new ActionCommand(action.Value, target.id));
                    break;
                }
            }
        }

        if (result.Commands.Count == 0 && result.Errors.Count == 0)
            result.Errors.Add("no action verb or known object found");

        sw.Stop();
        result.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
        return result;
    }

    /// Look at That's scoring: +1 colour word, +1 shape word, +2 exact id; the best score must be unique.
    /// One change: when "me" ties with a real object ("show me the cup"), the object wins.
    static SceneTarget Best(string[] words, int from, int to, IReadOnlyList<SceneTarget> targets,
                            Func<SceneTarget, bool> allowed, out bool tie, out string tieName)
    {
        tie = false; tieName = null;
        if (targets == null || from >= to) return null;
        var set = new HashSet<string>();
        for (int i = Mathf.Max(0, from); i < to && i < words.Length; i++) set.Add(words[i]);

        SceneTarget best = null; int bestScore = 0;
        foreach (var t in targets)
        {
            if (!allowed(t)) continue;
            int s = 0;
            if (!string.IsNullOrEmpty(t.colorWord) && set.Contains(t.colorWord)) s += 1;
            if (!string.IsNullOrEmpty(t.shapeWord) && set.Contains(t.shapeWord)) s += 1;
            if (set.Contains(t.id)) s += 2;
            if (s == 0) continue;
            if (s > bestScore) { best = t; bestScore = s; tie = false; tieName = null; }
            else if (s == bestScore)
            {
                if (t.id == PlayerId) continue;                                  // keep the object
                if (best.id == PlayerId) { best = t; tie = false; tieName = null; continue; }
                tie = true; tieName = Pretty(t.id);
            }
        }
        return best;
    }

    public static string Pretty(string id) => string.IsNullOrEmpty(id) ? "" : id.Replace('_', ' ');
}
