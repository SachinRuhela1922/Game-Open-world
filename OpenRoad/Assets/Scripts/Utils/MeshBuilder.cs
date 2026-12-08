using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds low-poly meshes (boxes, cylinders, cones, spheres, roofs) with multiple sub-meshes
    /// so many objects can be combined into one draw-call-friendly mesh.
    /// Faces use Unity's clockwise front-face winding.
    /// </summary>
    public class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> norms = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] subs;

        public MeshBuilder(int subMeshCount = 1)
        {
            subs = new List<int>[Mathf.Max(1, subMeshCount)];
            for (int i = 0; i < subs.Length; i++) subs[i] = new List<int>();
        }

        public int VertexCount { get { return verts.Count; } }
        public bool IsEmpty { get { return verts.Count == 0; } }

        public int AddVertex(Vector3 p, Vector3 n, Vector2 uv)
        {
            verts.Add(p);
            norms.Add(n);
            uvs.Add(uv);
            return verts.Count - 1;
        }

        public void AddTriangleIndices(int sub, int a, int b, int c)
        {
            List<int> l = subs[sub];
            l.Add(a); l.Add(b); l.Add(c);
        }

        public void AddTriangle(int sub, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            int i0 = AddVertex(a, n, ua);
            int i1 = AddVertex(b, n, ub);
            int i2 = AddVertex(c, n, uc);
            AddTriangleIndices(sub, i0, i1, i2);
        }

        public void AddTriangle(int sub, Vector3 a, Vector3 b, Vector3 c)
        {
            AddTriangle(sub, a, b, c, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(1f, 0f));
        }

        /// <summary>Quad given clockwise as seen from the front: bottom-left, top-left, top-right, bottom-right.</summary>
        public void AddQuad(int sub, Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br, Vector2 uvMin, Vector2 uvMax)
        {
            Vector3 n = Vector3.Cross(tl - bl, tr - bl).normalized;
            int i0 = AddVertex(bl, n, new Vector2(uvMin.x, uvMin.y));
            int i1 = AddVertex(tl, n, new Vector2(uvMin.x, uvMax.y));
            int i2 = AddVertex(tr, n, new Vector2(uvMax.x, uvMax.y));
            int i3 = AddVertex(br, n, new Vector2(uvMax.x, uvMin.y));
            AddTriangleIndices(sub, i0, i1, i2);
            AddTriangleIndices(sub, i0, i2, i3);
        }

        public void AddQuad(int sub, Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br)
        {
            AddQuad(sub, bl, tl, tr, br, Vector2.zero, Vector2.one);
        }

        /// <summary>Rectangle centred at c, facing normal n, with "up" direction u.</summary>
        public void AddFace(int sub, Vector3 c, Vector3 n, Vector3 u, float width, float height, float uvScale)
        {
            Vector3 r = Vector3.Cross(u, -n).normalized * (width * 0.5f);
            Vector3 up = u.normalized * (height * 0.5f);
            Vector2 uvMax = uvScale > 0f ? new Vector2(width / uvScale, height / uvScale) : Vector2.one;
            AddQuad(sub, c - r - up, c - r + up, c + r + up, c + r - up, Vector2.zero, uvMax);
        }

        public void AddBox(int sub, Vector3 center, Vector3 size, Quaternion rot, float uvScale = 0f, int topSub = -1, bool bottom = true)
        {
            Vector3 x = rot * Vector3.right;
            Vector3 y = rot * Vector3.up;
            Vector3 z = rot * Vector3.forward;
            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
            AddFace(sub, center + x * hx, x, y, size.z, size.y, uvScale);
            AddFace(sub, center - x * hx, -x, y, size.z, size.y, uvScale);
            AddFace(sub, center + z * hz, z, y, size.x, size.y, uvScale);
            AddFace(sub, center - z * hz, -z, y, size.x, size.y, uvScale);
            AddFace(topSub >= 0 ? topSub : sub, center + y * hy, y, z, size.x, size.z, uvScale);
            if (bottom) AddFace(sub, center - y * hy, -y, z, size.x, size.z, uvScale);
        }

        public void AddBox(int sub, Vector3 center, Vector3 size)
        {
            AddBox(sub, center, size, Quaternion.identity, 0f, -1, true);
        }

        /// <summary>Cylinder along the rotated up-axis, starting at baseCenter.</summary>
        public void AddCylinder(int sub, Vector3 baseCenter, float radius, float height, int segments, Quaternion rot, bool caps = true, int capSub = -1)
        {
            Vector3 up = rot * Vector3.up;
            int start = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 d = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float u = i / (float)segments;
                AddVertex(baseCenter + d * radius, d, new Vector2(u, 0f));
                AddVertex(baseCenter + d * radius + up * height, d, new Vector2(u, 1f));
            }
            for (int i = 0; i < segments; i++)
            {
                int b0 = start + i * 2;
                int t0 = b0 + 1;
                int b1 = b0 + 2;
                int t1 = b0 + 3;
                AddTriangleIndices(sub, b0, t0, t1);
                AddTriangleIndices(sub, b0, t1, b1);
            }
            if (!caps) return;

            int cs = capSub >= 0 ? capSub : sub;
            int ct = AddVertex(baseCenter + up * height, up, new Vector2(0.5f, 0.5f));
            int ringT = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 d = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                AddVertex(baseCenter + d * radius + up * height, up, new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
            }
            for (int i = 0; i < segments; i++) AddTriangleIndices(cs, ct, ringT + i + 1, ringT + i);

            int cb = AddVertex(baseCenter, -up, new Vector2(0.5f, 0.5f));
            int ringB = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 d = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                AddVertex(baseCenter + d * radius, -up, new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
            }
            for (int i = 0; i < segments; i++) AddTriangleIndices(cs, cb, ringB + i, ringB + i + 1);
        }

        public void AddCone(int sub, Vector3 baseCenter, float radius, float height, int segments, Quaternion rot, bool bottomCap = false)
        {
            Vector3 up = rot * Vector3.up;
            Vector3 apex = baseCenter + up * height;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 p0 = baseCenter + rot * new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
                Vector3 p1 = baseCenter + rot * new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                AddTriangle(sub, p0, apex, p1);
                if (bottomCap) AddTriangle(sub, baseCenter, p0, p1);
            }
        }

        public void AddSphere(int sub, Vector3 center, Vector3 radii, int lonSegments, int latSegments, Quaternion rot)
        {
            int start = verts.Count;
            for (int j = 0; j <= latSegments; j++)
            {
                float v = j / (float)latSegments;
                float lat = -Mathf.PI * 0.5f + v * Mathf.PI;
                float cy = Mathf.Sin(lat);
                float cr = Mathf.Cos(lat);
                for (int i = 0; i <= lonSegments; i++)
                {
                    float u = i / (float)lonSegments;
                    float a = u * Mathf.PI * 2f;
                    Vector3 unit = new Vector3(Mathf.Cos(a) * cr, cy, Mathf.Sin(a) * cr);
                    Vector3 local = Vector3.Scale(unit, radii);
                    Vector3 n = new Vector3(unit.x / radii.x, unit.y / radii.y, unit.z / radii.z).normalized;
                    AddVertex(center + rot * local, rot * n, new Vector2(u, v));
                }
            }
            int row = lonSegments + 1;
            for (int j = 0; j < latSegments; j++)
            {
                for (int i = 0; i < lonSegments; i++)
                {
                    int bl = start + j * row + i;
                    int tl = bl + row;
                    int tr = tl + 1;
                    int br = bl + 1;
                    AddTriangleIndices(sub, bl, tl, tr);
                    AddTriangleIndices(sub, bl, tr, br);
                }
            }
        }

        /// <summary>Gable roof whose ridge runs along local X. baseCenter is the centre of the roof base.</summary>
        public void AddGableRoof(int sub, Vector3 baseCenter, float width, float depth, float height, Quaternion rot, int gableSub = -1)
        {
            float hw = width * 0.5f, hd = depth * 0.5f;
            Vector3 p0 = baseCenter + rot * new Vector3(-hw, 0f, -hd);
            Vector3 p1 = baseCenter + rot * new Vector3(-hw, height, 0f);
            Vector3 p2 = baseCenter + rot * new Vector3(hw, height, 0f);
            Vector3 p3 = baseCenter + rot * new Vector3(hw, 0f, -hd);
            Vector3 p4 = baseCenter + rot * new Vector3(hw, 0f, hd);
            Vector3 p5 = baseCenter + rot * new Vector3(-hw, 0f, hd);
            float slope = Mathf.Sqrt(hd * hd + height * height);
            Vector2 uvMax = new Vector2(width / 3f, slope / 3f);
            AddQuad(sub, p0, p1, p2, p3, Vector2.zero, uvMax);   // front slope
            AddQuad(sub, p4, p2, p1, p5, Vector2.zero, uvMax);   // back slope
            int g = gableSub >= 0 ? gableSub : sub;
            AddTriangle(g, p5, p1, p0);                           // left gable
            AddTriangle(g, p3, p2, p4);                           // right gable
        }

        /// <summary>Flat upward-facing disc.</summary>
        public void AddDisc(int sub, Vector3 center, float radius, int segments, float uvScale)
        {
            int c = AddVertex(center, Vector3.up, new Vector2(0f, 0f));
            int ring = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 p = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                float s = uvScale > 0f ? 1f / uvScale : 1f / radius;
                AddVertex(p, Vector3.up, new Vector2((p.x - center.x) * s, (p.z - center.z) * s));
            }
            for (int i = 0; i < segments; i++) AddTriangleIndices(sub, c, ring + i + 1, ring + i);
        }

        public Mesh ToMesh(string name, bool recalculateNormals = false)
        {
            var m = new Mesh();
            m.name = name;
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.subMeshCount = subs.Length;
            for (int i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i);
            if (recalculateNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Creates a GameObject with MeshFilter + MeshRenderer from this builder.</summary>
        public GameObject ToGameObject(string name, Transform parent, Material[] materials, bool castShadows, bool recalculateNormals = false)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = ToMesh(name, recalculateNormals);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return go;
        }
    }
}
