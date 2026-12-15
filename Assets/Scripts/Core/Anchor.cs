using System.Collections.Generic;
using UnityEngine;

/// A named place in the apartment where objects can sit (table, sink, counter, desk...).
public class Anchor : MonoBehaviour
{
    public string id;
    public Transform place;

    static readonly Dictionary<string, Anchor> Registry = new Dictionary<string, Anchor>();
    public static IEnumerable<Anchor> All => Registry.Values;

    public Vector3 PlacePos => place != null ? place.position : transform.position;

    void OnEnable() { if (!string.IsNullOrEmpty(id)) Registry[id] = this; }
    void OnDisable() { if (Registry.TryGetValue(id, out var a) && a == this) Registry.Remove(id); }

    public static Anchor Get(string id) => Registry.TryGetValue(id, out var a) ? a : null;

    /// Which anchor (if any) is this world point resting on?
    public static string Locate(Vector3 p, float radius = 0.75f)
    {
        string best = "floor"; float bestD = radius;
        foreach (var a in Registry.Values)
        {
            var q = a.PlacePos;
            float dy = Mathf.Abs(p.y - q.y);
            float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(q.x, q.z));
            if (dy < 0.35f && d < bestD) { bestD = d; best = a.id; }
        }
        return best;
    }
}

/// Marker for furniture/walls; touching one counts as a collision in the metrics.
public class Prop : MonoBehaviour { }
