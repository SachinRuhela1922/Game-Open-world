using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds the four outer cities on their street grids: block ground and kerbs, buildings on every
    /// lot (the imported realistic models reused many times, plus procedural warehouses, motels,
    /// cabins, hotels, police stations, hospitals ...), street lamps, trees, parked cars and props,
    /// and each city's special district: Viceholow's beach and marina, Ironvale's container port,
    /// the cactus desert round Redstone, Pinecrest's lake.
    /// Procedural geometry is merged per 256 m chunk, so a whole district is a few dozen draw calls.
    /// </summary>
    public static partial class OuterCities
    {
        const string B = "Buildings/", P = "Props/";

        // Realistic models reused from the old city (same specs = same loaded template, no extra memory)
        static readonly ModelSpec Atlanta = new ModelSpec(B + "Tall/free__atlanta_corperate_office_building", Fit.Height, 150f) { Cull = 0.002f };
        static readonly ModelSpec Singapore = new ModelSpec(B + "Tall/singapore_office_skyscraper_free", Fit.Height, 100f) { Cull = 0.002f };
        static readonly ModelSpec London = new ModelSpec(B + "Tall/free_london_skyscraper", Fit.Height, 135f) { Cull = 0.002f };
        static readonly ModelSpec HongKong = new ModelSpec(B + "Tall/procedural_hong_kong_building", Fit.Height, 46f) { Cull = 0.002f };
        static ModelSpec NY(string part) { return new ModelSpec(B + "Tall/new_york_buildings", Fit.Scale, 30f) { Parts = new[] { part }, Cull = 0.002f }; }
        static readonly ModelSpec Whitehall = new ModelSpec(B + "Apartments/apartment1", Fit.Scale, 0.6f) { Cull = 0.015f };
        static readonly ModelSpec Panel = new ModelSpec(B + "Houses/ghar4", Fit.Height, 30f) { Cull = 0.015f };
        static readonly ModelSpec NightTower = new ModelSpec(B + "Houses/ghar3", Fit.Height, 42f) { Cull = 0.015f };
        static ModelSpec Chicago(string part) { return new ModelSpec(B + "Apartments/apartment4", Fit.Scale, 0.4f) { Parts = new[] { part }, Cull = 0.015f }; }
        static ModelSpec JJ(string part) { return new ModelSpec(B + "Apartments/apartment6", Fit.Scale, 0.5f) { Parts = new[] { part }, Cull = 0.015f }; }
        static ModelSpec ConcreteBlock(string part) { return new ModelSpec(B + "Apartments/apartment2", Fit.Scale, 1.6f) { Parts = new[] { part }, Cull = 0.03f }; }
        static readonly ModelSpec Abandoned = new ModelSpec(B + "Houses/ghar2", Fit.Height, 9f) { Cull = 0.03f };
        static readonly ModelSpec Derelict = new ModelSpec(B + "Apartments/apartment3", Fit.Height, 12f) { Cull = 0.03f };
        static readonly ModelSpec Midwest = new ModelSpec(B + "Apartments/apartment7", Fit.Scale, 0.01f) { Cull = 0.03f };
        static readonly ModelSpec SnackShop = new ModelSpec(B + "Shops/shop3", Fit.Scale, 0.8f) { Cull = 0.03f };
        static readonly ModelSpec CornerShop = new ModelSpec(B + "Shops/shop4", Fit.Scale, 0.01f) { Cull = 0.03f };

        // Poly Haven props (CC0)
        static readonly ModelSpec Barrel = new ModelSpec(P + "Industrial/Barrel_01/Barrel_01_1k", Fit.Height, 0.9f);
        static readonly ModelSpec Barrel3 = new ModelSpec(P + "Industrial/barrel_03/barrel_03_1k", Fit.Height, 0.9f);
        static readonly ModelSpec Crate = new ModelSpec(P + "Industrial/wooden_crate_01/wooden_crate_01_1k", Fit.Height, 1.0f);
        static readonly ModelSpec Crate2 = new ModelSpec(P + "Industrial/wooden_crate_02/wooden_crate_02_1k", Fit.Height, 0.8f);
        static readonly ModelSpec Tyre = new ModelSpec(P + "Industrial/old_tyre/old_tyre_1k", Fit.Length, 0.9f);
        static readonly ModelSpec Propane = new ModelSpec(P + "Industrial/propane_tank/propane_tank_1k", Fit.Height, 1.2f);
        static readonly ModelSpec AirCon = new ModelSpec(P + "Industrial/exterior_aircon_unit/exterior_aircon_unit_1k", Fit.Height, 1.1f);
        static readonly ModelSpec Shutter = new ModelSpec(P + "Industrial/rollershutter_door/rollershutter_door_1k", Fit.Height, 3.2f);
        static readonly ModelSpec Seating = new ModelSpec(P + "StreetFurniture/modular_street_seating/modular_street_seating_1k", Fit.Length, 2.4f);
        static readonly ModelSpec QuiverTrunk = new ModelSpec(P + "Desert/dead_quiver_trunk/dead_quiver_trunk_1k", Fit.Height, 4.5f) { Cull = 0.01f };
        static readonly ModelSpec SailShip = new ModelSpec(P + "Marine/dutch_ship_medium/dutch_ship_medium_1k", Fit.Length, 34f) { Cull = 0.004f };
        static readonly ModelSpec WoodPier = new ModelSpec(P + "Marine/modular_wooden_pier/modular_wooden_pier_1k", Fit.Scale, 1f) { Cull = 0.01f };

        /// <summary>City blocks for the world map, with their colour.</summary>
        public static readonly List<KeyValuePair<Rect, Color32>> MapBlocks = new List<KeyValuePair<Rect, Color32>>();
        public static int PlacedCount { get; private set; }

        const float Walk = 3.5f;   // sidewalk ring width
        const float Chunk = 256f;

        class Ctx
        {
            public WorldGenerator W;
            public CityDef C;
            public Transform Root, Models, Props;
            public System.Random Rng;
            public float Y;
            public readonly Dictionary<long, KitBatch> Batches = new Dictionary<long, KitBatch>();
            public int RealBudget, CarBudget, PropBudget;
            public readonly Queue<string> Specials = new Queue<string>();
            public int BlockIndex;

            public KitBatch At(float x, float z)
            {
                long key = ((long)Mathf.FloorToInt(x / Chunk) << 32) ^ (uint)Mathf.FloorToInt(z / Chunk);
                KitBatch b;
                if (!Batches.TryGetValue(key, out b))
                {
                    b = new KitBatch(C.Name + "_" + Batches.Count, Root);
                    Batches[key] = b;
                }
                return b;
            }

            public void Flush()
            {
                foreach (KitBatch b in Batches.Values) b.Flush();
                Batches.Clear();
            }
        }

        public static void Build(WorldGenerator w, Transform parent)
        {
            MapBlocks.Clear();
            PlacedCount = 0;
            clubCount = 0;
            int seed = 9001;
            foreach (CityDef c in WorldLayout.Cities)
            {
                var root = new GameObject("City_" + c.Name).transform;
                root.SetParent(parent, false);
                c.Root = root;
                var ctx = new Ctx { W = w, C = c, Root = root, Rng = new System.Random(seed++ * 7919), Y = c.PadY };
                ctx.Models = new GameObject("Models").transform;
                ctx.Models.SetParent(root, false);
                ctx.Props = new GameObject("Props").transform;
                ctx.Props.SetParent(root, false);

                switch (c.Theme)
                {
                    case CityTheme.Coastal:
                        ctx.RealBudget = 34; ctx.CarBudget = 26; ctx.PropBudget = 30;
                        foreach (string s in new[] { "POLICE", "HOSPITAL", "HOTEL", "MALL", "GUN SHOP", "FIRE DEPT", "AUTO SHOP", "STADIUM", "BANK", "CAR DEALER", "CLOTHES" }) ctx.Specials.Enqueue(s);
                        break;
                    case CityTheme.Industrial:
                        ctx.RealBudget = 10; ctx.CarBudget = 18; ctx.PropBudget = 70;
                        foreach (string s in new[] { "POLICE", "NIGHTCLUB", "HOSPITAL", "AUTO SHOP", "FIRE DEPT", "GUN SHOP", "DINER" }) ctx.Specials.Enqueue(s);
                        break;
                    case CityTheme.Desert:
                        ctx.RealBudget = 8; ctx.CarBudget = 16; ctx.PropBudget = 40;
                        foreach (string s in new[] { "GRAND HOTEL", "SHERIFF", "CLINIC", "SALOON", "NIGHTCLUB", "GUN SHOP", "BANK", "AUTO SHOP" }) ctx.Specials.Enqueue(s);
                        break;
                    case CityTheme.Residential:
                        ctx.RealBudget = 70; ctx.CarBudget = 60; ctx.PropBudget = 30;
                        foreach (string s in new[] { "SCHOOL", "SUPERMARKET", "LIBRARY", "CLINIC", "CLOTHES", "COMMUNITY HALL", "POLICE", "DINER", "REAL ESTATE" }) ctx.Specials.Enqueue(s);
                        break;
                    default:
                        ctx.RealBudget = 8; ctx.CarBudget = 14; ctx.PropBudget = 25;
                        foreach (string s in new[] { "POLICE", "RANGER STATION", "CLINIC", "GENERAL STORE", "AUTO SHOP", "GUN SHOP" }) ctx.Specials.Enqueue(s);
                        break;
                }

                BuildBlocks(ctx);
                StreetLamps(ctx);
                switch (c.Theme)
                {
                    case CityTheme.Coastal: Beach(ctx); break;
                    case CityTheme.Industrial: Port(ctx); break;
                    case CityTheme.Desert: break;
                    case CityTheme.Residential: break;
                    default: LakeSide(ctx); break;
                }
                ctx.Flush();
            }
            Countryside(w, parent);
            Debug.Log("[Open World Driver] Outer cities: " + PlacedCount + " realistic models reused, " + MapBlocks.Count + " blocks.");
        }

        // ================================================================== blocks and lots

        static void BuildBlocks(Ctx ctx)
        {
            CityDef c = ctx.C;
            var blocks = new List<Rect>();
            var mainFront = new List<int>(); // which side faces the main road: 1 north, -1 south, 0 none
            int nz = c.Zs.Length;
            for (int j = 0; j < nz - 1; j++)
            {
                var present = new List<int>();
                for (int i = 0; i < c.Xs.Length; i++)
                    if (c.XFrom[i] <= j && c.XTo[i] >= j + 1) present.Add(i);
                for (int k = 0; k < present.Count - 1; k++)
                {
                    int a = present[k], b = present[k + 1];
                    Rect r = Rect.MinMaxRect(c.Xs[a] + c.HalfWidthX(a), c.Zs[j] + c.HalfWidthZ(j), c.Xs[b] - c.HalfWidthX(b), c.Zs[j + 1] - c.HalfWidthZ(j + 1));
                    if (r.width < 20f || r.height < 20f) continue;
                    blocks.Add(r);
                    mainFront.Add(j + 1 == c.MainZ ? 1 : (j == c.MainZ ? -1 : 0));
                }
            }

            // Spread the special buildings over the town
            var specialAt = new Dictionary<int, string>();
            int ns = ctx.Specials.Count;
            for (int s = 0; s < ns; s++)
            {
                string sname = ctx.Specials.Dequeue();
                int bi = Mathf.Clamp(Mathf.RoundToInt((s + 0.5f) * blocks.Count / ns), 0, blocks.Count - 1);
                if (sname == "GRAND HOTEL")
                {
                    // the biggest block on the main road
                    float bestA = 0f;
                    for (int k = 0; k < blocks.Count; k++)
                        if (!specialAt.ContainsKey(k) && mainFront[k] != 0 && blocks[k].width * blocks[k].height > bestA) { bestA = blocks[k].width * blocks[k].height; bi = k; }
                }
                while (specialAt.ContainsKey(bi)) bi = (bi + 1) % blocks.Count;
                specialAt[bi] = sname;
            }

            for (int bi = 0; bi < blocks.Count; bi++)
            {
                ctx.BlockIndex = bi;
                Rect r = blocks[bi];
                bool park = c.Theme != CityTheme.Industrial && ctx.Rng.NextDouble() < 0.08 && !specialAt.ContainsKey(bi);
                Ground(ctx, r, park);
                MapBlocks.Add(new KeyValuePair<Rect, Color32>(r, MapColor(c.Theme, park)));
                Rect inner = Rect.MinMaxRect(r.xMin + Walk, r.yMin + Walk, r.xMax - Walk, r.yMax - Walk);
                if (park) { Park(ctx, inner); continue; }

                string special;
                specialAt.TryGetValue(bi, out special);
                if (special == "STADIUM") Debug.Log("[Open World Driver] Stadium block " + inner.width.ToString("0") + " x " + inner.height.ToString("0"));
                if (special == "STADIUM" && inner.width > 70f && inner.height > 55f) { Stadium(ctx, inner); continue; }
                if (special == "STADIUM") special = "SPORTS CLUB";
                if (special == "GRAND HOTEL" && inner.width > 66f && inner.height > 52f) { HotelBlock(ctx, inner, mainFront[bi] >= 0); continue; }
                if (special == "GRAND HOTEL") special = "HOTEL";
                float depthMax = DepthFor(c.Theme);
                if (inner.height >= depthMax * 1.6f)
                {
                    float d = inner.height * 0.5f;
                    Row(ctx, inner, true, Mathf.Min(depthMax, d), special);
                    Row(ctx, inner, false, Mathf.Min(depthMax, d), null);
                    // Back yards / service lanes between the two rows
                    float gapZ0 = inner.yMin + Mathf.Min(depthMax, d), gapZ1 = inner.yMax - Mathf.Min(depthMax, d);
                    if (gapZ1 - gapZ0 > 8f) Backyard(ctx, Rect.MinMaxRect(inner.xMin, gapZ0, inner.xMax, gapZ1));
                }
                else
                {
                    bool north = mainFront[bi] >= 0;
                    Row(ctx, inner, north, inner.height, special);
                }
            }
        }

        /// <summary>A football stadium filling a whole block: pitch, oval stands, floodlight masts.</summary>
        static void Stadium(Ctx ctx, Rect r)
        {
            KitBatch b = ctx.At(r.center.x, r.center.y);
            float y = ctx.Y + 0.12f;
            Vector3 c = new Vector3(r.center.x, y, r.center.y);
            float ax = r.width * 0.5f - 4f, az = r.height * 0.5f - 4f;
            // pitch with stripes
            b.Box(BuildingKit.Lawn, c + Vector3.up * 0.04f, new Vector3(ax * 1.05f, 0.08f, az * 1.05f), Quaternion.identity, 6f);
            for (int k = -3; k <= 3; k += 2)
                b.Box(BuildingKit.Painted(new Color(0.32f, 0.55f, 0.26f)), c + new Vector3(k * ax * 0.13f, 0.09f, 0f), new Vector3(ax * 0.13f, 0.02f, az * 1.05f), Quaternion.identity, 4f);
            b.Box(BuildingKit.White, c + Vector3.up * 0.1f, new Vector3(0.3f, 0.02f, az * 1.05f), Quaternion.identity, 2f);
            // stands: an oval of raked seating blocks
            int seg = 40;
            Material seats = BuildingKit.Painted(new Color(0.75f, 0.12f, 0.12f));
            Material conc = BuildingKit.Concrete;
            for (int i = 0; i < seg; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / seg;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 inner = c + new Vector3(Mathf.Cos(a) * ax * 0.62f, 0f, Mathf.Sin(a) * az * 0.62f);
                Vector3 outer = c + new Vector3(Mathf.Cos(a) * ax * 0.98f, 0f, Mathf.Sin(a) * az * 0.98f);
                float depth = Vector3.Distance(inner, outer);
                float segLen = 2f * Mathf.PI * Mathf.Sqrt((ax * ax + az * az) * 0.5f) * 0.8f / seg + 2f;
                Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                Vector3 mid = (inner + outer) * 0.5f;
                b.Solid(conc, outer - dir * 0.6f + Vector3.up * 7.5f, new Vector3(segLen, 15f, 1.2f), rot, 4f);
                // seating rake: tilted slab from the pitch edge up to the back wall
                Quaternion rake = rot * Quaternion.Euler(-Mathf.Atan2(13f, depth) * Mathf.Rad2Deg, 0f, 0f);
                b.Box(seats, (inner + outer) * 0.5f + Vector3.up * 7f - dir * depth * 0.05f, new Vector3(segLen, 0.4f, Mathf.Sqrt(depth * depth + 169f)), rake, 3f);
                b.Box(conc, outer + Vector3.up * 15f, new Vector3(segLen, 2.2f, 1f), rot, 3f);
            }
            // floodlight masts at the four corners
            for (int k = 0; k < 4; k++)
            {
                Vector3 m = c + new Vector3((k % 2 == 0 ? -1f : 1f) * ax * 0.9f, 0f, (k < 2 ? -1f : 1f) * az * 0.9f);
                b.Solid(BuildingKit.Steel, m + Vector3.up * 19f, new Vector3(1.2f, 38f, 1.2f), Quaternion.identity, 4f);
                Quaternion face = Quaternion.LookRotation(new Vector3(c.x - m.x, 0f, c.z - m.z).normalized);
                b.Box(BuildingKit.Neon(new Color(1f, 0.97f, 0.9f)), m + Vector3.up * 38f, new Vector3(6f, 3f, 0.4f), face, 2f);
            }
            BuildingKit.Sign(ctx.Props, "VICEHOLOW STADIUM", c + new Vector3(0f, 17.5f, -az * 0.98f - 0.8f), Quaternion.Euler(0f, 180f, 0f), 2.2f, new Color(1f, 0.85f, 0.3f));
            string label = WorldLayout.CityTitle(ctx.C) + " Stadium";
            ctx.W.Landmarks.Add(new MapLandmark { Name = label, Pos = new Vector2(c.x, c.z), Kind = 4 });
            MapBlocks.Add(new KeyValuePair<Rect, Color32>(Rect.MinMaxRect(c.x - ax * 0.5f, c.z - az * 0.5f, c.x + ax * 0.5f, c.z + az * 0.5f), new Color32(70, 140, 62, 255)));
        }

        static float DepthFor(CityTheme t)
        {
            switch (t)
            {
                case CityTheme.Coastal: return 48f;
                case CityTheme.Industrial: return 58f;
                case CityTheme.Desert: return 32f;
                case CityTheme.Residential: return 30f;
                default: return 36f;
            }
        }

        static Color32 MapColor(CityTheme t, bool park)
        {
            if (park) return new Color32(70, 128, 62, 255);
            switch (t)
            {
                case CityTheme.Coastal: return new Color32(214, 196, 200, 255);
                case CityTheme.Industrial: return new Color32(150, 146, 140, 255);
                case CityTheme.Desert: return new Color32(206, 170, 128, 255);
                case CityTheme.Residential: return new Color32(198, 168, 150, 255);
                default: return new Color32(150, 128, 98, 255);
            }
        }

        static Material GroundMat(CityTheme t)
        {
            switch (t)
            {
                case CityTheme.Industrial: return BuildingKit.Asphalt;
                case CityTheme.Desert: return BuildingKit.Dirt;
                default: return BuildingKit.Lawn;
            }
        }

        /// <summary>Kerbed sidewalk ring round the block, and the block's own ground inside.</summary>
        static void Ground(Ctx ctx, Rect r, bool park)
        {
            float y = ctx.Y;
            KitBatch b = ctx.At(r.center.x, r.center.y);
            float h = 0.6f, top = y + 0.18f, cy = top - h * 0.5f;
            Material walk = BuildingKit.Sidewalk;
            b.Solid(walk, new Vector3(r.center.x, cy, r.yMin + Walk * 0.5f), new Vector3(r.width, h, Walk), Quaternion.identity, 2.5f);
            b.Solid(walk, new Vector3(r.center.x, cy, r.yMax - Walk * 0.5f), new Vector3(r.width, h, Walk), Quaternion.identity, 2.5f);
            b.Solid(walk, new Vector3(r.xMin + Walk * 0.5f, cy, r.center.y), new Vector3(Walk, h, r.height - Walk * 2f), Quaternion.identity, 2.5f);
            b.Solid(walk, new Vector3(r.xMax - Walk * 0.5f, cy, r.center.y), new Vector3(Walk, h, r.height - Walk * 2f), Quaternion.identity, 2.5f);
            Material g = park ? BuildingKit.Lawn : GroundMat(ctx.C.Theme);
            b.Solid(g, new Vector3(r.center.x, y + 0.12f - h * 0.5f, r.center.y), new Vector3(r.width - Walk * 2f, h, r.height - Walk * 2f), Quaternion.identity, 6f);
        }

        /// <summary>One row of lots along a block's north (facing +Z) or south side.</summary>
        static void Row(Ctx ctx, Rect inner, bool north, float depth, string special)
        {
            System.Random rng = ctx.Rng;
            Quaternion face = north ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            float zc = north ? inner.yMax - depth * 0.5f : inner.yMin + depth * 0.5f;
            float cursor = inner.xMin;
            int guard = 0;
            while (inner.xMax - cursor > 14f && guard++ < 40)
            {
                float want = LotWidth(ctx.C.Theme, rng);
                if (special != null) want = Mathf.Max(want, 42f);
                float left = inner.xMax - cursor;
                float lw = Mathf.Min(want, left);
                if (left - lw < 16f) lw = left;
                var o = new Vector3(cursor + lw * 0.5f, ctx.Y + 0.12f, zc);
                if (special != null)
                {
                    Special(ctx, special, o, face, lw, depth);
                    special = null;
                }
                else
                {
                    FillLot(ctx, o, face, lw, depth);
                }
                cursor += lw;
            }
        }

        static float LotWidth(CityTheme t, System.Random rng)
        {
            switch (t)
            {
                case CityTheme.Coastal: return 28f + (float)rng.NextDouble() * 26f;
                case CityTheme.Industrial: return 46f + (float)rng.NextDouble() * 36f;
                case CityTheme.Desert: return rng.NextDouble() < 0.18 ? 50f : 22f + (float)rng.NextDouble() * 12f;
                case CityTheme.Residential: return 17f + (float)rng.NextDouble() * 5f;
                default: return 26f + (float)rng.NextDouble() * 12f;
            }
        }

        static Vector3 Local(Vector3 o, Quaternion face, float x, float z) { return o + face * new Vector3(x, 0f, z); }

        static void FillLot(Ctx ctx, Vector3 o, Quaternion face, float w, float d)
        {
            switch (ctx.C.Theme)
            {
                case CityTheme.Coastal: CoastalLot(ctx, o, face, w, d); break;
                case CityTheme.Industrial: IndustrialLot(ctx, o, face, w, d); break;
                case CityTheme.Desert: DesertLot(ctx, o, face, w, d); break;
                case CityTheme.Residential: ResidentialLot(ctx, o, face, w, d); break;
                default: ForestLot(ctx, o, face, w, d); break;
            }
        }

        // ------------------------------------------------------------------ Viceholow

        static readonly string[] ShopNames = { "SURF SHOP", "PIZZA", "CAFE", "BAR", "DINER", "TACOS", "ICE CREAM", "PAWN", "LIQUOR", "TATTOO", "BURGERS", "GYM" };

        static void CoastalLot(Ctx ctx, Vector3 o, Quaternion face, float w, float d)
        {
            System.Random rng = ctx.Rng;
            KitBatch b = ctx.At(o.x, o.z);
            CityDef c = ctx.C;
            // Downtown towers along Viceholow Boulevard, lower buildings toward the edges
            float dz = Mathf.Abs(o.z - c.Zs[c.MainZ]);
            bool downtown = dz < 170f && o.x < c.Area.xMax - 130f && o.x > c.Area.xMin + 80f;
            double roll = rng.NextDouble();

            if (downtown && ctx.RealBudget > 0 && roll < 0.55)
            {
                ModelSpec[] towers = { Atlanta, Singapore, London, HongKong, NY("g2"), NY("g6"), NY("g3"), NY("metlife"), NY("tower_one"), NightTower, Whitehall, Panel };
                if (PlaceFitted(ctx, towers[rng.Next(towers.Length)], o, face, w - 4f, d - 4f, 0.65f + (float)rng.NextDouble() * 0.35f)) return;
            }
            if (downtown && roll < 0.8)
            {
                int floors = 8 + rng.Next(14);
                BuildingKit.Civic(b, ctx.Props, Local(o, face, 0f, 0f), face, w - 6f, Mathf.Min(d - 6f, 30f), floors, rng.NextDouble() < 0.5 ? 3 : rng.Next(3),
                    BuildingKit.PastelWalls[rng.Next(BuildingKit.PastelWalls.Length)], null, Color.white);
                return;
            }
            if (roll < 0.15 && ctx.RealBudget > 0)
            {
                ModelSpec[] mid = { Chicago("Building 1"), Chicago("Building 2"), JJ("Low-poly Building 1"), JJ("Low-poly Building 3"), JJ("Low-poly Building 5"), Midwest, SnackShop, CornerShop };
                if (PlaceFitted(ctx, mid[rng.Next(mid.Length)], o, face, w - 4f, d - 6f, 1f)) return;
            }
            if (roll < 0.30)
            {
                // Pastel beach house with a pool and palms
                Color wall = BuildingKit.PastelWalls[rng.Next(BuildingKit.PastelWalls.Length)];
                float bw = Mathf.Min(w - 8f, 18f), bd = Mathf.Min(d * 0.45f, 14f);
                BuildingKit.Adobe(b, Local(o, face, 0f, -d * 0.5f + bd * 0.5f + 4f), face, bw, bd, wall, rng);
                b.Box(BuildingKit.Concrete, Local(o, face, 0f, d * 0.12f) + Vector3.up * 0.05f, new Vector3(Mathf.Min(w - 6f, 14f), 0.1f, 8f), face, 3f);
                b.Box(BuildingKit.Pool, Local(o, face, 0f, d * 0.12f) + Vector3.up * 0.11f, new Vector3(Mathf.Min(w - 8f, 11f), 0.05f, 5.5f), face, 3f);
                BuildingKit.Palm(b, Local(o, face, -w * 0.5f + 2.5f, d * 0.35f), 7f + (float)rng.NextDouble() * 4f, rng);
                BuildingKit.Palm(b, Local(o, face, w * 0.5f - 2.5f, d * 0.3f), 7f + (float)rng.NextDouble() * 4f, rng);
                MaybeParkedCar(ctx, Local(o, face, w * 0.25f, d * 0.5f - 3.5f), face * Quaternion.Euler(0f, 90f, 0f));
                return;
            }
            if (roll < 0.40 && clubCount == 0)
            {
                BuildingKit.Nightclub(b, ctx.Props, Local(o, face, 0f, d * 0.5f - 13f), face, w - 6f, 20f,
                    new[] { new Color(1f, 0.2f, 0.6f), new Color(0.3f, 0.9f, 1f), new Color(0.7f, 0.3f, 1f) }[rng.Next(3)]);
                MaybeParkedCar(ctx, Local(o, face, w * 0.3f, d * 0.5f - 1.5f), face * Quaternion.Euler(0f, 90f, 0f));
                // every club on the strip is a real, walk-in club
                string clubName = WorldLayout.CityTitle(ctx.C) + " " + ClubNames[clubCount++ % ClubNames.Length] + (clubCount > ClubNames.Length ? " " + (clubCount / ClubNames.Length + 1) : "");
                Services.Register(clubName, ServiceKind.Nightclub, Local(o, face, 0f, d * 0.5f - 1.6f) + Vector3.up * 0.1f, face);
                return;
            }
            if (roll < 0.48 && w > 32f)
            {
                BuildingKit.ParkingGarage(b, ctx.Props, Local(o, face, 0f, 0f), face, w - 4f, Mathf.Min(d - 4f, 40f), 3 + rng.Next(3));
                return;
            }
            if (roll < 0.75)
            {
                // Low-rise shops with apartments above
                int floors = 2 + rng.Next(4);
                string shop = ShopNames[rng.Next(ShopNames.Length)];
                BuildingKit.Civic(b, ctx.Props, Local(o, face, 0f, d * 0.5f - 11f), face, w - 4f, 18f, floors, rng.Next(3),
                    BuildingKit.PastelWalls[rng.Next(BuildingKit.PastelWalls.Length)], shop, new Color(1f, 0.85f, 0.4f));
                ServiceKind sk;
                if (Services.KindFor(shop, out sk)) Services.Register(WorldLayout.CityTitle(ctx.C) + " " + Title(shop), sk, Local(o, face, 0f, d * 0.5f - 0.5f), face);
                if (rng.NextDouble() < 0.5) Roof(ctx, Local(o, face, w * 0.2f, d * 0.5f - 14f) + Vector3.up * (floors * 3.6f + 0.05f));
                return;
            }
            // Mid-rise apartment block
            BuildingKit.Civic(b, ctx.Props, Local(o, face, 0f, 0f), face, w - 6f, Mathf.Min(d - 8f, 26f), 4 + rng.Next(6), rng.Next(4),
                BuildingKit.PastelWalls[rng.Next(BuildingKit.PastelWalls.Length)], null, Color.white);
            BuildingKit.Palm(b, Local(o, face, -w * 0.5f + 2f, d * 0.5f - 2f), 8f, rng);
        }

        // ------------------------------------------------------------------ Ironvale

        static readonly Color[] IndustrialWalls =
        {
            new Color(0.62f, 0.64f, 0.66f), new Color(0.35f, 0.45f, 0.55f), new Color(0.72f, 0.66f, 0.52f), new Color(0.55f, 0.30f, 0.22f),
            new Color(0.40f, 0.50f, 0.40f), new Color(0.85f, 0.85f, 0.82f),
        };

        static void IndustrialLot(Ctx ctx, Vector3 o, Quaternion face, float w, float d)
        {
            System.Random rng = ctx.Rng;
            KitBatch b = ctx.At(o.x, o.z);
            double roll = rng.NextDouble();
            if (roll < 0.42)
            {
                float bd = Mathf.Min(d - 10f, 42f), bw = w - 8f;
                Vector3 c = Local(o, face, 0f, d * 0.5f - 6f - bd * 0.5f);
                BuildingKit.Warehouse(b, c, face, bw, bd, 9f + (float)rng.NextDouble() * 5f, IndustrialWalls[rng.Next(IndustrialWalls.Length)], rng);
                for (int k = 0; k < 3; k++) RandomProp(ctx, Local(o, face, -w * 0.5f + 3f + (float)rng.NextDouble() * (w - 6f), d * 0.5f - 2.5f), new[] { Barrel, Barrel3, Crate, Crate2, Tyre, Propane });
                if (rng.NextDouble() < 0.4) Roof(ctx, c + Vector3.up * 13.5f);
                MaybeParkedCar(ctx, Local(o, face, w * 0.35f, d * 0.5f - 3f), face * Quaternion.Euler(0f, 90f, 0f));
                return;
            }
            if (roll < 0.60 && w >= 48f)
            {
                BuildingKit.Factory(b, ctx.Props, Local(o, face, 0f, 0f), face, w - 6f, d - 6f, rng);
                return;
            }
            if (roll < 0.76)
            {
                // Container yard
                b.Box(BuildingKit.Concrete, o + Vector3.up * 0.03f, new Vector3(w - 2f, 0.06f, d - 2f), face, 6f);
                for (float z = -d * 0.5f + 4f; z < d * 0.5f - 4f; z += 3.4f)
                    for (float x = -w * 0.5f + 7f; x < w * 0.5f - 7f; x += 13.5f)
                        if (rng.NextDouble() < 0.75) BuildingKit.ContainerStack(b, Local(o, face, x, z), face, 1 + rng.Next(3), rng);
                return;
            }
            if (roll < 0.84)
            {
                BuildingKit.ConstructionSite(b, Local(o, face, 0f, 0f), face, w - 4f, d - 4f, rng);
                return;
            }
            if (ctx.RealBudget > 0)
            {
                ModelSpec[] homes = { Derelict, Abandoned, ConcreteBlock("building 1"), ConcreteBlock("building 4"), ConcreteBlock("building 5"), Midwest };
                if (PlaceFitted(ctx, homes[rng.Next(homes.Length)], o, face, w - 6f, d - 8f, 1f)) return;
            }
            // Brick workers' flats
            BuildingKit.Civic(b, ctx.Props, Local(o, face, 0f, 0f), face, w - 8f, Mathf.Min(d - 8f, 22f), 3 + rng.Next(3), 2, new Color(0.3f, 0.3f, 0.32f), null, Color.white);
        }

        // ------------------------------------------------------------------ Redstone

        static readonly string[] DesertShops = { "DINER", "SALOON", "GENERAL STORE", "AUTO REPAIR", "PAWN", "BAR", "MOTOR PARTS", "CAFE" };

        static void DesertLot(Ctx ctx, Vector3 o, Quaternion face, float w, float d)
        {
            System.Random rng = ctx.Rng;
            KitBatch b = ctx.At(o.x, o.z);
            double roll = rng.NextDouble();
            if (w >= 44f)
            {
                if (roll < 0.5)
                {
                    BuildingKit.Motel(b, ctx.Props, Local(o, face, 0f, d * 0.5f - 16f), face, w - 6f, BuildingKit.WarmWalls[rng.Next(BuildingKit.WarmWalls.Length)], rng);
                    Services.Register(WorldLayout.CityTitle(ctx.C) + " Motel", ServiceKind.Hotel, Local(o, face, 0f, d * 0.5f - 2f), face);
                }
                else
                {
                    BuildingKit.FuelStation(b, ctx.Props, Local(o, face, 0f, d * 0.5f - 17.5f), face, new[] { new Color(0.8f, 0.1f, 0.1f), new Color(0.1f, 0.4f, 0.8f), new Color(0.1f, 0.6f, 0.25f) }[rng.Next(3)]);
                    Services.Register(WorldLayout.CityTitle(ctx.C) + " Gas Station", ServiceKind.GasStation, Local(o, face, 0f, d * 0.5f - 6f), face);
                }
                MaybeParkedCar(ctx, Local(o, face, -w * 0.3f, d * 0.5f - 4f), face * Quaternion.Euler(0f, 90f, 0f));
                MaybeParkedCar(ctx, Local(o, face, w * 0.32f, -d * 0.1f), face);
                return;
            }
            if (roll < 0.60)
            {
                float bw = Mathf.Min(w - 6f, 14f), bd = Mathf.Min(d - 10f, 12f);
                BuildingKit.Adobe(b, Local(o, face, 0f, d * 0.5f - 6f - bd * 0.5f), face, bw, bd, BuildingKit.WarmWalls[rng.Next(BuildingKit.WarmWalls.Length)], rng);
                for (int k = 0; k < 2; k++) BuildingKit.Cactus(b, Local(o, face, ((float)rng.NextDouble() - 0.5f) * (w - 4f), -d * 0.5f + 3f + (float)rng.NextDouble() * 5f), rng);
                BuildingKit.DesertShrub(b, Local(o, face, w * 0.4f, d * 0.4f), rng);
                MaybeParkedCar(ctx, Local(o, face, w * 0.5f - 3f, d * 0.5f - 7f), face);
                if (rng.NextDouble() < 0.35) RandomProp(ctx, Local(o, face, -w * 0.4f, 0f), new[] { Tyre, Barrel3, Propane });
                return;
            }
            if (roll < 0.72 && ctx.RealBudget > 0)
            {
                if (PlaceFitted(ctx, rng.NextDouble() < 0.5 ? SnackShop : CornerShop, o, face, w - 4f, d - 4f, 1f)) return;
            }
            if (roll < 0.88)
            {
                BuildingKit.Civic(b, ctx.Props, Local(o, face, 0f, d * 0.5f - 9f), face, w - 4f, 14f, 1 + rng.Next(2), 0,
                    new Color(0.6f, 0.35f, 0.2f), DesertShops[rng.Next(DesertShops.Length)], new Color(1f, 0.55f, 0.25f));
                MaybeParkedCar(ctx, Local(o, face, 0f, d * 0.5f - 1.5f), face * Quaternion.Euler(0f, 90f, 0f));
                return;
            }
            BuildingKit.Barn(b, Local(o, face, 0f, 0f), face, Mathf.Min(w - 6f, 14f), Mathf.Min(d - 6f, 18f));
            for (int k = 0; k < 3; k++) BuildingKit.Cactus(b, Local(o, face, ((float)rng.NextDouble() - 0.5f) * w, ((float)rng.NextDouble() - 0.5f) * d * 0.2f + d * 0.4f), rng);
        }

        // ------------------------------------------------------------------ Pinecrest

        static readonly string[] ForestShops = { "LODGE", "OUTFITTERS", "DINER", "BAKERY", "HARDWARE", "TAVERN", "BAIT & TACKLE" };

        static void ForestLot(Ctx ctx, Vector3 o, Quaternion face, float w, float d)
        {
            System.Random rng = ctx.Rng;
            KitBatch b = ctx.At(o.x, o.z);
            double roll = rng.NextDouble();
            if (roll < 0.14 && ctx.RealBudget > 0)
            {
                // A walk-in house from the colony
                ModelSpec[] homes = { ColonyBuilder.HouseA, ColonyBuilder.HouseB, ColonyBuilder.HouseC };
                ModelSpec spec = homes[rng.Next(homes.Length)];
                Bounds bb;
                if (RealisticAssets.TryGetBounds(spec, out bb) && bb.size.x < w - 2f && bb.size.z < d - 4f)
                {
                    Vector3 c = Local(o, face, 0f, d * 0.5f - 5f - bb.size.z * 0.5f);
                    GameObject go = RealisticAssets.Spawn(spec, ctx.Models, c + Vector3.up * 0.01f, face);
                    if (go != null)
                    {
                        Layers.SetLayerRecursive(go, Layers.Default);
                        if (!ColonyBuilder.AddMeshColliders(go)) RealisticAssets.AddPieceColliders(go, 1.5f);
                        ColonyBuilder.WalkInHouses.Add(go);
                        Vector3 door = Local(o, face, 0f, d * 0.5f - 5f);
                        Vector3 inward = face * Vector3.back;
                        ColonyBuilder.EnterableDoors.Add(new Ray(new Vector3(door.x, ctx.Y + 0.2f, door.z), inward));
                        ctx.RealBudget--;
                        PlacedCount++;
                        Firs(ctx, b, o, face, w, d, 2);
                        return;
                    }
                }
            }
            if (roll < 0.72)
            {
                float bw = Mathf.Min(w - 8f, 12f), bd = Mathf.Min(d - 14f, 10f);
                BuildingKit.Cabin(b, Local(o, face, 0f, d * 0.5f - 7f - bd * 0.5f), face, bw, bd, rng);
                Firs(ctx, b, o, face, w, d, 3 + rng.Next(3));
                MaybeParkedCar(ctx, Local(o, face, w * 0.5f - 3f, d * 0.5f - 6f), face);
                if (rng.NextDouble() < 0.3) RandomProp(ctx, Local(o, face, -w * 0.35f, -d * 0.2f), new[] { Crate, Barrel, Propane });
                return;
            }
            if (roll < 0.82)
            {
                BuildingKit.Barn(b, Local(o, face, 0f, -d * 0.1f), face, Mathf.Min(w - 6f, 14f), Mathf.Min(d - 8f, 18f));
                Firs(ctx, b, o, face, w, d, 2);
                return;
            }
            BuildingKit.Civic(b, ctx.Props, Local(o, face, 0f, d * 0.5f - 10f), face, w - 6f, 15f, 1 + rng.Next(2), 2,
                new Color(0.25f, 0.35f, 0.25f), ForestShops[rng.Next(ForestShops.Length)], new Color(1f, 0.9f, 0.6f));
            Firs(ctx, b, o, face, w, d, 2);
        }

        static void Firs(Ctx ctx, KitBatch b, Vector3 o, Quaternion face, float w, float d, int n)
        {
            for (int k = 0; k < n; k++)
            {
                float x = ((float)ctx.Rng.NextDouble() - 0.5f) * (w - 4f);
                float z = -d * 0.5f + 2.5f + (float)ctx.Rng.NextDouble() * d * 0.3f;
                BuildingKit.Fir(b, Local(o, face, x, z), 6f + (float)ctx.Rng.NextDouble() * 6f, ctx.Rng);
            }
        }

        // ------------------------------------------------------------------ special buildings

        /// <summary>The Grand Hotel filling a block, facing the main road.</summary>
        static void HotelBlock(Ctx ctx, Rect inner, bool north)
        {
            Quaternion face = north ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            float zc = north ? inner.yMax - 16f : inner.yMin + 16f;
            var o = new Vector3(inner.center.x, ctx.Y + 0.12f, zc);
            string name = WorldLayout.CityTitle(ctx.C) + " Grand Hotel";
            GrandHotel h = GrandHotel.Build(ctx.At(o.x, o.z), ctx.Props, o, face, name);
            Services.All.Add(new ServicePoint { Name = name, Kind = ServiceKind.Hotel, Entrance = h.GateCenter + face * Vector3.forward * 2f, Facing = face, MapOnly = true });
            Debug.Log("[Open World Driver] Grand Hotel at " + o.ToString("F0") + " block " + inner.width.ToString("0") + " x " + inner.height.ToString("0"));
        }

        static readonly string[] ClubNames = { "Club Neon", "Velvet Lounge", "Bassline Club", "Club Tropicana", "Pulse Club", "Moonlight Bar", "Club Sapphire", "Skyline Club", "Disco Palace", "Club Paradise" };
        static int clubCount;

        static void Special(Ctx ctx, string name, Vector3 o, Quaternion face, float w, float d)
        {
            KitBatch b = ctx.At(o.x, o.z);
            float bw = Mathf.Min(w - 6f, 46f), bd = Mathf.Min(d - 10f, 28f);
            Vector3 c = Local(o, face, 0f, d * 0.5f - 7f - bd * 0.5f);
            Color stripe, sign = Color.white;
            int floors, facade = 1;
            switch (name)
            {
                case "POLICE": case "SHERIFF": stripe = new Color(0.1f, 0.2f, 0.55f); floors = 3; sign = new Color(0.4f, 0.7f, 1f); break;
                case "HOSPITAL": case "CLINIC": stripe = new Color(0.8f, 0.1f, 0.1f); floors = name == "CLINIC" ? 2 : 6; facade = 0; sign = new Color(1f, 0.3f, 0.3f); break;
                case "FIRE DEPT": stripe = new Color(0.75f, 0.1f, 0.08f); floors = 2; facade = 2; sign = new Color(1f, 0.6f, 0.2f); break;
                case "MALL": stripe = new Color(0.9f, 0.5f, 0.1f); floors = 3; facade = 3; sign = new Color(1f, 0.8f, 0.3f); bw = w - 4f; bd = d - 8f; break;
                case "HOTEL": stripe = new Color(0.9f, 0.75f, 0.4f); floors = 14; facade = 3; sign = new Color(1f, 0.85f, 0.5f); break;
                case "BANK": stripe = new Color(0.2f, 0.5f, 0.3f); floors = 3; facade = 0; sign = new Color(0.6f, 1f, 0.6f); break;
                case "GUN SHOP": stripe = new Color(0.2f, 0.2f, 0.2f); floors = 1; facade = 2; sign = new Color(1f, 0.35f, 0.2f); bw = Mathf.Min(bw, 24f); break;
                case "AUTO SHOP": stripe = new Color(0.95f, 0.75f, 0.1f); floors = 2; facade = 2; sign = new Color(1f, 0.9f, 0.2f); break;
                case "CAR DEALER": stripe = new Color(0.1f, 0.3f, 0.7f); floors = 2; facade = 3; sign = new Color(0.5f, 0.8f, 1f); break;
                case "CLOTHES": stripe = new Color(0.75f, 0.2f, 0.55f); floors = 2; facade = 3; sign = new Color(1f, 0.5f, 0.85f); break;
                case "DINER": case "SALOON": stripe = new Color(0.7f, 0.15f, 0.1f); floors = 1; facade = 0; sign = new Color(1f, 0.85f, 0.4f); break;
                case "REAL ESTATE": stripe = new Color(0.2f, 0.45f, 0.35f); floors = 2; facade = 0; sign = new Color(0.6f, 1f, 0.8f); break;
                case "NIGHTCLUB": stripe = new Color(0.45f, 0.08f, 0.6f); floors = 2; facade = 3; sign = new Color(1f, 0.25f, 0.95f); break;
                default: stripe = new Color(0.35f, 0.25f, 0.15f); floors = 2; facade = 0; break;
            }
            BuildingKit.Civic(b, ctx.Props, c, face, bw, bd, floors, facade, stripe, name, sign);
            // Its car park out front, with a couple of the service's cars
            b.Box(BuildingKit.Asphalt, Local(o, face, 0f, d * 0.5f - 3.5f) + Vector3.up * 0.02f, new Vector3(bw, 0.05f, 6f), face, 6f);
            MaybeParkedCar(ctx, Local(o, face, -bw * 0.3f, d * 0.5f - 3.5f), face * Quaternion.Euler(0f, 90f, 0f));
            MaybeParkedCar(ctx, Local(o, face, bw * 0.3f, d * 0.5f - 3.5f), face * Quaternion.Euler(0f, 90f, 0f));
            if (name == "HOSPITAL") b.Box(BuildingKit.Painted(new Color(0.85f, 0.1f, 0.1f)), c + Vector3.up * (floors * 3.6f + 0.15f), new Vector3(8f, 0.1f, 8f), face, 1f);

            string label = WorldLayout.CityTitle(ctx.C) + " " + Title(name);
            ctx.W.Landmarks.Add(new MapLandmark { Name = label, Pos = new Vector2(c.x, c.z), Kind = 5 });
            ServiceKind kind;
            if (Services.KindFor(name, out kind))
                Services.Register(label, kind, Local(o, face, 0f, d * 0.5f - 5f), face);
        }

        static string Title(string s)
        {
            var parts = s.ToLowerInvariant().Split(' ');
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].Length > 0) parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
            return string.Join(" ", parts);
        }

        // ------------------------------------------------------------------ fill-ins

        static void Park(Ctx ctx, Rect inner)
        {
            KitBatch b = ctx.At(inner.center.x, inner.center.y);
            System.Random rng = ctx.Rng;
            // Paths crossing the park
            b.Box(BuildingKit.Sidewalk, new Vector3(inner.center.x, ctx.Y + 0.14f, inner.center.y), new Vector3(inner.width, 0.05f, 3f), Quaternion.identity, 3f);
            b.Box(BuildingKit.Sidewalk, new Vector3(inner.center.x, ctx.Y + 0.14f, inner.center.y), new Vector3(3f, 0.05f, inner.height), Quaternion.identity, 3f);
            int trees = Mathf.Clamp(Mathf.RoundToInt(inner.width * inner.height / 260f), 6, 40);
            for (int k = 0; k < trees; k++)
            {
                float x = inner.xMin + 3f + (float)rng.NextDouble() * (inner.width - 6f);
                float z = inner.yMin + 3f + (float)rng.NextDouble() * (inner.height - 6f);
                if (Mathf.Abs(x - inner.center.x) < 4f || Mathf.Abs(z - inner.center.y) < 4f) continue;
                var p = new Vector3(x, ctx.Y + 0.1f, z);
                switch (ctx.C.Theme)
                {
                    case CityTheme.Coastal: BuildingKit.Palm(b, p, 7f + (float)rng.NextDouble() * 5f, rng); break;
                    case CityTheme.Desert: if (rng.NextDouble() < 0.6) BuildingKit.Cactus(b, p, rng); else BuildingKit.DesertShrub(b, p, rng); break;
                    default: if (rng.NextDouble() < 0.6) BuildingKit.Fir(b, p, 7f + (float)rng.NextDouble() * 6f, rng); else BuildingKit.StreetTree(b, p, 7f, rng); break;
                }
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 off = Quaternion.Euler(0f, k * 90f + 45f, 0f) * Vector3.forward * 7f;
                Vector3 p = new Vector3(inner.center.x + off.x, ctx.Y + 0.16f, inner.center.y + off.z);
                if (ctx.PropBudget-- > 0) CityDresser.Prop(k % 2 == 0 ? Seating : CityDresser.Bench, ctx.Props, p, Quaternion.LookRotation(-off, Vector3.up), 60f, 3.5f);
            }
        }

        static void Backyard(Ctx ctx, Rect r)
        {
            KitBatch b = ctx.At(r.center.x, r.center.y);
            if (ctx.C.Theme == CityTheme.Industrial)
            {
                b.Box(BuildingKit.Concrete, new Vector3(r.center.x, ctx.Y + 0.15f, r.center.y), new Vector3(r.width, 0.06f, r.height), Quaternion.identity, 6f);
                for (int k = 0; k < 3; k++)
                    RandomProp(ctx, new Vector3(r.xMin + (float)ctx.Rng.NextDouble() * r.width, ctx.Y + 0.2f, r.center.y), new[] { Crate, Crate2, Barrel, Tyre });
            }
        }

        static void Roof(Ctx ctx, Vector3 p)
        {
            if (ctx.PropBudget <= 0) return;
            GameObject go = RealisticAssets.Spawn(AirCon, ctx.Props, p, Quaternion.Euler(0f, ctx.Rng.Next(4) * 90f, 0f));
            if (go != null) { ctx.PropBudget--; PlacedCount++; }
        }

        static void RandomProp(Ctx ctx, Vector3 p, ModelSpec[] choices)
        {
            if (ctx.PropBudget <= 0) return;
            ctx.PropBudget--;
            ModelSpec s = choices[ctx.Rng.Next(choices.Length)];
            if (CityDresser.Prop(s, ctx.Props, p, Quaternion.Euler(0f, (float)ctx.Rng.NextDouble() * 360f, 0f), 40f, 2.5f) != null) PlacedCount++;
        }

        static void MaybeParkedCar(Ctx ctx, Vector3 p, Quaternion rot)
        {
            if (ctx.CarBudget <= 0 || ctx.Rng.NextDouble() > 0.35) return;
            ctx.CarBudget--;
            CityDresser.ParkedCar(ctx.Props, p + Vector3.up * 0.05f, rot, ctx.Rng);
        }

        /// <summary>A realistic model scaled to fit its lot (turned 90 degrees if it fits better), facing the street.</summary>
        static bool PlaceFitted(Ctx ctx, ModelSpec spec, Vector3 o, Quaternion face, float w, float d, float extra)
        {
            Bounds bb;
            if (!RealisticAssets.TryGetBounds(spec, out bb)) return false;
            float fit0 = Mathf.Min(1f, Mathf.Min(w / bb.size.x, d / bb.size.z));
            float fit90 = Mathf.Min(1f, Mathf.Min(w / bb.size.z, d / bb.size.x));
            bool turn = fit90 > fit0 + 0.02f;
            float scale = Mathf.Max(fit0, fit90) * extra;
            if (scale < 0.3f) return false;
            Quaternion rot = face * Quaternion.Euler(0f, turn ? 90f : 0f, 0f);
            GameObject go = RealisticAssets.Spawn(spec, ctx.Models, o + Vector3.up * 0.02f, rot, scale);
            if (go == null) return false;
            Layers.SetLayerRecursive(go, Layers.Default);
            RealisticAssets.AddPieceColliders(go, 1.5f);
            ctx.RealBudget--;
            PlacedCount++;
            return true;
        }

        // ================================================================== streets

        /// <summary>Lamp posts (and palms / trees) along every street, merged into the block meshes.</summary>
        static void StreetLamps(Ctx ctx)
        {
            CityDef c = ctx.C;
            Material pole = BuildingKit.Steel;
            Material head = BuildingKit.Neon(new Color(1f, 0.85f, 0.6f));
            for (int j = 0; j < c.Zs.Length; j++)
            {
                float hw = c.HalfWidthZ(j);
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = c.Zs[j] + side * (hw + 1.2f);
                    if (j == 0 && side < 0 || j == c.Zs.Length - 1 && side > 0) continue; // the town edge has no sidewalk outside
                    for (float x = c.Xs[0] + 20f + (side > 0 ? 18f : 0f); x < c.Xs[c.Xs.Length - 1] - 12f; x += 36f)
                    {
                        if (NearXLine(c, x, j, 12f)) continue;
                        Lamp(ctx, new Vector3(x, ctx.Y + 0.18f, z), new Vector3(0f, 0f, -side), pole, head);
                        if (c.Theme == CityTheme.Coastal && (j == c.MainZ)) BuildingKit.Palm(ctx.At(x, z), new Vector3(x + 18f, ctx.Y + 0.18f, z), 9f, ctx.Rng);
                        else if (c.Theme == CityTheme.Industrial || c.Theme == CityTheme.Forest)
                        {
                            if (ctx.Rng.NextDouble() < 0.4) BuildingKit.StreetTree(ctx.At(x, z), new Vector3(x + 18f, ctx.Y + 0.18f, z), 6.5f, ctx.Rng);
                        }
                    }
                }
            }
            for (int i = 0; i < c.Xs.Length; i++)
            {
                float hw = c.HalfWidthX(i);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (i == 0 && side < 0 || i == c.Xs.Length - 1 && side > 0) continue;
                    float x = c.Xs[i] + side * (hw + 1.2f);
                    float z0 = c.Zs[c.XFrom[i]], z1 = c.Zs[c.XTo[i]];
                    for (float z = z0 + 20f + (side > 0 ? 18f : 0f); z < z1 - 12f; z += 36f)
                    {
                        if (NearZLine(c, z, 12f)) continue;
                        Lamp(ctx, new Vector3(x, ctx.Y + 0.18f, z), new Vector3(-side, 0f, 0f), pole, head);
                        if (c.Theme == CityTheme.Coastal && (i == c.Xs.Length - 1 || ctx.Rng.NextDouble() < 0.5))
                            BuildingKit.Palm(ctx.At(x, z), new Vector3(x, ctx.Y + 0.18f, z + 18f), 8f + (float)ctx.Rng.NextDouble() * 3f, ctx.Rng);
                    }
                }
            }
        }

        static bool NearXLine(CityDef c, float x, int j, float r)
        {
            for (int i = 0; i < c.Xs.Length; i++)
                if (c.XFrom[i] <= j && c.XTo[i] >= j && Mathf.Abs(x - c.Xs[i]) < c.HalfWidthX(i) + Walk + r) return true;
            return false;
        }

        static bool NearZLine(CityDef c, float z, float r)
        {
            for (int j = 0; j < c.Zs.Length; j++)
                if (Mathf.Abs(z - c.Zs[j]) < c.HalfWidthZ(j) + Walk + r) return true;
            return false;
        }

        static void Lamp(Ctx ctx, Vector3 p, Vector3 toRoad, Material pole, Material head)
        {
            KitBatch b = ctx.At(p.x, p.z);
            Quaternion rot = Quaternion.LookRotation(toRoad, Vector3.up);
            b.Box(pole, p + Vector3.up * 3.6f, new Vector3(0.2f, 7.2f, 0.2f), Quaternion.identity, 2f);
            b.Box(pole, p + Vector3.up * 7.1f + toRoad * 1.1f, new Vector3(0.12f, 0.12f, 2.2f), rot, 2f);
            b.Box(head, p + Vector3.up * 7.0f + toRoad * 2.1f, new Vector3(0.45f, 0.14f, 0.8f), rot, 1f);
            b.Collider(p + Vector3.up * 3.6f, new Vector3(0.25f, 7.2f, 0.25f), Quaternion.identity);
        }

        // ================================================================== districts

        /// <summary>Viceholow: the sand beach east of Ocean Drive, palms, lifeguard towers, umbrellas, piers, the marina.</summary>
        /// <summary>Where the motor yacht is moored (north side of the first marina pier).</summary>
        public static Vector3 YachtMooring;
        /// <summary>Cruise ship terminals: the end of Viceholow's long pier, Ironvale's container quay.</summary>
        public static Vector3 CruisePier, CruiseQuay;
        public static bool HasCruisePier, HasCruiseQuay;
        public static bool HasYachtMooring;

        static void Beach(Ctx ctx)
        {
            WorldGenerator w = ctx.W;
            CityDef c = ctx.C;
            System.Random rng = ctx.Rng;
            float x0 = c.Xs[c.Xs.Length - 1] + c.HalfWidthX(c.Xs.Length - 1) + 1.5f;
            float wl = WorldGenerator.WaterLevel;
            // Beach promenade along Ocean Drive
            for (float z = c.Area.yMin; z < c.Area.yMax; z += 32f)
            {
                KitBatch b = ctx.At(x0, z);
                b.Solid(BuildingKit.Sidewalk, new Vector3(x0 + 2.5f, ctx.Y + 0.18f - 0.3f, z + 16f), new Vector3(5f, 0.6f, 32f), Quaternion.identity, 3f);
                BuildingKit.Palm(b, new Vector3(x0 + 2.5f, ctx.Y + 0.2f, z + 8f), 8f + (float)rng.NextDouble() * 4f, rng);
                Lamp(ctx, new Vector3(x0 + 0.8f, ctx.Y + 0.18f, z + 24f), Vector3.left, BuildingKit.Steel, BuildingKit.Neon(new Color(1f, 0.85f, 0.6f)));
            }
            // Sand: palms, umbrellas and lifeguard towers down to the water
            for (float z = c.Area.yMin + 10f; z < c.Area.yMax - 10f; z += 9f)
            {
                float shore = ShoreX(w, x0, z);
                for (float x = x0 + 9f; x < shore - 6f; x += 11f + (float)rng.NextDouble() * 8f)
                {
                    float y = w.SampleHeight(x, z);
                    KitBatch b = ctx.At(x, z);
                    double r = rng.NextDouble();
                    if (r < 0.10) BuildingKit.Palm(b, new Vector3(x, y, z), 7f + (float)rng.NextDouble() * 5f, rng);
                    else if (r < 0.18) Umbrella(b, new Vector3(x, y, z), rng);
                }
            }
            for (float z = c.Area.yMin + 60f; z < c.Area.yMax; z += 170f)
            {
                float shore = ShoreX(w, x0, z);
                float x = shore - 22f;
                BuildingKit.LifeguardTower(ctx.At(x, z), new Vector3(x, w.SampleHeight(x, z), z), Quaternion.Euler(0f, 90f, 0f));
            }
            // Fishing piers and the marina with moored ships
            float[] piers = { -300f, 250f };
            foreach (float pz in piers)
            {
                float shore = ShoreX(w, x0, pz);
                BuildingKit.Pier(ctx.At(shore, pz), new Vector3(shore - 30f, 0f, pz), Quaternion.Euler(0f, 90f, 0f), 120f, 4.5f, wl + 2.2f);
                if (pz > 0f) { CruisePier = new Vector3(shore + 84f, wl + 2.25f, pz); HasCruisePier = true; }
            }
            for (int k = 0; k < 3; k++)
            {
                float pz = c.Area.yMax - 40f - k * 34f;
                float shore = ShoreX(w, x0, pz);
                BuildingKit.Pier(ctx.At(shore, pz), new Vector3(shore - 20f, 0f, pz), Quaternion.Euler(0f, 90f, 0f), 70f, 3.5f, wl + 1.4f);
                if (k == 0) { YachtMooring = new Vector3(shore + 26f, wl, pz + 5.6f); HasYachtMooring = true; }
                GameObject ship = RealisticAssets.Spawn(SailShip, ctx.Models, new Vector3(shore + 35f, wl - 1.6f, pz - 13f), Quaternion.Euler(0f, 90f + (float)rng.NextDouble() * 6f, 0f), 0.7f + k * 0.15f);
                if (ship != null) PlacedCount++;
            }
            float bigShore = ShoreX(w, x0, 0f);
            GameObject big = RealisticAssets.Spawn(SailShip, ctx.Models, new Vector3(bigShore + 160f, wl - 2.2f, 30f), Quaternion.Euler(0f, 20f, 0f), 1.6f);
            if (big != null) PlacedCount++;
            GameObject dock = RealisticAssets.Spawn(WoodPier, ctx.Models, new Vector3(ShoreX(w, x0, -120f) - 2f, wl + 0.6f, -120f), Quaternion.Euler(0f, 90f, 0f));
            if (dock != null) PlacedCount++;

            w.Landmarks.Add(new MapLandmark { Name = "Viceholow Beach", Pos = new Vector2(x0 + 110f, -150f), Kind = 4 });
            w.Landmarks.Add(new MapLandmark { Name = "Marina", Pos = new Vector2(x0 + 150f, c.Area.yMax - 80f), Kind = 4 });
        }

        /// <summary>Where the beach meets the sea along a line of constant z (scanning east).</summary>
        static float ShoreX(WorldGenerator w, float x0, float z)
        {
            for (float x = x0; x < x0 + 600f; x += 4f)
                if (w.SampleHeight(x, z) < WorldGenerator.WaterLevel + 0.1f) return x;
            return x0 + 200f;
        }

        static void Umbrella(KitBatch b, Vector3 p, System.Random rng)
        {
            Color[] cols = { new Color(0.95f, 0.2f, 0.2f), new Color(0.2f, 0.5f, 0.95f), new Color(1f, 0.85f, 0.2f), new Color(0.2f, 0.75f, 0.4f) };
            b.For(BuildingKit.White).AddCylinder(0, p, 0.05f, 2.4f, 5, Quaternion.identity, false);
            b.For(BuildingKit.Painted(cols[rng.Next(cols.Length)])).AddCone(0, p + Vector3.up * 2.0f, 1.6f, 0.6f, 10, Quaternion.identity, true);
            b.Box(BuildingKit.White, p + new Vector3(1.2f, 0.2f, 0.3f), new Vector3(0.7f, 0.15f, 1.9f), Quaternion.Euler(0f, (float)rng.NextDouble() * 40f, 0f), 1f);
        }

        /// <summary>Ironvale's container port north of Port Road: quay wall, gantry cranes, container stacks, a freight line, cargo ships.</summary>
        static void Port(Ctx ctx)
        {
            WorldGenerator w = ctx.W;
            CityDef c = ctx.C;
            System.Random rng = ctx.Rng;
            Rect port = WorldLayout.PortArea;
            CruiseQuay = new Vector3(port.center.x, ctx.Y + 0.2f, port.yMax - 3f);
            HasCruiseQuay = true;
            float y = ctx.Y;
            // Paved yard (in strips so each chunk mesh stays local)
            for (float x = port.xMin; x < port.xMax; x += 128f)
            {
                float x1 = Mathf.Min(port.xMax, x + 128f);
                float zs = c.Zs[c.Zs.Length - 1] + c.HalfWidthZ(c.Zs.Length - 1);
                ctx.At(x, port.yMax).Solid(BuildingKit.Concrete, new Vector3((x + x1) * 0.5f, y + 0.1f - 0.3f, (zs + port.yMax) * 0.5f), new Vector3(x1 - x, 0.6f, port.yMax - zs), Quaternion.identity, 8f);
            }
            for (float x = port.xMin; x < port.xMax; x += 120f)
                BuildingKit.Quay(ctx.At(x, port.yMax), new Vector3(x, y, port.yMax + 1.5f), new Vector3(Mathf.Min(port.xMax, x + 120f), y, port.yMax + 1.5f), y + 0.1f);

            // Freight line along the back of the yard
            float railZ = c.Zs[c.Zs.Length - 1] + c.HalfWidthZ(c.Zs.Length - 1) + 12f;
            for (float x = port.xMin + 10f; x < port.xMax - 10f; x += 150f)
                BuildingKit.RailLine(ctx.At(x, railZ), new Vector3(x, y + 0.1f, railZ), new Vector3(Mathf.Min(port.xMax - 10f, x + 150f), y + 0.1f, railZ), rng);

            // Container stacks in blocks with lanes between
            for (float z = railZ + 14f; z < port.yMax - 34f; z += 3.2f)
            {
                if (Mathf.Repeat(z - railZ, 34f) > 22f) continue; // a driving lane every few rows
                for (float x = port.xMin + 14f; x < port.xMax - 14f; x += 13.2f)
                {
                    if (Mathf.Repeat(x - port.xMin, 120f) > 95f) continue;
                    if (rng.NextDouble() < 0.18) continue;
                    BuildingKit.ContainerStack(ctx.At(x, z), new Vector3(x, y + 0.1f, z), Quaternion.identity, 1 + rng.Next(4), rng);
                }
            }
            // Ship-to-shore cranes on the quay
            for (float x = port.xMin + 120f; x < port.xMax - 60f; x += 210f)
                BuildingKit.GantryCrane(ctx.At(x, port.yMax), new Vector3(x, y + 0.1f, port.yMax - 13f), Quaternion.identity);
            // Cargo ships alongside
            CargoShip(ctx, new Vector3(port.xMin + 330f, 0f, port.yMax + 26f), rng);
            CargoShip(ctx, new Vector3(port.xMin + 820f, 0f, port.yMax + 26f), rng);
            // Loose cargo round the yard
            for (int k = 0; k < 24; k++)
            {
                float x = port.xMin + 20f + (float)rng.NextDouble() * (port.width - 40f);
                float z = port.yMax - 8f - (float)rng.NextDouble() * 18f;
                RandomProp(ctx, new Vector3(x, y + 0.15f, z), new[] { Crate, Crate2, Barrel, Barrel3, Propane, Tyre });
            }
            w.Landmarks.Add(new MapLandmark { Name = "Port of Ironvale", Pos = new Vector2(port.center.x, port.yMax + 60f), Kind = 4 });
        }

        static void CargoShip(Ctx ctx, Vector3 center, System.Random rng)
        {
            float wl = WorldGenerator.WaterLevel;
            KitBatch b = ctx.At(center.x, center.z);
            float len = 150f, beam = 22f;
            Quaternion r = Quaternion.Euler(0f, 90f, 0f); // length along X
            Color hull = new[] { new Color(0.55f, 0.12f, 0.1f), new Color(0.12f, 0.2f, 0.35f), new Color(0.15f, 0.3f, 0.2f) }[rng.Next(3)];
            Vector3 c = new Vector3(center.x, wl - 3f, center.z);
            b.Solid(BuildingKit.Painted(hull), c + Vector3.up * 3f, new Vector3(len, 12f, beam), Quaternion.identity, 4f);
            b.Box(BuildingKit.Painted(new Color(0.15f, 0.15f, 0.16f)), c + Vector3.up * 9.1f, new Vector3(len - 1f, 0.2f, beam - 1f), Quaternion.identity, 4f);
            // bow
            b.For(BuildingKit.Painted(hull)).AddCone(0, c + new Vector3(len * 0.5f, 3f, 0f), beam * 0.5f, 14f, 4, Quaternion.Euler(0f, 0f, -90f) * Quaternion.Euler(0f, 45f, 0f), true);
            // bridge house at the stern
            b.Solid(BuildingKit.White, c + new Vector3(-len * 0.5f + 12f, 17f, 0f), new Vector3(14f, 16f, beam - 2f), Quaternion.identity, 3f);
            b.Box(BuildingKit.DarkGlass, c + new Vector3(-len * 0.5f + 19.1f, 22.5f, 0f), new Vector3(0.1f, 2f, beam - 3f), Quaternion.identity, 2f);
            b.Box(BuildingKit.Painted(hull), c + new Vector3(-len * 0.5f + 8f, 28f, 0f), new Vector3(4f, 6f, 4f), Quaternion.identity, 2f);
            // containers on deck
            for (float x = -len * 0.5f + 24f; x < len * 0.5f - 16f; x += 13f)
                for (float z = -beam * 0.5f + 2f; z < beam * 0.5f - 1.5f; z += 2.6f)
                    BuildingKit.ContainerStack(b, c + new Vector3(x, 9.2f, z), Quaternion.identity, 1 + rng.Next(3), rng);
        }

        /// <summary>Pinecrest: boat jetties and cabins round its lake.</summary>
        static void LakeSide(Ctx ctx)
        {
            WorldGenerator w = ctx.W;
            Zone lake = null;
            foreach (Zone z in w.Lakes) if (z.Name == "Pinecrest Lake") lake = z;
            if (lake == null) return;
            System.Random rng = ctx.Rng;
            for (int k = 0; k < 7; k++)
            {
                float a = k / 7f * Mathf.PI * 2f + 0.3f;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 p = lake.Center + dir * (lake.Radius + 38f);
                float y = w.SampleHeight(p.x, p.y);
                if (w.SlopeDegrees(p.x, p.y) > 14f || w.RoadIndex.EdgeDistance(p.x, p.y, 20f) < 12f) continue;
                Quaternion face = Quaternion.LookRotation(new Vector3(-dir.x, 0f, -dir.y), Vector3.up);
                BuildingKit.Cabin(ctx.At(p.x, p.y), new Vector3(p.x, y - 0.3f, p.y), face, 10f, 8f, rng);
                if (k % 2 == 0)
                {
                    Vector2 s = lake.Center + dir * (lake.Radius + 6f);
                    BuildingKit.Pier(ctx.At(s.x, s.y), new Vector3(s.x, 0f, s.y), face, 30f, 2.5f, WorldGenerator.WaterLevel + 0.9f);
                }
            }
        }

        // ================================================================== countryside between the cities

        /// <summary>Cacti and dead trees across the desert, palms along the eastern coast.</summary>
        static void Countryside(WorldGenerator w, Transform parent)
        {
            var root = new GameObject("Countryside").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(4401);
            var batches = new Dictionary<long, KitBatch>();
            System.Func<float, float, KitBatch> at = (x, z) =>
            {
                long key = ((long)Mathf.FloorToInt(x / 512f) << 32) ^ (uint)Mathf.FloorToInt(z / 512f);
                KitBatch b;
                if (!batches.TryGetValue(key, out b)) { b = new KitBatch("Country_" + batches.Count, root); batches[key] = b; }
                return b;
            };
            int q = GameSettings.Quality;
            int desertN = q == 0 ? 900 : (q == 1 ? 1500 : 2200);
            int quiver = 0;
            for (int i = 0, tries = 0; i < desertN && tries < desertN * 8; tries++)
            {
                float x = -3000f + (float)rng.NextDouble() * 6000f;
                float z = -3400f + (float)rng.NextDouble() * 1300f;
                if (WorldLayout.Desertness(x, z) < 0.55f || !GoodSpot(w, x, z, 28f)) continue;
                float y = w.SampleHeight(x, z);
                if (rng.NextDouble() < 0.4) BuildingKit.Cactus(at(x, z), new Vector3(x, y - 0.1f, z), rng);
                else BuildingKit.DesertShrub(at(x, z), new Vector3(x, y - 0.1f, z), rng);
                if (quiver < 40 && rng.NextDouble() < 0.03)
                {
                    GameObject go = RealisticAssets.Spawn(QuiverTrunk, root, new Vector3(x + 3f, w.SampleHeight(x + 3f, z), z), Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), 0.8f + (float)rng.NextDouble() * 0.5f);
                    if (go != null) { RealisticAssets.AddPieceColliders(go, 0.8f); quiver++; PlacedCount++; }
                }
                i++;
            }
            int palmN = q == 0 ? 300 : 520;
            for (int i = 0, tries = 0; i < palmN && tries < palmN * 10; tries++)
            {
                float x = 2000f + (float)rng.NextDouble() * 1500f;
                float z = -2400f + (float)rng.NextDouble() * 4800f;
                float coast = WorldLayout.CoastDistance(x, z);
                if (coast < 25f || coast > 260f || !GoodSpot(w, x, z, 20f)) continue;
                BuildingKit.Palm(at(x, z), new Vector3(x, w.SampleHeight(x, z) - 0.1f, z), 7f + (float)rng.NextDouble() * 6f, rng);
                i++;
            }
            foreach (KitBatch b in batches.Values) b.Flush();
        }

        static bool GoodSpot(WorldGenerator w, float x, float z, float cityMargin)
        {
            if (WorldLayout.CityAt(x, z, cityMargin) != null) return false;
            if (WorldLayout.InAirport(x, z, 30f)) return false;
            if (WorldLayout.InArmyBase(x, z, 40f)) return false;
            if (w.IsInLake(x, z, 4f)) return false;
            if (w.RoadIndex != null && w.RoadIndex.EdgeDistance(x, z, 10f) < 6f) return false;
            if (w.SlopeDegrees(x, z) > 24f) return false;
            return w.SampleHeight(x, z) > WorldGenerator.WaterLevel + 0.8f;
        }
    }
}
