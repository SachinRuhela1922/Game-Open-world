using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Redstone International Airport on its desert pad east of Redstone: a 1.1 km runway with
    /// markings and edge lights, taxiway, apron with airliners at jet bridges, a glass terminal,
    /// control tower, hangars, fuel farm, the landside car park and an underground garage reached
    /// down a ramp (the terrain is opened over the ramp). One airliner flies a circuit round the island.
    /// </summary>
    public static class AirportBuilder
    {
        const float RunwayZ = -2420f, RunwayX0 = 800f, RunwayX1 = 1900f, RunwayW = 45f;
        const float TaxiZ = -2490f;
        static float Y { get { return WorldLayout.AirportY; } }

        // Underground garage under the landside car park, reached by a ramp from the west
        static readonly Rect Garage = Rect.MinMaxRect(1120f, -2805f, 1320f, -2756f);
        static readonly Rect Ramp = Rect.MinMaxRect(1060f, -2788f, 1120f, -2772f);
        const float GarageDepth = 6.6f;

        /// <summary>Terrain cells to open (read by WorldGenerator.ApplyHoles).</summary>
        public static readonly List<Rect> HoleRects = new List<Rect> { Ramp };

        public static void Build(WorldGenerator w, Transform parent)
        {
            var root = new GameObject("Airport").transform;
            root.SetParent(parent, false);
            var props = new GameObject("Props").transform;
            props.SetParent(root, false);
            var rng = new System.Random(747);
            var batches = new Dictionary<long, KitBatch>();
            System.Func<float, float, KitBatch> at = (x, z) =>
            {
                long key = ((long)Mathf.FloorToInt(x / 256f) << 32) ^ (uint)Mathf.FloorToInt(z / 256f);
                KitBatch kb;
                if (!batches.TryGetValue(key, out kb)) batches[key] = kb = new KitBatch("Airport_" + batches.Count, root);
                return kb;
            };

            Material runway = MaterialLibrary.Lit("Air_Runway", new Color(0.36f, 0.36f, 0.37f), TextureFactory.Asphalt(), 0.12f, 0f);
            Material apron = MaterialLibrary.Lit("Air_Apron", new Color(0.78f, 0.77f, 0.74f), TextureFactory.Concrete(), 0.1f, 0f);
            Material paint = MaterialLibrary.Lit("Air_Paint", new Color(0.95f, 0.95f, 0.93f), null, 0.3f, 0f);
            Material yellow = MaterialLibrary.Lit("Air_Yellow", new Color(0.95f, 0.75f, 0.1f), null, 0.3f, 0f);
            Material edgeLight = MaterialLibrary.Emissive("Air_EdgeLight", new Color(1f, 0.95f, 0.8f), new Color(2.5f, 2.3f, 1.6f), null, null, true);
            Material greenLight = MaterialLibrary.Emissive("Air_GreenLight", new Color(0.2f, 1f, 0.3f), new Color(0.3f, 2.8f, 0.5f), null, null, true);
            Material blueLight = MaterialLibrary.Emissive("Air_BlueLight", new Color(0.2f, 0.4f, 1f), new Color(0.3f, 0.6f, 3f), null, null, true);
            Material glass = MaterialLibrary.Emissive("Air_TerminalGlass", new Color(0.16f, 0.24f, 0.3f), new Color(0.9f, 0.8f, 0.6f), null, null, true, 0.9f);
            Material steel = BuildingKit.Steel;
            Material white = BuildingKit.White;
            float y = Y;

            // ---------------- runway
            for (float x = RunwayX0; x < RunwayX1; x += 100f)
            {
                float len = Mathf.Min(100f, RunwayX1 - x);
                KitBatch b = at(x, RunwayZ);
                b.Box(runway, new Vector3(x + len * 0.5f, y + 0.06f, RunwayZ), new Vector3(len, 0.12f, RunwayW), Quaternion.identity, 8f);
                // shoulders
                b.Box(apron, new Vector3(x + len * 0.5f, y + 0.03f, RunwayZ + RunwayW * 0.5f + 4f), new Vector3(len, 0.06f, 8f), Quaternion.identity, 8f);
                b.Box(apron, new Vector3(x + len * 0.5f, y + 0.03f, RunwayZ - RunwayW * 0.5f - 4f), new Vector3(len, 0.06f, 8f), Quaternion.identity, 8f);
                // edge lines, centreline dashes, edge lights
                for (int s = -1; s <= 1; s += 2)
                    b.Box(paint, new Vector3(x + len * 0.5f, y + 0.13f, RunwayZ + s * (RunwayW * 0.5f - 1f)), new Vector3(len, 0.02f, 0.9f), Quaternion.identity, 4f);
                if (x > RunwayX0 + 150f && x < RunwayX1 - 200f)
                    b.Box(paint, new Vector3(x + 25f, y + 0.13f, RunwayZ), new Vector3(30f, 0.02f, 0.9f), Quaternion.identity, 4f);
                for (float lx = x; lx < x + len; lx += 50f)
                    for (int s = -1; s <= 1; s += 2)
                        b.Box(edgeLight, new Vector3(lx, y + 0.3f, RunwayZ + s * (RunwayW * 0.5f + 1.5f)), new Vector3(0.3f, 0.45f, 0.3f), Quaternion.identity, 1f);
            }
            // threshold "piano keys", aiming points, threshold lights, runway numbers
            foreach (int end in new[] { -1, 1 })
            {
                float tx = end < 0 ? RunwayX0 + 12f : RunwayX1 - 12f;
                KitBatch b = at(tx, RunwayZ);
                for (int k = -6; k <= 6; k++)
                {
                    if (k == 0) continue;
                    b.Box(paint, new Vector3(tx, y + 0.13f, RunwayZ + k * 3.1f), new Vector3(30f, 0.02f, 1.8f), Quaternion.identity, 4f);
                }
                float ax = end < 0 ? RunwayX0 + 300f : RunwayX1 - 300f;
                for (int s = -1; s <= 1; s += 2)
                    b.Box(paint, new Vector3(ax, y + 0.13f, RunwayZ + s * 9f), new Vector3(45f, 0.02f, 6f), Quaternion.identity, 4f);
                float lx = end < 0 ? RunwayX0 - 1f : RunwayX1 + 1f;
                for (float z = RunwayZ - RunwayW * 0.5f; z <= RunwayZ + RunwayW * 0.5f; z += 3f)
                    b.Box(greenLight, new Vector3(lx, y + 0.3f, z), new Vector3(0.3f, 0.4f, 0.3f), Quaternion.identity, 1f);
            }

            // ---------------- taxiway and connectors
            for (float x = 850f; x < 1850f; x += 100f)
            {
                KitBatch b = at(x, TaxiZ);
                b.Box(runway, new Vector3(x + 50f, y + 0.05f, TaxiZ), new Vector3(100f, 0.1f, 23f), Quaternion.identity, 8f);
                b.Box(yellow, new Vector3(x + 50f, y + 0.11f, TaxiZ), new Vector3(100f, 0.02f, 0.35f), Quaternion.identity, 4f);
                for (float lx = x; lx < x + 100f; lx += 30f)
                    for (int s = -1; s <= 1; s += 2)
                        b.Box(blueLight, new Vector3(lx, y + 0.25f, TaxiZ + s * 12.5f), new Vector3(0.25f, 0.35f, 0.25f), Quaternion.identity, 1f);
            }
            foreach (float cx in new[] { 860f, 1350f, 1840f })
            {
                KitBatch b = at(cx, TaxiZ);
                b.Box(runway, new Vector3(cx, y + 0.055f, (TaxiZ + RunwayZ) * 0.5f), new Vector3(23f, 0.1f, RunwayZ - TaxiZ), Quaternion.identity, 8f);
                b.Box(yellow, new Vector3(cx, y + 0.115f, (TaxiZ + RunwayZ) * 0.5f), new Vector3(0.35f, 0.02f, RunwayZ - TaxiZ), Quaternion.identity, 4f);
                b.Box(yellow, new Vector3(cx, y + 0.115f, RunwayZ - RunwayW * 0.5f - 6f), new Vector3(23f, 0.02f, 0.6f), Quaternion.identity, 4f); // hold line
            }

            // ---------------- apron with stands
            Rect ap = Rect.MinMaxRect(980f, -2640f, 1720f, -2502f);
            for (float x = ap.xMin; x < ap.xMax; x += 120f)
            {
                float len = Mathf.Min(120f, ap.xMax - x);
                at(x, ap.center.y).Box(apron, new Vector3(x + len * 0.5f, y + 0.04f, ap.center.y), new Vector3(len, 0.08f, ap.height), Quaternion.identity, 8f);
            }
            float[] gates = { 1120f, 1270f, 1420f };
            Color[] liveries = { new Color(0.75f, 0.12f, 0.1f), new Color(0.1f, 0.25f, 0.6f), new Color(0.1f, 0.5f, 0.35f) };
            for (int g = 0; g < gates.Length; g++)
            {
                float gx = gates[g];
                KitBatch b = at(gx, -2600f);
                b.Box(yellow, new Vector3(gx, y + 0.1f, -2580f), new Vector3(0.4f, 0.02f, 110f), Quaternion.identity, 4f); // lead-in line
                GameObject plane = VehicleModels.Airliner(root, "Parked_Airliner_" + g, liveries[g], true);
                plane.transform.position = new Vector3(gx, y + 0.08f, -2598f);
                plane.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                // jet bridge from the terminal to the front door
                Quaternion bq = Quaternion.identity;
                b.Solid(Facade(1), new Vector3(gx - 3.4f, y + 5.6f, -2633f), new Vector3(3.6f, 3.2f, 24f), bq, 3f, true);
                b.Box(steel, new Vector3(gx - 3.4f, y + 2.0f, -2625f), new Vector3(0.7f, 4f, 0.7f), bq, 1f);
                // ground service vehicles
                b.Solid(BuildingKit.Yellow, new Vector3(gx + 9f, y + 1f, -2615f), new Vector3(2.4f, 2f, 5f), bq, 2f);
                b.Solid(white, new Vector3(gx - 10f, y + 1.3f, -2585f), new Vector3(2.5f, 2.6f, 7f), bq, 2f);
            }

            // ---------------- terminal (airside glass to the north, landside entrance to the south)
            {
                Rect t = Rect.MinMaxRect(1050f, -2700f, 1500f, -2645f);
                KitBatch b = at(t.center.x, t.center.y);
                float h = 16f;
                b.Solid(BuildingKit.Concrete, new Vector3(t.center.x, y + h * 0.5f, t.center.y), new Vector3(t.width, h, t.height), Quaternion.identity, 6f);
                for (int s = -1; s <= 1; s += 2)
                {
                    float fz = s > 0 ? t.yMax + 0.06f : t.yMin - 0.06f;
                    b.Box(glass, new Vector3(t.center.x, y + 6.5f, fz), new Vector3(t.width - 8f, 10f, 0.12f), Quaternion.identity, 4f);
                    for (float x = t.xMin + 6f; x < t.xMax - 4f; x += 9f)
                        b.Box(steel, new Vector3(x, y + 6.5f, fz + s * 0.08f), new Vector3(0.35f, 10.2f, 0.25f), Quaternion.identity, 1f);
                }
                // wave roof: overhanging canopy slabs stepping up
                for (int k = 0; k < 6; k++)
                {
                    float z0 = t.yMin - 8f + k * (t.height + 16f) / 6f;
                    b.Box(white, new Vector3(t.center.x, y + h + 0.6f + Mathf.Sin(k * 0.9f) * 1.2f, z0 + (t.height + 16f) / 12f), new Vector3(t.width + 14f, 0.6f, (t.height + 16f) / 6f + 0.4f), Quaternion.Euler(-4f, 0f, 0f), 4f, true);
                }
                for (float x = t.xMin - 4f; x <= t.xMax + 4f; x += 30f)
                    b.Box(steel, new Vector3(x, y + h * 0.5f, t.yMin - 7f), new Vector3(0.8f, h, 0.8f), Quaternion.identity, 1f);
                // landside kerb and drop-off lane
                b.Solid(BuildingKit.Sidewalk, new Vector3(t.center.x, y + 0.1f, t.yMin - 6f), new Vector3(t.width, 0.2f, 12f), Quaternion.identity, 3f);
                BuildingKit.Sign(props, "REDSTONE INTERNATIONAL", new Vector3(t.center.x, y + h - 2.2f, t.yMin - 0.2f), Quaternion.LookRotation(Vector3.back), 2.6f, new Color(1f, 0.85f, 0.45f));
                BuildingKit.Sign(props, "REDSTONE INTL", new Vector3(t.center.x, y + h - 2.2f, t.yMax + 0.2f), Quaternion.LookRotation(Vector3.forward), 2.6f, new Color(1f, 0.85f, 0.45f));
                w.Landmarks.Add(new MapLandmark { Name = "Airport Terminal", Pos = new Vector2(t.center.x, t.center.y), Kind = 5 });
            }

            // ---------------- control tower
            {
                Vector3 c = new Vector3(1600f, y, -2690f);
                KitBatch b = at(c.x, c.z);
                b.For(BuildingKit.Concrete).AddCylinder(0, c, 3.4f, 38f, 16, Quaternion.identity, false);
                b.Collider(c + Vector3.up * 19f, new Vector3(6.6f, 38f, 6.6f), Quaternion.identity);
                b.For(BuildingKit.Concrete).AddCylinder(0, c + Vector3.up * 37f, 7.5f, 1.2f, 12, Quaternion.identity, true);
                b.For(glass).AddCylinder(0, c + Vector3.up * 38.2f, 7.2f, 4.6f, 12, Quaternion.identity, false);
                b.For(white).AddCylinder(0, c + Vector3.up * 42.8f, 8f, 0.8f, 12, Quaternion.identity, true);
                b.For(steel).AddCylinder(0, c + Vector3.up * 43.6f, 0.15f, 6f, 6, Quaternion.identity, false);
                b.Solid(BuildingKit.Concrete, c + new Vector3(0f, 4f, -10f), new Vector3(22f, 8f, 14f), Quaternion.identity, 4f);
            }

            // ---------------- hangars and fuel farm
            for (int k = 0; k < 2; k++)
            {
                float hx = 1760f + k * 95f;
                KitBatch b = at(hx, -2640f);
                Vector3 o = new Vector3(hx, y, -2645f);
                b.Solid(BuildingKit.Corrugated(new Color(0.72f, 0.74f, 0.76f)), o + Vector3.up * 8f, new Vector3(80f, 16f, 70f), Quaternion.identity, 4f);
                b.For(BuildingKit.Corrugated(new Color(0.6f, 0.62f, 0.64f))).AddGableRoof(0, o + Vector3.up * 16f, 80.6f, 70.6f, 5f, Quaternion.identity, -1);
                b.Box(BuildingKit.DarkGlass, o + new Vector3(0f, 7f, 35.06f), new Vector3(66f, 13f, 0.1f), Quaternion.identity, 4f);
                BuildingKit.Sign(props, "HANGAR " + (k + 1), o + new Vector3(0f, 14.6f, 35.2f), Quaternion.LookRotation(Vector3.forward), 1.8f, Color.white);
                b.Box(apron, new Vector3(hx, y + 0.04f, -2580f), new Vector3(80f, 0.08f, 60f), Quaternion.identity, 8f);
            }
            {
                KitBatch b = at(800f, -2600f);
                for (int k = 0; k < 4; k++)
                    b.For(white).AddCylinder(0, new Vector3(770f + (k % 2) * 34f, y, -2620f + (k / 2) * 34f), 12f, 11f, 20, Quaternion.identity, true);
                for (int k = 0; k < 4; k++)
                    b.Collider(new Vector3(770f + (k % 2) * 34f, y + 5.5f, -2620f + (k / 2) * 34f), new Vector3(20f, 11f, 20f), Quaternion.identity);
            }
            // windsock and approach lights west of the runway
            {
                KitBatch b = at(900f, -2380f);
                b.For(steel).AddCylinder(0, new Vector3(900f, y, -2375f), 0.15f, 8f, 6, Quaternion.identity, false);
                b.For(BuildingKit.Painted(new Color(1f, 0.45f, 0.1f))).AddCone(0, new Vector3(900f, y + 7.6f, -2375f), 0.6f, 4f, 10, Quaternion.Euler(0f, 0f, -80f));
                for (float x = RunwayX0 - 30f; x > RunwayX0 - 110f; x -= 20f)
                    for (int s = -2; s <= 2; s++)
                        b.Box(edgeLight, new Vector3(x, y + 0.5f, RunwayZ + s * 3f), new Vector3(0.4f, 0.6f, 0.4f), Quaternion.identity, 1f);
            }

            // ---------------- landside car park and underground garage
            {
                Rect lot = Rect.MinMaxRect(1060f, -2805f, 1500f, -2752f);
                // surface lot east of the ramp
                Rect surf = Rect.MinMaxRect(1120f, lot.yMin, lot.xMax, lot.yMax);
                KitBatch b = at(surf.center.x, surf.center.y);
                b.Box(runway, new Vector3(surf.center.x, y + 0.05f, surf.center.y), new Vector3(surf.width, 0.1f, surf.height), Quaternion.identity, 8f);
                for (float x = surf.xMin + 4f; x < surf.xMax; x += 3f)
                    for (int s = -1; s <= 1; s += 2)
                        b.Box(paint, new Vector3(x, y + 0.11f, surf.center.y + s * 17f), new Vector3(0.15f, 0.02f, 5f), Quaternion.identity, 1f);
                for (int k = 0; k < 14; k++)
                {
                    float x = surf.xMin + 6f + rng.Next(120) * 3f;
                    int s = rng.Next(2) == 0 ? -1 : 1;
                    CityDresser.ParkedCar(props, new Vector3(x - 1.5f, y + 0.12f, surf.center.y + s * 17f), Quaternion.Euler(0f, s > 0 ? 0f : 180f, 0f), rng);
                }
                BuildGarage(at, props, rng, apron, paint, edgeLight);
            }

            // ---------------- map
            OuterCities.MapBlocks.Add(new KeyValuePair<Rect, Color32>(Rect.MinMaxRect(RunwayX0, RunwayZ - RunwayW * 0.5f, RunwayX1, RunwayZ + RunwayW * 0.5f), new Color32(70, 70, 74, 255)));
            OuterCities.MapBlocks.Add(new KeyValuePair<Rect, Color32>(Rect.MinMaxRect(850f, TaxiZ - 11f, 1850f, TaxiZ + 11f), new Color32(92, 92, 96, 255)));
            OuterCities.MapBlocks.Add(new KeyValuePair<Rect, Color32>(ap, new Color32(178, 176, 170, 255)));
            OuterCities.MapBlocks.Add(new KeyValuePair<Rect, Color32>(Rect.MinMaxRect(1050f, -2700f, 1500f, -2645f), new Color32(120, 150, 175, 255)));

            foreach (KitBatch b in batches.Values) b.Flush();

            // ---------------- the scheduled flight
            GameObject flyer = VehicleModels.Airliner(root, "Flight_RI101", new Color(0.85f, 0.45f, 0.08f), false);
            flyer.AddComponent<AirTraffic>().Init(y);

            // ---------------- the plane the player can fly: waiting at the east end of the runway, facing west
            PlaneController.Spawn(w, root, new Vector3(RunwayX1 - 45f, y + 0.08f, RunwayZ), 270f);

            // ---------------- a helipad north of the runway with the player's helicopter
            {
                Vector3 pad = new Vector3(RunwayX1 - 170f, y, RunwayZ + 80f);
                GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = "Helipad";
                slab.transform.SetParent(root, false);
                slab.transform.position = pad + Vector3.up * 0.1f;
                slab.transform.localScale = new Vector3(22f, 0.2f, 22f);
                slab.GetComponent<Renderer>().sharedMaterial = BuildingKit.Concrete;
                Material yel = BuildingKit.Yellow;
                foreach (Vector3 bar in new[] { new Vector3(-2.5f, 0f, 0f), new Vector3(2.5f, 0f, 0f) })
                {
                    GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(g.GetComponent<Collider>());
                    g.transform.SetParent(root, false);
                    g.transform.position = pad + bar + Vector3.up * 0.21f;
                    g.transform.localScale = new Vector3(1f, 0.02f, 8f);
                    g.GetComponent<Renderer>().sharedMaterial = yel;
                }
                GameObject mid = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(mid.GetComponent<Collider>());
                mid.transform.SetParent(root, false);
                mid.transform.position = pad + Vector3.up * 0.21f;
                mid.transform.localScale = new Vector3(5f, 0.02f, 1f);
                mid.GetComponent<Renderer>().sharedMaterial = yel;
                HeliController.Spawn(w, root, pad + Vector3.up * 0.2f, 270f);
            }
            Debug.Log("[Open World Driver] Airport built: runway 09/27, 3 stands, terminal, tower, hangars, underground garage.");
        }

        static Material Facade(int v) { return BuildingKit.Facade(v); }

        static void BuildGarage(System.Func<float, float, KitBatch> at, Transform props, System.Random rng, Material concrete, Material paint, Material lamp)
        {
            float y = Y, fl = y - GarageDepth;
            KitBatch b = at(Garage.center.x, Garage.center.y);
            b.CastShadows = true;
            Material wall = MaterialLibrary.Lit("Garage_Wall", new Color(0.6f, 0.6f, 0.58f), TextureFactory.Concrete(), 0.15f, 0f);
            Material floor = MaterialLibrary.Lit("Garage_Floor", new Color(0.45f, 0.45f, 0.46f), TextureFactory.Concrete(), 0.35f, 0f);
            Material stripe = MaterialLibrary.Lit("Garage_Stripe", new Color(0.95f, 0.75f, 0.1f), null, 0.3f, 0f);
            Material light = MaterialLibrary.Emissive("Garage_Light", new Color(1f, 1f, 0.95f), new Color(2.8f, 2.8f, 2.5f), null, null, false);

            Rect g = Garage;
            float ceil = y - 0.9f;
            // floor slab and ceiling slab (the ground above rests on it)
            b.Solid(floor, new Vector3(g.center.x, fl - 0.25f, g.center.y), new Vector3(g.width, 0.5f, g.height), Quaternion.identity, 6f);
            b.Solid(wall, new Vector3(g.center.x, ceil + 0.25f, g.center.y), new Vector3(g.width, 0.5f, g.height), Quaternion.identity, 6f, true);
            // walls, west wall with the ramp opening
            float wh = ceil - fl;
            b.Solid(wall, new Vector3(g.center.x, fl + wh * 0.5f, g.yMin - 0.3f), new Vector3(g.width, wh, 0.6f), Quaternion.identity, 4f);
            b.Solid(wall, new Vector3(g.center.x, fl + wh * 0.5f, g.yMax + 0.3f), new Vector3(g.width, wh, 0.6f), Quaternion.identity, 4f);
            b.Solid(wall, new Vector3(g.xMax + 0.3f, fl + wh * 0.5f, g.center.y), new Vector3(0.6f, wh, g.height), Quaternion.identity, 4f);
            float openA = Ramp.yMin + 2f, openB = Ramp.yMax - 2f;
            b.Solid(wall, new Vector3(g.xMin - 0.3f, fl + wh * 0.5f, (g.yMin + openA) * 0.5f), new Vector3(0.6f, wh, openA - g.yMin), Quaternion.identity, 4f);
            b.Solid(wall, new Vector3(g.xMin - 0.3f, fl + wh * 0.5f, (openB + g.yMax) * 0.5f), new Vector3(0.6f, wh, g.yMax - openB), Quaternion.identity, 4f);
            // pillars, lamp strips, bays
            for (float x = g.xMin + 16f; x < g.xMax - 4f; x += 16f)
                for (float z = g.yMin + 12f; z < g.yMax - 4f; z += 12.5f)
                {
                    b.Solid(wall, new Vector3(x, fl + wh * 0.5f, z), new Vector3(0.8f, wh, 0.8f), Quaternion.identity, 2f);
                    b.Box(stripe, new Vector3(x, fl + 0.6f, z), new Vector3(0.84f, 1.2f, 0.84f), Quaternion.identity, 1f);
                }
            for (float x = g.xMin + 8f; x < g.xMax; x += 16f)
                for (float z = g.yMin + 6f; z < g.yMax; z += 12.5f)
                    b.Box(light, new Vector3(x, ceil - 0.08f, z), new Vector3(3f, 0.1f, 0.4f), Quaternion.identity, 1f);
            for (float x = g.xMin + 4f; x < g.xMax - 2f; x += 3f)
                for (int s = -1; s <= 1; s += 2)
                    b.Box(paint, new Vector3(x, fl + 0.02f, g.center.y + s * 17f), new Vector3(0.12f, 0.02f, 5f), Quaternion.identity, 1f);
            for (int k = 0; k < 16; k++)
            {
                float x = g.xMin + 6f + rng.Next(60) * 3f;
                int s = rng.Next(2) == 0 ? -1 : 1;
                CityDresser.ParkedCar(props, new Vector3(x - 1.5f, fl + 0.05f, g.center.y + s * 17f), Quaternion.Euler(0f, s > 0 ? 0f : 180f, 0f), rng);
            }
            // a few real lights so the cars and the floor read underground
            for (int k = 0; k < 3; k++)
            {
                var lg = new GameObject("GarageLight_" + k);
                lg.transform.SetParent(props, false);
                lg.transform.position = new Vector3(g.xMin + 30f + k * 70f, ceil - 0.6f, g.center.y);
                Light l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 45f;
                l.intensity = 1.4f;
                l.color = new Color(1f, 0.97f, 0.9f);
                l.shadows = LightShadows.None;
            }

            // ramp down from the forecourt: sloped slab, retaining walls, a portal frame
            Rect r = Ramp;
            float len = r.width;
            float drop = y - fl;
            float pitch = Mathf.Atan2(drop, len) * Mathf.Rad2Deg;
            float slope = Mathf.Sqrt(len * len + drop * drop);
            KitBatch rb = at(r.center.x, r.center.y);
            rb.Solid(floor, new Vector3(r.center.x, (y + fl) * 0.5f - 0.3f, r.center.y), new Vector3(slope + 0.6f, 0.5f, r.height - 4f), Quaternion.Euler(0f, 0f, -pitch), 4f);
            for (int s = -1; s <= 1; s += 2)
            {
                float z = s < 0 ? r.yMin + 1f : r.yMax - 1f;
                rb.Solid(wall, new Vector3(r.center.x, fl + (drop + 1.1f) * 0.5f, z), new Vector3(len, drop + 1.1f, 2f), Quaternion.identity, 4f);
            }
            rb.Solid(wall, new Vector3(r.xMax, y + 0.1f, r.center.y), new Vector3(1.2f, 1.6f, r.height), Quaternion.identity, 2f);
            BuildingKit.Sign(props, "P  PARKING", new Vector3(r.xMax - 0.7f, y - 0.9f, r.center.y), Quaternion.LookRotation(Vector3.left), 1.1f, new Color(0.4f, 0.75f, 1f));
        }
    }

    /// <summary>
    /// The airliner on a loop: hold at the runway end, take-off roll, climb out over the sea, a wide
    /// circuit round the island, approach and landing from the west, roll-out and taxi back.
    /// </summary>
    public class AirTraffic : MonoBehaviour
    {
        Vector3[] pts;
        float[] dist, spd;
        float total, s, v, hold;
        int seg;

        public void Init(float g)
        {
            // position (x, height, z) and target speed (m/s) at each control point
            var ctrl = new List<Vector4>
            {
                new Vector4(820f, g, -2420f, 0f), new Vector4(1000f, g, -2420f, 32f), new Vector4(1350f, g, -2420f, 72f),
                new Vector4(1700f, g + 25f, -2420f, 80f), new Vector4(2300f, g + 120f, -2380f, 85f), new Vector4(3300f, 260f, -2000f, 95f),
                new Vector4(3900f, 400f, -500f, 100f), new Vector4(4000f, 450f, 1500f, 100f), new Vector4(3200f, 450f, 3400f, 100f),
                new Vector4(1000f, 450f, 4100f, 100f), new Vector4(-1500f, 450f, 4000f, 100f), new Vector4(-3600f, 450f, 2600f, 100f),
                new Vector4(-4100f, 420f, 0f, 100f), new Vector4(-3600f, 350f, -2300f, 95f), new Vector4(-2200f, 250f, -2900f, 85f),
                new Vector4(-900f, 170f, -2440f, 80f), new Vector4(100f, 90f, -2420f, 72f), new Vector4(700f, g + 18f, -2420f, 66f),
                new Vector4(950f, g, -2420f, 58f), new Vector4(1400f, g, -2420f, 25f), new Vector4(1700f, g, -2420f, 9f),
                new Vector4(1840f, g, -2450f, 7f), new Vector4(1840f, g, -2490f, 8f), new Vector4(1500f, g, -2490f, 10f),
                new Vector4(1000f, g, -2490f, 10f), new Vector4(860f, g, -2475f, 6f), new Vector4(845f, g, -2435f, 4f),
            };
            var p = new List<Vector3>();
            var sp = new List<float>();
            int n = ctrl.Count;
            for (int i = 0; i < n; i++)
            {
                Vector4 a = ctrl[(i - 1 + n) % n], b = ctrl[i], c = ctrl[(i + 1) % n], d = ctrl[(i + 2) % n];
                float len = Vector3.Distance(b, c);
                int steps = Mathf.Max(2, Mathf.CeilToInt(len / 6f));
                for (int k = 0; k < steps; k++)
                {
                    float t = k / (float)steps;
                    Vector3 q = 0.5f * ((2f * (Vector3)b) + (-(Vector3)a + (Vector3)c) * t + (2f * (Vector3)a - 5f * (Vector3)b + 4f * (Vector3)c - (Vector3)d) * t * t + (-(Vector3)a + 3f * (Vector3)b - 3f * (Vector3)c + (Vector3)d) * t * t * t);
                    // stay exactly on the ground while rolling
                    if (b.y <= g + 0.01f && c.y <= g + 0.01f) q.y = g;
                    p.Add(q);
                    sp.Add(Mathf.Lerp(b.w, c.w, t));
                }
            }
            pts = p.ToArray();
            spd = sp.ToArray();
            dist = new float[pts.Length + 1];
            for (int i = 1; i <= pts.Length; i++) dist[i] = dist[i - 1] + Vector3.Distance(pts[i - 1], pts[i % pts.Length]);
            total = dist[pts.Length];
            s = 0f; v = 0f; hold = 25f;
            transform.position = pts[0] + Vector3.up * 0.08f;
            transform.rotation = Quaternion.LookRotation(pts[1] - pts[0], Vector3.up);
        }

        void Update()
        {
            if (pts == null) return;
            float dt = Time.deltaTime;
            if (hold > 0f) { hold -= dt; return; }

            while (seg < pts.Length - 1 && dist[seg + 1] < s) seg++;
            float target = Mathf.Max(spd[seg], 3f);
            float accel = target > v ? (v < 60f ? 3.2f : 1.5f) : 2.4f;
            v = Mathf.MoveTowards(v, target, accel * dt);
            s += v * dt;
            if (s >= total)
            {
                s = 0f; seg = 0; v = 0f; hold = 30f;
            }

            Vector3 pos, fwd;
            Sample(s, out pos, out fwd);
            Vector3 ahead, fwd2;
            Sample(s + Mathf.Max(30f, v * 1.5f), out ahead, out fwd2);
            // bank into turns
            float turn = Vector3.SignedAngle(new Vector3(fwd.x, 0f, fwd.z), new Vector3(fwd2.x, 0f, fwd2.z), Vector3.up);
            bool air = pos.y > WorldLayout.AirportY + 1f || v > 70f;
            float bank = air ? Mathf.Clamp(-turn * 1.6f, -28f, 28f) : 0f;
            float pitchUp = (!air && v > 62f) ? -6f : 0f;
            Quaternion want = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(pitchUp, 0f, bank);
            transform.position = pos + Vector3.up * 0.08f;
            transform.rotation = Quaternion.Slerp(transform.rotation, want, Mathf.Clamp01(dt * 2.5f));
        }

        void Sample(float d, out Vector3 pos, out Vector3 fwd)
        {
            d = Mathf.Repeat(d, total);
            int lo = 0, hi = pts.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (dist[mid] <= d) lo = mid; else hi = mid - 1;
            }
            Vector3 a = pts[lo], b = pts[(lo + 1) % pts.Length];
            float seglen = Mathf.Max(0.001f, dist[lo + 1] - dist[lo]);
            pos = Vector3.Lerp(a, b, (d - dist[lo]) / seglen);
            fwd = (b - a).sqrMagnitude > 1e-6f ? (b - a).normalized : transform.forward;
        }
    }
}
