using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver.EditorTools
{
    /// <summary>
    /// The Tuscan villa GLB is ~7 million triangles in 260 meshes (436 MB). This bakes a game-ready
    /// version once: meshes merged per material, simplified with vertex clustering into a near LOD
    /// (visually identical) and a far LOD, wrapped in a LODGroup with a light collision mesh, saved as
    /// Resources/VillaOptimized.prefab. The source GLB is moved out of Resources so builds stay small.
    /// </summary>
    public static class VillaOptimizer
    {
        const string SourceInResources = "Assets/Resources/tuscan_villa_-_italian_villa.glb";
        const string SourceMoved = "Assets/Models/Source/tuscan_villa_-_italian_villa.glb";
        const string PrefabPath = "Assets/Resources/VillaOptimized.prefab";
        const string MeshDir = "Assets/Models/Villa";

        public static bool Exists { get { return File.Exists(PrefabPath); } }

        [MenuItem("Open World Driver/5. Rebuild Optimized Villa", false, 5)]
        public static void Rebuild()
        {
            if (File.Exists(PrefabPath)) AssetDatabase.DeleteAsset(PrefabPath);
            Build();
        }

        public static void EnsureBuilt()
        {
            if (!Exists) Build();
            MoveSourceOutOfResources();
        }

        static string SourcePath
        {
            get { return File.Exists(SourceInResources) ? SourceInResources : SourceMoved; }
        }

        static void MoveSourceOutOfResources()
        {
            if (!File.Exists(SourceInResources)) return;
            if (!AssetDatabase.IsValidFolder("Assets/Models/Source")) AssetDatabase.CreateFolder("Assets/Models", "Source");
            string err = AssetDatabase.MoveAsset(SourceInResources, SourceMoved);
            if (!string.IsNullOrEmpty(err)) Debug.LogWarning("[Open World Driver] Could not move villa GLB: " + err);
        }

        struct Key : System.IEquatable<Key>
        {
            public int x, y, z, u, v, n;
            public bool Equals(Key o) { return x == o.x && y == o.y && z == o.z && u == o.u && v == o.v && n == o.n; }
            public override int GetHashCode()
            {
                unchecked { return ((((x * 73856093) ^ (y * 19349663)) ^ (z * 83492791)) * 31 + u * 4271 + v * 7919) * 7 + n; }
            }
        }

        class Group
        {
            public Material mat;
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        static void Build()
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
            if (src == null) { Debug.LogWarning("[Open World Driver] Villa GLB not found - optimized villa skipped."); return; }
            if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Models", "Villa");
            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));

            // Same placement as the original runtime code: Z-up model turned upright, 38 m footprint, centred, floor at 0
            var pivot = new GameObject("VillaPivot").transform;
            var holder = new GameObject("Holder").transform;
            holder.SetParent(pivot, false);
            GameObject inst = Object.Instantiate(src, holder, false);
            inst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            Bounds b = new Bounds();
            bool hb = false;
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!hb) { b = r.bounds; hb = true; } else b.Encapsulate(r.bounds);
            }
            float scale = 38f / Mathf.Max(0.5f, Mathf.Max(b.size.x, b.size.z));
            float yOff = (b.min.y < -0.08f * b.size.y) ? 0f : -b.min.y * scale;
            holder.localScale = Vector3.one * scale;
            holder.localPosition = new Vector3(-b.center.x * scale, yOff, -b.center.z * scale);

            long srcTris = 0, near = 0, mid = 0, far = 0, col = 0;
            var nearGroups = new Dictionary<Material, Group>();
            var midGroups = new Dictionary<Material, Group>();
            var farGroups = new Dictionary<Material, Group>();
            var colGroup = new Group();
            foreach (MeshFilter mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh m = mf.sharedMesh;
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (m == null || mr == null || !mr.enabled || !m.isReadable) continue;
                Matrix4x4 toPivot = pivot.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Vector3[] v = m.vertices;
                Vector3[] n = m.normals;
                Vector2[] uv = m.uv;
                var pv = new Vector3[v.Length];
                var pn = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    pv[i] = toPivot.MultiplyPoint3x4(v[i]);
                    pn[i] = n != null && i < n.Length ? toPivot.MultiplyVector(n[i]).normalized : Vector3.up;
                }
                Material[] mats = mr.sharedMaterials;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    int[] tris = m.GetTriangles(s);
                    srcTris += tris.Length / 3;
                    Material mat = mats[Mathf.Min(s, mats.Length - 1)];
                    if (mat == null) continue;
                    near += Cluster(pv, pn, uv, tris, 0.04f, 6f, GetGroup(nearGroups, mat));
                    mid += Cluster(pv, pn, uv, tris, 0.09f, 0f, GetGroup(midGroups, mat));
                    far += Cluster(pv, pn, uv, tris, 0.45f, 0f, GetGroup(farGroups, mat));
                    col += Cluster(pv, pn, uv, tris, 0.35f, 0f, colGroup);
                }
            }
            Object.DestroyImmediate(pivot.gameObject);

            var root = new GameObject("VillaOptimized");
            GameObject lod0 = MakeRenderer(root.transform, "LOD0_Near", nearGroups, true);
            GameObject lod1 = MakeRenderer(root.transform, "LOD1_Mid", midGroups, false);
            GameObject lod2 = MakeRenderer(root.transform, "LOD2_Far", farGroups, false);
            var colGo = new GameObject("Collision");
            colGo.transform.SetParent(root.transform, false);
            Mesh colMesh = ToMesh("Villa_Collision", new List<Group> { colGroup });
            AssetDatabase.CreateAsset(colMesh, MeshDir + "/Villa_Collision.asset");
            colGo.AddComponent<MeshCollider>().sharedMesh = colMesh;

            var lg = root.AddComponent<LODGroup>();
            lg.SetLODs(new[]
            {
                new LOD(0.45f, lod0.GetComponentsInChildren<Renderer>()),
                new LOD(0.07f, lod1.GetComponentsInChildren<Renderer>()),
                new LOD(0.004f, lod2.GetComponentsInChildren<Renderer>()),
            });
            lg.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[Open World Driver] Optimized villa: source " + srcTris + " tris -> near " + near + ", mid " + mid + ", far " + far + ", collision " + col +
                      " (" + nearGroups.Count + " materials)");
        }

        static Group GetGroup(Dictionary<Material, Group> d, Material m)
        {
            Group g;
            if (!d.TryGetValue(m, out g)) { g = new Group { mat = m }; d[m] = g; }
            return g;
        }

        /// <summary>Vertex-clustering simplification (keeps UV seams and hard edges apart). Returns triangles kept.</summary>
        static int Cluster(Vector3[] v, Vector3[] n, Vector2[] uv, int[] tris, float cell, float uvQuant, Group g)
        {
            var map = new Dictionary<Key, int>();
            var remap = new Dictionary<int, int>();
            var seen = new HashSet<long>();
            int kept = 0;
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = Rep(tris[i], v, n, uv, cell, uvQuant, map, remap, g);
                int b = Rep(tris[i + 1], v, n, uv, cell, uvQuant, map, remap, g);
                int c = Rep(tris[i + 2], v, n, uv, cell, uvQuant, map, remap, g);
                if (a == b || b == c || a == c) continue;
                // drop exact duplicate triangles
                int lo = Mathf.Min(a, Mathf.Min(b, c)), hi = Mathf.Max(a, Mathf.Max(b, c)), mid = a + b + c - lo - hi;
                long h = ((long)lo * 73856093L) ^ ((long)mid * 19349663L) ^ ((long)hi * 83492791L);
                if (!seen.Add(h ^ ((long)a << 40))) continue;
                g.t.Add(a); g.t.Add(b); g.t.Add(c);
                kept++;
            }
            return kept;
        }

        static int Rep(int i, Vector3[] v, Vector3[] n, Vector2[] uv, float cell, float uvQuant, Dictionary<Key, int> map, Dictionary<int, int> remap, Group g)
        {
            int r;
            if (remap.TryGetValue(i, out r)) return r;
            Vector3 p = v[i];
            Vector3 nn = n[i];
            Vector2 t = uv != null && i < uv.Length ? uv[i] : Vector2.zero;
            var k = new Key { x = Mathf.FloorToInt(p.x / cell), y = Mathf.FloorToInt(p.y / cell), z = Mathf.FloorToInt(p.z / cell) };
            if (uvQuant > 0f)
            {
                k.u = Mathf.FloorToInt(t.x * uvQuant);
                k.v = Mathf.FloorToInt(t.y * uvQuant);
                float ax = Mathf.Abs(nn.x), ay = Mathf.Abs(nn.y), az = Mathf.Abs(nn.z);
                k.n = ax > ay && ax > az ? (nn.x > 0 ? 1 : 2) : (ay > az ? (nn.y > 0 ? 3 : 4) : (nn.z > 0 ? 5 : 6));
            }
            if (!map.TryGetValue(k, out r))
            {
                r = g.v.Count;
                map[k] = r;
                g.v.Add(p);
                g.n.Add(nn);
                g.uv.Add(t);
            }
            remap[i] = r;
            return r;
        }

        static GameObject MakeRenderer(Transform parent, string name, Dictionary<Material, Group> groups, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            // Split into chunks of <= 60 materials so each mesh stays manageable
            var list = new List<Group>(groups.Values);
            int part = 0;
            for (int start = 0; start < list.Count; start += 60, part++)
            {
                var slice = list.GetRange(start, Mathf.Min(60, list.Count - start));
                Mesh mesh = ToMesh("Villa_" + name + "_" + part, slice);
                AssetDatabase.CreateAsset(mesh, MeshDir + "/Villa_" + name + "_" + part + ".asset");
                var child = new GameObject(name + "_" + part);
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = child.AddComponent<MeshRenderer>();
                var mats = new Material[slice.Count];
                for (int i = 0; i < slice.Count; i++) mats[i] = slice[i].mat;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            return go;
        }

        static Mesh ToMesh(string name, List<Group> groups)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var subs = new List<List<int>>();
            foreach (Group g in groups)
            {
                int b = v.Count;
                v.AddRange(g.v); n.AddRange(g.n); uv.AddRange(g.uv);
                var t = new List<int>(g.t.Count);
                foreach (int i in g.t) t.Add(i + b);
                subs.Add(t);
            }
            var m = new Mesh();
            m.name = name;
            m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            m.RecalculateBounds();
            return m;
        }
    }
}
