// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Collections.Generic;
using UnityEngine;

namespace LookAtThat
{
    /// <summary>
    /// Marks an object the digital human can look at, point at or reach for.
    /// Parsers only see the words (id, colour, shape); Unity resolves the id back to this object
    /// every frame, so moving the object at runtime makes the avatar re-target immediately.
    /// </summary>
    [DisallowMultipleComponent]
    public class SceneTarget : MonoBehaviour
    {
        [Tooltip("Stable id the parser outputs, e.g. red_sphere")]
        public string id = "red_sphere";
        public string colorWord = "red";
        public string shapeWord = "sphere";
        public Color labelColor = Color.white;

        Collider col;
        Renderer rend;
        Vector3 homePosition;
        Quaternion homeRotation;

        static readonly List<SceneTarget> all = new List<SceneTarget>();
        public static IReadOnlyList<SceneTarget> All => all;

        public string DisplayName => colorWord + " " + shapeWord;

        /// <summary>Visual centre (renderer bounds update immediately when the object moves).</summary>
        public Vector3 Center => rend != null ? rend.bounds.center : transform.position;
        public float HalfHeight => rend != null ? rend.bounds.extents.y : 0.1f;

        /// <summary>Closest point on the object's surface (physics collider) to <paramref name="from"/>.</summary>
        public Vector3 ClosestPoint(Vector3 from) => col != null ? col.ClosestPoint(from) : Center;

        void Awake()
        {
            col = GetComponent<Collider>();
            rend = GetComponent<Renderer>();
            homePosition = transform.position;
            homeRotation = transform.rotation;
        }

        void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
        }

        void OnDisable()
        {
            all.Remove(this);
        }

        public void ResetToHome()
        {
            transform.SetPositionAndRotation(homePosition, homeRotation);
            Physics.SyncTransforms();
        }

        public static SceneTarget Find(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;
            for (int i = 0; i < all.Count; i++)
                if (all[i].id == targetId) return all[i];
            return null;
        }
    }
}
