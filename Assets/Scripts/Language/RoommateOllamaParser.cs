// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using LookAtThat;
using UnityEngine;
using UnityEngine.Networking;

/// Local LLM parser (issues #3 / #4): the same system prompt, JSON schema and checks as RoommateLlmParser, but
/// answered by an open-weight model running on this machine through Ollama (https://ollama.com) instead of by
/// Claude. No API key or credits; it needs Ollama running with the model pulled (`ollama pull llama3.1:8b`).
///
/// Structured outputs: Ollama's "format" takes the same JSON schema as Claude's request, with enums of the real
/// ids, and constrains decoding to it. The reply is then checked with the keyword parser's rules, exactly like
/// Claude's, so an unknown action or id is an error, never a guess. temperature 0 and a fixed seed keep eval
/// runs repeatable.
///
/// -parser local picks it at start-up; -ollama-model NAME picks the model (default llama3.1:8b, which fits an
/// 8 GB GPU). OLLAMA_HOST overrides http://127.0.0.1:11434 (the variable Ollama itself reads).
public class RoommateOllamaParser : ICommandParser
{
    public string model = "llama3.1:8b";
    /// The first request after Ollama starts also loads the model into memory, which can take a while.
    public int timeoutSeconds = 60;
    /// Live demo: if the local model can't answer, the keyword parser answers instead and the HUD says why.
    /// The evals turn this off so every score is the model's own.
    public bool fallbackToKeyword = true;

    readonly MonoBehaviour host;
    readonly RoommateKeywordParser keyword = new RoommateKeywordParser();

    /// host runs the request coroutine (the command console).
    public RoommateOllamaParser(MonoBehaviour host) { this.host = host; }

    public string Name => "local LLM (" + model + " via Ollama)";
    public bool Busy { get; private set; }
    /// Did Ollama answer the last request or probe? Null until asked.
    public bool? ServerUp { get; private set; }
    /// Is the model pulled? Null until a probe has listed the models.
    public bool? ModelReady { get; private set; }

    /// Ollama's address. OLLAMA_HOST may be "host", "host:port" or a URL; 0.0.0.0 (listen everywhere) means this machine.
    public static string BaseUrl
    {
        get
        {
            string h = (Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "").Trim().TrimEnd('/');
            if (h.Length == 0) return "http://127.0.0.1:11434";
            if (!h.StartsWith("http://") && !h.StartsWith("https://")) h = "http://" + (h.Contains(":") ? h : h + ":11434");
            return h.Replace("//0.0.0.0", "//127.0.0.1");
        }
    }

    // ------------------------------------------------------------------ parse
    public void Parse(string text, IReadOnlyList<SceneTarget> targets, Action<ParseResult> onDone)
    {
        var sw = Stopwatch.StartNew();
        if (host == null || !host.isActiveAndEnabled) { onDone?.Invoke(Failed(text, targets, sw, "parser has no active host")); return; }
        host.StartCoroutine(Send(text, targets, sw, onDone));
    }

    IEnumerator Send(string text, IReadOnlyList<SceneTarget> targets, Stopwatch sw, Action<ParseResult> onDone)
    {
        Busy = true;
        byte[] payload = Encoding.UTF8.GetBytes(BuildRequestJson(text, targets));
        ParseResult result = null;
        string why = null;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            using (var req = new UnityWebRequest(BaseUrl + "/api/chat", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(payload);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = timeoutSeconds;
                req.SetRequestHeader("content-type", "application/json");
                yield return req.SendWebRequest();

                string reply = req.downloadHandler != null ? req.downloadHandler.text : "";
                long code = req.responseCode;
                ServerUp = code > 0;
                if (req.result == UnityWebRequest.Result.Success)
                {
                    ModelReady = true;
                    result = ReadReply(text, reply, targets, out why);
                    break;
                }

                bool timedOut = code == 0 && req.error != null && req.error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
                why = code > 0 ? $"HTTP {code}: {ErrorMessage(reply)}"
                    : timedOut ? $"no answer within {timeoutSeconds} s"
                    : $"Ollama isn't running at {BaseUrl}";
                if (code == 404) ModelReady = false;   // "model not found, try pulling it first"
                // one retry for a dropped connection or a server error; not for a timeout or a 4xx
                if (timedOut || (code >= 400 && code < 500) || attempt == 1) break;
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        Busy = false;
        if (result == null) result = Failed(text, targets, sw, why ?? "no reply");
        else result.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
        onDone?.Invoke(result);
    }

    ParseResult Failed(string text, IReadOnlyList<SceneTarget> targets, Stopwatch sw, string why)
    {
        ParseResult r;
        if (fallbackToKeyword)
        {
            r = keyword.ParseNow(text, targets);
            r.ParserName = "keyword fallback (local LLM: " + why + ")";
            r.UsedFallback = true;
        }
        else
        {
            r = new ParseResult { Input = text, ParserName = Name };
            r.Errors.Add("local LLM unavailable: " + why);
        }
        r.ParseMilliseconds = sw.Elapsed.TotalMilliseconds;
        UnityEngine.Debug.LogWarning("[LLM local] " + why + (fallbackToKeyword ? " (used the keyword parser)" : ""));
        return r;
    }

    // ------------------------------------------------------------------ request
    string BuildRequestJson(string text, IReadOnlyList<SceneTarget> targets)
    {
        string system = RoommateLlmParser.Prompt(targets, keyword, out var ids, out var places);
        var sb = new StringBuilder();
        sb.Append("{\"model\":").Append(RoommateLlmParser.Str(model))
          .Append(",\"stream\":false,\"keep_alive\":\"30m\"")
          .Append(",\"options\":{\"temperature\":0,\"seed\":7}")
          .Append(",\"format\":").Append(RoommateLlmParser.Schema(ids, places))
          .Append(",\"messages\":[{\"role\":\"system\",\"content\":").Append(RoommateLlmParser.Str(system))
          .Append("},{\"role\":\"user\",\"content\":").Append(RoommateLlmParser.Str(text)).Append("}]}");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ response
    [Serializable] class OllamaMessage { public string role; public string content; }
    [Serializable] class OllamaReply { public OllamaMessage message; public string done_reason; public string error; }
    [Serializable] class OllamaError { public string error; }
    [Serializable] class OllamaModel { public string name; public string model; }
    [Serializable] class OllamaTags { public OllamaModel[] models; }

    static string ErrorMessage(string body)
    {
        try { var e = JsonUtility.FromJson<OllamaError>(body); if (!string.IsNullOrEmpty(e?.error)) return e.error; }
        catch (Exception) { }
        return "request failed";
    }

    /// Ollama /api/chat reply -> ParseResult. Null (and a reason) if the reply can't be used at all.
    ParseResult ReadReply(string input, string body, IReadOnlyList<SceneTarget> targets, out string problem)
    {
        problem = null;
        OllamaReply r;
        try { r = JsonUtility.FromJson<OllamaReply>(body); }
        catch (Exception) { problem = "unreadable reply from Ollama"; return null; }
        if (r == null) { problem = "empty reply from Ollama"; return null; }
        if (!string.IsNullOrEmpty(r.error)) { problem = r.error; return null; }
        if (r.done_reason == "length") { problem = "reply cut off (length)"; return null; }
        string json = r.message != null ? r.message.content : null;
        if (string.IsNullOrWhiteSpace(json)) { problem = "no text in the reply"; return null; }
        return RoommateLlmParser.FromModelJson(input, json, targets, keyword, Name, out problem);
    }

    // ------------------------------------------------------------------ probe
    /// Ask Ollama which models it has, so the HUD can say if it isn't running or the model isn't pulled.
    /// onDone (optional) runs when the answer is in.
    public void Probe(Action onDone = null)
    {
        if (host != null && host.isActiveAndEnabled) host.StartCoroutine(ProbeCo(onDone));
    }

    IEnumerator ProbeCo(Action onDone)
    {
        using (var req = UnityWebRequest.Get(BaseUrl + "/api/tags"))
        {
            req.timeout = 3;
            yield return req.SendWebRequest();
            ServerUp = req.result == UnityWebRequest.Result.Success;
            if (ServerUp == true)
            {
                bool found = false;
                try
                {
                    var tags = JsonUtility.FromJson<OllamaTags>(req.downloadHandler.text);
                    if (tags?.models != null)
                        foreach (var m in tags.models)
                            if (m != null && (Same(m.name, model) || Same(m.model, model))) { found = true; break; }
                }
                catch (Exception) { }
                ModelReady = found;
            }
        }
        onDone?.Invoke();
    }

    /// "llama3.1" and "llama3.1:latest" are the same model.
    static bool Same(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        string A = a.Contains(":") ? a : a + ":latest", B = b.Contains(":") ? b : b + ":latest";
        return string.Equals(A, B, StringComparison.OrdinalIgnoreCase);
    }
}
