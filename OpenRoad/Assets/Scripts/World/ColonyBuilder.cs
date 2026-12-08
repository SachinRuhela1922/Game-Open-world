using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Westside Colony + Bazaar (the south-west quadrant): a street grid of house lots, apartment
    /// blocks, a shopping street with shops used again and again, supermarkets, a mall, food carts,
    /// parking lots and a monument plaza - all from the realistic Sketchfab / Poly Haven models.
    /// Houses with interiors get mesh colliders so you can walk in through the door.
    /// </summary>
    public static class ColonyBuilder
    {
        const string B = "Buildings/", P = "Props/";

        // ---------------- Houses with interiors (walk-in)
        internal static readonly ModelSpec HouseA = new ModelSpec(B + "Enterable/ghar-int1", Fit.Scale, 0.01f) { Cull = 0.03f };
        internal static readonly ModelSpec HouseB = new ModelSpec(B + "Enterable/ghae-int2", Fit.Scale, 0.01f) { Cull = 0.03f };
        internal static readonly ModelSpec HouseC = new ModelSpec(B + "Enterable/ghar-int3", Fit.Scale, 1f) { Cull = 0.03f };

        // ---------------- Small apartment buildings
        static readonly ModelSpec Abandoned = new ModelSpec(B + "Houses/ghar2", Fit.Height, 9f) { Cull = 0.03f };
        static readonly ModelSpec Derelict = new ModelSpec(B + "Apartments/apartment3", Fit.Height, 12f) { Cull = 0.03f };
        static readonly ModelSpec Midwest = new ModelSpec(B + "Apartments/apartment7", Fit.Scale, 0.01f) { Cull = 0.03f };
        static ModelSpec Concrete(string part) { return new ModelSpec(B + "Apartments/apartment2", Fit.Scale, 1.6f) { Parts = new[] { part }, Cull = 0.03f }; }

        // ---------------- Big apartment blocks
        static readonly ModelSpec Whitehall = new ModelSpec(B + "Apartments/apartment1", Fit.Scale, 0.6f) { Cull = 0.015f };
        static readonly ModelSpec Panel = new ModelSpec(B + "Houses/ghar4", Fit.Height, 30f) { Cull = 0.015f };
        static readonly ModelSpec NightTower = new ModelSpec(B + "Houses/ghar3", Fit.Height, 42f) { Cull = 0.015f };
        static ModelSpec Chicago(string part) { return new ModelSpec(B + "Apartments/apartment4", Fit.Scale, 0.4f) { Parts = new[] { part }, Cull = 0.015f }; }
        static ModelSpec JJ(string part) { return new ModelSpec(B + "Apartments/apartment6", Fit.Scale, 0.5f) { Parts = new[] { part }, Cull = 0.015f }; }

        // ---------------- Shops
        static readonly ModelSpec SnackShop = new ModelSpec(B + "Shops/shop3", Fit.Scale, 0.8f) { Cull = 0.03f };
        static readonly ModelSpec CornerShop = new ModelSpec(B + "Shops/shop4", Fit.Scale, 0.01f) { Cull = 0.03f };
        // (shop2 "PSX market" is an interior-only model with no outside walls: not placed)
        static readonly ModelSpec Mall = new ModelSpec(B + "Apartments/apartment8", Fit.Scale, 0.7f) { Cull = 0.015f };
        static readonly ModelSpec FoodCart = new ModelSpec(B + "Shops/shop5", Fit.Height, 2.6f);
        static readonly ModelSpec Thatch = new ModelSpec(B + "Houses/ghar6", Fit.Length, 36f) { Cull = 0.003f };

        // ---------------- Props
        static readonly ModelSpec PowerPole = new ModelSpec(P + "Poles/modular_electricity_poles/modular_electricity_poles_2k", Fit.Scale, 1f) { Parts = new[] { "preset_01" } };
        // (the chain-link fence renders as a black panel here: hedges are built instead)
        static readonly ModelSpec Gate = new ModelSpec(P + "Fences/large_iron_gate/large_iron_gate_2k", Fit.Scale, 1f);
        static readonly ModelSpec Barrier = new ModelSpec(P + "Barriers/concrete_road_barrier_02/concrete_road_barrier_02_2k", Fit.Scale, 1f);
        static readonly ModelSpec Barrier2 = new ModelSpec(P + "Barriers/concrete_road_barrier/concrete_road_barrier_2k", Fit.Scale, 1f);

        static readonly HashSet<ModelSpec> Enterable = new HashSet<ModelSpec> { HouseA, HouseB, HouseC };
        static readonly HashSet<ModelSpec> FencedHouse = new HashSet<ModelSpec> { HouseA, HouseB, HouseC };

        /// <summary>Every building model of the colony, for the front-facing check in the screenshot test.</summary>
        public static ModelSpec[] AllForShowroom
        {
            get
            {
                return new[]
                {
                    HouseA, HouseB, HouseC, Abandoned, Derelict, Midwest, Concrete("building 1"), Concrete("building 4"), Concrete("building 5"),
                    Whitehall, Panel, NightTower, Chicago("Building 1"), Chicago("Building 2"),
                    JJ("Low-poly Building 1"), JJ("Low-poly Building 2"), JJ("Low-poly Building 3"), JJ("Low-poly Building 4"),
                    JJ("Low-poly Building 5"), JJ("Low-poly Building 7"), JJ("Low-poly Building 8"),
                    SnackShop, CornerShop, Mall, FoodCart, Thatch, PowerPole, Gate, Barrier,
                };
            }
        }

        enum Kind { Residential, Market }

        class Block
        {
            public string Name;
            public Rect R;             // outer edge = road edge (x, z)
            public Kind K;
            public ModelSpec[][] Edges; // lots per side: 0 south, 1 east, 2 north, 3 west (null = no lots)
            public float[] Depth;       // max lot depth per side
            public Rect[] Reserved;     // no lots here
        }

        const float Sidewalk = 4.5f;
        public static int PlacedCount { get; private set; }
        /// <summary>Front door of each walk-in building (origin) and the way in (direction).</summary>
        public static readonly List<Ray> EnterableDoors = new List<Ray>();
        /// <summary>Every walk-in building, for HouseEntry (E to go in / out).</summary>
        public static readonly List<GameObject> WalkInHouses = new List<GameObject>();
        /// <summary>Block outlines for the map: x = residential (0) or bazaar (1).</summary>
        public static readonly List<KeyValuePair<Rect, int>> MapBlocks = new List<KeyValuePair<Rect, int>>();

        public static void Build(WorldGenerator w, Transform parent)
        {
            bazaarShop = 0;
            PlacedCount = 0;
            EnterableDoors.Clear();
            WalkInHouses.Clear();
            MapBlocks.Clear();
            if (!RealisticAssets.Exists(HouseC) && !RealisticAssets.Exists(SnackShop)) return;
            var root = new GameObject("WestsideColony").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(55021);
            float y = WorldGenerator.ColonyHeight;

            ModelSpec[] homes =
            {
                HouseC, HouseA, Concrete("building 1"), HouseB, Abandoned, HouseC, Concrete("building 4"),
                Midwest, HouseA, Derelict, HouseB, Concrete("building 5"),
            };
            ModelSpec[] towers = { Whitehall, Chicago("Building 1"), NightTower, Chicago("Building 2") };
            ModelSpec[] shopsA = { SnackShop, CornerShop, Chicago("Building 2"), SnackShop, CornerShop, SnackShop, CornerShop, Chicago("Building 1") };
            ModelSpec[] shopsB = { CornerShop, SnackShop, CornerShop, Chicago("Building 1"), SnackShop, CornerShop, SnackShop };

            var blocks = new List<Block>
            {
                // Residential colony (west of Colony Road)
                Res("R1", -334.5f, -334.5f, -155.5f, -259.5f, towers, homes, homes, homes, 30f, 24f, 24f, 24f),
                Res("R2", -334.5f, -250.5f, -249.5f, -176f, homes, homes, homes, homes, 24f, 24f, 24f, 24f),
                Res("R3", -240.5f, -250.5f, -155.5f, -176f, homes, homes, homes, homes, 24f, 24f, 24f, 24f),
                Res("R4", -334.5f, -164f, -249.5f, -89.5f, homes, homes, homes, homes, 24f, 24f, 24f, 24f),
                Res("R5", -240.5f, -164f, -155.5f, -89.5f, homes, homes, homes, homes, 24f, 24f, 24f, 24f),
                Res("R6", -300f, -80.5f, -155.5f, -14f, homes, homes, new[] { Panel, NightTower }, null, 24f, 24f, 30f, 24f),
                // Bazaar (east of Colony Road, both sides of Market Street)
                new Block
                {
                    Name = "M1", K = Kind.Market, R = Rect.MinMaxRect(-144.5f, -164f, -18f, -14f),
                    Edges = new[] { shopsA, new[] { JJ("Low-poly Building 3"), JJ("Low-poly Building 1") }, new[] { JJ("Low-poly Building 2"), JJ("Low-poly Building 8") }, new[] { CornerShop, JJ("Low-poly Building 7"), SnackShop } },
                    Depth = new[] { 42f, 34f, 30f, 30f },
                    Reserved = new[] { Rect.MinMaxRect(-82f, -80f, -18f, -14f) },
                },
                new Block
                {
                    Name = "M2", K = Kind.Market, R = Rect.MinMaxRect(-144.5f, -334.5f, -18f, -176f),
                    Edges = new[] { new[] { Mall, JJ("Low-poly Building 5") }, new[] { NightTower, JJ("Low-poly Building 1") }, shopsB, new[] { SnackShop, JJ("Low-poly Building 4"), CornerShop, JJ("Low-poly Building 8") } },
                    Depth = new[] { 34f, 34f, 42f, 30f },
                    Reserved = new[] { Rect.MinMaxRect(-82f, -334.5f, -18f, -268f) },
                },
            };

            Material walkMat = MaterialLibrary.Lit("ColonySidewalk", new Color(0.78f, 0.77f, 0.74f), TextureFactory.Sidewalk(), 0.12f);
            Material lawnMat = MaterialLibrary.Lit("ColonyLawn", new Color(0.55f, 0.68f, 0.45f), TextureFactory.Grass(), 0.04f);
            Material lotMat = MaterialLibrary.Lit("ColonyAsphalt", new Color(0.55f, 0.55f, 0.56f), TextureFactory.Asphalt(), 0.15f);
            Material lineMat = MaterialLibrary.Lit("ParkingLine", new Color(0.92f, 0.92f, 0.90f), null, 0.1f);
            var ground = new MeshBuilder(3);
            hedgeMb = new MeshBuilder(1);
            hedgeCols = new GameObject("HedgeColliders").transform;
            hedgeCols.SetParent(root, false);
            var lines = new MeshBuilder(1);

            foreach (Block blk in blocks)
            {
                var bt = new GameObject(blk.Name).transform;
                bt.SetParent(root, false);
                AddGround(ground, blk, y);
                MapBlocks.Add(new KeyValuePair<Rect, int>(blk.R, blk.K == Kind.Market ? 1 : 0));
                for (int side = 0; side < 4; side++)
                    if (blk.Edges[side] != null) Frontage(bt, blk, side, y, rng);
                DressStreets(bt, blk, y, rng);
                if (blk.K == Kind.Market) Parking(bt, blk, y, rng, lines);
            }

            GameObject g = ground.ToGameObject("ColonyGround", root, new[] { walkMat, lawnMat, lotMat }, true);
            g.layer = Layers.Default;
            g.AddComponent<MeshCollider>().sharedMesh = g.GetComponent<MeshFilter>().sharedMesh;
            if (!lines.IsEmpty) lines.ToGameObject("ParkingLines", root, new[] { lineMat }, false);
            if (!hedgeMb.IsEmpty)
            {
                Material hedgeMat = MaterialLibrary.Lit("ColonyHedge", new Color(0.30f, 0.46f, 0.22f), TextureFactory.Grass(), 0.03f);
                hedgeMb.ToGameObject("Hedges", root, new[] { hedgeMat }, true).layer = Layers.Default;
            }

            // Monument plaza at the bazaar's north-east corner, a gated parking corner in the south-east
            var plaza = new GameObject("BazaarPlaza").transform;
            plaza.SetParent(root, false);
            CityDresser.PlaceFountainPlaza(plaza, CityDresser.Gothic, Rect.MinMaxRect(-80f, -78f, -20f, -16f), y + 0.04f, rng);
            w.Landmarks.Add(new MapLandmark { Name = "Gothic Monument", Pos = new Vector2(-50f, -47f), Kind = 4 });
            BarrierRow(plaza, new Vector2(-80f, -268f), new Vector2(-20f, -268f), y + 0.12f);

            // A thatched-roof village out on the Green Plains
            CityDresser.PlaceLandmark(w, root, Thatch, "Thatch Village", new Vector2(470f, -880f));

            Debug.Log("[Open World Driver] Westside Colony: " + PlacedCount + " models, " + EnterableDoors.Count + " walk-in buildings.");
        }

        static Block Res(string name, float x0, float z0, float x1, float z1, ModelSpec[] s, ModelSpec[] e, ModelSpec[] n, ModelSpec[] wst,
                         float ds, float de, float dn, float dw)
        {
            return new Block { Name = name, K = Kind.Residential, R = Rect.MinMaxRect(x0, z0, x1, z1), Edges = new[] { s, e, n, wst }, Depth = new[] { ds, de, dn, dw }, Reserved = new Rect[0] };
        }

        // ------------------------------------------------------------------ Ground: sidewalk ring + lawn / parking asphalt

        static void AddGround(MeshBuilder mb, Block blk, float y)
        {
            Rect r = blk.R;
            float top = y + 0.18f, h = 0.6f;
            float cy = top - h * 0.5f;
            // Sidewalk ring (its outer faces are the kerb)
            mb.AddBox(0, new Vector3(r.center.x, cy, r.yMin + Sidewalk * 0.5f), new Vector3(r.width, h, Sidewalk), Quaternion.identity, 2.5f);
            mb.AddBox(0, new Vector3(r.center.x, cy, r.yMax - Sidewalk * 0.5f), new Vector3(r.width, h, Sidewalk), Quaternion.identity, 2.5f);
            mb.AddBox(0, new Vector3(r.xMin + Sidewalk * 0.5f, cy, r.center.y), new Vector3(Sidewalk, h, r.height - Sidewalk * 2f), Quaternion.identity, 2.5f);
            mb.AddBox(0, new Vector3(r.xMax - Sidewalk * 0.5f, cy, r.center.y), new Vector3(Sidewalk, h, r.height - Sidewalk * 2f), Quaternion.identity, 2.5f);
            // Inside: lawn for the houses, asphalt for the bazaar
            float itop = y + 0.12f;
            mb.AddBox(blk.K == Kind.Market ? 2 : 1, new Vector3(r.center.x, itop - h * 0.5f, r.center.y),
                new Vector3(r.width - Sidewalk * 2f, h, r.height - Sidewalk * 2f), Quaternion.identity, blk.K == Kind.Market ? 8f : 5f);
        }

        // ------------------------------------------------------------------ Lots along one side of a block

        static void SideFrame(Rect r, int side, out Vector2 a, out Vector2 b, out Vector2 outward)
        {
            switch (side)
            {
                case 0: a = new Vector2(r.xMin, r.yMin); b = new Vector2(r.xMax, r.yMin); outward = Vector2.down; break;
                case 1: a = new Vector2(r.xMax, r.yMin); b = new Vector2(r.xMax, r.yMax); outward = Vector2.right; break;
                case 2: a = new Vector2(r.xMax, r.yMax); b = new Vector2(r.xMin, r.yMax); outward = Vector2.up; break;
                default: a = new Vector2(r.xMin, r.yMax); b = new Vector2(r.xMin, r.yMin); outward = Vector2.left; break;
            }
        }

        static void Frontage(Transform parent, Block blk, int side, float y, System.Random rng)
        {
            Vector2 a, b, outward;
            SideFrame(blk.R, side, out a, out b, out outward);
            Vector2 along = (b - a).normalized, inward = -outward;
            float len = Vector2.Distance(a, b);
            float depth = blk.Depth[side];
            bool res = blk.K == Kind.Residential;
            float setback = res ? 7f : 1.5f;
            float gap = res ? 3.5f : 0.4f;

            // South / north sides run the full length; east / west sides stop short of their lots
            float start = Sidewalk + 1f, end = len - Sidewalk - 1f;
            if (side == 1) { start = Sidewalk + LotSpan(blk, 0) + 2f; end = len - Sidewalk - LotSpan(blk, 2) - 2f; }
            if (side == 3) { start = Sidewalk + LotSpan(blk, 2) + 2f; end = len - Sidewalk - LotSpan(blk, 0) - 2f; }

            Vector2 line = a + inward * Sidewalk;
            Vector3 out3 = new Vector3(outward.x, 0f, outward.y);
            Quaternion face = Quaternion.LookRotation(out3, Vector3.up);
            ModelSpec[] list = blk.Edges[side];
            int pick = rng.Next(list.Length);
            float cursor = start;
            int guard = 0;
            while (cursor < end - 6f && guard++ < 60)
            {
                // First model in the cycle that still fits
                ModelSpec spec = null;
                Bounds bb = default(Bounds);
                float scale = 1f;
                for (int k = 0; k < list.Length; k++)
                {
                    ModelSpec cand = list[(pick + k) % list.Length];
                    Bounds cb;
                    if (!RealisticAssets.TryGetBounds(cand, out cb)) continue;
                    float sc = Mathf.Min(1f, (depth - setback) / Mathf.Max(0.1f, cb.size.z));
                    if (cursor + cb.size.x * sc > end) continue;
                    spec = cand; bb = cb; scale = sc; pick = pick + k + 1;
                    break;
                }
                if (spec == null) break;
                float wdt = bb.size.x * scale, dpt = bb.size.z * scale;
                Vector2 c = line + along * (cursor + wdt * 0.5f) + inward * (setback + dpt * 0.5f);
                if (Overlaps(blk, c, Mathf.Max(wdt, dpt) * 0.5f))
                {
                    cursor += 8f;
                    continue;
                }

                GameObject go = RealisticAssets.Spawn(spec, parent, new Vector3(c.x, y + 0.13f, c.y), face, scale);
                if (go != null)
                {
                    Layers.SetLayerRecursive(go, Layers.Default);
                    if (Enterable.Contains(spec))
                    {
                        if (!AddMeshColliders(go)) RealisticAssets.AddPieceColliders(go, 1.5f);
                        WalkInHouses.Add(go);
                        Vector2 door = line + along * (cursor + wdt * 0.5f) + inward * setback;
                        EnterableDoors.Add(new Ray(new Vector3(door.x, y + 0.2f, door.y), new Vector3(inward.x, 0f, inward.y)));
                    }
                    else
                    {
                        RealisticAssets.AddPieceColliders(go, 1.5f);
                        if (res)
                        {
                            // not walk-in as a model: its front door opens into a furnished home room
                            Vector2 hd = line + along * (cursor + wdt * 0.5f) + inward * Mathf.Max(1f, setback - 1.2f);
                            Services.RegisterHouse(new Vector3(hd.x, y + 0.2f, hd.y), face);
                        }
                    }
                    PlacedCount++;

                    if (res && FencedHouse.Contains(spec)) Yard(parent, line, along, inward, cursor, wdt, setback, y, face, rng);
                    if (!res)
                    {
                        // Bazaar shops are places to use (shops, the local police post, clinic, garage...)
                        int k = bazaarShop++;
                        ServiceKind sk = spec == Mall ? ServiceKind.Mall : BazaarKinds[k % BazaarKinds.Length];
                        bool extraClub = sk == ServiceKind.Nightclub && k >= BazaarNames.Length;   // one club in the bazaar is enough
                        if (extraClub) sk = ServiceKind.Restaurant;
                        Vector2 door = line + along * (cursor + wdt * 0.5f) - inward * 1.2f;
                        string nm = extraClub ? "Bazaar Sweet House" : "Bazaar " + (sk == ServiceKind.Mall ? "Mall" : BazaarNames[k % BazaarNames.Length]) + (k >= BazaarNames.Length && sk != ServiceKind.Mall ? " " + (k / BazaarNames.Length + 1) : "");
                        Services.Register(nm, sk, new Vector3(door.x, y + 0.2f, door.y), Quaternion.LookRotation(new Vector3(-inward.x, 0f, -inward.y)));
                    }
                    if (!res && rng.NextDouble() < 0.6)
                    {
                        // Bikes parked in front of the shop
                        int n = 1 + rng.Next(3);
                        for (int k = 0; k < n; k++)
                        {
                            Vector2 bp = line + along * (cursor + 1.5f + k * 1.1f) - inward * 1.4f;
                            CityDresser.Prop(CityDresser.Bikes[rng.Next(CityDresser.Bikes.Length)], parent, new Vector3(bp.x, y + 0.2f, bp.y),
                                face * Quaternion.Euler(0f, 180f + (float)rng.NextDouble() * 14f - 7f, 0f), 180f, 3f);
                        }
                    }
                }
                cursor += wdt + gap;
            }
        }

        static int bazaarShop;
        static readonly ServiceKind[] BazaarKinds = { ServiceKind.Restaurant, ServiceKind.GunShop, ServiceKind.Clothing, ServiceKind.Garage, ServiceKind.Store, ServiceKind.Police,
            ServiceKind.Hospital, ServiceKind.CarDealer, ServiceKind.Bank, ServiceKind.Nightclub, ServiceKind.Hotel, ServiceKind.RealEstate, ServiceKind.Store };
        static readonly string[] BazaarNames = { "Dhaba", "Gun Shop", "Fashion House", "Auto Shop", "Kirana Store", "Police Post", "Clinic", "Car Dealer", "Bank", "Club Mirchi", "Guest House", "Property Office", "Supermarket" };

        /// <summary>How far the lots of one side reach into the block (to keep the corner lots from overlapping).</summary>
        static float LotSpan(Block blk, int side)
        {
            return blk.Edges[side] == null ? 0f : blk.Depth[side];
        }

        static bool Overlaps(Block blk, Vector2 c, float radius)
        {
            foreach (Rect r in blk.Reserved)
                if (c.x + radius > r.xMin && c.x - radius < r.xMax && c.y + radius > r.yMin && c.y - radius < r.yMax) return true;
            return false;
        }

        /// <summary>Front yard of a house: chain-link fence with a path gap, a car on the driveway, a bin by the gate.</summary>
        static void Yard(Transform parent, Vector2 line, Vector2 along, Vector2 inward, float lotStart, float lotW, float setback,
                         float y, Quaternion face, System.Random rng)
        {
            float py = y + 0.13f;
            bool car = rng.NextDouble() < 0.55;
            float pathAt = lotStart + lotW * 0.5f;
            float driveAt = lotStart + lotW - 1.6f;
            // Trimmed hedge along the front, with gaps for the garden path and the driveway
            var cuts = new List<Vector2> { new Vector2(pathAt - 1.3f, pathAt + 1.3f) };
            if (car) cuts.Add(new Vector2(driveAt - 1.8f, driveAt + 1.8f));
            cuts.Sort((p, q) => p.x.CompareTo(q.x));
            float s0 = lotStart + 0.4f, sEnd = lotStart + lotW - 0.4f;
            foreach (Vector2 cut in cuts)
            {
                Hedge(line, along, inward, s0, Mathf.Min(cut.x, sEnd), py);
                s0 = Mathf.Max(s0, cut.y);
            }
            Hedge(line, along, inward, s0, sEnd, py);
            if (car)
            {
                Vector2 cp = line + along * driveAt + inward * (setback * 0.5f + 0.3f);
                CityDresser.ParkedCar(parent, new Vector3(cp.x, py, cp.y), face * Quaternion.Euler(0f, rng.NextDouble() < 0.5 ? 0f : 180f, 0f), rng);
            }
            Vector2 bin = line + along * (pathAt + 1.9f) + inward * 1.2f;
            CityDresser.Prop(CityDresser.Bin, parent, new Vector3(bin.x, py, bin.y), face, 25f, 2.5f);
        }

        static MeshBuilder hedgeMb;
        static Transform hedgeCols;

        static void Hedge(Vector2 line, Vector2 along, Vector2 inward, float from, float to, float y)
        {
            if (to - from < 0.8f) return;
            float mid = (from + to) * 0.5f;
            Vector2 p = line + along * mid + inward * 0.7f;
            Quaternion rot = Quaternion.LookRotation(new Vector3(along.x, 0f, along.y), Vector3.up);
            Vector3 c = new Vector3(p.x, y + 0.5f, p.y);
            Vector3 size = new Vector3(0.75f, 1.0f, to - from);
            hedgeMb.AddBox(0, c, size, rot, 1.2f);
            var col = new GameObject("HedgeCol");
            col.transform.SetParent(hedgeCols, false);
            col.transform.SetPositionAndRotation(c, rot);
            col.AddComponent<BoxCollider>().size = size;
        }

        // ------------------------------------------------------------------ Street furniture on the sidewalks

        static void DressStreets(Transform parent, Block blk, float y, System.Random rng)
        {
            float py = y + 0.18f;
            bool market = blk.K == Kind.Market;
            for (int side = 0; side < 4; side++)
            {
                Vector2 a, b, outward;
                SideFrame(blk.R, side, out a, out b, out outward);
                Vector2 along = (b - a).normalized, inward = -outward;
                float len = Vector2.Distance(a, b);
                Vector3 out3 = new Vector3(outward.x, 0f, outward.y);
                Quaternion faceRoad = Quaternion.LookRotation(out3, Vector3.up);
                Quaternion faceIn = Quaternion.LookRotation(-out3, Vector3.up);
                bool shoppingStreet = market && ((blk.Name == "M1" && side == 0) || (blk.Name == "M2" && side == 2));
                int n = 0;
                for (float t = 14f; t < len - 14f; t += market ? 20f : 22f, n++)
                {
                    Vector2 p = a + along * t;
                    if (Overlaps(blk, p, 2f)) continue;
                    // Street lamp at the kerb (arm over the road); power poles between them in the colony
                    if (!market && n % 2 == 1) CityDresser.Prop(PowerPole, parent, V(p + inward * 0.7f, py), faceRoad * Quaternion.Euler(0f, 90f, 0f), 160f, 5f);
                    else CityDresser.Prop(CityDresser.Lamp, parent, V(p + inward * 1.0f, py), faceRoad, 140f, 4.5f);

                    Vector2 q = a + along * (t + 10f);
                    if (t + 10f > len - 14f || Overlaps(blk, q, 2f)) continue;
                    int roll = (n + side) % 4;
                    if (shoppingStreet)
                    {
                        // Food carts along the bazaar kerb, benches and bins between them
                        CityDresser.Prop(FoodCart, parent, V(q + inward * 2.2f, py), faceIn, 200f, 5f);
                        Vector2 bq = q + along * 5f;
                        if (roll % 2 == 0) CityDresser.Prop(CityDresser.Bench, parent, V(bq + inward * 3.4f, py), faceRoad, 60f, 3.5f);
                        else CityDresser.Prop(CityDresser.Bin, parent, V(bq + inward * 3.2f, py), faceRoad, 25f, 2.5f);
                    }
                    else if (roll == 0) CityDresser.Prop(CityDresser.Hydrant, parent, V(q + inward * 0.9f, py), faceRoad, 90f, 6f);
                    else if (roll == 1) CityDresser.Prop(CityDresser.Bench, parent, V(q + inward * 3.4f, py), faceRoad, 60f, 3.5f);
                    else if (roll == 2 && market) CityDresser.Prop(CityDresser.Dumpster, parent, V(q + inward * 3.2f, py), faceRoad, 300f, 7f);
                    else CityDresser.Prop(CityDresser.Bin, parent, V(q + inward * 3.2f, py), faceRoad, 25f, 2.5f);
                }
            }
        }

        static Vector3 V(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }

        // ------------------------------------------------------------------ Parking lots behind the shops

        static void Parking(Transform parent, Block blk, float y, System.Random rng, MeshBuilder lines)
        {
            Rect r = blk.R;
            Rect inner = Rect.MinMaxRect(
                r.xMin + Sidewalk + LotSpan(blk, 3) + 4f, r.yMin + Sidewalk + LotSpan(blk, 0) + 4f,
                r.xMax - Sidewalk - LotSpan(blk, 1) - 4f, r.yMax - Sidewalk - LotSpan(blk, 2) - 4f);
            foreach (Rect res in blk.Reserved)
            {
                // The reserved corner of M2 is a car park too
                if (blk.Name == "M2") ParkingArea(parent, Rect.MinMaxRect(res.xMin + 3f, res.yMin + 2f, res.xMax - 2f, res.yMax - 3f), y, rng, lines, null);
            }
            if (inner.width < 12f || inner.height < 12f) return;
            ParkingArea(parent, inner, y, rng, lines, blk.Reserved);
        }

        static bool Inside(Rect[] avoid, float x, float z, float m)
        {
            if (avoid == null) return false;
            foreach (Rect r in avoid)
                if (x > r.xMin - m && x < r.xMax + m && z > r.yMin - m && z < r.yMax + m) return true;
            return false;
        }

        static void ParkingArea(Transform parent, Rect area, float y, System.Random rng, MeshBuilder lines, Rect[] avoid)
        {
            float py = y + 0.13f;
            const float stall = 2.8f, rowD = 5.4f, aisle = 7f;
            int placed = 0;
            for (float z = area.yMin; z + rowD * 2f + aisle <= area.yMax + 0.01f; z += rowD * 2f + aisle + 4f)
            {
                for (int row = 0; row < 2; row++)
                {
                    float rz = row == 0 ? z : z + rowD + aisle;
                    float carZ = rz + rowD * 0.5f;
                    Quaternion facing = Quaternion.Euler(0f, row == 0 ? 0f : 180f, 0f); // noses toward the aisle
                    for (float x = area.xMin; x + stall <= area.xMax; x += stall)
                    {
                        if (Inside(avoid, x + stall * 0.5f, carZ, 3f)) continue;
                        lines.AddBox(0, new Vector3(x, py + 0.01f, carZ), new Vector3(0.12f, 0.02f, rowD));
                        if (placed < 34 && rng.NextDouble() < 0.5)
                        {
                            CityDresser.ParkedCar(parent, new Vector3(x + stall * 0.5f, py, carZ), facing * Quaternion.Euler(0f, (float)rng.NextDouble() * 4f - 2f, 0f), rng);
                            placed++;
                        }
                    }
                }
                // Lamps on the divider between the double rows
                float dz = z + rowD * 2f + aisle + 2f;
                if (dz < area.yMax)
                    for (float x = area.xMin + 6f; x < area.xMax - 3f; x += 18f)
                        if (!Inside(avoid, x, dz, 2f)) CityDresser.Prop(CityDresser.Lamp2, parent, new Vector3(x, py, dz), Quaternion.identity, 90f, 4.5f);
            }
        }

        static void BarrierRow(Transform parent, Vector2 from, Vector2 to, float y)
        {
            Vector2 d = to - from;
            float len = d.magnitude;
            Vector2 dir = d / len;
            Quaternion rot = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y), Vector3.up) * Quaternion.Euler(0f, 90f, 0f);
            int i = 0;
            for (float t = 1f; t < len - 1f; t += 1.65f, i++)
            {
                if (Mathf.Abs(t - len * 0.5f) < 4f) continue; // entrance gap
                Vector2 p = from + dir * t;
                CityDresser.Prop(i % 5 == 4 ? Barrier2 : Barrier, parent, new Vector3(p.x, y, p.y), rot, 900f, 9f);
            }
        }

        // ------------------------------------------------------------------ Colliders for walk-in buildings

        /// <summary>Exact mesh colliders (walls, floors, door openings) so the player can walk inside; false when the meshes are not readable.</summary>
        static bool IsDoorPanel(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                if (n.StartsWith("door") && !n.StartsWith("doorframe")) return true;
            }
            return false;
        }

        internal static bool AddMeshColliders(GameObject go)
        {
            bool any = false;
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh m = mf.sharedMesh;
                if (m == null || !m.isReadable || m.vertexCount < 3) continue;
                var r = mf.GetComponent<Renderer>();
                if (r != null && r.bounds.size.magnitude < 0.3f) continue;
                if (IsDoorPanel(mf.transform, go.transform)) continue; // walk through doors (frames still collide)
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m;
                any = true;
            }
            return any;
        }
    }
}
