// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace LookAtThat
{
    /// <summary>
    /// CLOUD parser from the proposal: sends the typed sentence plus a description of the scene
    /// (every object's id, colour, shape and where it is relative to the avatar) to Claude through the
    /// Anthropic Messages API, and asks for the same JSON payload the keyword parser produces.
    /// Because the model sees positions, it can resolve "the thing on your left" or "the closest one".
    ///
    /// Raw HTTP via UnityWebRequest (the C# SDK is a NuGet package that does not drop into Unity's
    /// player runtime). Structured outputs (output_config.format = json_schema) guarantee the reply
    /// matches our schema, and the target field is an enum of the real object ids.
    ///
    /// Robustness: no API key, a network error, a timeout, a refusal or an unreadable reply all fall
    /// back to the local keyword parser, and the payload bar says so. The key is read from the
    /// ANTHROPIC_API_KEY environment variable and never logged.
    /// </summary>
    public class LlmCommandParser : ICommandParser
    {
        /// <summary>Messages endpoint; ANTHROPIC_BASE_URL overrides the host (same variable the official SDKs read).</summary>
        public static string Endpoint
        {
            get
            {
                string b = Environment.GetEnvironmentVariable("ANTHROPIC_BASE_URL");
                return (string.IsNullOrEmpty(b) ? "https://api.anthropic.com" : b.TrimEnd('/')) + "/v1/messages";
            }
        }
        public string model = "claude-opus-5-5";
        public string effort = "low";          // a short classification task: low effort keeps latency down
        public int timeoutSeconds = 20;

        readonly KeywordCommandParser fallback = new KeywordCommandParser();
        readonly Transform character;

        public LlmCommandParser(Transform character) { this.character = character; }

        public string Name => "cloud LLM parser (" + model + ")";
        public static string ApiKey => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        public static bool HasKey => !string.IsNullOrEmpty(ApiKey);
        public bool Busy { get; private set; }

        public void Parse(string text, IReadOnlyList<SceneTarget> targets, Action<ParseResult> onDone)
        {
            var sw = Stopwatch.StartNew();
            if (!HasKey) { onDone?.Invoke(Fallback(text, targets, sw, "no ANTHROPIC_API_KEY set")); return; }

            var req = new UnityWebRequest(Endpoint, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(BuildRequestJson(text, targets))),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = timeoutSeconds,
            };
            req.SetRequestHeader("content-type", "application/json");
            req.SetRequestHeader("x-api-key", ApiKey);
            req.SetRequestHeader("anthropic-version", "2026-10-21");
            req.SetRequestHeader("anthropic-beta", "server-side-fallback-2026-07-01");

            Busy = true;
            req.SendWebRequest().completed += _ =>
            {
                Busy = false;
                ParseResult result;
                string body = req.downloadHandler != null ? req.downloadHandler.text : "";
                if (req.result != UnityWebRequest.Result.Success)
                {
                    string why = req.responseCode > 0 ? $"HTTP {req.responseCode}: {ApiErrorMessage(body)}" : req.error;
                    result = Fallback(text, targets, sw, why);
                }
                else
                {
                    result = ReadResponse(text, body, out string problem);
                    if (result == null) result = Fallback(text, targets, sw, problem);
                    else result.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
                }
                req.Dispose();
                onDone?.Invoke(result);
            };
        }

        ParseResult Fallback(string text, IReadOnlyList<SceneTarget> targets, Stopwatch sw, string why)
        {
            ParseResult r = fallback.ParseNow(text, targets);
            r.ParserName = "keyword fallback (LLM: " + why + ")";
            r.UsedFallback = true;
            r.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
            UnityEngine.Debug.LogWarning("[LLM] falling back to keyword parser: " + why);
            return r;
        }

        // ------------------------------------------------------------------ request
        string BuildRequestJson(string text, IReadOnlyList<SceneTarget> targets)
        {
            var ids = new List<string>();
            var scene = new StringBuilder();
            foreach (SceneTarget t in targets)
            {
                ids.Add(t.id);
                scene.Append("- ").Append(t.id).Append(": ").Append(t.colorWord).Append(' ').Append(t.shapeWord)
                     .Append(", ").Append(Describe(t)).Append('\n');
            }

            string system =
                "You turn one typed instruction for a 3D digital human into action commands.\n" +
                "Actions: look (turn eyes and head to it), point (extend an arm toward it), " +
                "reach (touch it with a hand), reset (return to rest; target \"none\").\n" +
                "The scene, described from the avatar's point of view (left/right are the avatar's own):\n" + scene +
                "Rules: use only the ids above. Resolve synonyms (ball = sphere, box = cube, can = cylinder, " +
                "pill = capsule, donut or ring = torus), colours alone (\"the red one\"), and spatial words " +
                "(left, right, closest, farthest, highest, lowest, in front, behind) using the positions. " +
                "\"show me\" or \"gesture toward\" means point; \"eyes on\", \"peek\", \"check out\" mean look; " +
                "\"touch\" or \"grab\" mean reach. One command per action, in the order spoken. " +
                "hand is \"left\" or \"right\" only if the user names a hand, otherwise \"auto\". " +
                "If the instruction cannot be mapped to these actions and objects, return no commands and explain in error; " +
                "otherwise error is an empty string.";

            var sb = new StringBuilder();
            sb.Append("{\"model\":").Append(Str(model))
              .Append(",\"max_tokens\":4000")
              .Append(",\"fallbacks\":\"default\"")
              .Append(",\"system\":").Append(Str(system))
              .Append(",\"messages\":[{\"role\":\"user\",\"content\":").Append(Str(text)).Append("}]")
              .Append(",\"output_config\":{\"effort\":").Append(Str(effort))
              .Append(",\"format\":{\"type\":\"json_schema\",\"schema\":").Append(Schema(ids)).Append("}}}");
            return sb.ToString();
        }

        static string Schema(List<string> ids)
        {
            var targetEnum = new StringBuilder("[\"none\"");
            foreach (string id in ids) targetEnum.Append(',').Append(Str(id));
            targetEnum.Append(']');
            return "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"commands\",\"error\"],\"properties\":{" +
                   "\"commands\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"additionalProperties\":false," +
                   "\"required\":[\"action\",\"target\",\"hand\"],\"properties\":{" +
                   "\"action\":{\"type\":\"string\",\"enum\":[\"look\",\"point\",\"reach\",\"reset\"]}," +
                   "\"target\":{\"type\":\"string\",\"enum\":" + targetEnum + "}," +
                   "\"hand\":{\"type\":\"string\",\"enum\":[\"auto\",\"left\",\"right\"]}}}}," +
                   "\"error\":{\"type\":\"string\"}}}";
        }

        /// <summary>"0.6 m to the left, 0.4 m in front, at chest height, 0.7 m away" in the avatar's frame.</summary>
        string Describe(SceneTarget t)
        {
            if (character == null) return "position unknown";
            Vector3 p = character.InverseTransformPoint(t.Center);
            var c = CultureInfo.InvariantCulture;
            string side = Mathf.Abs(p.x) < 0.1f ? "centred" : (p.x < 0 ? $"{(-p.x).ToString("0.00", c)} m to the left" : $"{p.x.ToString("0.00", c)} m to the right");
            string depth = p.z >= 0 ? $"{p.z.ToString("0.00", c)} m in front" : $"{(-p.z).ToString("0.00", c)} m behind";
            float dist = new Vector2(p.x, p.z).magnitude;
            return $"{side}, {depth}, {p.y.ToString("0.00", c)} m above the floor, {dist.ToString("0.00", c)} m away horizontally";
        }

        // ------------------------------------------------------------------ response
        [Serializable] class ApiBlock { public string type; public string text; }
        [Serializable] class ApiResponse { public ApiBlock[] content; public string stop_reason; }
        [Serializable] class ApiErrorBody { public string message; }
        [Serializable] class ApiError { public ApiErrorBody error; }
        [Serializable] class LlmCommand { public string action; public string target; public string hand; }
        [Serializable] class LlmOutput { public LlmCommand[] commands; public string error; }

        static string ApiErrorMessage(string body)
        {
            try { var e = JsonUtility.FromJson<ApiError>(body); if (e?.error?.message != null) return e.error.message; } catch { }
            return "request failed";
        }

        /// <summary>Messages API response body -> ParseResult. Null (and a reason) if it cannot be used.</summary>
        public ParseResult ReadResponse(string input, string body, out string problem)
        {
            problem = null;
            ApiResponse resp;
            try { resp = JsonUtility.FromJson<ApiResponse>(body); }
            catch (Exception) { problem = "unreadable API response"; return null; }
            if (resp == null) { problem = "empty API response"; return null; }
            if (resp.stop_reason == "refusal") { problem = "model declined"; return null; }
            if (resp.stop_reason == "max_tokens") { problem = "reply cut off (max_tokens)"; return null; }

            string json = null;
            if (resp.content != null)
                foreach (ApiBlock b in resp.content)
                    if (b != null && b.type == "text" && !string.IsNullOrEmpty(b.text)) json = b.text;
            if (json == null) { problem = "no text in reply"; return null; }

            LlmOutput output;
            try { output = JsonUtility.FromJson<LlmOutput>(json); }
            catch (Exception) { problem = "reply was not valid JSON"; return null; }

            var result = new ParseResult { Input = input, ParserName = Name };
            if (output?.commands != null)
                foreach (LlmCommand c in output.commands)
                {
                    if (!TryAction(c.action, out ActionType a)) { result.Errors.Add("unknown action " + c.action); continue; }
                    string target = a == ActionType.Reset || c.target == "none" ? null : c.target;
                    if (a != ActionType.Reset && SceneTarget.Find(target) == null) { result.Errors.Add("unknown object " + c.target); continue; }
                    HandSide hand = c.hand == "left" ? HandSide.Left : c.hand == "right" ? HandSide.Right : HandSide.Auto;
                    result.Commands.Add(new ActionCommand(a, target, hand));
                }
            if (result.Commands.Count == 0)
                result.Errors.Add(string.IsNullOrEmpty(output?.error) ? "no command" : output.error);
            return result;
        }

        static bool TryAction(string s, out ActionType a)
        {
            switch (s)
            {
                case "look": a = ActionType.Look; return true;
                case "point": a = ActionType.Point; return true;
                case "reach": a = ActionType.Reach; return true;
                case "reset": a = ActionType.Reset; return true;
                default: a = ActionType.Look; return false;
            }
        }

        /// <summary>JSON string literal with escaping.</summary>
        static string Str(string s)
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
}
