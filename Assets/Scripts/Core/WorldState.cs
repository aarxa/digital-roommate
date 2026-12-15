using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

[System.Serializable]
public class ObjectRecord
{
    public string id;
    public string location;
    public string status;
    public string movedBy;
    public bool seen;
    public Vector3 position;
    public float time;
}

/// The roommate's simple world model: one record per object, updated after every action,
/// plus whether you are home. Persisted to disk after every change.
public class WorldState : MonoBehaviour
{
    public static WorldState I;

    readonly Dictionary<string, ObjectRecord> _records = new Dictionary<string, ObjectRecord>();
    readonly List<string> _awayChanges = new List<string>();

    public readonly List<string> Log = new List<string>();
    public bool PlayerHome { get; private set; } = true;
    public List<string> LastAwaySummary { get; private set; } = new List<string>();
    public float LastReturnTime { get; private set; } = -100f;
    public bool QuietLog; // eval mode: don't spam

    string SavePath => Path.Combine(Application.persistentDataPath, "world_state.json");

    void Awake() { I = this; }

    public ObjectRecord Get(string id) => _records.TryGetValue(id, out var r) ? r : null;
    public IEnumerable<ObjectRecord> Records => _records.Values;

    public void Clear()
    {
        _records.Clear();
        _awayChanges.Clear();
        LastAwaySummary.Clear();
    }

    public void Set(string id, string location, string status, string movedBy, Vector3 position)
    {
        var r = Get(id);
        bool isNew = r == null;
        if (isNew) { r = new ObjectRecord { id = id }; _records[id] = r; }
        bool changed = isNew || r.location != location || r.status != status;
        string from = isNew ? null : r.location;

        r.location = location; r.status = status; r.movedBy = movedBy; r.position = position; r.time = Time.time;
        if (changed) r.seen = false;

        if (changed)
        {
            string msg = Describe(id, from, location, status, movedBy);
            if (msg != null) AddLog(msg);
            if (msg != null && !PlayerHome && movedBy != "init") _awayChanges.Add(msg);
        }
        Save();
    }

    /// A record change in words: "Someone else moved the cup from the table to the desk".
    static string Describe(string id, string from, string to, string status, string by)
    {
        string thing = Plain.Name(id);
        string who = by == "roommate" ? "the roommate" : by == "someone else" ? "someone else" : by == "you" ? "you" : by;
        if (by == "init") return id == "cup" ? $"the {thing} starts {Plain.At(to)} ({status})" : null; // layout records: no log line
        if (from != null && from != to)
        {
            if (to == "hand") return $"{who} picked up the {thing} {(from == "sink" ? "from the sink" : $"from the {Plain.Name(from)}")}";
            if (from == "hand") return $"{who} put the {thing} {Plain.At(to)}";
            return $"{who} moved the {thing} from the {Plain.Name(from)} to the {Plain.Name(to)}";
        }
        return status == "dirty" ? $"the {thing} is dirty now" : status == "clean" ? $"the {thing} is clean again" : $"the {thing} is {status} now";
    }

    /// Keep the position of a carried object current without logging.
    public void Track(string id, Vector3 position)
    {
        var r = Get(id); if (r != null) r.position = position;
    }

    public void MarkSeen(string id)
    {
        var r = Get(id);
        if (r == null || r.seen) return;
        r.seen = true;
        if (r.movedBy != "init" && r.location != "hand") AddLog($"you noticed the {Plain.Name(id)} {Plain.At(r.location)}");
        Save();
    }

    public void SetPlayerHome(bool home)
    {
        if (home == PlayerHome) return;
        PlayerHome = home;
        AddLog(home ? "you came home" : "you stepped out");
        if (home)
        {
            LastAwaySummary = new List<string>(_awayChanges);
            LastReturnTime = Time.time;
            _awayChanges.Clear();
        }
    }

    public void AddLog(string s)
    {
        if (QuietLog) return;
        int t = Mathf.FloorToInt(Time.timeSinceLevelLoad);
        Log.Add($"{t / 60}:{t % 60:00}  {Plain.Capital(s)}");
        if (Log.Count > 60) Log.RemoveAt(0);
    }

    public string ToJson(ObjectRecord r)
    {
        if (r == null) return "{}";
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"object\":   \"{r.id}\",\n");
        sb.Append($"  \"location\": \"{r.location}\",\n");
        sb.Append($"  \"status\":   \"{r.status}\",\n");
        sb.Append($"  \"moved_by\": \"{(r.movedBy == "init" ? "setup" : r.movedBy)}\",\n");
        sb.Append($"  \"seen\":     {(r.seen ? "true" : "false")}\n");
        sb.Append("}");
        return sb.ToString();
    }

    void Save()
    {
        if (QuietLog) return;
        try
        {
            var sb = new StringBuilder();
            sb.Append("{\n\"player_home\": ").Append(PlayerHome ? "true" : "false").Append(",\n\"objects\": [\n");
            bool first = true;
            foreach (var r in _records.Values)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append(ToJson(r));
            }
            sb.Append("\n]\n}\n");
            File.WriteAllText(SavePath, sb.ToString());
        }
        catch (System.Exception e) { Debug.LogWarning("WorldState save failed: " + e.Message); }
    }
}
