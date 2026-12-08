using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds dense, tall, wind-swaying and car-bending 3D grass tufts in 96 m chunks
    /// optimized for smooth FPS on both PC and mobile, grounded accurately to SampleHeight.
    /// </summary>
    public static class GrassBuilder
    {
        const float ChunkSize = 96f;
        const float Range = 672f;

        public static void Build(WorldGenerator w, Transform parent, System.Random rng)
        {
            Material mat = Resources.Load<Material>("Materials/OWD_Grass");
            if (mat == null)
            {
                Shader sh = Shader.Find("OpenWorldDriver/SwayingGrass");
                if (sh != null) mat = new Material(sh);
            }
            if (mat == null) return;
            // natural, slightly muted greens with dry straw-coloured patches (the old bright tint looked cartoony)
            mat = new Material(mat);
            mat.SetColor("_BaseColor", new Color(0.10f, 0.16f, 0.05f));
            mat.SetColor("_TipColor", new Color(0.36f, 0.46f, 0.17f));
            mat.SetColor("_DryColor", new Color(0.55f, 0.50f, 0.27f));

            var root = new GameObject("SwayingGrass").transform;
            root.SetParent(parent, false);

            int q = GameSettings.Quality;
            int tuftsPerChunk = Application.isMobilePlatform
                ? (q == 0 ? 340 : 520)
                : (q == 0 ? 480 : (q == 1 ? 820 : 1200));

            int grid = Mathf.RoundToInt((Range * 2f) / ChunkSize);

            for (int cz = 0; cz < grid; cz++)
            {
                float z0 = -Range + cz * ChunkSize;
                for (int cx = 0; cx < grid; cx++)
                {
                    float x0 = -Range + cx * ChunkSize;
                    var mb = new MeshBuilder(1);
                    for (int i = 0; i < tuftsPerChunk; i++)
                    {
                        float x = x0 + (float)rng.NextDouble() * ChunkSize;
                        float z = z0 + (float)rng.NextDouble() * ChunkSize;
                        if (WorldGenerator.SoilWeight(x, z) > 0.35f) continue;
                        if (w.RoadIndex != null && w.RoadIndex.EdgeDistance(x, z, 12f) < 3.0f) continue;
                        if (w.IsNearInterchange(x, z, 65f) || w.IsNearSignal(x, z, 30f)) continue;
                        if (w.IsNearVilla(x, z, 2.5f) || w.IsInDowntownPlaza(x, z, 2f) || w.IsInColony(x, z, 1f)) continue;
                        if (WorldLayout.InArmyBase(x, z, 10f)) continue;

                        float y = w.SampleHeight(x, z);
                        if (y < WorldGenerator.WaterLevel + 0.35f) continue;
                        if (w.SlopeDegrees(x, z) > 26f) continue;

                        float h = 0.45f + (float)rng.NextDouble() * 0.7f;
                        float baseRot = (float)rng.NextDouble() * 180f;
                        AddTuft(mb, new Vector3(x, y - 0.06f, z), h, baseRot, rng);
                    }
                    if (mb.IsEmpty) continue;
                    GameObject chunk = mb.ToGameObject("Grass_" + cx + "_" + cz, root, new[] { mat }, false);
                    chunk.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    chunk.GetComponent<MeshRenderer>().receiveShadows = true;
                }
            }
        }

        static void AddTuft(MeshBuilder mb, Vector3 p, float height, float baseRotDeg, System.Random rng)
        {
            // 4 narrow blades of different heights fanned round the tuft
            for (int b = 0; b < 4; b++)
            {
                float yaw = (baseRotDeg + b * 45f + ((float)rng.NextDouble() - 0.5f) * 30f) * Mathf.Deg2Rad;
                float bh = height * (0.7f + (float)rng.NextDouble() * 0.45f);
                float dx = Mathf.Cos(yaw);
                float dz = Mathf.Sin(yaw);
                float lean = 0.12f + (float)rng.NextDouble() * 0.26f;
                float lx = -dz * lean;
                float lz = dx * lean;

                float w0 = 0.085f;
                float w1 = w0 * 0.6f;
                float hMid = bh * 0.52f;

                Vector3 p0L = p + new Vector3(-dx * w0, 0f, -dz * w0);
                Vector3 p0R = p + new Vector3(dx * w0, 0f, dz * w0);
                Vector3 p1L = p + new Vector3(-dx * w1 + lx * 0.4f, hMid, -dz * w1 + lz * 0.4f);
                Vector3 p1R = p + new Vector3(dx * w1 + lx * 0.4f, hMid, dz * w1 + lz * 0.4f);
                Vector3 sp = p + new Vector3(dz, 0f, -dx) * (((float)rng.NextDouble() - 0.5f) * 0.18f);
                p0L += sp - p; p0R += sp - p; p1L += sp - p; p1R += sp - p;
                Vector3 tip = sp + new Vector3(lx, bh, lz);

                Vector3 n = new Vector3(-dz, 0.35f, dx).normalized;
                int i0 = mb.AddVertex(p0L, n, new Vector2(0f, 0f));
                int i1 = mb.AddVertex(p0R, n, new Vector2(1f, 0f));
                int i2 = mb.AddVertex(p1L, n, new Vector2(0.15f, 0.52f));
                int i3 = mb.AddVertex(p1R, n, new Vector2(0.85f, 0.52f));
                int i4 = mb.AddVertex(tip, n, new Vector2(0.5f, 1f));

                mb.AddTriangleIndices(0, i0, i2, i3);
                mb.AddTriangleIndices(0, i0, i3, i1);
                mb.AddTriangleIndices(0, i2, i4, i3);
            }
        }
    }
}
