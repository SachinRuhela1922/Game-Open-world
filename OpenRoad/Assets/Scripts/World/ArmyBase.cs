using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Fort Redstone: a walled army base on a levelled desert pad north-west of Redstone. Watchtowers,
    /// barracks, HQ with a turning radar, a hangar, an airstrip with two fighter jets, a helipad with an
    /// attack helicopter and a tank park (three tanks to take). Walk or drive in and the alarm goes off:
    /// soldiers pour out of the barracks and open fire, tower guards snipe, two guard tanks shell you
    /// and a gunship comes after you. Everything hunting you shows red on the minimap radar.
    /// </summary>
    public class ArmyBase : MonoBehaviour
    {
        public static ArmyBase Instance { get; private set; }

        public bool Alert { get; private set; }
        public int SoldiersAlive { get { soldiers.RemoveAll(s => s == null || s.Dead); return soldiers.Count; } }
        public int TotalSpawned { get; private set; }
        public bool GunshipActive { get { return gunship != null; } }
        public readonly List<TankController> Tanks = new List<TankController>();
        public readonly List<JetController> Jets = new List<JetController>();
        public HeliController Heli { get; private set; }
        public readonly List<ArmyTankAI> GuardTanks = new List<ArmyTankAI>();
        public Vector3 Center { get { Rect r = WorldLayout.ArmyBaseArea; return new Vector3(r.center.x, Y, r.center.y); } }
        public Vector3 GatePos { get { return new Vector3(WorldLayout.ArmyBaseArea.xMax + 14f, Y, -2550f); } }

        const float Y = WorldLayout.ArmyBaseY;
        WorldGenerator world;
        readonly List<NpcWalker> soldiers = new List<NpcWalker>();
        readonly List<Vector3> spawnPoints = new List<Vector3>();
        readonly List<Vector3> towerPoints = new List<Vector3>();
        readonly List<Light> searchlights = new List<Light>();
        readonly List<Vector3> guardTankSpots = new List<Vector3>();
        readonly List<float> guardTankYaw = new List<float>();
        Transform radarDish, flag;
        AudioSource alarm;
        PoliceHeli gunship;
        float outsideTimer, reinforceTimer, gunshipTimer, lightAngle;

        // ------------------------------------------------------------------ building

        static MeshBuilder mb;
        static readonly List<Material> mats = new List<Material>();
        const int Slab = 0, Asphalt = 1, WallM = 2, OliveM = 3, SteelM = 4, Roof = 5, Bags = 6, WhiteM = 7, YellowM = 8, Crate = 9, Dark = 10, RedM = 11, GlassM = 12;

        static void Box(int sub, Vector3 c, Vector3 size, float yaw = 0f, float uv = 3f)
        {
            mb.AddBox(sub, c, size, Quaternion.Euler(0f, yaw, 0f), uv);
        }

        /// <summary>Box standing on the pad: x/z in world, y = height above the pad of its base.</summary>
        static void Stand(int sub, float x, float z, Vector3 size, float yaw = 0f, float above = 0f, float uv = 3f)
        {
            Box(sub, new Vector3(x, Y + above + size.y * 0.5f, z), size, yaw, uv);
        }

        public static ArmyBase Build(WorldGenerator w, Transform parent)
        {
            var root = new GameObject("FortRedstone");
            root.transform.SetParent(parent, false);
            ArmyBase b = root.AddComponent<ArmyBase>();
            Instance = b;
            b.world = w;

            mats.Clear();
            mats.Add(BuildingKit.Concrete);
            mats.Add(BuildingKit.Asphalt);
            mats.Add(BuildingKit.Painted(new Color(0.66f, 0.63f, 0.56f)));
            mats.Add(BuildingKit.Painted(MilitaryModels.Olive));
            mats.Add(BuildingKit.Steel);
            mats.Add(BuildingKit.Corrugated(new Color(0.5f, 0.54f, 0.42f)));
            mats.Add(BuildingKit.Painted(new Color(0.62f, 0.54f, 0.38f)));
            mats.Add(BuildingKit.White);
            mats.Add(BuildingKit.Yellow);
            mats.Add(BuildingKit.Wood);
            mats.Add(BuildingKit.Painted(new Color(0.1f, 0.1f, 0.09f)));
            mats.Add(BuildingKit.Painted(new Color(0.7f, 0.1f, 0.08f)));
            mats.Add(BuildingKit.DarkGlass);
            mb = new MeshBuilder(mats.Count);

            Rect r = WorldLayout.ArmyBaseArea;
            float x0 = r.xMin, x1 = r.xMax, z0 = r.yMin, z1 = r.yMax;
            const float runZ = -2645f, runHalf = 13f, gateZ = -2550f, gateHalf = 10f;

            // --- ground: concrete pad, airstrip, roads, helipad
            Box(Slab, new Vector3(r.center.x, Y - 0.2f, r.center.y), new Vector3(r.width + 4f, 0.5f, r.height + 4f), 0f, 6f);
            Box(Asphalt, new Vector3(r.center.x, Y + 0.07f, runZ), new Vector3(r.width + 60f, 0.1f, runHalf * 2f), 0f, 8f);
            for (float x = x0 + 20f; x < x1 - 20f; x += 24f) Box(WhiteM, new Vector3(x, Y + 0.13f, runZ), new Vector3(12f, 0.02f, 0.6f), 0f, 0f);
            for (int s = -1; s <= 1; s += 2) Box(WhiteM, new Vector3(r.center.x, Y + 0.13f, runZ + s * (runHalf - 1f)), new Vector3(r.width + 50f, 0.02f, 0.4f), 0f, 0f);
            for (int k = 0; k < 6; k++) Box(WhiteM, new Vector3(x0 + 8f, Y + 0.13f, runZ - 9f + k * 3.6f), new Vector3(10f, 0.02f, 1.2f), 0f, 0f);  // threshold piano keys
            Box(Asphalt, new Vector3(r.center.x + 20f, Y + 0.07f, gateZ), new Vector3(r.width - 40f, 0.1f, 12f), 0f, 8f);                   // main road
            Box(Asphalt, new Vector3(GateRoadX(x1), Y + 0.07f, gateZ), new Vector3(60f, 0.1f, 12f), 0f, 8f);                                  // out of the gate
            Box(Asphalt, new Vector3(-760f, Y + 0.07f, -2600f), new Vector3(12f, 0.1f, 90f), 0f, 8f);                                          // to the airstrip
            Vector3 pad = new Vector3(-690f, Y, -2605f);
            mb.AddDisc(Asphalt, pad + Vector3.up * 0.13f, 13f, 32, 8f);
            Box(YellowM, pad + Vector3.up * 0.16f, new Vector3(1.2f, 0.02f, 8f), 0f, 0f);
            Box(YellowM, pad + new Vector3(-2.5f, 0.16f, 0f), new Vector3(0.9f, 0.02f, 8f), 0f, 0f);
            Box(YellowM, pad + new Vector3(2.5f, 0.16f, 0f), new Vector3(0.9f, 0.02f, 8f), 0f, 0f);
            Box(YellowM, pad + Vector3.up * 0.16f, new Vector3(5f, 0.02f, 0.9f), 0f, 0f);

            // --- perimeter wall with barbed wire, gaps for the gate and the airstrip
            const float wallH = 3.4f;
            WallX(z1, x0, x1, wallH, float.NaN, 0f);
            WallX(z0, x0, x1, wallH, float.NaN, 0f);
            WallZ(x0, z0, z1, wallH, runZ, runHalf + 8f, float.NaN, 0f);
            WallZ(x1, z0, z1, wallH, runZ, runHalf + 8f, gateZ, gateHalf);

            // --- gate: booth, boom barrier, sign
            Stand(WallM, x1 - 6f, gateZ + gateHalf + 3f, new Vector3(4f, 3f, 4f));
            Stand(GlassM, x1 - 3.95f, gateZ + gateHalf + 3f, new Vector3(0.1f, 1.2f, 3f), 0f, 1.3f);
            Stand(Roof, x1 - 6f, gateZ + gateHalf + 3f, new Vector3(5f, 0.3f, 5f), 0f, 3f);
            Stand(RedM, x1 + 1f, gateZ, new Vector3(0.25f, 0.25f, gateHalf * 1.8f), 0f, 1.1f, 0f);
            Stand(SteelM, x1 + 1f, gateZ + gateHalf - 0.3f, new Vector3(0.5f, 1.3f, 0.5f));
            Stand(SteelM, x1 + 1f, gateZ + gateHalf + 1f, new Vector3(0.3f, 7f, 0.3f));
            Stand(SteelM, x1 + 1f, gateZ - gateHalf - 1f, new Vector3(0.3f, 7f, 0.3f));
            Stand(OliveM, x1 + 1f, gateZ, new Vector3(0.3f, 1.8f, gateHalf * 2f + 3f), 0f, 6.2f);
            // sandbag nests either side of the gate
            for (int s = -1; s <= 1; s += 2) SandbagNest(x1 - 9f, gateZ + s * (gateHalf + 9f));

            // --- watchtowers in the corners
            Vector3[] corners = { new Vector3(x0 + 7f, 0f, z1 - 7f), new Vector3(x1 - 7f, 0f, z1 - 7f), new Vector3(x0 + 7f, 0f, z0 + 7f), new Vector3(x1 - 7f, 0f, z0 + 7f) };
            foreach (Vector3 c in corners) b.Tower(c.x, c.z, root.transform);

            // --- HQ with radar, barracks, mess, hangar, fuel tanks
            Building(-780f, z1 - 22f, 26f, 14f, 9f, OliveM, true);
            b.radarDish = b.Dish(root.transform, new Vector3(-780f, Y + 9.6f, z1 - 22f));
            for (int k = 0; k < 3; k++) Building(-690f, z1 - 18f - k * 20f, 44f, 11f, 5f, WallM, false);
            Building(-870f, z1 - 26f, 22f, 16f, 5f, WallM, false);
            Hangar(-880f, -2590f);
            for (int k = 0; k < 3; k++)
            {
                mb.AddCylinder(SteelM, new Vector3(-930f + k * 9f, Y, -2490f), 3.4f, 7f, 20, Quaternion.identity);
                mb.AddCylinder(Dark, new Vector3(-930f + k * 9f, Y + 7f, -2490f), 3.5f, 0.3f, 20, Quaternion.identity);
            }
            // flag
            Stand(SteelM, -760f, z1 - 40f, new Vector3(0.25f, 14f, 0.25f));
            // parade ground markings
            Box(WhiteM, new Vector3(-780f, Y + 0.13f, -2505f), new Vector3(40f, 0.02f, 0.4f), 0f, 0f);
            Box(WhiteM, new Vector3(-780f, Y + 0.13f, -2525f), new Vector3(40f, 0.02f, 0.4f), 0f, 0f);
            // tank park: bays with painted lines
            for (int k = 0; k <= 3; k++) Box(YellowM, new Vector3(-840f + k * 14f, Y + 0.13f, -2565f), new Vector3(0.4f, 0.02f, 12f), 0f, 0f);
            // crates, barrels, sandbag lines, barriers
            var rng = new System.Random(5150);
            for (int k = 0; k < 26; k++)
            {
                float x = -900f + (float)rng.NextDouble() * 50f, z = -2560f + (float)rng.NextDouble() * 18f;
                if (k % 2 == 0) Stand(Crate, x, z, new Vector3(1.6f, 1.2f, 1.6f), (float)rng.NextDouble() * 90f, 0f, 1.6f);
                else mb.AddCylinder(OliveM, new Vector3(x, Y, z), 0.42f, 1.2f, 12, Quaternion.identity);
            }
            for (int k = 0; k < 5; k++) SandbagNest(-830f + k * 40f, -2615f);
            for (int k = 0; k < 8; k++) Stand(WallM, -730f + k * 6f, -2530f, new Vector3(3.6f, 1.1f, 0.8f), 0f, 0f, 2f);   // jersey barriers

            GameObject geo = mb.ToGameObject("FortGeometry", root.transform, mats.ToArray(), true);
            geo.AddComponent<MeshCollider>().sharedMesh = geo.GetComponent<MeshFilter>().sharedMesh;
            Layers.SetLayerRecursive(geo, Layers.Default);
            mb = null;

            // flag cloth, waving
            GameObject cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(cloth.GetComponent<Collider>());
            cloth.transform.SetParent(root.transform, false);
            cloth.transform.position = new Vector3(-757.5f, Y + 12.6f, z1 - 40f);
            cloth.transform.localScale = new Vector3(4.6f, 2.6f, 0.05f);
            cloth.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.2f, 0.32f, 0.16f));
            b.flag = cloth.transform;

            b.Signs(root.transform, x1, gateZ, gateHalf);

            // --- vehicles
            for (int k = 0; k < 3; k++)
                b.Tanks.Add(TankController.Spawn(w, root.transform, new Vector3(-833f + k * 14f, Y + 0.1f, -2565f), 0f, k == 1 ? MilitaryModels.DesertTan : MilitaryModels.Olive));
            b.Jets.Add(JetController.Spawn(w, root.transform, new Vector3(x0 + 26f, Y + 0.06f, runZ - 6.5f), 90f, new Color(0.46f, 0.5f, 0.54f)));
            b.Jets.Add(JetController.Spawn(w, root.transform, new Vector3(x0 + 46f, Y + 0.06f, runZ + 6.5f), 90f, new Color(0.38f, 0.42f, 0.36f)));
            b.Heli = HeliController.Spawn(w, root.transform, pad + Vector3.up * 0.2f, 270f, true);
            b.guardTankSpots.Add(new Vector3(x1 - 22f, Y + 0.1f, gateZ - 22f)); b.guardTankYaw.Add(90f);
            b.guardTankSpots.Add(new Vector3(-740f, Y + 0.1f, -2585f)); b.guardTankYaw.Add(200f);
            b.SpawnGuardTanks();

            // where soldiers come from: barracks doors, HQ, hangar, the gate booth
            for (int k = 0; k < 3; k++) b.spawnPoints.Add(new Vector3(-690f, Y, z1 - 18f - k * 20f - 7f));
            b.spawnPoints.Add(new Vector3(-780f, Y, z1 - 31f));
            b.spawnPoints.Add(new Vector3(-870f, Y, z1 - 36f));
            b.spawnPoints.Add(new Vector3(-880f, Y, -2575f));
            b.spawnPoints.Add(new Vector3(x1 - 10f, Y, gateZ + gateHalf + 8f));
            b.spawnPoints.Add(new Vector3(-800f, Y, -2600f));

            // alarm siren
            var siren = new GameObject("AlarmSiren");
            siren.transform.SetParent(root.transform, false);
            siren.transform.position = b.Center + Vector3.up * 10f;
            b.alarm = siren.AddComponent<AudioSource>();
            b.alarm.playOnAwake = false;
            b.alarm.clip = AlarmClip();
            b.alarm.loop = true;
            b.alarm.spatialBlend = 0.85f;
            b.alarm.minDistance = 120f;
            b.alarm.maxDistance = 900f;
            b.alarm.rolloffMode = AudioRolloffMode.Linear;
            b.alarm.volume = 0f;

            w.Landmarks.Add(new MapLandmark { Name = "Fort Redstone Army Base", Pos = new Vector2(r.center.x, r.center.y), Kind = 5 });
            w.Landmarks.Add(new MapLandmark { Name = "Tanks", Pos = new Vector2(-819f, -2565f), Kind = 4 });
            w.Landmarks.Add(new MapLandmark { Name = "Fighter jets", Pos = new Vector2(x0 + 36f, runZ), Kind = 4 });
            Debug.Log("[Open World Driver] Fort Redstone: " + b.Tanks.Count + " tanks, " + b.Jets.Count + " jets, attack heli " + (b.Heli != null) + ", " + b.GuardTanks.Count + " guard tanks");
            return b;
        }

        static float GateRoadX(float x1) { return x1 + 30f; }

        static void WallX(float z, float xa, float xb, float h, float gapC, float gapHalf)
        {
            Segment(new Vector3(xa, 0f, z), new Vector3(xb, 0f, z), h);
        }

        static void WallZ(float x, float za, float zb, float h, float gap1, float gap1Half, float gap2, float gap2Half)
        {
            var cuts = new List<Vector2> { new Vector2(gap1 - gap1Half, gap1 + gap1Half) };
            if (!float.IsNaN(gap2)) cuts.Add(new Vector2(gap2 - gap2Half, gap2 + gap2Half));
            cuts.Sort((a, b) => a.x.CompareTo(b.x));
            float s = za;
            foreach (Vector2 c in cuts)
            {
                if (c.x > s) Segment(new Vector3(x, 0f, s), new Vector3(x, 0f, c.x), h);
                s = c.y;
            }
            if (zb > s) Segment(new Vector3(x, 0f, s), new Vector3(x, 0f, zb), h);
        }

        static void Segment(Vector3 a, Vector3 b, float h)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            Vector3 c = (a + b) * 0.5f;
            Box(WallM, new Vector3(c.x, Y + h * 0.5f, c.z), new Vector3(0.6f, h, len), yaw, 3f);
            Box(Dark, new Vector3(c.x, Y + h + 0.35f, c.z), new Vector3(0.25f, 0.5f, len), yaw, 0f);   // barbed wire coil
            // posts
            int n = Mathf.FloorToInt(len / 12f);
            for (int i = 0; i <= n; i++)
            {
                Vector3 p = a + d * (n > 0 ? i / (float)n : 0.5f);
                Box(WallM, new Vector3(p.x, Y + (h + 0.4f) * 0.5f, p.z), new Vector3(1f, h + 0.4f, 1f), yaw, 3f);
            }
        }

        static void SandbagNest(float x, float z)
        {
            for (int k = 0; k < 4; k++)
            {
                float a = k * 90f;
                Vector3 off = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 2.2f);
                if (k == 2) continue; // open at the back
                for (int row = 0; row < 3; row++)
                    Stand(Bags, x + off.x, z + off.z, new Vector3(4.4f, 0.4f, 0.8f), a, row * 0.4f, 1f);
            }
        }

        static void Building(float x, float z, float w, float d, float h, int wallSub, bool hq)
        {
            Stand(wallSub, x, z, new Vector3(w, h, d), 0f, 0f, 3f);
            Stand(Roof, x, z, new Vector3(w + 0.8f, 0.3f, d + 0.8f), 0f, h, 3f);
            // windows and a door on the south side
            int nw = Mathf.FloorToInt(w / 4f);
            for (int i = 0; i < nw; i++)
            {
                float wx = x - w * 0.5f + 2f + i * 4f;
                for (int fl = 0; fl < (hq ? 2 : 1); fl++)
                    Stand(GlassM, wx, z - d * 0.5f - 0.03f, new Vector3(1.8f, 1.2f, 0.06f), 0f, 1.6f + fl * 3.8f, 0f);
            }
            Stand(Dark, x, z - d * 0.5f - 0.04f, new Vector3(2f, 2.4f, 0.08f), 0f, 0f, 0f);
            Stand(OliveM, x, z - d * 0.5f - 1.2f, new Vector3(3.2f, 0.15f, 2.4f), 0f, 2.6f, 0f);
        }

        static void Hangar(float x, float z)
        {
            const float w = 42f, d = 30f, h = 12f;
            // back and side walls, open towards the airstrip (south)
            Stand(Roof, x, z + d * 0.5f, new Vector3(w, h, 0.5f), 0f, 0f, 4f);
            Stand(Roof, x - w * 0.5f, z, new Vector3(0.5f, h, d), 0f, 0f, 4f);
            Stand(Roof, x + w * 0.5f, z, new Vector3(0.5f, h, d), 0f, 0f, 4f);
            // curved-ish roof: three tilted panels
            Box(Roof, new Vector3(x - w * 0.32f, Y + h + 1.1f, z), new Vector3(w * 0.38f, 0.4f, d + 1f), 0f, 4f);
            Box(Roof, new Vector3(x, Y + h + 1.9f, z), new Vector3(w * 0.3f, 0.4f, d + 1f), 0f, 4f);
            Box(Roof, new Vector3(x + w * 0.32f, Y + h + 1.1f, z), new Vector3(w * 0.38f, 0.4f, d + 1f), 0f, 4f);
            Stand(Roof, x - w * 0.32f, z, new Vector3(w * 0.38f, 1.2f, d), 0f, h, 4f);
            Stand(Roof, x + w * 0.32f, z, new Vector3(w * 0.38f, 1.2f, d), 0f, h, 4f);
            Stand(Roof, x, z, new Vector3(w * 0.3f, 2f, d), 0f, h, 4f);
            Stand(SteelM, x, z - d * 0.5f, new Vector3(w, 1.2f, 0.6f), 0f, h - 1.2f, 2f);   // door header
            // workbenches inside
            for (int k = 0; k < 3; k++) Stand(Crate, x - 12f + k * 12f, z + d * 0.5f - 2f, new Vector3(5f, 1f, 1.6f), 0f, 0f, 2f);
        }

        void Tower(float x, float z, Transform root)
        {
            const float h = 9f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    Stand(SteelM, x + sx * 1.7f, z + sz * 1.7f, new Vector3(0.3f, h, 0.3f));
            Stand(Slab, x, z, new Vector3(4.6f, 0.3f, 4.6f), 0f, h, 2f);
            for (int k = 0; k < 4; k++)
            {
                Vector3 off = Quaternion.Euler(0f, k * 90f, 0f) * new Vector3(0f, 0f, 2.2f);
                Stand(OliveM, x + off.x, z + off.z, new Vector3(4.6f, 1.1f, 0.2f), k * 90f, h + 0.3f, 2f);
            }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    Stand(SteelM, x + sx * 2.1f, z + sz * 2.1f, new Vector3(0.15f, 3.1f, 0.15f), 0f, h + 0.3f);
            Stand(Roof, x, z, new Vector3(5.4f, 0.25f, 5.4f), 0f, h + 3.4f, 2f);
            // ladder
            for (int k = 0; k < 18; k++) Stand(SteelM, x + 2.35f, z, new Vector3(0.06f, 0.06f, 0.7f), 0f, 0.4f + k * 0.5f, 0f);
            towerPoints.Add(new Vector3(x, Y + h + 0.32f, z));

            var lg = new GameObject("Searchlight");
            lg.transform.SetParent(root, false);
            lg.transform.position = new Vector3(x, Y + h + 2.2f, z);
            Light l = lg.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = 18f;
            l.range = 160f;
            l.intensity = 0f;
            l.color = new Color(1f, 0.97f, 0.88f);
            l.shadows = LightShadows.None;
            searchlights.Add(l);
        }

        Transform Dish(Transform root, Vector3 at)
        {
            var t = new GameObject("RadarDish").transform;
            t.SetParent(root, false);
            t.position = at;
            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(mast.GetComponent<Collider>());
            mast.transform.SetParent(t, false);
            mast.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            mast.transform.localScale = new Vector3(0.4f, 1.2f, 0.4f);
            mast.GetComponent<Renderer>().sharedMaterial = BuildingKit.Steel;
            GameObject dish = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(dish.GetComponent<Collider>());
            dish.transform.SetParent(t, false);
            dish.transform.localPosition = new Vector3(0f, 2.8f, 0.4f);
            dish.transform.localRotation = Quaternion.Euler(-15f, 0f, 0f);
            dish.transform.localScale = new Vector3(5f, 1.6f, 0.2f);
            dish.GetComponent<Renderer>().sharedMaterial = BuildingKit.White;
            return t;
        }

        void Signs(Transform root, float x1, float gateZ, float gateHalf)
        {
            Text3D(root, "FORT REDSTONE", new Vector3(x1 + 1.35f, Y + 7.1f, gateZ), Quaternion.Euler(0f, -90f, 0f), 0.32f, new Color(0.95f, 0.85f, 0.3f));
            Text3D(root, "FORT REDSTONE", new Vector3(x1 + 0.65f, Y + 7.1f, gateZ), Quaternion.Euler(0f, 90f, 0f), 0.32f, new Color(0.95f, 0.85f, 0.3f));
            // warning boards outside the wall
            foreach (Vector3 p in new[] { new Vector3(x1 + 8f, 0f, gateZ + gateHalf + 6f), new Vector3(x1 + 8f, 0f, gateZ - gateHalf - 6f) })
            {
                GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                board.transform.SetParent(root, false);
                board.transform.position = new Vector3(p.x, Y + 2.2f, p.z);
                board.transform.localScale = new Vector3(0.1f, 1.6f, 4f);
                board.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.75f, 0.1f, 0.08f));
                Text3D(root, "RESTRICTED AREA\nMILITARY - KEEP OUT\nTrespassers will be shot", new Vector3(p.x + 0.07f, Y + 2.2f, p.z), Quaternion.Euler(0f, -90f, 0f), 0.07f, Color.white);
            }
        }

        static void Text3D(Transform root, string text, Vector3 pos, Quaternion rot, float size, Color c)
        {
            var go = new GameObject("Sign");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(pos, rot);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = UIFactory.DefaultFont;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = c;
            go.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
        }

        void SpawnGuardTanks()
        {
            foreach (ArmyTankAI t in GuardTanks) if (t != null) Destroy(t.gameObject);
            GuardTanks.Clear();
            for (int i = 0; i < guardTankSpots.Count; i++)
                GuardTanks.Add(ArmyTankAI.Spawn(world, transform, guardTankSpots[i], guardTankYaw[i]));
        }

        // ------------------------------------------------------------------ the alarm

        public static float TestForceInside = -1f;

        void Update()
        {
            if (PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;

            if (radarDish != null) radarDish.Rotate(0f, 40f * dt, 0f, Space.World);
            if (flag != null) flag.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 2.3f) * 8f, Mathf.Sin(Time.time * 3.1f) * 2f);
            float night = DayNightCycle.Instance != null ? DayNightCycle.Instance.NightFactor : 0f;
            lightAngle += dt * (Alert ? 0f : 25f);
            Vector3 pp = MissionSystem.PlayerPos;
            for (int i = 0; i < searchlights.Count; i++)
            {
                Light l = searchlights[i];
                l.intensity = Mathf.Max(night, Alert ? 0.6f : 0f) * 30f;
                Vector3 target = Alert ? pp : Center + Quaternion.Euler(0f, lightAngle + i * 90f, 0f) * Vector3.forward * 90f;
                l.transform.rotation = Quaternion.Slerp(l.transform.rotation, Quaternion.LookRotation(target - l.transform.position), dt * 3f);
            }

            Rect r = WorldLayout.ArmyBaseArea;
            bool inside = WorldLayout.InArmyBase(pp.x, pp.z, 6f) && pp.y < Y + 140f && !Interiors.IsInside;
            if (TestForceInside >= 0f) inside = TestForceInside > 0.5f;
            if (inside)
            {
                outsideTimer = 0f;
                if (!Alert) StartAlert();
            }
            else if (Alert)
            {
                outsideTimer += dt;
                float dx = Mathf.Max(0f, Mathf.Max(r.xMin - pp.x, pp.x - r.xMax));
                float dz = Mathf.Max(0f, Mathf.Max(r.yMin - pp.z, pp.z - r.yMax));
                float away = Mathf.Sqrt(dx * dx + dz * dz);
                if ((outsideTimer > 30f && away > 150f) || away > 700f || (PlayerHealth.Instance != null && PlayerHealth.Instance.Down && outsideTimer > 3f)) StandDown();
            }
            if (PlayerHealth.Instance != null && PlayerHealth.Instance.Down && Alert && !inside) StandDown();

            if (alarm != null)
            {
                alarm.volume = Mathf.MoveTowards(alarm.volume, Alert ? 0.6f : 0f, dt * 0.8f);
                if (Alert && !alarm.isPlaying) alarm.Play();
                else if (!Alert && alarm.volume <= 0f && alarm.isPlaying) alarm.Stop();
            }
            if (!Alert) return;

            // reinforcements while the intruder is inside
            reinforceTimer -= dt;
            if (inside && reinforceTimer <= 0f && SoldiersAlive < 10 && TotalSpawned < 48)
            {
                reinforceTimer = 6f;
                for (int k = 0; k < 2; k++) SpawnSoldier(PickSpawn(pp), false);
            }
            // the gunship
            gunshipTimer -= dt;
            if (gunship == null && gunshipTimer <= 0f && (inside || outsideTimer < 15f))
            {
                gunshipTimer = 70f;
                Vector3 from = Center + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized * 320f;
                from.y = Y + 90f;
                gunship = PoliceHeli.Create(from, true);
            }
        }

        public void StartAlert()
        {
            Alert = true;
            outsideTimer = 0f;
            reinforceTimer = 6f;
            gunshipTimer = 25f;
            if (HUD.Instance != null) HUD.Instance.ShowMessage("RESTRICTED MILITARY AREA!  The army opens fire!", 4f);
            Vector3 pp = MissionSystem.PlayerPos;
            foreach (Vector3 t in towerPoints) SpawnSoldier(t, true);
            for (int k = 0; k < 8; k++) SpawnSoldier(PickSpawn(pp), false);
        }

        public void StandDown()
        {
            Alert = false;
            foreach (NpcWalker s in soldiers) if (s != null && !s.Dead && NpcManager.Instance != null) NpcManager.Instance.Despawn(s);
            soldiers.Clear();
            TotalSpawned = 0;
            if (gunship != null) gunship.Leave();
            gunship = null;
            bool wrecked = false;
            foreach (ArmyTankAI t in GuardTanks) if (t == null || t.Destroyed) wrecked = true;
            if (wrecked) SpawnGuardTanks();
            if (HUD.Instance != null) HUD.Instance.ShowMessage("The army has lost you - alert over", 2.5f);
        }

        Vector3 PickSpawn(Vector3 player)
        {
            for (int tries = 0; tries < 8; tries++)
            {
                Vector3 p = spawnPoints[Random.Range(0, spawnPoints.Count)];
                if (Vector3.Distance(p, player) > 18f) return p + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
            }
            return spawnPoints[0];
        }

        void SpawnSoldier(Vector3 at, bool tower)
        {
            if (NpcManager.Instance == null) return;
            var brain = new Hostile(at, tower ? 1.2f : 1f) { Range = tower ? 110f : 75f, Accuracy = tower ? 0.22f : 0.3f, Damage = tower ? 12f : 8f, Leash = false, Static = tower };
            NpcWalker w = NpcManager.Instance.SpawnScripted(at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), brain, 1);
            if (w == null) return;
            w.SetHealth(tower ? 90f : 120f);
            RadarContact.Mark(w.gameObject, RadarContact.Enemy, "Soldier");
            // helmet
            GameObject helmet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(helmet.GetComponent<Collider>());
            helmet.transform.SetParent(w.transform, false);
            helmet.transform.localPosition = new Vector3(0f, w.Height - 0.04f, 0f);
            helmet.transform.localScale = new Vector3(0.3f, 0.2f, 0.33f);
            helmet.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.26f, 0.3f, 0.18f));
            soldiers.Add(w);
            TotalSpawned++;
        }

        static AudioClip alarmClip;

        /// <summary>Rising and falling air-raid siren.</summary>
        static AudioClip AlarmClip()
        {
            if (alarmClip != null) return alarmClip;
            const int rate = 22050;
            int n = rate * 4;
            var d = new float[n];
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float f = 420f + 260f * (0.5f - 0.5f * Mathf.Cos(t / 4f * Mathf.PI * 2f));
                ph += 2f * Mathf.PI * f / rate;
                d[i] = (Mathf.Sin(ph) * 0.6f + Mathf.Sin(ph * 2f) * 0.15f) * 0.7f;
            }
            alarmClip = AudioClip.Create("ArmyAlarm", n, 1, rate, false);
            alarmClip.SetData(d, 0);
            return alarmClip;
        }
    }

    /// <summary>
    /// A guard tank at Fort Redstone: while the alarm is on its turret tracks the intruder and it fires
    /// a shell every few seconds (closer = more accurate) plus machine-gun bursts. 900 HP.
    /// </summary>
    public class ArmyTankAI : MonoBehaviour
    {
        MilitaryModels.TankParts parts;
        CarDamage damage;
        RadarContact contact;
        float turretYaw, gunPitch, reload = 3f, mgTimer, recoil;

        public bool Destroyed { get { return damage == null || damage.Destroyed; } }
        public int ShotsFired { get; private set; }

        public static ArmyTankAI Spawn(WorldGenerator w, Transform parent, Vector3 at, float heading)
        {
            MilitaryModels.TankParts p = MilitaryModels.Tank(parent, "GuardTank", new Color(0.26f, 0.29f, 0.18f));
            p.Root.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f));
            Layers.SetLayerRecursive(p.Root, Layers.Traffic);
            var ai = p.Root.AddComponent<ArmyTankAI>();
            ai.parts = p;
            ai.damage = p.Root.AddComponent<CarDamage>();
            ai.damage.SetMaxHealth(900f);
            ai.contact = RadarContact.Mark(p.Root, RadarContact.Enemy, "Tank", true);
            ai.contact.enabled = false;   // only on the radar while the base is on alert
            return ai;
        }

        void Update()
        {
            if (PauseMenu.IsPaused || Destroyed) return;
            float dt = Time.deltaTime;
            ArmyBase b = ArmyBase.Instance;
            bool alert = b != null && b.Alert && !(PlayerHealth.Instance != null && PlayerHealth.Instance.Down);
            if (contact != null && contact.enabled != alert) contact.enabled = alert;
            Vector3 target = MissionSystem.PlayerPos + Vector3.up * 1.2f;
            float wantYaw = 0f, wantPitch = 0f;
            float dist = Vector3.Distance(target, transform.position);
            if (alert)
            {
                Vector3 local = transform.InverseTransformDirection(target - parts.Turret.position);
                wantYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                Vector3 gl = parts.Turret.InverseTransformDirection(target - parts.Gun.position);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(gl.y, new Vector2(gl.x, gl.z).magnitude) * Mathf.Rad2Deg, -18f, 9f);
            }
            turretYaw = Mathf.MoveTowardsAngle(turretYaw, wantYaw, 32f * dt);
            gunPitch = Mathf.MoveTowards(gunPitch, wantPitch, 15f * dt);
            parts.Turret.localRotation = Quaternion.Euler(0f, turretYaw, 0f);
            parts.Gun.localRotation = Quaternion.Euler(gunPitch, 0f, 0f);
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 1.4f);
            parts.Barrel.localPosition = new Vector3(0f, 0f, -recoil);
            if (!alert) return;

            reload -= dt;
            mgTimer -= dt;
            bool onTarget = Mathf.Abs(Mathf.DeltaAngle(turretYaw, wantYaw)) < 5f;
            if (reload <= 0f && onTarget && dist < 280f)
            {
                reload = Random.Range(4.5f, 7f);
                recoil = 0.5f;
                ShotsFired++;
                float miss = Mathf.Lerp(2.5f, 10f, dist / 280f);
                Vector3 aim = target + new Vector3(Random.Range(-miss, miss), Random.Range(-0.5f, 1.5f), Random.Range(-miss, miss));
                Vector3 from = parts.Muzzle.position;
                VehicleGuns.Shell(from, (aim - from).normalized, 320f, transform, 0.75f);
            }
            if (mgTimer <= 0f && dist < 90f)
            {
                mgTimer = 0.45f;
                Hostile.FireAt(parts.Mg.position + parts.Turret.forward, MissionSystem.PlayerPos, dist, 90f, 0.25f, 7f, true);
            }
        }
    }
}
