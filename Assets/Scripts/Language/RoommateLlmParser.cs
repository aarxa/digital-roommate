// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using LookAtThat;
using UnityEngine;
using UnityEngine.Networking;

/// Cloud LLM parser for the roommate (issue #3). Look at That's LlmCommandParser, aimed at the apartment:
/// it sends the typed request plus the list of things in the apartment to Claude through the Anthropic
/// Messages API, and gets back the same payload the keyword parser makes:
///   "hand me my mug" -> {"action":"bring","target":"cup","destination":"you"}
///
/// Fair comparison with the keyword baseline: the prompt gives Claude the keyword parser's own lexicon
/// (its verb table and the words for each thing) plus a short description of the apartment. It never
/// lists the test sentences, so anything it gets right beyond the baseline comes from reading the language.
///
/// Validation: structured outputs (output_config.format = json_schema) make the reply follow our schema,
/// with enums of the real ids. The reply is checked again here with the keyword parser's rules (only the
/// cup can be carried or cleaned, put needs a place, ...). An unknown action or id becomes an error,
/// never a guess.
///
/// Raw HTTP via UnityWebRequest in a coroutine on the host MonoBehaviour, so onDone runs on the main
/// thread (the official C# SDK is a NuGet package that doesn't drop into Unity's player). Connection
/// errors, 408 / 409 / 429 and 5xx are retried twice, like the official SDKs do.
///
/// API key: the ANTHROPIC_API_KEY environment variable, else the first line of anthropic_api_key.txt in
/// the project folder (next to the .exe in a Windows build). That file is gitignored. The key is never
/// logged. ANTHROPIC_BASE_URL overrides the host, which is how it is tested against a local mock server.
public class RoommateLlmParser : ICommandParser
{
    public string model = "claude-opus-5-5";
    public string effort = "low";      // a short classification task: low effort keeps the round trip short
    public int timeoutSeconds = 20;
    public int maxRetries = 2;
    /// Live demo: if Claude can't answer, the keyword parser answers instead and the HUD says why.
    /// The evals turn this off so every LLM score is the LLM's own.
    public bool fallbackToKeyword = true;

    public const string ApiVersion = "2026-10-21";
    public const string KeyFile = "anthropic_api_key.txt";

    readonly MonoBehaviour host;
    readonly RoommateKeywordParser keyword = new RoommateKeywordParser();

    /// host runs the request coroutine (the command console).
    public RoommateLlmParser(MonoBehaviour host) { this.host = host; }

    public string Name => "LLM parser (" + model + ")";
    public bool Busy { get; private set; }

    // ------------------------------------------------------------------ key and endpoint
    public static string KeyFilePath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", KeyFile));

    static string _fileKey;
    static float _fileCheckedAt = -100f;

    /// The environment variable wins; otherwise the key file (re-checked every few seconds until found).
    public static string ApiKey
    {
        get
        {
            string env = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
            if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
            if (_fileKey == null && Time.realtimeSinceStartup - _fileCheckedAt > 3f)
            {
                _fileCheckedAt = Time.realtimeSinceStartup;
                try
                {
                    if (File.Exists(KeyFilePath))
                        foreach (string line in File.ReadAllLines(KeyFilePath))
                        {
                            string l = line.Trim();
                            if (l.Length > 0 && !l.StartsWith("#")) { _fileKey = l; break; }
                        }
                }
                catch (Exception) { /* unreadable file: treat as no key */ }
            }
            return _fileKey;
        }
    }

    public static bool HasKey => !string.IsNullOrEmpty(ApiKey);

    /// Messages endpoint; ANTHROPIC_BASE_URL overrides the host (the same variable the official SDKs read).
    public static string Endpoint
    {
        get
        {
            string b = Environment.GetEnvironmentVariable("ANTHROPIC_BASE_URL");
            return (string.IsNullOrEmpty(b) ? "https://api.anthropic.com" : b.TrimEnd('/')) + "/v1/messages";
        }
    }

    // ------------------------------------------------------------------ parse
    public void Parse(string text, IReadOnlyList<SceneTarget> targets, Action<ParseResult> onDone)
    {
        var sw = Stopwatch.StartNew();
        if (!HasKey) { onDone?.Invoke(Failed(text, targets, sw, "no API key (set ANTHROPIC_API_KEY or add " + KeyFile + ")")); return; }
        if (host == null || !host.isActiveAndEnabled) { onDone?.Invoke(Failed(text, targets, sw, "parser has no active host")); return; }
        host.StartCoroutine(Send(text, targets, sw, onDone));
    }

    IEnumerator Send(string text, IReadOnlyList<SceneTarget> targets, Stopwatch sw, Action<ParseResult> onDone)
    {
        Busy = true;
        byte[] payload = Encoding.UTF8.GetBytes(BuildRequestJson(text, targets));
        ParseResult result = null;
        string why = null;

        for (int attempt = 0; attempt <= maxRetries; attempt++)
        {
            using (var req = new UnityWebRequest(Endpoint, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(payload);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = timeoutSeconds;
                req.SetRequestHeader("content-type", "application/json");
                req.SetRequestHeader("x-api-key", ApiKey);
                req.SetRequestHeader("anthropic-version", ApiVersion);
                req.SetRequestHeader("anthropic-beta", "server-side-fallback-2026-07-01");
                yield return req.SendWebRequest();

                string reply = req.downloadHandler != null ? req.downloadHandler.text : "";
                if (req.result == UnityWebRequest.Result.Success)
                {
                    result = ReadResponse(text, reply, targets, out why);
                    break;
                }

                long code = req.responseCode;
                why = code > 0 ? $"HTTP {code}: {ApiErrorMessage(reply)}" : (req.error ?? "network error");
                bool timedOut = code == 0 && req.error != null && req.error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
                bool retry = !timedOut && (code == 0 || code == 408 || code == 409 || code == 429 || code >= 500);
                if (!retry || attempt == maxRetries) break;
                yield return new WaitForSecondsRealtime(RetryDelay(req.GetResponseHeader("retry-after"), attempt));
            }
        }

        Busy = false;
        if (result == null) result = Failed(text, targets, sw, why ?? "no reply");
        else result.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
        onDone?.Invoke(result);
    }

    static float RetryDelay(string retryAfter, int attempt)
    {
        if (!string.IsNullOrEmpty(retryAfter) &&
            float.TryParse(retryAfter, NumberStyles.Float, CultureInfo.InvariantCulture, out float s) && s >= 0f)
            return Mathf.Min(s, 10f);
        return 0.5f * (1 << attempt);   // 0.5 s, then 1 s
    }

    ParseResult Failed(string text, IReadOnlyList<SceneTarget> targets, Stopwatch sw, string why)
    {
        ParseResult r;
        if (fallbackToKeyword)
        {
            r = keyword.ParseNow(text, targets);
            r.ParserName = "keyword fallback (LLM: " + why + ")";
            r.UsedFallback = true;
        }
        else
        {
            r = new ParseResult { Input = text, ParserName = Name };
            r.Errors.Add("LLM unavailable: " + why);
        }
        r.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
        UnityEngine.Debug.LogWarning("[LLM] " + why + (fallbackToKeyword ? " (used the keyword parser)" : ""));
        return r;
    }

    // ------------------------------------------------------------------ request
    /// The keyword parser's verb table, so Claude starts from the same words the baseline knows.
    const string Actions =
        "- find: tell the person where the target is and point at it (where, find, locate)\n" +
        "- look: turn its head toward the target (look, gaze, glance, stare, watch)\n" +
        "- point: point its arm at the target (point, indicate, show)\n" +
        "- reach: go to the target and touch it (reach, touch, grab)\n" +
        "- put: carry a movable object to a destination place (put, place, move, carry, set)\n" +
        "- bring: carry a movable object to the person (destination \"you\") or to the place they name (bring, fetch)\n" +
        "- clean: wash a movable object at the sink (clean, wash, tidy)\n" +
        "- reset: stop and cancel everything; target \"none\" (reset, stop, cancel)\n";

    string BuildRequestJson(string text, IReadOnlyList<SceneTarget> targets)
    {
        string system = Prompt(targets, keyword, out var ids, out var places);
        var sb = new StringBuilder();
        sb.Append("{\"model\":").Append(Str(model))
          .Append(",\"max_tokens\":16000")
          .Append(",\"fallbacks\":\"default\"")
          .Append(",\"system\":").Append(Str(system))
          .Append(",\"messages\":[{\"role\":\"user\",\"content\":").Append(Str(text)).Append("}]")
          .Append(",\"output_config\":{\"effort\":").Append(Str(effort))
          .Append(",\"format\":{\"type\":\"json_schema\",\"schema\":").Append(Schema(ids, places)).Append("}}}");
        return sb.ToString();
    }

    /// The system prompt both LLM parsers send (Claude here, a local model in RoommateOllamaParser), so they
    /// are compared on exactly the same instructions. ids / places feed Schema's enums.
    internal static string Prompt(IReadOnlyList<SceneTarget> targets, RoommateKeywordParser keyword,
                                  out List<string> ids, out List<string> places)
    {
        ids = new List<string>();
        places = new List<string>();
        var things = new StringBuilder();
        foreach (SceneTarget t in targets)
        {
            if (t == null || string.IsNullOrEmpty(t.id)) continue;
            var kind = keyword.KindOf(t);
            ids.Add(t.id);
            if (kind != RoommateKeywordParser.Kind.Movable) places.Add(t.id);
            things.Append("- ").Append(t.id).Append(": ").Append(Describe(t, kind)).Append('\n');
        }

        return
            "You turn one typed request to a home robot into commands for the robot.\n" +
            "The robot shares a small apartment with the person typing. The person speaks to the robot: " +
            "\"you\" and \"your\" in a request mean the robot, \"me\" and \"my\" mean the person. There is one cup, " +
            "and the robot drinks from it and sometimes leaves it out. Its cleanup job is to take the cup to the sink " +
            "and wash it, so the sink is where the cup belongs.\n\n" +
            "Things in the apartment (use only these ids):\n" + things + "\n" +
            "Actions (in brackets: the words the robot's keyword parser already knows for each):\n" + Actions + "\n" +
            "Rules:\n" +
            "- Return one command per action, in the order they were asked for.\n" +
            "- target is the id the action is about. destination is only for put and bring; use \"none\" for every other action.\n" +
            "- put always needs a destination place. bring without a named place means destination \"you\".\n" +
            "- clean, put and bring only work on a movable object. find works on objects and places, not on the person.\n" +
            "- Map other wordings, synonyms and pronouns onto these actions and ids when the meaning is clear.\n" +
            "- If the request can't be expressed with these actions and ids, or it is unclear what it refers to, " +
            "return no commands and say why in error. Otherwise error is an empty string. Never invent an id.";
    }

    static string Describe(SceneTarget t, RoommateKeywordParser.Kind kind)
    {
        string words = ((t.colorWord ?? "") + " " + (t.shapeWord ?? "")).Trim();
        switch (kind)
        {
            case RoommateKeywordParser.Kind.Movable: return $"\"{words}\", an object the robot can pick up and carry";
            case RoommateKeywordParser.Kind.Person: return "the person typing (they say \"me\")";
            default: return $"\"{words}\", a place";
        }
    }

    /// The reply's JSON schema, shared by both LLM parsers: Claude's structured outputs and Ollama's "format".
    internal static string Schema(List<string> ids, List<string> places)
    {
        return "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"commands\",\"error\"],\"properties\":{" +
               "\"commands\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"additionalProperties\":false," +
               "\"required\":[\"action\",\"target\",\"destination\"],\"properties\":{" +
               "\"action\":{\"type\":\"string\",\"enum\":[\"find\",\"look\",\"point\",\"reach\",\"put\",\"bring\",\"clean\",\"reset\"]}," +
               "\"target\":{\"type\":\"string\",\"enum\":" + Enum(ids) + "}," +
               "\"destination\":{\"type\":\"string\",\"enum\":" + Enum(places) + "}}}}," +
               "\"error\":{\"type\":\"string\"}}}";
    }

    static string Enum(List<string> values)
    {
        var sb = new StringBuilder("[\"none\"");
        foreach (string v in values) sb.Append(',').Append(Str(v));
        return sb.Append(']').ToString();
    }

    // ------------------------------------------------------------------ response
    [Serializable] class ApiBlock { public string type; public string text; }
    [Serializable] class ApiResponse { public ApiBlock[] content; public string stop_reason; }
    [Serializable] class ApiErrorBody { public string message; }
    [Serializable] class ApiError { public ApiErrorBody error; }
    [Serializable] class LlmCommand { public string action; public string target; public string destination; }
    [Serializable] class LlmOutput { public LlmCommand[] commands; public string error; }

    static string ApiErrorMessage(string body)
    {
        try { var e = JsonUtility.FromJson<ApiError>(body); if (e?.error?.message != null) return e.error.message; }
        catch (Exception) { }
        return "request failed";
    }

    /// Messages API response body -> ParseResult. Null (and a reason) if the reply can't be used at all.
    public ParseResult ReadResponse(string input, string body, IReadOnlyList<SceneTarget> targets, out string problem)
    {
        problem = null;
        ApiResponse resp;
        try { resp = JsonUtility.FromJson<ApiResponse>(body); }
        catch (Exception) { problem = "unreadable API response"; return null; }
        if (resp == null) { problem = "empty API response"; return null; }
        if (resp.stop_reason == "refusal") { problem = "the model declined"; return null; }
        if (resp.stop_reason == "max_tokens") { problem = "reply cut off (max_tokens)"; return null; }

        string json = null;
        if (resp.content != null)
            foreach (ApiBlock b in resp.content)
                if (b != null && b.type == "text" && !string.IsNullOrEmpty(b.text)) json = b.text;
        if (json == null) { problem = "no text in the reply"; return null; }
        return FromModelJson(input, json, targets, keyword, Name, out problem);
    }

    /// The model's reply ({"commands":[...],"error":"..."}) -> ParseResult, every command checked with the
    /// keyword parser's rules. Shared by both LLM parsers. Null (and a reason) if it isn't valid JSON.
    internal static ParseResult FromModelJson(string input, string json, IReadOnlyList<SceneTarget> targets,
                                              RoommateKeywordParser keyword, string parserName, out string problem)
    {
        problem = null;
        LlmOutput output;
        try { output = JsonUtility.FromJson<LlmOutput>(json); }
        catch (Exception) { problem = "reply was not valid JSON"; return null; }
        if (output == null) { problem = "reply was not valid JSON"; return null; }

        var result = new ParseResult { Input = input, ParserName = parserName };
        if (output.commands != null)
            foreach (LlmCommand c in output.commands)
            {
                if (c == null) continue;
                string err = ToCommand(c, targets, keyword, out ActionCommand cmd);
                if (err != null) result.Errors.Add(err);
                else result.Commands.Add(cmd);
            }
        if (!string.IsNullOrWhiteSpace(output.error)) result.Errors.Add(output.error.Trim());
        if (result.Commands.Count == 0 && result.Errors.Count == 0) result.Errors.Add("no command");
        return result;
    }

    /// One reply command -> ActionCommand, with the same rules as the keyword parser. Returns an error or null.
    static string ToCommand(LlmCommand c, IReadOnlyList<SceneTarget> targets, RoommateKeywordParser keyword, out ActionCommand cmd)
    {
        cmd = default;
        if (!TryAction(c.action, out ActionType a)) return $"unknown action \"{c.action}\"";
        if (a == ActionType.Reset) { cmd = new ActionCommand(ActionType.Reset, null); return null; }

        SceneTarget t = Find(targets, c.target);
        if (t == null)
            return string.IsNullOrEmpty(c.target) || c.target == "none" ? $"no object to {c.action}" : $"unknown object \"{c.target}\"";
        var kind = keyword.KindOf(t);

        switch (a)
        {
            case ActionType.Put:
            case ActionType.Bring:
            {
                if (kind != RoommateKeywordParser.Kind.Movable) return $"can't carry the {RoommateKeywordParser.Pretty(t.id)}";
                string dest = c.destination;
                if (string.IsNullOrEmpty(dest) || dest == "none")
                {
                    if (a == ActionType.Put) return "no destination (put it where?)";
                    dest = RoommateKeywordParser.PlayerId;
                }
                SceneTarget d = Find(targets, dest);
                if (d == null) return $"unknown place \"{dest}\"";
                if (keyword.KindOf(d) == RoommateKeywordParser.Kind.Movable) return $"can't put it on the {RoommateKeywordParser.Pretty(d.id)}";
                cmd = new ActionCommand(a, t.id, d.id);
                return null;
            }
            case ActionType.Clean:
                if (kind != RoommateKeywordParser.Kind.Movable) return $"can't clean the {RoommateKeywordParser.Pretty(t.id)}";
                break;
            case ActionType.Find:
                if (kind == RoommateKeywordParser.Kind.Person) return "can't find a person";
                break;
        }
        cmd = new ActionCommand(a, t.id);
        return null;
    }

    static SceneTarget Find(IReadOnlyList<SceneTarget> targets, string id)
    {
        if (targets == null || string.IsNullOrEmpty(id)) return null;
        foreach (SceneTarget t in targets) if (t != null && t.id == id) return t;
        return null;
    }

    static bool TryAction(string s, out ActionType a)
    {
        switch (s)
        {
            case "find": a = ActionType.Find; return true;
            case "look": a = ActionType.Look; return true;
            case "point": a = ActionType.Point; return true;
            case "reach": a = ActionType.Reach; return true;
            case "put": a = ActionType.Put; return true;
            case "bring": a = ActionType.Bring; return true;
            case "clean": a = ActionType.Clean; return true;
            case "reset": a = ActionType.Reset; return true;
            default: a = ActionType.Look; return false;
        }
    }

    /// JSON string literal with escaping.
    internal static string Str(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s ?? "")
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4")); else sb.Append(ch);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
