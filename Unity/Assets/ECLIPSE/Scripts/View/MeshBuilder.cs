using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eclipse.Client
{
    /// <summary>
    /// Builds flat-shaded, vertex-coloured meshes from primitives. Every placeholder model is a
    /// single mesh + single material, which keeps draw calls low on mobile and WebGL.
    /// </summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Vector3> _n = new List<Vector3>();
        private readonly List<Color> _c = new List<Color>();
        private readonly List<int> _t = new List<int>();

        public Matrix4x4 Transform = Matrix4x4.identity;

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col)
        {
            a = Transform.MultiplyPoint3x4(a);
            b = Transform.MultiplyPoint3x4(b);
            c = Transform.MultiplyPoint3x4(c);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            int i = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c);
            _n.Add(n); _n.Add(n); _n.Add(n);
            _c.Add(col); _c.Add(col); _c.Add(col);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
        }

        /// <summary>Quad a-b-c-d, clockwise when seen from the front (Unity winding).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            Tri(a, b, c, col);
            Tri(a, c, d, col);
        }

        public void Box(Vector3 center, Vector3 size, Color col) => Box(center, size, Quaternion.identity, col);

        public void Box(Vector3 center, Vector3 size, Quaternion rot, Color col)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x * h.x, y * h.y, z * h.z);
            Vector3 p000 = P(-1, -1, -1), p100 = P(1, -1, -1), p010 = P(-1, 1, -1), p110 = P(1, 1, -1);
            Vector3 p001 = P(-1, -1, 1), p101 = P(1, -1, 1), p011 = P(-1, 1, 1), p111 = P(1, 1, 1);
            Quad(p010, p011, p111, p110, col);                 // top
            Quad(p000, p100, p101, p001, Shade(col, 0.6f));    // bottom
            Quad(p001, p101, p111, p011, col);                 // front (+z)
            Quad(p100, p000, p010, p110, col);                 // back (-z)
            Quad(p101, p100, p110, p111, col);                 // right (+x)
            Quad(p000, p001, p011, p010, col);                 // left (-x)
        }

        /// <summary>Tapered box: bottom size and top size differ (superstructures with sloped sides).</summary>
        public void Frustum(Vector3 baseCenter, Vector2 bottom, Vector2 top, float height, Color col, float topOffsetZ = 0f)
        {
            Vector3 c = baseCenter;
            Vector3 b0 = c + new Vector3(-bottom.x, 0, -bottom.y) * 0.5f, b1 = c + new Vector3(bottom.x, 0, -bottom.y) * 0.5f;
            Vector3 b2 = c + new Vector3(bottom.x, 0, bottom.y) * 0.5f, b3 = c + new Vector3(-bottom.x, 0, bottom.y) * 0.5f;
            Vector3 tc = c + new Vector3(0, height, topOffsetZ);
            Vector3 t0 = tc + new Vector3(-top.x, 0, -top.y) * 0.5f, t1 = tc + new Vector3(top.x, 0, -top.y) * 0.5f;
            Vector3 t2 = tc + new Vector3(top.x, 0, top.y) * 0.5f, t3 = tc + new Vector3(-top.x, 0, top.y) * 0.5f;
            Quad(t0, t3, t2, t1, col);
            Quad(b3, b2, t2, t3, col); // front
            Quad(b1, b0, t0, t1, col); // back
            Quad(b2, b1, t1, t2, col); // right
            Quad(b0, b3, t3, t0, col); // left
        }

        /// <summary>Cylinder along local +z (or the given rotation), flat-shaded.</summary>
        public void Cylinder(Vector3 center, float radius, float length, Quaternion rot, Color col, int segments = 10, bool caps = true)
        {
            BodyOfRevolution(center, rot, length, segments, t => radius, col, caps);
        }

        /// <summary>
        /// Lathe a profile radius(t) for t in [0,1] from -length/2 to +length/2 along the local z axis.
        /// </summary>
        public void BodyOfRevolution(Vector3 center, Quaternion rot, float length, int segments, Func<float, float> radius, Color col, bool caps = true, int stations = 12, float ellipseY = 1f)
        {
            var rings = new Vector3[stations + 1, segments];
            for (int i = 0; i <= stations; i++)
            {
                float t = i / (float)stations;
                float z = (t - 0.5f) * length;
                float r = Mathf.Max(radius(t), 0.0001f);
                for (int s = 0; s < segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    rings[i, s] = center + rot * new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r * ellipseY, z);
                }
            }
            for (int i = 0; i < stations; i++)
                for (int s = 0; s < segments; s++)
                {
                    int s2 = (s + 1) % segments;
                    Quad(rings[i, s], rings[i, s2], rings[i + 1, s2], rings[i + 1, s], col);
                }
            if (!caps) return;
            Vector3 front = center + rot * new Vector3(0, 0, length * 0.5f);
            Vector3 back = center + rot * new Vector3(0, 0, -length * 0.5f);
            for (int s = 0; s < segments; s++)
            {
                int s2 = (s + 1) % segments;
                Tri(front, rings[stations, s], rings[stations, s2], col);
                Tri(back, rings[0, s2], rings[0, s], col);
            }
        }

        /// <summary>Thin wing panel from a planform polygon (x right, z forward) with thickness.</summary>
        public void Panel(Vector3[] outline, float thickness, Color col)
        {
            Vector3 up = new Vector3(0, thickness * 0.5f, 0);
            for (int i = 1; i < outline.Length - 1; i++)
            {
                Tri(outline[0] + up, outline[i] + up, outline[i + 1] + up, col);
                Tri(outline[0] - up, outline[i + 1] - up, outline[i] - up, Shade(col, 0.8f));
            }
            for (int i = 0; i < outline.Length; i++)
            {
                var a = outline[i]; var b = outline[(i + 1) % outline.Length];
                Quad(a - up, b - up, b + up, a + up, Shade(col, 0.9f));
            }
        }

        /// <summary>Vertical fin panel (outline in local z/y plane at x).</summary>
        public void Fin(Vector3[] outlineZY, float x, float thickness, Color col)
        {
            var pts = new Vector3[outlineZY.Length];
            Vector3 side = new Vector3(thickness * 0.5f, 0, 0);
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector3(x, outlineZY[i].y, outlineZY[i].z);
            for (int i = 1; i < pts.Length - 1; i++)
            {
                Tri(pts[0] + side, pts[i + 1] + side, pts[i] + side, col);
                Tri(pts[0] - side, pts[i] - side, pts[i + 1] - side, col);
            }
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                Quad(a - side, a + side, b + side, b - side, Shade(col, 0.85f));
            }
        }

        public static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (_v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetColors(_c);
            m.SetTriangles(_t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
