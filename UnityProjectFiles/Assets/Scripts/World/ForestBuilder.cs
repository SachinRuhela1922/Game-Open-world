using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds a large dedicated pine forest across the separate Western/Northwestern region
    /// by reusing and repeating clean tree clusters from pine_forest.glb and individual ponderosa
    /// trees + fallen logs from pine_forest_at_sunset.glb along winding forest roads.
    /// </summary>
    public static class ForestBuilder
    {
        struct TreeProto
        {
            public GameObject template;
            public float approxRadius;
        }

        public static void Build(WorldGenerator w, Transform parent, System.Random rng)
        {
            var root = new GameObject("WesternPineForest").transform;
            root.SetParent(parent, false);

            var protoRoot = new GameObject("ForestPrototypes");
            protoRoot.transform.SetParent(root, false);
            protoRoot.SetActive(false);

            TreeProto clusterProto = ExtractClusterProto(protoRoot.transform);
            List<TreeProto> treeProtos = new List<TreeProto>();
            List<TreeProto> logProtos = new List<TreeProto>();
            ExtractSunsetProtos(protoRoot.transform, treeProtos, logProtos);

            var placedTrees = new List<Vector2>(280);

            // 1. Place large multi-tree pine clusters in deeper interior forest clearings (away from roads & steep cliffs)
            if (clusterProto.template != null)
            {
                int clusterTarget = GameSettings.Quality == 0 ? 10 : 18;
                int placedClusters = 0;
                for (int attempt = 0; attempt < 420 && placedClusters < clusterTarget; attempt++)
                {
                    float x = Mathf.Lerp(-605f, -155f, (float)rng.NextDouble());
                    float z = Mathf.Lerp(-35f, 585f, (float)rng.NextDouble());
                    if (!w.IsInForestZone(x, z, -24f)) continue;
                    if (w.IsInLake(x, z, 36f)) continue;
                    if (w.IsNearInterchange(x, z, 90f) || w.IsNearSignal(x, z, 55f)) continue;
                    if (w.RoadIndex != null && w.RoadIndex.EdgeDistance(x, z, 12f) < 34f) continue;

                    float hC = w.SampleHeight(x, z);
                    if (hC < WorldGenerator.WaterLevel + 1.5f) continue;

                    float scale = 1.35f + (float)rng.NextDouble() * 0.45f;
                    float spanCheck = 20f * scale;
                    float h1 = w.SampleHeight(x - spanCheck, z - spanCheck);
                    float h2 = w.SampleHeight(x + spanCheck, z - spanCheck);
                    float h3 = w.SampleHeight(x - spanCheck, z + spanCheck);
                    float h4 = w.SampleHeight(x + spanCheck, z + spanCheck);
                    float minH = Mathf.Min(Mathf.Min(h1, h2), Mathf.Min(h3, h4));
                    float maxH = Mathf.Max(Mathf.Max(h1, h2), Mathf.Max(h3, h4));
                    if (maxH - minH > 2.8f) continue;

                    if (TooClose(placedTrees, x, z, 42f)) continue;

                    GameObject g = Object.Instantiate(clusterProto.template, root, false);
                    g.name = "PineCluster_" + placedClusters;
                    g.transform.position = new Vector3(x, Mathf.Lerp(minH, hC, 0.45f) - 0.15f, z);
                    g.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    g.transform.localScale = Vector3.one * scale;
                    g.SetActive(true);
                    placedTrees.Add(new Vector2(x, z));
                    placedClusters++;
                }
            }

            // 2. Scatter individual Ponderosa / Florasynth trees densely all across the forest & along winding forest roads
            if (treeProtos.Count > 0)
            {
                int treeTarget = GameSettings.Quality == 0 ? 130 : (GameSettings.Quality == 1 ? 200 : 250);
                int placed = 0;
                for (int attempt = 0; attempt < 3500 && placed < treeTarget; attempt++)
                {
                    float x = Mathf.Lerp(-625f, -125f, (float)rng.NextDouble());
                    float z = Mathf.Lerp(-55f, 605f, (float)rng.NextDouble());
                    if (!w.IsInForestZone(x, z, 0f)) continue;
                    if (w.IsInLake(x, z, 11f)) continue;
                    if (w.IsNearInterchange(x, z, 68f) || w.IsNearSignal(x, z, 34f)) continue;
                    if (w.IsNearVilla(x, z, 12f) || w.IsInDowntownPlaza(x, z, 8f)) continue;

                    float roadClear = w.RoadIndex != null ? w.RoadIndex.EdgeDistance(x, z, 12f) : 99f;
                    if (roadClear < 4.5f) continue;

                    float y = w.SampleHeight(x, z);
                    if (y < WorldGenerator.WaterLevel + 0.8f) continue;
                    if (w.SlopeDegrees(x, z) > 28f) continue;
                    if (TooClose(placedTrees, x, z, 10.5f)) continue;

                    TreeProto tp = treeProtos[rng.Next(treeProtos.Count)];
                    float scale = 1.15f + (float)rng.NextDouble() * 0.55f;
                    GameObject tree = Object.Instantiate(tp.template, root, false);
                    tree.name = "ForestTree_" + placed;
                    tree.transform.position = new Vector3(x, y, z);
                    tree.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    tree.transform.localScale = Vector3.one * scale;
                    tree.SetActive(true);

                    // Lightweight trunk collider for realistic driving collisions without mesh-collider lag
                    var col = tree.AddComponent<CapsuleCollider>();
                    col.center = new Vector3(0f, 4.5f, 0f);
                    col.radius = 0.55f;
                    col.height = 9.0f;

                    placedTrees.Add(new Vector2(x, z));
                    placed++;
                }
            }

            // 3. Scatter fallen forest logs along forest ground
            if (logProtos.Count > 0)
            {
                int logTarget = GameSettings.Quality == 0 ? 18 : 38;
                int placedLogs = 0;
                for (int attempt = 0; attempt < 500 && placedLogs < logTarget; attempt++)
                {
                    float x = Mathf.Lerp(-615f, -135f, (float)rng.NextDouble());
                    float z = Mathf.Lerp(-45f, 595f, (float)rng.NextDouble());
                    if (!w.IsInForestZone(x, z, -4f)) continue;
                    if (w.IsInLake(x, z, 12f)) continue;
                    if (w.RoadIndex != null && w.RoadIndex.EdgeDistance(x, z, 12f) < 6.0f) continue;

                    float y = w.SampleHeight(x, z);
                    if (y < WorldGenerator.WaterLevel + 0.8f || w.SlopeDegrees(x, z) > 18f) continue;

                    TreeProto lp = logProtos[rng.Next(logProtos.Count)];
                    GameObject log = Object.Instantiate(lp.template, root, false);
                    log.name = "ForestLog_" + placedLogs;
                    log.transform.position = new Vector3(x, y + 0.05f, z);
                    log.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    log.transform.localScale = Vector3.one * (1.0f + (float)rng.NextDouble() * 0.45f);
                    log.SetActive(true);
                    placedLogs++;
                }
            }
        }

        static bool TooClose(List<Vector2> pts, float x, float z, float minDist)
        {
            float md2 = minDist * minDist;
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = x - pts[i].x, dz = z - pts[i].y;
                if (dx * dx + dz * dz < md2) return true;
            }
            return false;
        }

        static TreeProto ExtractClusterProto(Transform protoRoot)
        {
            GameObject prefab = Resources.Load<GameObject>("pine_forest");
            if (prefab == null) return default(TreeProto);

            GameObject temp = Object.Instantiate(prefab, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            Physics.SyncTransforms();

            Transform grp = temp.transform;
            while (grp.childCount == 1 && grp.GetComponent<Renderer>() == null)
                grp = grp.GetChild(0);

            Transform pineCluster = null;
            for (int i = 0; i < grp.childCount; i++)
            {
                Transform c = grp.GetChild(i);
                // Extract only the pure pine trees mesh (pine1_0), discarding the ground slab and giant background cube
                if (c.name.ToLowerInvariant().Contains("pine"))
                {
                    pineCluster = c;
                    break;
                }
            }

            if (pineCluster == null)
            {
                Object.Destroy(temp);
                return default(TreeProto);
            }

            var wrap = new GameObject("Proto_PineCluster").transform;
            wrap.SetParent(protoRoot, false);
            wrap.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var holder = new GameObject("Holder").transform;
            holder.SetParent(wrap, false);
            pineCluster.SetParent(holder, true);
            Physics.SyncTransforms();

            Bounds b = MeasureBounds(pineCluster.gameObject);
            holder.localPosition = new Vector3(-b.center.x, -b.min.y - 0.15f, -b.center.z);
            Layers.SetLayerRecursive(wrap.gameObject, Layers.Default);

            Object.Destroy(temp);
            return new TreeProto { template = wrap.gameObject, approxRadius = Mathf.Max(b.size.x, b.size.z) * 0.5f };
        }

        static void ExtractSunsetProtos(Transform protoRoot, List<TreeProto> trees, List<TreeProto> logs)
        {
            GameObject prefab = Resources.Load<GameObject>("pine_forest_at_sunset");
            if (prefab == null) return;

            GameObject temp = Object.Instantiate(prefab, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            Physics.SyncTransforms();

            Transform grp = temp.transform;
            while (grp.childCount == 1 && grp.GetComponent<Renderer>() == null)
                grp = grp.GetChild(0);

            // Pair each *_branches_* child with its matching *_foliage_* sibling up to 7 distinct tree models
            int n = grp.childCount;
            var children = new Transform[n];
            for (int i = 0; i < n; i++) children[i] = grp.GetChild(i);

            for (int i = 0; i < n; i++)
            {
                Transform br = children[i];
                if (br == null) continue;
                string low = br.name.ToLowerInvariant();

                if (low.Contains("branches") && trees.Count < 8)
                {
                    int idxPos = low.IndexOf("_branches");
                    string prefix = idxPos > 0 ? low.Substring(0, idxPos) : low;

                    Transform fol = null;
                    for (int j = i + 1; j < Mathf.Min(n, i + 4); j++)
                    {
                        if (children[j] != null && children[j].name.ToLowerInvariant().StartsWith(prefix) && children[j].name.ToLowerInvariant().Contains("foliage"))
                        {
                            fol = children[j];
                            break;
                        }
                    }

                    var wrap = new GameObject("Proto_Tree_" + trees.Count).transform;
                    wrap.SetParent(protoRoot, false);
                    wrap.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                    var holder = new GameObject("Holder").transform;
                    holder.SetParent(wrap, false);
                    br.SetParent(holder, true);
                    if (fol != null) fol.SetParent(holder, true);
                    Physics.SyncTransforms();

                    Bounds b = MeasureBounds(holder.gameObject);
                    // Embed base 0.25m into soil so hillside trunks never float
                    holder.localPosition = new Vector3(-b.center.x, -b.min.y - 0.25f, -b.center.z);
                    Layers.SetLayerRecursive(wrap.gameObject, Layers.Default);
                    trees.Add(new TreeProto { template = wrap.gameObject, approxRadius = Mathf.Max(b.size.x, b.size.z) * 0.5f });
                }
                else if (low.StartsWith("log") && logs.Count < 5)
                {
                    var wrap = new GameObject("Proto_Log_" + logs.Count).transform;
                    wrap.SetParent(protoRoot, false);
                    wrap.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                    var holder = new GameObject("Holder").transform;
                    holder.SetParent(wrap, false);
                    br.SetParent(holder, true);
                    Physics.SyncTransforms();

                    Bounds b = MeasureBounds(holder.gameObject);
                    holder.localPosition = new Vector3(-b.center.x, -b.min.y - 0.08f, -b.center.z);
                    Layers.SetLayerRecursive(wrap.gameObject, Layers.Default);
                    logs.Add(new TreeProto { template = wrap.gameObject, approxRadius = Mathf.Max(b.size.x, b.size.z) * 0.5f });
                }
            }

            Object.Destroy(temp);
        }

        static Bounds MeasureBounds(GameObject go)
        {
            Bounds b = new Bounds();
            bool hasB = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasB) { b = r.bounds; hasB = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }
    }
}
