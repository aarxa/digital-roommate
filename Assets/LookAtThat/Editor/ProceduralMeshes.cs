// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.

using System.Collections.Generic;
using UnityEngine;

namespace LookAtThat.EditorTools
{
    /// <summary>Cone, square pyramid and torus meshes (Unity has no built-in primitives for these).</summary>
    public static class ProceduralMeshes
    {
        /// <summary>Cone with its pivot at the centre of the base, apex at +Y.</summary>
        public static Mesh Cone(float radius, float height, int segments)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tris = new List<int>();
            Vector3 apex = new Vector3(0f, height, 0f);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * 2f * Mathf.PI / segments, a1 = (i + 1) * 2f * Mathf.PI / segments, am = 0.5f * (a0 + a1);
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                int b = v.Count;
                v.Add(p0); v.Add(apex); v.Add(p1);
                n.Add(SideNormal(a0, radius, height)); n.Add(SideNormal(am, radius, height)); n.Add(SideNormal(a1, radius, height));
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);

                int c = v.Count; // base cap (faces down)
                v.Add(Vector3.zero); v.Add(p0); v.Add(p1);
                n.Add(Vector3.down); n.Add(Vector3.down); n.Add(Vector3.down);
                tris.Add(c); tris.Add(c + 1); tris.Add(c + 2);
            }
            return Build("Cone", v, n, tris);
        }

        static Vector3 SideNormal(float a, float r, float h) => new Vector3(Mathf.Cos(a) * h, r, Mathf.Sin(a) * h).normalized;

        /// <summary>Square pyramid, pivot at the centre of the base, apex at +Y, flat shaded.</summary>
        public static Mesh Pyramid(float baseSize, float height)
        {
            float s = baseSize * 0.5f;
            Vector3[] c =
            {
                new Vector3(s, 0f, s), new Vector3(-s, 0f, s), new Vector3(-s, 0f, -s), new Vector3(s, 0f, -s),
            };
            Vector3 apex = new Vector3(0f, height, 0f);
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = c[i], b = c[(i + 1) % 4];
                Vector3 mid = (a + b) * 0.5f;
                Vector3 normal = (mid.normalized * height + Vector3.up * s).normalized;
                int k = v.Count;
                v.Add(a); v.Add(apex); v.Add(b);
                n.Add(normal); n.Add(normal); n.Add(normal);
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
            }
            int q = v.Count; // base (faces down)
            for (int i = 0; i < 4; i++) { v.Add(c[i]); n.Add(Vector3.down); }
            tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
            tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
            return Build("Pyramid", v, n, tris);
        }

        /// <summary>Torus lying in the XZ plane (hole along Y), centred at the origin.</summary>
        public static Mesh Torus(float majorRadius, float minorRadius, int majorSegments, int minorSegments)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= majorSegments; i++)
            {
                float u = i * 2f * Mathf.PI / majorSegments;
                Vector3 center = new Vector3(Mathf.Cos(u) * majorRadius, 0f, Mathf.Sin(u) * majorRadius);
                for (int j = 0; j <= minorSegments; j++)
                {
                    float w = j * 2f * Mathf.PI / minorSegments;
                    Vector3 normal = new Vector3(Mathf.Cos(u) * Mathf.Cos(w), Mathf.Sin(w), Mathf.Sin(u) * Mathf.Cos(w));
                    v.Add(center + normal * minorRadius);
                    n.Add(normal);
                }
            }
            int row = minorSegments + 1;
            for (int i = 0; i < majorSegments; i++)
                for (int j = 0; j < minorSegments; j++)
                {
                    int a = i * row + j, b = (i + 1) * row + j;
                    tris.Add(a); tris.Add(a + 1); tris.Add(b);
                    tris.Add(b); tris.Add(a + 1); tris.Add(b + 1);
                }
            return Build("Torus", v, n, tris);
        }

        static Mesh Build(string name, List<Vector3> v, List<Vector3> n, List<int> tris)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
