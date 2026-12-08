using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Scatters realistic multi-faceted stone boulders and rock clusters across mountain slopes,
    /// lake shores, stream banks, and rocky outcrops, with colliders on larger boulders.
    /// </summary>
    public static class RockBuilder
    {
        const float ChunkSize = 256f;

        public static void Build(WorldGenerator w, Transform parent, System.Random rng)
        {
            var root = new GameObject("StonesAndRocks").transform;
            root.SetParent(parent, false);

            Material rockMat = MaterialLibrary.Lit("StoneRock", Color.white, TextureFactory.Rock(), 0.12f);
            int perSide = Mathf.CeilToInt(WorldGenerator.MapSize / ChunkSize);
            var builders = new MeshBuilder[perSide * perSide];
            var objects = new GameObject[perSide * perSide];

            int q = GameSettings.Quality;
            int rockClusters = q == 0 ? 1200 : (q == 1 ? 2000 : 2800); // the island is 4x the old map

            for (int i = 0, attempts = 0; i < rockClusters && attempts < rockClusters * 12; attempts++)
            {
                float range = WorldGenerator.Half - 70f;
                float x = ((float)rng.NextDouble() * 2f - 1f) * range;
                float z = ((float)rng.NextDouble() * 2f - 1f) * range;
                if (w.IsNearInterchange(x, z, 75f) || w.IsNearSignal(x, z, 36f)) continue;
                if (w.IsNearVilla(x, z, 6f) || w.IsInDowntownPlaza(x, z, 4f) || w.IsInColony(x, z, 6f)) continue;
                if (WorldLayout.InAirport(x, z, 25f) || WorldLayout.CityAt(x, z, 10f) != null) continue;
                if (WorldLayout.InArmyBase(x, z, 40f)) continue;
                if (w.RoadIndex != null && w.RoadIndex.EdgeDistance(x, z, 14f) < 5.5f) continue;

                float h = w.SampleHeight(x, z);
                float slope = w.SlopeDegrees(x, z);
                bool nearWater = w.IsInLake(x, z, 22f) && h >= WorldGenerator.WaterLevel - 0.3f;
                bool rockySlope = slope > 14f || h > 45f;
                bool soilOutcrop = WorldGenerator.SoilWeight(x, z) > 0.45f;
                if (!nearWater && !rockySlope && !soilOutcrop && rng.NextDouble() > 0.12) continue;
                if (h < WorldGenerator.WaterLevel - 0.2f) continue;

                int cx = Mathf.Clamp(Mathf.FloorToInt((x + WorldGenerator.Half) / ChunkSize), 0, perSide - 1);
                int cz = Mathf.Clamp(Mathf.FloorToInt((z + WorldGenerator.Half) / ChunkSize), 0, perSide - 1);
                int ci = cz * perSide + cx;
                if (builders[ci] == null)
                {
                    builders[ci] = new MeshBuilder(1);
                    objects[ci] = new GameObject("Rocks_" + ci);
                    objects[ci].transform.SetParent(root, false);
                }

                // Place a main boulder + 1-2 smaller companion stones
                float mainR = (nearWater ? 0.65f : 0.9f) + (float)rng.NextDouble() * 1.6f;
                AddStone(builders[ci], new Vector3(x, h - mainR * 0.22f, z), mainR, rng);
                if (mainR > 1.0f)
                {
                    var col = objects[ci].AddComponent<SphereCollider>();
                    col.center = new Vector3(x, h + mainR * 0.25f, z);
                    col.radius = mainR * 0.72f;
                }

                int extra = rng.Next(1, 3);
                for (int e = 0; e < extra; e++)
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float dist = mainR * (0.9f + (float)rng.NextDouble() * 1.1f);
                    float sx = x + Mathf.Cos(ang) * dist;
                    float sz = z + Mathf.Sin(ang) * dist;
                    float sh = w.SampleHeight(sx, sz);
                    float sr = mainR * (0.28f + (float)rng.NextDouble() * 0.35f);
                    AddStone(builders[ci], new Vector3(sx, sh - sr * 0.2f, sz), sr, rng);
                }
                i++;
            }

            bool shadows = q > 0;
            for (int i = 0; i < builders.Length; i++)
            {
                if (builders[i] == null || builders[i].IsEmpty) continue;
                GameObject go = objects[i];
                go.AddComponent<MeshFilter>().sharedMesh = builders[i].ToMesh("RockChunk_" + i);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { rockMat };
                mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        static void AddStone(MeshBuilder mb, Vector3 center, float radius, System.Random rng)
        {
            Vector3 scale = new Vector3(
                radius * (0.85f + (float)rng.NextDouble() * 0.55f),
                radius * (0.55f + (float)rng.NextDouble() * 0.45f),
                radius * (0.85f + (float)rng.NextDouble() * 0.55f));
            Quaternion rot = Quaternion.Euler(
                ((float)rng.NextDouble() - 0.5f) * 35f,
                (float)rng.NextDouble() * 360f,
                ((float)rng.NextDouble() - 0.5f) * 35f);
            mb.AddSphere(0, center, scale, 7, 5, rot);
        }
    }
}
