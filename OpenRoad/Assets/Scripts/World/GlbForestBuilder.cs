using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds the forests (huge western Blackwood Forest + the central Pine Ridge forest) from the
    /// user's GLB trees in Resources/pine_forest_at_sunset.glb (Florasynth ponderosa trees, ponderosa
    /// pine saplings used as trees and undergrowth, fallen logs).
    ///
    /// Performance: every GLB tree becomes a prototype with three levels of detail, drawn with GPU
    /// instancing in small chunks:
    ///   LOD0 - the original GLB meshes (near the camera, casts shadows)
    ///   LOD1 - the same tree auto-simplified (bark vertex-clustered, foliage cards thinned)
    ///   LOD2 - an impostor: two crossed cards textured with a render of the GLB tree, made at load time
    /// </summary>
    public static class GlbForestBuilder
    {
        const float ChunkSize = 40f;

        enum Kind { Tree, Bush, Log }

        class Source
        {
            public string name;
            public Kind kind;
            public Mesh lod0;
            public Material[] mats;
            public float height;
            public Bounds bounds;
            public int tris;
        }

        public static void Build(WorldGenerator w, Transform parent, System.Random rng)
        {
            var root = new GameObject("GlbForest");
            root.transform.SetParent(parent, false);
            w.BigForestTrees.Clear();

            List<GlbForestRenderer.Proto> protos = null;
            if (Application.isMobilePlatform) protos = LoadBakedPrototypes();
            if (protos == null) protos = CreatePrototypesFromGlb();
            var big = new List<int>();
            var medium = new List<int>();
            var bushes = new List<int>();
            var logs = new List<int>();
            for (int idx = 0; idx < protos.Count; idx++)
            {
                GlbForestRenderer.Proto p = protos[idx];
                if (p.isLog) logs.Add(idx);
                else if (p.isBush) bushes.Add(idx);
                else if (p.height >= 9f) big.Add(idx);
                else medium.Add(idx);
            }
            if (big.Count + medium.Count == 0)
            {
                Debug.LogWarning("[Open World Driver] No GLB trees found in Resources/pine_forest_at_sunset - forest skipped.");
                return;
            }
            Debug.Log("[Open World Driver] GLB forest prototypes: big=" + big.Count + " medium=" + medium.Count + " bushes=" + bushes.Count + " logs=" + logs.Count);

            int q = GameSettings.Quality;
            bool mobile = Application.isMobilePlatform;
            float spacing = mobile ? 14.5f : (q == 0 ? 11.5f : (q == 1 ? 9.5f : 8.5f));

            var chunks = new Dictionary<long, GlbForestRenderer.Chunk>();
            var colliderHosts = new Dictionary<long, GameObject>();
            var collRoot = new GameObject("TreeTrunkColliders").transform;
            collRoot.SetParent(root.transform, false);

            // Blackwood (x -2250..-665) and the Pinecrest wilderness further west, up to the coast
            float xMin = -3560f, xMax = 0f;
            float zMin = -2250f, zMax = 2620f;
            int placedTrees = 0, placedBushes = 0, placedLogs = 0;

            for (float gz = zMin; gz < zMax; gz += spacing)
            {
                for (float gx = xMin; gx < xMax; gx += spacing)
                {
                    float x = gx + ((float)rng.NextDouble() - 0.5f) * spacing * 0.9f;
                    float z = gz + ((float)rng.NextDouble() - 0.5f) * spacing * 0.9f;
                    double roll = rng.NextDouble();
                    double roll2 = rng.NextDouble();

                    bool bigForest = w.IsInBigForest(x, z, 0f);
                    bool pineRidge = !bigForest && w.IsInForestZone(x, z, 0f);
                    bool wilderness = !bigForest && !pineRidge && WorldLayout.OuterForestness(x, z) > 0.35f;
                    if (!bigForest && !pineRidge && !wilderness) continue;
                    if (wilderness)
                    {
                        // Thinner than Blackwood, nothing inside the town, a sandy strip along the shore
                        if (roll > 0.5 || WorldLayout.CityAt(x, z, 22f) != null || WorldLayout.CoastDistance(x, z) < 70f) continue;
                    }

                    // Natural clearings, and a thinner forest edge toward the old outer ring
                    float clearing = Mathf.PerlinNoise(x * 0.006f + 411f, z * 0.006f + 87f);
                    if (clearing < 0.22f) continue;
                    if (bigForest && roll > 0.4 + 0.6 * Mathf.InverseLerp(WorldGenerator.BigForestEastEdge, WorldGenerator.BigForestEastEdge - 90f, x)) continue;

                    if (w.IsInLake(x, z, 6f)) continue;
                    if (WorldLayout.RailDistance(x, z) < 12f) continue; // the metro viaduct passes above
                    float roadEdge = w.RoadIndex != null ? w.RoadIndex.EdgeDistance(x, z, 14f) : 99f;
                    if (roadEdge < 5f) continue;
                    if (w.IsNearSignal(x, z, 32f) || w.IsNearInterchange(x, z, 70f)) continue;
                    if (w.IsNearVilla(x, z, 12f) || w.IsInDowntownPlaza(x, z, 8f) || w.IsInColony(x, z, 8f)) continue;
                    if (WorldLayout.InArmyBase(x, z, 40f)) continue;

                    float y = w.SampleHeight(x, z);
                    if (y < WorldGenerator.WaterLevel + 0.9f || y > 175f) continue;
                    float slope = w.SlopeDegrees(x, z);
                    if (slope > 34f) continue;

                    // Tree: 30% big Florasynth ponderosa, the rest scaled-up ponderosa pines
                    int pi;
                    float scale;
                    if (big.Count > 0 && (medium.Count == 0 || roll2 < 0.3))
                    {
                        pi = big[rng.Next(big.Count)];
                        scale = 0.95f + (float)rng.NextDouble() * 0.4f;
                    }
                    else
                    {
                        pi = medium[rng.Next(medium.Count)];
                        float target = 9.5f + (float)rng.NextDouble() * 5.5f;
                        scale = target / Mathf.Max(1f, protos[pi].height);
                    }
                    AddInstance(chunks, protos, pi, x, y, z, scale, slope, rng);
                    w.BigForestTrees.Add(new Vector2(x, z));
                    AddTrunkCollider(colliderHosts, collRoot, x, y, z, protos[pi].trunkRadius * scale);
                    placedTrees++;

                    // Undergrowth bush beside some trees
                    if (bushes.Count > 0 && rng.NextDouble() < (q == 0 ? 0.25 : 0.45))
                    {
                        float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
                        float bx = x + Mathf.Cos(a) * spacing * 0.45f, bz = z + Mathf.Sin(a) * spacing * 0.45f;
                        if (!w.IsInLake(bx, bz, 4f) && (w.RoadIndex == null || w.RoadIndex.EdgeDistance(bx, bz, 8f) > 3f))
                        {
                            float by = w.SampleHeight(bx, bz);
                            AddInstance(chunks, protos, bushes[rng.Next(bushes.Count)], bx, by, bz, 0.9f + (float)rng.NextDouble() * 0.7f, slope, rng);
                            placedBushes++;
                        }
                    }

                    // Occasional fallen log
                    if (logs.Count > 0 && rng.NextDouble() < 0.035 && slope < 18f)
                    {
                        float lx = x + spacing * 0.5f, lz = z - spacing * 0.3f;
                        if (!w.IsInLake(lx, lz, 4f) && (w.RoadIndex == null || w.RoadIndex.EdgeDistance(lx, lz, 10f) > 5f))
                        {
                            AddInstance(chunks, protos, logs[rng.Next(logs.Count)], lx, w.SampleHeight(lx, lz) + 0.05f, lz, 1f + (float)rng.NextDouble() * 0.4f, 0f, rng);
                            placedLogs++;
                        }
                    }
                }
            }

            var renderer = root.AddComponent<GlbForestRenderer>();
            renderer.Init(protos.ToArray(), new List<GlbForestRenderer.Chunk>(chunks.Values).ToArray());
            Debug.Log("[Open World Driver] GLB forest: " + placedTrees + " trees, " + placedBushes + " bushes, " + placedLogs + " logs in " + chunks.Count + " chunks.");
        }

        static void AddInstance(Dictionary<long, GlbForestRenderer.Chunk> chunks, List<GlbForestRenderer.Proto> protos, int pi,
            float x, float y, float z, float scale, float slope, System.Random rng)
        {
            GlbForestRenderer.Proto p = protos[pi];
            float sink = p.isLog ? 0f : 0.2f + slope * 0.03f;
            float sxz = scale * (0.92f + (float)rng.NextDouble() * 0.16f);
            Quaternion rot = Quaternion.Euler(((float)rng.NextDouble() - 0.5f) * 4f, (float)rng.NextDouble() * 360f, ((float)rng.NextDouble() - 0.5f) * 4f);
            Matrix4x4 m = Matrix4x4.TRS(new Vector3(x, y - sink, z), rot, new Vector3(sxz, scale, sxz));

            long key = ((long)Mathf.FloorToInt(x / ChunkSize) << 32) ^ (uint)Mathf.FloorToInt(z / ChunkSize);
            GlbForestRenderer.Chunk ch;
            if (!chunks.TryGetValue(key, out ch))
            {
                ch = new GlbForestRenderer.Chunk();
                ch.bounds = new Bounds(new Vector3(x, y, z), Vector3.one);
                chunks[key] = ch;
            }
            ch.protoIndex.Add(pi);
            ch.matrices.Add(m);
            float r = p.radius * sxz;
            ch.bounds.Encapsulate(new Bounds(new Vector3(x, y + p.height * scale * 0.5f, z), new Vector3(r * 2f, p.height * scale, r * 2f)));
        }

        static void AddTrunkCollider(Dictionary<long, GameObject> hosts, Transform root, float x, float y, float z, float radius)
        {
            long key = ((long)Mathf.FloorToInt(x / 128f) << 32) ^ (uint)Mathf.FloorToInt(z / 128f);
            GameObject host;
            if (!hosts.TryGetValue(key, out host))
            {
                host = new GameObject("Trunks");
                host.transform.SetParent(root, false);
                host.layer = Layers.Default;
                host.isStatic = true;
                hosts[key] = host;
            }
            var col = host.AddComponent<CapsuleCollider>();
            col.center = new Vector3(x, y + 2.6f, z);
            col.radius = Mathf.Clamp(radius, 0.18f, 0.7f);
            col.height = 5.2f;
        }

        // ------------------------------------------------------------------ prototypes

        /// <summary>Builds the tree prototypes from the forest GLB (reads meshes, simplifies, renders impostors). Also used by the editor baker.</summary>
        public static List<GlbForestRenderer.Proto> CreatePrototypesFromGlb()
        {
            var protos = new List<GlbForestRenderer.Proto>();
            foreach (Source s in ExtractSources()) protos.Add(MakeProto(s));
            return protos;
        }

        /// <summary>Phone path: prototypes pre-baked by the editor (Resources/Mobile/ForestBake). Null if missing.</summary>
        static List<GlbForestRenderer.Proto> LoadBakedPrototypes()
        {
            var data = Resources.Load<ForestBakeData>(ModelLoader.MobilePrefix + "ForestBake");
            if (data == null || data.entries == null || data.entries.Length == 0) return null;
            var protos = new List<GlbForestRenderer.Proto>();
            foreach (ForestBakeData.Entry e in data.entries)
            {
                if (e.lod0 == null) continue;
                protos.Add(new GlbForestRenderer.Proto
                {
                    name = e.name,
                    lod0 = e.lod0,
                    lod1 = e.lod1,
                    lod2 = e.lod2,
                    mats = new[] { e.bark, e.leaves },
                    impostorMat = e.impostor,
                    height = e.height,
                    radius = e.radius,
                    trunkRadius = e.trunkRadius,
                    isBush = e.kind == 1,
                    isLog = e.kind == 2,
                });
            }
            Debug.Log("[Open World Driver] Using pre-baked mobile forest (" + protos.Count + " prototypes).");
            return protos.Count > 0 ? protos : null;
        }

        public static void ClearMaterialCache()
        {
            matCache.Clear();
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        // ------------------------------------------------------------------ GLB extraction

        static List<Source> ExtractSources()
        {
            var result = new List<Source>();
            GameObject prefab = Resources.Load<GameObject>("pine_forest_at_sunset");
            if (prefab == null) return result;

            GameObject temp = Object.Instantiate(prefab, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            foreach (Camera c in temp.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (Light l in temp.GetComponentsInChildren<Light>(true)) l.enabled = false;
            Transform grp = temp.transform;
            while (grp.childCount == 1 && grp.GetComponent<Renderer>() == null) grp = grp.GetChild(0);

            var children = new List<Transform>();
            for (int i = 0; i < grp.childCount; i++) children.Add(grp.GetChild(i));

            var candidates = new List<Source>();
            foreach (Transform br in children)
            {
                string low = br.name.ToLowerInvariant();
                if (low.Contains("branches"))
                {
                    string prefix = low.Substring(0, low.IndexOf("_branches"));
                    Transform fol = null;
                    foreach (Transform c in children)
                    {
                        string cl = c.name.ToLowerInvariant();
                        if (cl.Contains("foliage") && cl.StartsWith(prefix + "_")) { fol = c; break; }
                    }
                    if (fol == null) continue; // bare branches without needles
                    Source s = Bake(br.name, br, fol);
                    if (s != null) candidates.Add(s);
                }
                else if (low.StartsWith("log"))
                {
                    Source s = Bake(br.name, br, null);
                    if (s != null) { s.kind = Kind.Log; result.Add(s); }
                }
            }
            Kill(temp);

            // Pick a varied but affordable set: all big trees, the 8 tallest pines, 4 small ones as bushes
            candidates.Sort((a, b) => b.height.CompareTo(a.height));
            int mediumCount = 0, bushCount = 0;
            foreach (Source s in candidates)
            {
                if (s.height >= 9f) { s.kind = Kind.Tree; result.Add(s); }
                else if (s.height >= 4.6f && mediumCount < 8 && s.tris < 22000) { s.kind = Kind.Tree; result.Add(s); mediumCount++; }
                else if (s.height < 4.6f && s.height > 2.2f && bushCount < 4 && s.tris < 9000) { s.kind = Kind.Bush; result.Add(s); bushCount++; }
            }
            int logsKept = 0;
            result.RemoveAll(s => s.kind == Kind.Log && ++logsKept > 3);
            return result;
        }

        /// <summary>Bakes the branch (+ foliage) meshes into one upright, base-centred mesh: submesh 0 bark, 1 foliage.</summary>
        static Source Bake(string name, Transform bark, Transform foliage)
        {
            var parts = new List<KeyValuePair<MeshFilter, int>>();
            foreach (MeshFilter mf in bark.GetComponentsInChildren<MeshFilter>(true)) parts.Add(new KeyValuePair<MeshFilter, int>(mf, 0));
            if (foliage != null)
                foreach (MeshFilter mf in foliage.GetComponentsInChildren<MeshFilter>(true)) parts.Add(new KeyValuePair<MeshFilter, int>(mf, 1));

            Bounds b = new Bounds();
            bool hasB = false;
            foreach (var kv in parts)
            {
                Renderer r = kv.Key.GetComponent<Renderer>();
                if (r == null || kv.Key.sharedMesh == null) continue;
                if (!hasB) { b = r.bounds; hasB = true; } else b.Encapsulate(r.bounds);
            }
            if (!hasB) return null;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var subs = new[] { new List<int>(), new List<int>() };
            var mats = new Material[2];
            Matrix4x4 center = Matrix4x4.Translate(new Vector3(-b.center.x, -b.min.y, -b.center.z));
            int tris = 0;
            foreach (var kv in parts)
            {
                Mesh m = kv.Key.sharedMesh;
                MeshRenderer mr = kv.Key.GetComponent<MeshRenderer>();
                if (m == null || mr == null || !m.isReadable) continue;
                Matrix4x4 toTree = center * kv.Key.transform.localToWorldMatrix;
                Vector3[] v = m.vertices;
                Vector3[] n = m.normals;
                Vector2[] uv = m.uv;
                int baseIdx = verts.Count;
                for (int i = 0; i < v.Length; i++)
                {
                    verts.Add(toTree.MultiplyPoint3x4(v[i]));
                    norms.Add(n != null && i < n.Length ? toTree.MultiplyVector(n[i]).normalized : Vector3.up);
                    uvs.Add(uv != null && i < uv.Length ? uv[i] : Vector2.zero);
                }
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    int[] t = m.GetTriangles(s);
                    for (int i = 0; i < t.Length; i++) subs[kv.Value].Add(baseIdx + t[i]);
                    tris += t.Length / 3;
                }
                if (mats[kv.Value] == null) mats[kv.Value] = mr.sharedMaterial;
            }
            if (verts.Count == 0) return null;

            var mesh = new Mesh();
            mesh.name = "GLB_" + name;
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(subs[0], 0);
            mesh.SetTriangles(subs[1], 1);
            mesh.RecalculateBounds();
            return new Source { name = name, kind = Kind.Tree, lod0 = mesh, mats = mats, height = b.size.y, bounds = mesh.bounds, tris = tris };
        }

        // ------------------------------------------------------------------ materials

        static readonly Dictionary<Material, Material> matCache = new Dictionary<Material, Material>();

        static Material ForestMaterial(Material src, bool foliage)
        {
            if (src == null) return null;
            Material m;
            if (matCache.TryGetValue(src, out m) && m != null) return m;
            Material baseMat = Resources.Load<Material>("Materials/OWD_Foliage");
            if (baseMat != null) m = new Material(baseMat);
            else
            {
                Shader sh = Shader.Find("OpenWorldDriver/FoliageCutout");
                m = sh != null ? new Material(sh) : new Material(src);
            }
            m.name = "Forest_" + src.name;
            m.mainTexture = GetTexture(src);
            m.color = GetColor(src);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", foliage ? 0.42f : 0.02f);
            m.enableInstancing = true;
            matCache[src] = m;
            return m;
        }

        static Texture GetTexture(Material m)
        {
            foreach (string p in new[] { "baseColorTexture", "_MainTex", "_BaseMap", "_BaseColorMap" })
            {
                if (!m.HasProperty(p)) continue;
                Texture t = m.GetTexture(p);
                if (t != null) return t;
            }
            return Texture2D.whiteTexture;
        }

        static Color GetColor(Material m)
        {
            foreach (string p in new[] { "baseColorFactor", "_Color", "_BaseColor" })
                if (m.HasProperty(p)) { Color c = m.GetColor(p); c.a = 1f; return c; }
            return Color.white;
        }

        // ------------------------------------------------------------------ LODs

        static GlbForestRenderer.Proto MakeProto(Source s)
        {
            Material bark = ForestMaterial(s.mats[0], false);
            Material leaves = ForestMaterial(s.mats[1] != null ? s.mats[1] : s.mats[0], s.mats[1] != null);
            var p = new GlbForestRenderer.Proto();
            p.name = s.name;
            p.height = s.bounds.size.y;
            p.radius = Mathf.Max(s.bounds.size.x, s.bounds.size.z) * 0.5f;
            p.trunkRadius = Mathf.Clamp(p.radius * 0.07f, 0.2f, 0.55f);
            p.isLog = s.kind == Kind.Log;
            p.isBush = s.kind == Kind.Bush;
            p.lod0 = s.lod0;
            p.mats = new[] { bark, leaves };
            foreach (Material m in p.mats)
                if (m != null && m.HasProperty("_SwayHeight")) m.SetFloat("_SwayHeight", 12f);

            if (s.kind == Kind.Bush) p.lod1 = Simplify(s.lod0, s.height);
            if (s.kind == Kind.Tree)
            {
                p.lod1 = Simplify(s.lod0, s.height);
                Texture2D tex = CaptureImpostor(s.lod0, p.mats, s.bounds);
                p.lod2 = ImpostorMesh(s.bounds);
                Material im = ForestMaterial(s.mats[1] != null ? s.mats[1] : s.mats[0], true);
                Material imp = new Material(im);
                imp.name = "Impostor_" + s.name;
                imp.mainTexture = tex;
                imp.color = new Color(1.12f, 1.12f, 1.12f, 1f);
                imp.SetFloat("_Cutoff", 0.38f);
                imp.SetFloat("_Sway", 0.5f);
                imp.enableInstancing = true;
                p.impostorMat = imp;
            }
            return p;
        }

        /// <summary>Far-LOD copy: bark is vertex-clustered (thin twigs vanish, trunk & limbs stay); 30% of foliage cards are kept, enlarged.</summary>
        static Mesh Simplify(Mesh src, float height)
        {
            Vector3[] v = src.vertices;
            Vector3[] n = src.normals;
            Vector2[] uv = src.uv;
            float cell = Mathf.Max(0.22f, height * 0.028f);

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var map = new Dictionary<Vector3Int, int>();
            var bark = new List<int>();
            int[] bt = src.GetTriangles(0);
            var remap = new int[v.Length];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            for (int i = 0; i < bt.Length; i += 3)
            {
                int a = Cluster(bt[i], v, n, uv, cell, map, remap, verts, norms, uvs);
                int b = Cluster(bt[i + 1], v, n, uv, cell, map, remap, verts, norms, uvs);
                int c = Cluster(bt[i + 2], v, n, uv, cell, map, remap, verts, norms, uvs);
                if (a == b || b == c || a == c) continue;
                bark.Add(a); bark.Add(b); bark.Add(c);
            }

            var leaves = new List<int>();
            int[] ft = src.subMeshCount > 1 ? src.GetTriangles(1) : new int[0];
            for (int i = 0, k = 0; i < ft.Length; i += 6, k++)
            {
                // Keep whole cards (pairs of triangles) - 4 out of every 10
                if (k % 10 > 3) continue;
                int end = Mathf.Min(i + 6, ft.Length);
                Vector3 cen = Vector3.zero;
                for (int j = i; j < end; j++) cen += v[ft[j]];
                cen /= (end - i);
                int baseIdx = verts.Count;
                for (int j = i; j < end; j++)
                {
                    verts.Add(cen + (v[ft[j]] - cen) * 1.45f);
                    norms.Add(n[ft[j]]);
                    uvs.Add(uv[ft[j]]);
                    leaves.Add(baseIdx + (j - i));
                }
            }

            var m = new Mesh();
            m.name = src.name + "_LOD1";
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.subMeshCount = 2;
            m.SetTriangles(bark, 0);
            m.SetTriangles(leaves, 1);
            m.RecalculateBounds();
            return m;
        }

        static int Cluster(int i, Vector3[] v, Vector3[] n, Vector2[] uv, float cell, Dictionary<Vector3Int, int> map, int[] remap,
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs)
        {
            if (remap[i] >= 0) return remap[i];
            Vector3 p = v[i];
            var key = new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            int idx;
            if (!map.TryGetValue(key, out idx))
            {
                idx = verts.Count;
                map[key] = idx;
                verts.Add(p);
                norms.Add(n != null && i < n.Length ? n[i] : Vector3.up);
                uvs.Add(uv != null && i < uv.Length ? uv[i] : Vector2.zero);
            }
            remap[i] = idx;
            return idx;
        }

        static Mesh ImpostorMesh(Bounds b)
        {
            float w = Mathf.Max(b.size.x, b.size.z) * 0.5f;
            float h = b.size.y;
            var mb = new MeshBuilder(1);
            for (int q = 0; q < 2; q++)
            {
                Vector3 r = q == 0 ? Vector3.right : Vector3.forward;
                int i0 = mb.AddVertex(-r * w, Vector3.up, new Vector2(0f, 0f));
                int i1 = mb.AddVertex(-r * w + Vector3.up * h, Vector3.up, new Vector2(0f, 1f));
                int i2 = mb.AddVertex(r * w + Vector3.up * h, Vector3.up, new Vector2(1f, 1f));
                int i3 = mb.AddVertex(r * w, Vector3.up, new Vector2(1f, 0f));
                mb.AddTriangleIndices(0, i0, i1, i2);
                mb.AddTriangleIndices(0, i0, i2, i3);
            }
            Mesh m = mb.ToMesh("ForestImpostor");
            m.subMeshCount = 1;
            return m;
        }

        /// <summary>Renders the GLB tree from the side (on black and on white to recover alpha) into an impostor texture.</summary>
        static Texture2D CaptureImpostor(Mesh mesh, Material[] mats, Bounds b)
        {
            const int layer = 31;
            const int W = 256, H = 512;
            Vector3 origin = new Vector3(0f, -4000f, 0f);

            var go = new GameObject("ImpostorCapture");
            go.layer = layer;
            go.transform.position = origin;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            var camGo = new GameObject("ImpostorCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            float halfW = Mathf.Max(b.size.x, b.size.z) * 0.5f;
            cam.orthographicSize = Mathf.Max(b.size.y * 0.5f, halfW * H / (float)W);
            cam.aspect = W / (float)H;
            cam.cullingMask = 1 << layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            Vector3 c = origin + new Vector3(0f, cam.orthographicSize, 0f);
            camGo.transform.SetPositionAndRotation(c - Vector3.forward * 60f, Quaternion.identity);

            // Neutral lighting: one light from the camera, others off, no fog
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            var wasOn = new bool[lights.Length];
            for (int i = 0; i < lights.Length; i++) { wasOn[i] = lights[i].enabled; lights[i].enabled = false; }
            var lightGo = new GameObject("ImpostorLight");
            var lt = lightGo.AddComponent<Light>();
            lt.type = LightType.Directional;
            lt.intensity = 0.95f;
            lt.color = Color.white;
            lt.shadows = LightShadows.None;
            lt.cullingMask = 1 << layer;
            lightGo.transform.rotation = Quaternion.Euler(25f, 15f, 0f);
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;

            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            Color[] black = RenderTo(cam, rt, Color.black, W, H);
            Color[] white = RenderTo(cam, rt, Color.white, W, H);

            RenderSettings.fog = fog;
            for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lights[i].enabled = wasOn[i];
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Kill(lightGo);
            Kill(camGo);
            Kill(go);

            var px = new Color[W * H];
            Color avg = Color.black;
            int opaque = 0;
            for (int i = 0; i < px.Length; i++)
            {
                Color k = black[i], wcol = white[i];
                float a = 1f - ((wcol.r - k.r) + (wcol.g - k.g) + (wcol.b - k.b)) / 3f;
                a = Mathf.Clamp01(a);
                Color col = a > 0.01f ? new Color(k.r / a, k.g / a, k.b / a, a) : new Color(0f, 0f, 0f, 0f);
                px[i] = col;
                if (a > 0.5f) { avg += col; opaque++; }
            }
            // Fill transparent texels with the average colour so mipmaps do not get dark halos
            if (opaque > 0) avg /= opaque;
            for (int i = 0; i < px.Length; i++)
                if (px[i].a < 0.5f) px[i] = new Color(avg.r, avg.g, avg.b, px[i].a);

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }

        static Color[] RenderTo(Camera cam, RenderTexture rt, Color bg, int w, int h)
        {
            cam.backgroundColor = bg;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply(false);
            RenderTexture.active = prev;
            Color[] c = t.GetPixels();
            Kill(t);
            return c;
        }
    }

    /// <summary>
    /// Draws all forest instances with GPU instancing. Each frame the visible chunks are sorted into
    /// per-prototype, per-LOD buckets, so the whole forest costs only a few dozen draw calls.
    /// </summary>
    public class GlbForestRenderer : MonoBehaviour
    {
        public class Proto
        {
            public string name;
            public Mesh lod0, lod1, lod2;
            public Material[] mats;
            public Material impostorMat;
            public float height, radius, trunkRadius;
            public bool isLog, isBush;
        }

        public class Chunk
        {
            public Bounds bounds;
            public readonly List<int> protoIndex = new List<int>();
            public readonly List<Matrix4x4> matrices = new List<Matrix4x4>();
        }

        Proto[] protos;
        Chunk[] chunks;
        List<Matrix4x4>[,] buckets;
        readonly Plane[] planes = new Plane[6];
        const int Batch = 1023;

        public int InstanceCount { get; private set; }
        public readonly int[] LastLodCounts = new int[3];
        public int LastTriangles;

        public void Init(Proto[] p, Chunk[] c)
        {
            protos = p;
            chunks = c;
            buckets = new List<Matrix4x4>[p.Length, 3];
            for (int i = 0; i < p.Length; i++)
                for (int l = 0; l < 3; l++) buckets[i, l] = new List<Matrix4x4>(256);
            int n = 0;
            foreach (Chunk ch in c) n += ch.matrices.Count;
            InstanceCount = n;
        }

        void Update()
        {
            if (chunks == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            int q = GameSettings.Quality;
            bool mobile = Application.isMobilePlatform;
            float lod0D = mobile ? 22f : (q == 0 ? 24f : (q == 1 ? 32f : 48f));
            float lod1D = mobile ? 55f : (q == 0 ? 60f : (q == 1 ? 75f : 110f));
            float maxD = GameSettings.DrawDistance + 100f;
            float bushD = q == 0 ? 60f : 85f;
            float logD = 110f;

            Vector3 cp = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int i = 0; i < protos.Length; i++)
                for (int l = 0; l < 3; l++) buckets[i, l].Clear();

            for (int c = 0; c < chunks.Length; c++)
            {
                Chunk ch = chunks[c];
                float d = Mathf.Sqrt(ch.bounds.SqrDistance(cp));
                if (d > maxD) continue;
                // Near chunks are kept even off-screen so their shadows still land in view
                if (d > lod0D && !GeometryUtility.TestPlanesAABB(planes, ch.bounds)) continue;
                int chunkLod = d < lod0D ? 0 : (d < lod1D ? 1 : 2);
                float near0 = lod0D * lod0D, near1 = lod1D * lod1D;
                List<int> pi = ch.protoIndex;
                List<Matrix4x4> mx = ch.matrices;
                for (int k = 0; k < pi.Count; k++)
                {
                    Proto p = protos[pi[k]];
                    if (p.isBush && d > bushD) continue;
                    if (p.isLog && d > logD) continue;
                    int l = chunkLod;
                    if (l < 2)
                    {
                        // Per-tree LOD for chunks close to the camera
                        Matrix4x4 m = mx[k];
                        float dx = m.m03 - cp.x, dy = m.m13 - cp.y, dz = m.m23 - cp.z;
                        float d2 = dx * dx + dy * dy + dz * dz;
                        l = d2 < near0 ? 0 : (d2 < near1 ? 1 : 2);
                    }
                    if (p.lod1 == null) l = 0;
                    else if (l == 2 && p.lod2 == null) l = 1;
                    buckets[pi[k], l].Add(mx[k]);
                }
            }

            bool shadows = GameSettings.Shadows && q > 0;
            LastLodCounts[0] = LastLodCounts[1] = LastLodCounts[2] = 0;
            LastTriangles = 0;
            var rp = new RenderParams();
            rp.layer = gameObject.layer;
            rp.receiveShadows = true;
            rp.worldBounds = new Bounds(cp, Vector3.one * (maxD * 2f + 200f));

            for (int i = 0; i < protos.Length; i++)
            {
                Proto p = protos[i];
                for (int l = 0; l < 3; l++)
                {
                    List<Matrix4x4> list = buckets[i, l];
                    if (list.Count == 0) continue;
                    Mesh mesh = l == 0 ? p.lod0 : (l == 1 ? p.lod1 : p.lod2);
                    LastLodCounts[l] += list.Count;
                    LastTriangles += list.Count * (int)(mesh.GetIndexCount(0) + (mesh.subMeshCount > 1 ? mesh.GetIndexCount(1) : 0)) / 3;
                    rp.shadowCastingMode = l == 0 && shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    int subCount = l == 2 ? 1 : mesh.subMeshCount;
                    for (int s = 0; s < subCount; s++)
                    {
                        Material m = l == 2 ? p.impostorMat : p.mats[Mathf.Min(s, p.mats.Length - 1)];
                        if (m == null || mesh.GetSubMesh(s).indexCount == 0) continue;
                        rp.material = m;
                        for (int start = 0; start < list.Count; start += Batch)
                            Graphics.RenderMeshInstanced(rp, mesh, s, list, Mathf.Min(Batch, list.Count - start), start);
                    }
                }
            }
        }
    }
}
