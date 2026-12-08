using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Dresses the world with the realistic Sketchfab / Poly Haven models: the downtown skyline
    /// (real towers instead of the low-poly pack), fountain plazas, monuments out in the country,
    /// street lamps along the highways, pedestrian signals and road signs at the junctions, and
    /// parked cars, bikes and street furniture on the downtown sidewalks. Small props break loose
    /// when a car hits them; parked cars are full physics bodies that can be shot and blown up.
    /// </summary>
    public static class CityDresser
    {
        const string B = "Buildings/", V = "Vehicles/", P = "Props/";

        // ---------------- Downtown towers
        static readonly ModelSpec Atlanta = new ModelSpec(B + "Tall/free__atlanta_corperate_office_building", Fit.Height, 150f) { Cull = 0.002f };
        static readonly ModelSpec Singapore = new ModelSpec(B + "Tall/singapore_office_skyscraper_free", Fit.Height, 100f) { Cull = 0.002f };
        static readonly ModelSpec London = new ModelSpec(B + "Tall/free_london_skyscraper", Fit.Height, 135f) { Cull = 0.002f };
        static readonly ModelSpec HongKong = new ModelSpec(B + "Tall/procedural_hong_kong_building", Fit.Height, 46f) { Cull = 0.002f };
        // (flatiron_building is a broken photo-scan: not used)
        static ModelSpec NY(string part) { return new ModelSpec(B + "Tall/new_york_buildings", Fit.Scale, 30f) { Parts = new[] { part }, Cull = 0.002f }; }

        // ---------------- Landmarks
        static readonly ModelSpec Artemis = new ModelSpec(B + "Landmarks/artemis_fountain", Fit.Height, 9f);
        static readonly ModelSpec BrnoFountain = new ModelSpec(B + "Landmarks/fountain_with_three_putts_brno_luzanky", Fit.Height, 5f);
        internal static readonly ModelSpec Gothic = new ModelSpec(B + "Landmarks/gothic_style_monument", Fit.Height, 13f) { Cull = 0.004f };
        static readonly ModelSpec Temple = new ModelSpec(B + "Landmarks/japanese_temple", Fit.Height, 13f) { Cull = 0.004f };
        static readonly ModelSpec Gate = new ModelSpec(B + "Landmarks/main_gate", Fit.Height, 13f) { Cull = 0.004f };

        // ---------------- Street props (Poly Haven + Sketchfab)
        public static readonly ModelSpec Lamp = new ModelSpec(P + "StreetLights/street_lamp_01/street_lamp_01_2k", Fit.Height, 7.5f) { Cull = 0.008f };
        internal static readonly ModelSpec Lamp2 = new ModelSpec(P + "StreetLights/street_lamp_02/street_lamp_02_2k", Fit.Height, 5.5f);
        internal static readonly ModelSpec Bench = new ModelSpec(P + "StreetFurniture/painted_wooden_bench/painted_wooden_bench_2k", Fit.Length, 1.9f);
        internal static readonly ModelSpec Bin = new ModelSpec(P + "StreetFurniture/metal_trash_can/metal_trash_can_2k", Fit.Height, 1.0f);
        internal static readonly ModelSpec Hydrant = new ModelSpec(P + "StreetFurniture/fire_hydrant/fire_hydrant_2k", Fit.Height, 0.85f);
        static readonly ModelSpec PedLight = new ModelSpec(P + "TrafficSignals/pedestrian_traffic_light", Fit.Height, 3.4f);
        internal static readonly ModelSpec Dumpster = new ModelSpec(P + "TrafficSignals/street_and_city_props_dumpster_traffic_light", Fit.Length, 1.9f)
            { Parts = new[] { "metal street props low poly.006" } };
        static readonly ModelSpec SignPole = new ModelSpec(P + "Signs/worn_street_signs", Fit.Scale, 1f) { Parts = new[] { "StreetSign_Pole_01" } };
        static readonly string[] SignPlates = { "StreetSign_NoEntry", "StreetSign_NoPassing", "StreetSign_CrossWalk", "StreetSign_NoStopping", "StreetSign_Pedestrian", "StreetSign_Truck", "StreetSign_Bicycle" };
        static ModelSpec Plate(string part) { return new ModelSpec(P + "Signs/worn_street_signs", Fit.Scale, 1.15f) { Parts = new[] { part } }; }
        static ModelSpec PackSign(int i)
        {
            string n = i.ToString("000");
            return new ModelSpec(P + "Signs/sign_package", Fit.Height, 3.0f) { Parts = new[] { "Box" + n, "Cylinder" + n } };
        }

        // ---------------- Parked vehicles
        internal static readonly ModelSpec[] Bikes =
        {
            new ModelSpec(V + "Bikes/honda_cb_750_f_super_sport_1970", Fit.Length, 2.15f),
            new ModelSpec(V + "Bikes/2022_yamaha_r1", Fit.Length, 2.05f),
            new ModelSpec(V + "Bikes/ducati_lenovo_team_-_motogp26", Fit.Length, 2.05f),
            new ModelSpec(V + "Bikes/enduro_bike", Fit.Length, 2.2f),
            new ModelSpec(V + "Bikes/old_scooter", Fit.Length, 1.8f),
        };
        internal static readonly ModelSpec Trailer = new ModelSpec(V + "Heavy/refrigerated_trailer_custom_model", Fit.Length, 12f);

        // Downtown plaza blocks (sidewalk outer edges), between Downtown Blvd / Skyline Ave and the expressways / avenues
        static readonly Rect[] Blocks =
        {
            Rect.MinMaxRect(21f, 25f, 155f, 155f),   // A  SW
            Rect.MinMaxRect(21f, 184f, 155f, 316f),  // B  NW
            Rect.MinMaxRect(185f, 184f, 319f, 316f), // C  NE
            Rect.MinMaxRect(185f, 25f, 319f, 155f),  // D  SE
        };

        struct Lot
        {
            public ModelSpec spec;
            public Rect uv; // part of the block's building zone (0..1)
            public bool fountain;
        }

        static Lot L(ModelSpec s, float u0, float v0, float u1, float v1, bool fountain = false)
        {
            return new Lot { spec = s, uv = Rect.MinMaxRect(u0, v0, u1, v1), fountain = fountain };
        }

        static readonly Lot[][] Layout =
        {
            new[] { L(Atlanta, 0f, 0f, 0.62f, 1f), L(Singapore, 0.62f, 0.5f, 1f, 1f), L(NY("g2"), 0.62f, 0f, 1f, 0.5f) },
            new[] { L(London, 0f, 0f, 0.5f, 0.5f), L(HongKong, 0.5f, 0f, 1f, 0.5f), L(NY("emp_state"), 0f, 0.5f, 0.5f, 1f), L(NY("tower_one"), 0.5f, 0.5f, 1f, 1f) },
            new[] { L(Artemis, 0f, 0f, 0.5f, 0.5f, true), L(NY("g6"), 0.5f, 0f, 1f, 0.5f), L(NY("christler"), 0f, 0.5f, 0.5f, 1f), L(NY("woolworth"), 0.5f, 0.5f, 1f, 1f) },
            new[] { L(NY("new_york_times"), 0f, 0f, 0.5f, 0.5f), L(NY("metlife"), 0.5f, 0f, 1f, 0.5f), L(BrnoFountain, 0f, 0.5f, 0.5f, 1f, true), L(NY("g3"), 0.5f, 0.5f, 1f, 1f) },
        };

        const float SidewalkBand = 15f;

        /// <summary>True once the realistic towers are imported (the low-poly skyline is skipped then).</summary>
        public static bool HasRealSkyline { get { return RealisticAssets.Exists(Atlanta); } }
        /// <summary>True once the Poly Haven street lamp is imported (the box lamps on the highways are skipped then).</summary>
        public static bool HasRealLamps { get { return RealisticAssets.Exists(Lamp); } }

        public static int PlacedCount { get; internal set; }

        public static void Build(WorldGenerator w, Transform parent)
        {
            PlacedCount = 0;
            var root = new GameObject("RealisticCity").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(77031);

            if (HasRealSkyline) BuildDowntown(w, root, rng);
            BuildLandmarks(w, root);
            BuildJunctionProps(w, root, rng);
            if (HasRealLamps) BuildHighwayLamps(w, root);
            Debug.Log("[Open World Driver] Realistic city: " + PlacedCount + " models placed.");
        }

        // ================================================================== Downtown

        static void BuildDowntown(WorldGenerator w, Transform root, System.Random rng)
        {
            var dt = new GameObject("DowntownRealistic").transform;
            dt.SetParent(root, false);
            float y = w.CityHeight;
            for (int bi = 0; bi < Blocks.Length; bi++)
            {
                Rect blk = Blocks[bi];
                Rect zone = Rect.MinMaxRect(blk.xMin + SidewalkBand, blk.yMin + SidewalkBand, blk.xMax - SidewalkBand, blk.yMax - SidewalkBand);
                foreach (Lot lot in Layout[bi])
                {
                    Rect cell = Rect.MinMaxRect(
                        Mathf.Lerp(zone.xMin, zone.xMax, lot.uv.xMin), Mathf.Lerp(zone.yMin, zone.yMax, lot.uv.yMin),
                        Mathf.Lerp(zone.xMin, zone.xMax, lot.uv.xMax), Mathf.Lerp(zone.yMin, zone.yMax, lot.uv.yMax));
                    if (lot.fountain) PlaceFountainPlaza(dt, lot.spec, cell, y, rng);
                    else PlaceTower(dt, lot.spec, cell, y, blk);
                }
                DressSidewalks(dt, blk, y, rng, bi);
            }
        }

        /// <summary>Puts a tower in its lot: turned to fit best and to face the nearest road, shrunk if its footprint is too big.</summary>
        static void PlaceTower(Transform parent, ModelSpec spec, Rect cell, float y, Rect blk)
        {
            Bounds b;
            if (!RealisticAssets.TryGetBounds(spec, out b)) return;
            float cw = cell.width - 5f, cd = cell.height - 5f;
            float fit0 = Mathf.Min(1f, Mathf.Min(cw / b.size.x, cd / b.size.z));
            float fit90 = Mathf.Min(1f, Mathf.Min(cw / b.size.z, cd / b.size.x));
            bool turn = fit90 > fit0 + 0.02f;
            float scale = Mathf.Max(fit0, fit90);

            // Face the closer outside edge of the block (where the road is)
            Vector2 c = cell.center;
            float dW = c.x - blk.xMin, dE = blk.xMax - c.x, dS = c.y - blk.yMin, dN = blk.yMax - c.y;
            float yaw;
            float m = Mathf.Min(Mathf.Min(dW, dE), Mathf.Min(dS, dN));
            if (m == dS) yaw = 180f; else if (m == dN) yaw = 0f; else if (m == dE) yaw = 90f; else yaw = 270f;
            bool yawTurned = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
            if (yawTurned != turn) yaw += 90f;

            GameObject go = RealisticAssets.Spawn(spec, parent, new Vector3(c.x, y + 0.05f, c.y), Quaternion.Euler(0f, yaw, 0f), scale);
            if (go == null) return;
            Layers.SetLayerRecursive(go, Layers.Default);
            RealisticAssets.AddPieceColliders(go, 1.5f);
            PlacedCount++;
        }

        internal static void PlaceFountainPlaza(Transform parent, ModelSpec fountain, Rect cell, float y, System.Random rng)
        {
            Vector2 c = cell.center;
            // Paved square with a low stone rim
            Material paveMat = MaterialLibrary.Lit("PlazaStone", new Color(0.62f, 0.60f, 0.56f), null, 0.18f);
            Material grassMat = MaterialLibrary.Lit("PlazaLawn", new Color(0.22f, 0.36f, 0.14f), null, 0.05f);
            var mb = new MeshBuilder(2);
            mb.AddBox(0, new Vector3(c.x, y + 0.08f, c.y), new Vector3(cell.width - 2f, 0.12f, cell.height - 2f));
            float lw = (cell.width - 2f) * 0.5f - 9f, ld = (cell.height - 2f) * 0.5f - 9f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    mb.AddBox(1, new Vector3(c.x + sx * (9f + lw * 0.5f + 0.5f), y + 0.17f, c.y + sz * (9f + ld * 0.5f + 0.5f)), new Vector3(lw - 1f, 0.08f, ld - 1f));
            GameObject sq = mb.ToGameObject("FountainSquare", parent, new[] { paveMat, grassMat }, true);
            sq.layer = Layers.Default;

            GameObject f = RealisticAssets.Spawn(fountain, parent, new Vector3(c.x, y + 0.14f, c.y), Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            if (f != null)
            {
                RealisticAssets.AddPieceColliders(f, 0.8f);
                PlacedCount++;
            }
            // Benches round the fountain, facing it
            for (int k = 0; k < 4; k++)
            {
                float a = k * 90f + 45f;
                Vector3 off = Quaternion.Euler(0f, a, 0f) * Vector3.forward * 8.5f;
                Prop(Bench, parent, new Vector3(c.x + off.x, y + 0.14f, c.y + off.z), Quaternion.LookRotation(-off, Vector3.up), 60f, 3.5f);
            }
            for (int k = 0; k < 4; k++)
            {
                float a = k * 90f;
                Vector3 off = Quaternion.Euler(0f, a, 0f) * Vector3.forward * 11f;
                Prop(Lamp2, parent, new Vector3(c.x + off.x, y + 0.14f, c.y + off.z), Quaternion.LookRotation(off, Vector3.up), 90f, 4.5f);
            }
        }

        /// <summary>Lamps, benches, bins, hydrants, parked bikes and a row of parked cars along each block.</summary>
        static void DressSidewalks(Transform parent, Rect blk, float y, System.Random rng, int blockIndex)
        {
            float py = y + 0.07f;
            for (int side = 0; side < 4; side++)
            {
                // Walk each edge; 'outward' points to the road
                Vector2 a, b2, outward;
                switch (side)
                {
                    case 0: a = new Vector2(blk.xMin, blk.yMin); b2 = new Vector2(blk.xMax, blk.yMin); outward = Vector2.down; break;
                    case 1: a = new Vector2(blk.xMax, blk.yMin); b2 = new Vector2(blk.xMax, blk.yMax); outward = Vector2.right; break;
                    case 2: a = new Vector2(blk.xMax, blk.yMax); b2 = new Vector2(blk.xMin, blk.yMax); outward = Vector2.up; break;
                    default: a = new Vector2(blk.xMin, blk.yMax); b2 = new Vector2(blk.xMin, blk.yMin); outward = Vector2.left; break;
                }
                Vector2 along = (b2 - a).normalized;
                float len = Vector2.Distance(a, b2);
                Vector3 outW = new Vector3(outward.x, 0f, outward.y);
                Quaternion faceRoad = Quaternion.LookRotation(outW, Vector3.up);
                Quaternion faceIn = Quaternion.LookRotation(-outW, Vector3.up);
                Quaternion alongRot = Quaternion.LookRotation(new Vector3(along.x, 0f, along.y), Vector3.up);

                for (float t = 8f; t < len - 6f; t += 24f)
                {
                    Vector2 p = a + along * t;
                    // Street lamp at the kerb, arm over the road
                    Prop(Lamp, parent, Pos(p, outward, -1.2f, py), faceRoad, 140f, 4.5f);
                    int pick = (int)(t / 24f + side + blockIndex) % 4;
                    Vector2 q = a + along * (t + 12f);
                    if (t + 12f > len - 8f) continue;
                    if (pick == 0)
                    {
                        Prop(Bench, parent, Pos(q, outward, -3.2f, py), faceRoad, 60f, 3.5f);
                        Prop(Bin, parent, Pos(q + along * 1.8f, outward, -3.0f, py), faceRoad, 25f, 2.5f);
                    }
                    else if (pick == 1) Prop(Hydrant, parent, Pos(q, outward, -0.9f, py), faceRoad, 90f, 6f);
                    else if (pick == 2)
                    {
                        // Two or three bikes parked side by side, kerbside
                        int n = 2 + rng.Next(2);
                        for (int k = 0; k < n; k++)
                        {
                            ModelSpec bike = Bikes[rng.Next(Bikes.Length)];
                            Vector2 bp = q + along * (k * 1.1f - 1f);
                            Prop(bike, parent, Pos(bp, outward, -1.6f, py), faceRoad * Quaternion.Euler(0f, 180f + (float)rng.NextDouble() * 16f - 8f, 0f), 180f, 3f);
                        }
                    }
                    else Prop(Bin, parent, Pos(q, outward, -3.0f, py), faceRoad, 25f, 2.5f);
                }

                // Parked cars (inner parking row) along the road-facing side nearest the middle of downtown
                if ((blockIndex + side) % 2 == 0)
                {
                    for (float t = 18f; t < len - 18f; t += 7.2f)
                    {
                        if (rng.NextDouble() < 0.35) continue;
                        Vector2 p = a + along * t;
                        ParkedCar(parent, Pos(p, outward, -10f, py), alongRot * Quaternion.Euler(0f, rng.NextDouble() < 0.5 ? 0f : 180f, 0f), rng);
                    }
                }
                else if (blockIndex == 3 && side == 3)
                {
                    // A loading bay with a dumpster and a parked reefer trailer
                    Vector2 p = a + along * (len * 0.5f);
                    GameObject tr = RealisticAssets.Spawn(Trailer, parent, Pos(p, outward, -11f, py + 0.05f), alongRot);
                    if (tr != null)
                    {
                        Bounds tb;
                        RealisticAssets.TryGetBounds(Trailer, out tb);
                        RealisticAssets.AddBoxCollider(tr, tb, 0.96f);
                        var rb = tr.AddComponent<Rigidbody>();
                        rb.mass = 4500f;
                        rb.interpolation = RigidbodyInterpolation.Interpolate;
                        PlacedCount++;
                    }
                    Prop(Dumpster, parent, Pos(p + along * 9f, outward, -10f, py), faceIn, 300f, 7f);
                }
            }
        }

        static Vector3 Pos(Vector2 p, Vector2 outward, float outOffset, float y)
        {
            Vector2 q = p + outward * outOffset;
            return new Vector3(q.x, y, q.y);
        }

        /// <summary>A breakable street prop: firm until a car slams into it.</summary>
        internal static GameObject Prop(ModelSpec spec, Transform parent, Vector3 pos, Quaternion rot, float mass, float breakSpeed)
        {
            GameObject go = RealisticAssets.Spawn(spec, parent, pos, rot);
            if (go == null) return null;
            Bounds b;
            RealisticAssets.TryGetBounds(spec, out b);
            Layers.SetLayerRecursive(go, Layers.Default);
            BreakableProp.Make(go, b, mass, breakSpeed);
            PlacedCount++;
            return go;
        }

        /// <summary>A parked car: a real physics body (push it, shoot it, blow it up).</summary>
        internal static void ParkedCar(Transform parent, Vector3 pos, Quaternion rot, System.Random rng)
        {
            ModelSpec spec = RealisticTraffic.PickParkedCar(rng);
            if (spec == null) return;
            if (ParkedCarOf(spec, parent, pos, rot) != null) PlacedCount++;
        }

        /// <summary>A parked (pushable, breakable, takeable) car of the given model.</summary>
        internal static GameObject ParkedCarOf(ModelSpec spec, Transform parent, Vector3 pos, Quaternion rot)
        {
            GameObject go = RealisticAssets.Spawn(spec, parent, pos + Vector3.up * 0.05f, rot);
            if (go == null) return null;
            Bounds b;
            RealisticAssets.TryGetBounds(spec, out b);
            Layers.SetLayerRecursive(go, Layers.Default);
            RealisticAssets.AddBoxCollider(go, b, 0.97f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1250f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.centerOfMass = new Vector3(0f, b.size.y * 0.3f, 0f);
            Compat.SetDamping(rb, 0.3f, 0.8f);
            rb.Sleep();
            go.AddComponent<CarDamage>().SetMaxHealth(90f);
            var look = go.AddComponent<VehicleLook>();
            look.Spec = spec;
            look.Length = b.size.z;
            return go;
        }

        // ================================================================== Landmarks in the countryside

        static void BuildLandmarks(WorldGenerator w, Transform root)
        {
            var lr = new GameObject("Landmarks").transform;
            lr.SetParent(root, false);
            // (the Gothic Monument stands in the Westside Bazaar plaza: ColonyBuilder)
            PlaceLandmark(w, lr, Gate, "Old Town Gate", new Vector2(92f, -262f));
            PlaceLandmark(w, lr, Temple, "Pagoda Temple", new Vector2(1010f, 160f));
        }

        internal static void PlaceLandmark(WorldGenerator w, Transform parent, ModelSpec spec, string name, Vector2 anchor)
        {
            Bounds b;
            if (!RealisticAssets.TryGetBounds(spec, out b)) return;
            float r = Mathf.Max(b.size.x, b.size.z) * 0.5f + 3f;
            Vector2 spot;
            float baseY;
            if (!FindFlatSpot(w, anchor, r, 160f, out spot, out baseY))
            {
                Debug.LogWarning("[Open World Driver] No flat spot for " + name + " near " + anchor);
                return;
            }
            // Face the nearest road
            float yaw = 0f;
            RoadPath road;
            int idx;
            float dist;
            if (w.RoadIndex != null && w.RoadIndex.FindNearest(new Vector3(spot.x, 0f, spot.y), 250f, out road, out idx, out dist))
            {
                Vector3 to = road.Points[idx] - new Vector3(spot.x, 0f, spot.y);
                to.y = 0f;
                if (to.sqrMagnitude > 1f) yaw = Quaternion.LookRotation(to.normalized, Vector3.up).eulerAngles.y;
            }
            // Stone pad under it so it never floats on the slope
            Material padMat = MaterialLibrary.Lit("MonumentPad", new Color(0.55f, 0.53f, 0.49f), null, 0.15f);
            var mb = new MeshBuilder(1);
            mb.AddBox(0, new Vector3(spot.x, baseY - 0.6f, spot.y), new Vector3(r * 2f + 2f, 1.4f, r * 2f + 2f), Quaternion.Euler(0f, yaw, 0f));
            GameObject pad = mb.ToGameObject(name + "_Pad", parent, new[] { padMat }, true);
            pad.layer = Layers.Default;

            GameObject go = RealisticAssets.Spawn(spec, parent, new Vector3(spot.x, baseY + 0.1f, spot.y), Quaternion.Euler(0f, yaw, 0f));
            if (go == null) return;
            go.name = name;
            Layers.SetLayerRecursive(go, Layers.Default);
            RealisticAssets.AddPieceColliders(go, 1f);
            w.Landmarks.Add(new MapLandmark { Name = name, Pos = spot, Kind = 4 });
            PlacedCount++;
        }

        /// <summary>Searches outward from an anchor for gentle open ground clear of roads, water, forest and buildings.</summary>
        static bool FindFlatSpot(WorldGenerator w, Vector2 anchor, float radius, float searchR, out Vector2 spot, out float baseY)
        {
            spot = anchor;
            baseY = 0f;
            for (float sr = 0f; sr <= searchR; sr += 12f)
            {
                int steps = sr < 1f ? 1 : Mathf.CeilToInt(sr * 2f * Mathf.PI / 12f);
                for (int k = 0; k < steps; k++)
                {
                    float a = k * Mathf.PI * 2f / steps;
                    Vector2 c = anchor + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sr;
                    if (w.IsInLake(c.x, c.y, radius + 10f) || w.IsInDowntownPlaza(c.x, c.y, radius + 8f) || w.IsNearVilla(c.x, c.y, radius + 8f) || w.IsInColony(c.x, c.y, radius + 8f)) continue;
                    if (w.IsInForestZone(c.x, c.y, radius) || w.IsInBigForest(c.x, c.y, radius)) continue;
                    RoadPath road;
                    int idx;
                    float dist;
                    if (w.RoadIndex != null && w.RoadIndex.FindNearest(new Vector3(c.x, 0f, c.y), radius + 14f, out road, out idx, out dist)) continue;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int s = 0; s < 9; s++)
                    {
                        float ox = (s % 3 - 1) * radius, oz = (s / 3 - 1) * radius;
                        float h = w.SampleHeight(c.x + ox, c.y + oz);
                        lo = Mathf.Min(lo, h);
                        hi = Mathf.Max(hi, h);
                    }
                    if (hi - lo > radius * 0.22f + 0.6f) continue;
                    spot = c;
                    baseY = hi;
                    return true;
                }
            }
            return false;
        }

        // ================================================================== Junctions: pedestrian signals and road signs

        static void BuildJunctionProps(WorldGenerator w, Transform root, System.Random rng)
        {
            var jr = new GameObject("JunctionProps").transform;
            jr.SetParent(root, false);
            int plate = 0;
            foreach (Vector2 c in w.SignalIntersections)
            {
                float y = w.SampleHeight(c.x, c.y);
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        // Two crossing lights per corner, each facing across its crosswalk
                        Prop(PedLight, jr, new Vector3(c.x + sx * 11f, y - 0.05f, c.y + sz * 14.8f), Quaternion.LookRotation(new Vector3(-sx, 0f, 0f)), 80f, 4f);
                        Prop(PedLight, jr, new Vector3(c.x + sx * 14.8f, y - 0.05f, c.y + sz * 11f), Quaternion.LookRotation(new Vector3(0f, 0f, -sz)), 80f, 4f);
                    }

                // A warning sign on the right of each approach, 34 m out, facing oncoming drivers
                for (int dIdx = 0; dIdx < 4; dIdx++)
                {
                    Vector3 toward = Quaternion.Euler(0f, dIdx * 90f, 0f) * Vector3.forward; // direction of travel into the junction
                    Vector3 right = new Vector3(toward.z, 0f, -toward.x);
                    Vector3 p = new Vector3(c.x, 0f, c.y) - toward * 34f + right * 10.5f;
                    if (w.IsInLake(p.x, p.z, 4f)) continue;
                    p.y = w.SampleHeight(p.x, p.z) - 0.05f;
                    Quaternion face = Quaternion.LookRotation(-toward, Vector3.up);
                    if ((plate + dIdx) % 3 == 2) Prop(PackSign(1 + (plate + dIdx) % 8), jr, p, face, 30f, 3f);
                    else AssembledSign(jr, p, face, SignPlates[(plate + dIdx) % SignPlates.Length]);
                }
                plate++;
            }
        }

        /// <summary>A sign plate bolted to a pole (the worn street-sign kit), breakable as one piece.</summary>
        static void AssembledSign(Transform parent, Vector3 pos, Quaternion rot, string plateName)
        {
            GameObject pole = RealisticAssets.Spawn(SignPole, parent, pos, rot);
            if (pole == null) return;
            ModelSpec plateSpec = Plate(plateName);
            Bounds pb, poleB;
            RealisticAssets.TryGetBounds(SignPole, out poleB);
            if (RealisticAssets.TryGetBounds(plateSpec, out pb))
            {
                float top = poleB.size.y - 0.08f;
                GameObject plate = RealisticAssets.Spawn(plateSpec, pole.transform,
                    pole.transform.TransformPoint(new Vector3(0f, top - pb.size.y, 0.06f)), rot);
                if (plate != null) plate.transform.SetParent(pole.transform, true);
            }
            Layers.SetLayerRecursive(pole, Layers.Default);
            BreakableProp.Make(pole, poleB, 30f, 3f);
            PlacedCount++;
        }

        // ================================================================== Highway street lamps

        static void BuildHighwayLamps(WorldGenerator w, Transform root)
        {
            var lr = new GameObject("HighwayLamps").transform;
            lr.SetParent(root, false);
            foreach (RoadPath road in w.Roads)
            {
                if (road.LanesPerDirection < 2) continue;
                float hw = road.HalfWidth;
                float d = 0f;
                float next = 24f;
                bool rightSide = true;
                for (int i = 1; i < road.Count; i++)
                {
                    Vector3 p = road.Points[i];
                    d += Vector3.Distance(road.Points[i - 1], p);
                    if (d < next) continue;
                    next += 38f;
                    rightSide = !rightSide;
                    if (w.IsNearSignal(p.x, p.z, 30f) || w.IsNearInterchange(p.x, p.z, 80f) || w.IsNearTJunction(p.x, p.z, 30f)) continue;
                    if (w.IsInLake(p.x, p.z, hw + 8f) || w.IsInDowntownPlaza(p.x, p.z, 6f) || w.IsInColony(p.x, p.z, -2f)) continue;
                    if (WorldLayout.CityAt(p.x, p.z, 12f) != null) continue; // the outer cities light their own streets
                    if (w.InTunnel(p.x, p.z, 25f) || WorldLayout.InAirport(p.x, p.z, 10f)) continue;
                    Vector3 fwd = road.FlatTangent(i);
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                    Vector3 side = rightSide ? right : -right;
                    Vector3 lp = p + side * (hw + 1.4f);
                    float ground = w.SampleHeight(lp.x, lp.z);
                    if (Mathf.Abs(ground - p.y) > 1.2f) continue; // embankment / cutting: no room for a pole
                    lp.y = Mathf.Min(ground, p.y) - 0.15f;
                    Prop(Lamp, lr, lp, Quaternion.LookRotation(-side, Vector3.up), 140f, 4.5f);
                }
            }
        }
    }
}
