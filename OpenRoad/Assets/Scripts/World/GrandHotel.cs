using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The Redstone Grand Hotel: a real, walkable 7-level building in the desert town.
    /// Walled plot with a big iron gate (E opens / closes it, Enter from a car), glass lobby doors,
    /// a reception desk with a receptionist (pay -> a random room, e.g. "Floor 6, Room 3"),
    /// 6 room floors x 6 luxury suites (bedroom, kitchen, bathroom, living corner) with lockable doors
    /// (only your room opens), a stair core with switchback flights to every floor, and a roof terrace
    /// with a pool and bar.
    ///
    /// Local frame: +Z faces the street; the building spans x -18..18, z 0..-22, floors every 4 m.
    /// Rooms: x -18..12 (3 per side of the corridor z -9.5..-12.5); stair core x 12..18.
    /// </summary>
    public class GrandHotel : MonoBehaviour
    {
        public static GrandHotel Instance { get; private set; }

        public const int Floors = 6, RoomsPerFloor = 6;
        public const float FH = 4f;
        public const int Price = 300;

        Vector3 o;
        Quaternion face;
        public string HotelName = "Grand Hotel";

        public class Door
        {
            public string Name;
            public Transform Pivot;
            public float OpenAngle;
            public float Angle;
            public bool Open;
            public Vector3 Center;
            public float Reach = 2f;
            public int Room;        // floor*100+room for a suite, 0 = public door
            public bool Gate;
            public float OpenTime;
        }
        public readonly List<Door> Doors = new List<Door>();
        readonly Dictionary<int, Vector3> beds = new Dictionary<int, Vector3>();
        readonly Dictionary<int, Vector3> roomCenters = new Dictionary<int, Vector3>();
        readonly Dictionary<int, Vector4> roomFrames = new Dictionary<int, Vector4>();

        /// <summary>A point in a suite's own frame: x across (-5..5), z from the door wall (0) to the window (9.4).</summary>
        public Vector3 RoomPoint(int number, float x, float y, float z)
        {
            Vector4 f;
            if (!roomFrames.TryGetValue(number, out f)) return o;
            Quaternion rr = f.w > 0.5f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            return o + face * (new Vector3(f.x, f.y, f.z) + rr * new Vector3(x, y, z));
        }

        /// <summary>The suite's frame rotation in the world (+Z from the door into the room).</summary>
        public Quaternion RoomRotation(int number)
        {
            Vector4 f;
            if (!roomFrames.TryGetValue(number, out f)) return face;
            return face * (f.w > 0.5f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f));
        }

        public Vector3 DeskSpot { get; private set; }      // where the guest stands
        Vector3 clerkSpot;
        NpcWalker clerk;
        Light followLight;
        float promptCooldown;
        int lastFloor = -99;

        public int BookedFloor { get; private set; }
        public int BookedRoom { get; private set; }
        public int BookedNumber { get { return BookedFloor > 0 ? BookedFloor * 100 + BookedRoom : 0; } }
        public Vector3 GateCenter { get; private set; }
        public Vector3 Origin { get { return o; } }
        public Quaternion Facing { get { return face; } }

        // ================================================================== construction

        KitBatch b;
        Transform props;

        Vector3 P(float x, float y, float z) { return o + face * new Vector3(x, y, z); }

        void S(Material m, float cx, float cy, float cz, float sx, float sy, float sz, float uv = 3f)
        {
            if (sx <= 0.01f || sy <= 0.01f || sz <= 0.01f) return;
            b.Solid(m, P(cx, cy, cz), new Vector3(sx, sy, sz), face, uv, true);
        }

        void V(Material m, float cx, float cy, float cz, float sx, float sy, float sz, float uv = 3f)
        {
            if (sx <= 0.01f || sy <= 0.01f || sz <= 0.01f) return;
            b.Box(m, P(cx, cy, cz), new Vector3(sx, sy, sz), face, uv, true);
        }

        /// <summary>Wall along X at depth z from x0 to x1 (y0..y1), with door/window gaps (x ranges).</summary>
        void WallX(Material m, float z, float x0, float x1, float y0, float y1, float thick, params float[] gaps)
        {
            float cur = x0;
            for (int i = 0; i + 1 < gaps.Length; i += 2)
            {
                S(m, (cur + gaps[i]) * 0.5f, (y0 + y1) * 0.5f, z, gaps[i] - cur, y1 - y0, thick);
                cur = gaps[i + 1];
            }
            S(m, (cur + x1) * 0.5f, (y0 + y1) * 0.5f, z, x1 - cur, y1 - y0, thick);
        }

        void WallZ(Material m, float x, float z0, float z1, float y0, float y1, float thick)
        {
            S(m, x, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f, thick, y1 - y0, Mathf.Abs(z1 - z0));
        }

        static Material Glass { get { return BuildingKit.Painted(new Color(0.3f, 0.42f, 0.52f)); } }
        static Material Sky { get { return BuildingKit.Neon(new Color(0.55f, 0.68f, 0.8f)); } }
        static Material Marble { get { return BuildingKit.Painted(new Color(0.9f, 0.88f, 0.84f)); } }
        static Material Gold { get { return BuildingKit.Painted(new Color(0.85f, 0.66f, 0.25f)); } }
        static Material Carpet { get { return BuildingKit.Painted(new Color(0.45f, 0.12f, 0.14f)); } }
        static Material Facade { get { return BuildingKit.Stucco(new Color(0.93f, 0.82f, 0.66f)); } }
        static Material Trim { get { return BuildingKit.Stucco(new Color(0.75f, 0.45f, 0.3f)); } }

        public static GrandHotel Build(KitBatch batch, Transform propsParent, Vector3 origin, Quaternion facing, string name)
        {
            var go = new GameObject("GrandHotel");
            go.transform.SetParent(propsParent, false);
            go.transform.position = origin;
            var h = go.AddComponent<GrandHotel>();
            Instance = h;
            h.o = origin;
            h.face = facing;
            h.HotelName = name;
            h.b = batch;
            h.props = go.transform;
            h.BuildAll();
            h.b = null;
            return h;
        }

        void BuildAll()
        {
            BuildPlot();
            BuildShell();
            BuildLobby();
            BuildStairs();
            for (int f = 1; f <= Floors; f++) BuildRoomFloor(f);
            BuildTerrace();
        }

        // ---------------------------------------------------------------- plot, gate, forecourt

        void BuildPlot()
        {
            Material wall = Trim;
            Material cap = Facade;
            const float zf = 14f, zb = -32f, xw = 30f, wh = 2.4f;
            // boundary wall with the gate opening x -4..4 at the front
            WallX(wall, zf, -xw, xw, 0f, wh, 0.4f, -4.6f, 4.6f);
            WallX(wall, zb, -xw, xw, 0f, wh, 0.4f);
            WallZ(wall, -xw, zf, zb, 0f, wh, 0.4f);
            WallZ(wall, xw, zf, zb, 0f, wh, 0.4f);
            V(cap, -17.3f, wh + 0.08f, zf, 25.4f, 0.16f, 0.6f);
            V(cap, 17.3f, wh + 0.08f, zf, 25.4f, 0.16f, 0.6f);
            // gate pillars with lamps
            for (int s = -1; s <= 1; s += 2)
            {
                S(cap, s * 4.6f, 1.6f, zf, 0.9f, 3.2f, 0.9f);
                V(Gold, s * 4.6f, 3.3f, zf, 1.1f, 0.2f, 1.1f);
                V(BuildingKit.Neon(new Color(1f, 0.85f, 0.55f)), s * 4.6f, 3.65f, zf, 0.45f, 0.5f, 0.45f);
            }
            BuildingKit.Sign(props, HotelName.ToUpperInvariant(), P(0f, 4.6f, zf + 0.3f), face, 1.1f, new Color(1f, 0.82f, 0.4f));
            V(BuildingKit.Painted(new Color(0.12f, 0.1f, 0.08f)), 0f, 4.6f, zf, 11f, 1.4f, 0.2f);
            S(cap, -5.6f, 4.6f, zf, 0.3f, 1.6f, 0.3f);
            S(cap, 5.6f, 4.6f, zf, 0.3f, 1.6f, 0.3f);

            // the gate: two iron leaves, 4 m each, swinging inwards
            GateCenter = P(0f, 0f, zf);
            for (int s = -1; s <= 1; s += 2)
            {
                var pivot = new GameObject(s < 0 ? "GateLeft" : "GateRight").transform;
                pivot.SetParent(props, false);
                pivot.position = P(s * 4.15f, 0f, zf);
                pivot.rotation = face;
                Material iron = BuildingKit.Painted(new Color(0.08f, 0.08f, 0.09f));
                float dir = -s; // leaf extends towards the middle
                Prim(pivot, iron, new Vector3(dir * 2.05f, 1.25f, 0f), new Vector3(4.1f, 2.5f, 0.08f), true, false);
                for (int k = 0; k < 14; k++)
                    Prim(pivot, iron, new Vector3(dir * (0.15f + k * 0.29f), 1.3f, 0f), new Vector3(0.05f, 2.4f, 0.05f), false, true);
                Prim(pivot, Gold, new Vector3(dir * 2.05f, 2.45f, 0f), new Vector3(4.1f, 0.08f, 0.1f), false, true);
                Prim(pivot, Gold, new Vector3(dir * 2.05f, 0.25f, 0f), new Vector3(4.1f, 0.08f, 0.1f), false, true);
                Prim(pivot, Gold, new Vector3(dir * 2.05f, 1.3f, 0f), new Vector3(1.2f, 1.2f, 0.06f), false, true);
                Doors.Add(new Door { Name = "the gate", Pivot = pivot, OpenAngle = s < 0 ? 95f : -95f, Center = P(0f, 1f, zf), Reach = 6f, Gate = true });
            }

            // forecourt: drive, fountain roundabout, parking, palms, lamps
            V(BuildingKit.Asphalt, 0f, 0.03f, (zf + 0f) * 0.5f + 1f, 9f, 0.06f, zf + 2f, 6f);
            V(BuildingKit.Asphalt, 0f, 0.03f, 6f, 26f, 0.06f, 7f, 6f);
            S(Marble, 0f, 0.35f, 6.5f, 4.6f, 0.7f, 4.6f);
            V(BuildingKit.Pool, 0f, 0.72f, 6.5f, 4.0f, 0.04f, 4.0f);
            S(Marble, 0f, 1.4f, 6.5f, 0.6f, 2.0f, 0.6f);
            V(BuildingKit.Pool, 0f, 2.5f, 6.5f, 1.4f, 0.2f, 1.4f);
            for (int k = 0; k < 6; k++)
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = s * (10f + k * 3f);
                    V(BuildingKit.White, x, 0.07f, 9.5f, 0.12f, 0.02f, 5f);
                }
            for (int k = 0; k < 6; k++)
            {
                float x = -26f + k * 10.4f;
                if (Mathf.Abs(x) < 6f) continue;
                BuildingKit.Palm(b, P(x, 0f, 12.2f), 7f + (k % 3), new System.Random(k * 31), true);
                BuildingKit.Palm(b, P(x, 0f, -29.5f), 7f + (k % 2) * 2f, new System.Random(k * 17), true);
            }
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 3; k++)
                    BuildingKit.Palm(b, P(s * 27.5f, 0f, -4f - k * 9f), 8f, new System.Random(k * 7 + s), true);
            // garden at the back
            V(BuildingKit.Lawn, 0f, 0.04f, -27f, 58f, 0.06f, 9f, 6f);
        }

        /// <summary>A loose primitive under a door pivot (door leaves move, so they cannot be batched).</summary>
        static GameObject Prim(Transform parent, Material m, Vector3 local, Vector3 size, bool collider, bool noShadow)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            if (!collider) Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = local;
            g.transform.localRotation = Quaternion.identity;
            g.transform.localScale = size;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            if (noShadow) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        // ---------------------------------------------------------------- the building shell

        void BuildShell()
        {
            const float top = 28f;
            // floor slabs: lobby (marble) and the room floors (corridor carpet over the whole slab)
            S(Marble, 0f, -0.15f, -11f, 36f, 0.3f, 22f, 4f);
            for (int L = 1; L <= 7; L++)
            {
                float y = L * FH;
                Material fm = L == 7 ? BuildingKit.Sidewalk : Carpet;
                S(fm, -3f, y - 0.15f, -11f, 30f, 0.3f, 22f, 4f);
                S(fm, 15f, y - 0.15f, -11f, 6f, 0.3f, 3f, 4f);                // stair landing
                if (L == 7) S(fm, 15f, y - 0.15f, -4.75f, 6f, 0.3f, 9.5f, 4f); // terrace over the void
                // white ceilings underneath (the slab's own underside is the carpet colour)
                V(BuildingKit.White, -3f, y - 0.31f, -11f, 29.9f, 0.02f, 21.9f);
                V(BuildingKit.White, 15f, y - 0.31f, -11f, 5.9f, 0.02f, 2.9f);
                // a band at every floor line outside
                V(Trim, 0f, y - 0.1f, 0.22f, 36.4f, 0.45f, 0.25f);
                V(Trim, 0f, y - 0.1f, -22.22f, 36.4f, 0.45f, 0.25f);
            }

            for (int L = 0; L <= 6; L++)
            {
                float y = L * FH;
                // front (z = 0) and back (z = -22) facades: sill band, header band, piers, glass
                for (int side = 0; side < 2; side++)
                {
                    float z = side == 0 ? 0f : -22f;
                    float sgn = side == 0 ? 1f : -1f;
                    if (L == 0 && side == 0)
                    {
                        // lobby: floor-to-ceiling glass, the entrance in the middle
                        S(Facade, 0f, y + 3.5f, z, 36f, 1f, 0.3f);
                        float[] xs = { -18f, -1.6f, 1.6f, 12f };
                        for (int k = 0; k < 3; k += 2)
                        {
                            float a = xs[k], c = xs[k + 1];
                            S(Glass, (a + c) * 0.5f, y + 1.5f, z, c - a, 3f, 0.08f);
                            for (float px = a; px <= c + 0.01f; px += (c - a) / 4f) S(Trim, px, y + 1.5f, z, 0.25f, 3f, 0.3f);
                        }
                        S(Facade, 15f, y + 1.5f, z, 6f, 3f, 0.3f);
                        continue;
                    }
                    S(Facade, 0f, y + 0.45f, z, 36f, 0.9f, 0.3f);
                    S(Facade, 0f, y + 3.5f, z, 36f, 1f, 0.3f);
                    float[] wins = { -13f, -3f, 7f, 15f };
                    float cur = -18f;
                    for (int k = 0; k < wins.Length; k++)
                    {
                        float half = k == 3 ? 1.2f : 3f;
                        float a = wins[k] - half, c = wins[k] + half;
                        S(Facade, (cur + a) * 0.5f, y + 1.95f, z, a - cur, 2.1f, 0.3f);
                        S(Glass, wins[k], y + 1.95f, z + sgn * 0.08f, c - a, 2.1f, 0.06f);
                        V(Sky, wins[k], y + 1.95f, z - sgn * 0.1f, c - a, 2.1f, 0.02f);
                        V(Trim, wins[k], y + 0.86f, z + sgn * 0.2f, c - a + 0.3f, 0.12f, 0.3f);
                        // small balconies on the room windows
                        if (k < 3 && L > 0)
                        {
                            V(BuildingKit.Steel, wins[k], y + 1.0f, z + sgn * 0.75f, c - a, 0.05f, 0.05f);
                            V(Glass, wins[k], y + 0.55f, z + sgn * 0.75f, c - a, 0.9f, 0.03f);
                        }
                        cur = c;
                    }
                    S(Facade, (cur + 18f) * 0.5f, y + 1.95f, z, 18f - cur, 2.1f, 0.3f);
                }
            }
            // side walls (full height) with window strips, east wall lights the stairs
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 18f;
                WallZ(Facade, x, 0f, -22f, 0f, top, 0.3f);
                for (int L = 0; L <= 6; L++)
                    for (int k = 0; k < 2; k++)
                    {
                        float zc = k == 0 ? -4.75f : -17.25f;
                        V(Glass, x + s * 0.17f, L * FH + 1.95f, zc, 0.04f, 2f, 3f);
                        V(Sky, x - s * 0.17f, L * FH + 1.95f, zc, 0.02f, 2f, 3f);
                    }
            }
            // parapet + crown
            WallX(Facade, 0f, -18f, 18f, top, top + 1.1f, 0.3f);
            WallX(Facade, -22f, -18f, 18f, top, top + 1.1f, 0.3f);
            WallZ(Facade, -18f, 0f, -22f, top, top + 1.1f, 0.3f);
            WallZ(Facade, 18f, 0f, -22f, top, top + 1.1f, 0.3f);
            V(Gold, 0f, top + 1.15f, 0.05f, 36.6f, 0.12f, 0.5f);
            // name on the facade + vertical blade sign
            BuildingKit.Sign(props, HotelName.ToUpperInvariant(), P(0f, top - 1.6f, 0.4f), face, 2.2f, new Color(1f, 0.8f, 0.35f));
            V(BuildingKit.Painted(new Color(0.15f, 0.1f, 0.08f)), -17.6f, 18f, 1.2f, 0.4f, 14f, 2.2f);
            for (int k = 0; k < 5; k++)
                BuildingKit.Sign(props, "HOTEL".Substring(k, 1), P(-17.6f, 23.5f - k * 2.7f, 2.4f), face * Quaternion.Euler(0f, 90f, 0f), 2.2f, new Color(1f, 0.3f, 0.25f));
            // entrance canopy on columns
            S(Trim, 0f, 4.3f, 3.2f, 8f, 0.35f, 6.4f);
            V(Gold, 0f, 4.1f, 6.42f, 8f, 0.12f, 0.08f);
            for (int s = -1; s <= 1; s += 2) S(Marble, s * 3.6f, 2.05f, 6f, 0.4f, 4.1f, 0.4f);
            V(Carpet, 0f, 0.02f, 3.2f, 2.6f, 0.04f, 6f);
            V(BuildingKit.Neon(new Color(1f, 0.9f, 0.7f)), 0f, 4.1f, 3.2f, 6f, 0.04f, 4.5f);

            // the lobby doors: two glass leaves, hinged at x = +-1.6, opening inwards
            for (int s = -1; s <= 1; s += 2)
            {
                var pivot = new GameObject("LobbyDoor").transform;
                pivot.SetParent(props, false);
                pivot.position = P(s * 1.6f, 0f, 0f);
                pivot.rotation = face;
                float dir = -s;
                Prim(pivot, Glass, new Vector3(dir * 0.8f, 1.5f, 0f), new Vector3(1.6f, 3f, 0.06f), true, true);
                Prim(pivot, Gold, new Vector3(dir * 1.45f, 1.1f, 0.06f), new Vector3(0.05f, 1.2f, 0.05f), false, true);
                Prim(pivot, Gold, new Vector3(dir * 0.8f, 2.95f, 0f), new Vector3(1.6f, 0.1f, 0.1f), false, true);
                Doors.Add(new Door { Name = "the lobby door", Pivot = pivot, OpenAngle = s < 0 ? 95f : -95f, Center = P(0f, 1f, 0f), Reach = 3f });
            }
        }

        // ---------------------------------------------------------------- lobby & reception

        void BuildLobby()
        {
            // reception desk across the back
            S(BuildingKit.Wood, -3f, 0.55f, -18f, 7f, 1.1f, 0.9f);
            V(Marble, -3f, 1.13f, -18f, 7.2f, 0.06f, 1.1f);
            V(Gold, -3f, 0.9f, -17.53f, 7f, 0.1f, 0.04f);
            V(BuildingKit.Painted(new Color(0.15f, 0.12f, 0.1f)), -3f, 2.4f, -21.75f, 9f, 2.2f, 0.1f);
            BuildingKit.Sign(props, "RECEPTION", P(-3f, 2.6f, -21.6f), face, 0.6f, new Color(1f, 0.82f, 0.45f));
            V(BuildingKit.Neon(new Color(1f, 0.85f, 0.6f)), -3f, 1.45f, -21.65f, 7f, 0.05f, 0.05f);
            S(BuildingKit.Wood, -3f, 1.2f, -21.6f, 7f, 2.4f, 0.4f);    // key cabinet
            for (int k = 0; k < 36; k++)
                V(Gold, -6.2f + (k % 12) * 0.55f, 0.6f + (k / 12) * 0.5f, -21.35f, 0.08f, 0.15f, 0.04f);
            DeskSpot = P(-3f, 0.05f, -16.4f);
            clerkSpot = P(-3f, 0.05f, -19.6f);

            // marble columns, sofas, rugs, plants, chandeliers
            for (int i = -1; i <= 1; i += 2)
                for (int k = 0; k < 2; k++)
                    S(Marble, i * 9f - 3f, 1.85f, -6f - k * 8f, 0.7f, 3.7f, 0.7f);
            V(Carpet, -3f, 0.02f, -8f, 12f, 0.03f, 8f);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 c = new Vector3(-3f + s * 4f, 0f, -8f);
                S(BuildingKit.Painted(new Color(0.85f, 0.8f, 0.7f)), c.x, 0.25f, c.z, 0.9f, 0.5f, 3f);
                V(BuildingKit.Painted(new Color(0.85f, 0.8f, 0.7f)), c.x + s * 0.4f, 0.7f, c.z, 0.2f, 0.6f, 3f);
            }
            S(BuildingKit.Wood, -3f, 0.22f, -8f, 1.2f, 0.44f, 2f);
            for (int k = 0; k < 4; k++)
            {
                float x = k < 2 ? -16.8f : 10.8f, z = k % 2 == 0 ? -2f : -20.5f;
                S(BuildingKit.Painted(new Color(0.55f, 0.3f, 0.2f)), x, 0.35f, z, 0.7f, 0.7f, 0.7f);
                V(BuildingKit.Painted(new Color(0.15f, 0.45f, 0.18f)), x, 1.2f, z, 1f, 1.2f, 1f);
            }
            for (int k = 0; k < 2; k++)
            {
                float z = -6f - k * 8f;
                V(Gold, -3f, 3.55f, z, 0.08f, 0.4f, 0.08f);
                V(BuildingKit.Neon(new Color(1f, 0.92f, 0.72f)), -3f, 3.2f, z, 1.6f, 0.4f, 1.6f);
            }
            V(BuildingKit.Neon(new Color(1f, 0.93f, 0.8f)), -3f, 3.66f, -11f, 26f, 0.04f, 0.6f);
            // lift doors (decor) next to the stairs, and a sign to the stairs
            V(BuildingKit.Steel, 15f, 1.3f, -9.32f, 1.6f, 2.4f, 0.06f);
            BuildingKit.Sign(props, "STAIRS  >", P(10.5f, 2.9f, -9.4f), face, 0.4f, new Color(0.9f, 0.95f, 1f));
        }

        // ---------------------------------------------------------------- stairs

        const float LaneA = 13.5f, LaneB = 16.5f, StairNear = -12.5f, StairFar = -20.5f;

        void BuildStairs()
        {
            float run = StairNear - StairFar;   // 8 m per flight, 2 m rise
            float ang = Mathf.Atan2(FH * 0.5f, run) * Mathf.Rad2Deg;
            float len = Mathf.Sqrt(run * run + FH * FH * 0.25f);
            Material step = Marble;
            for (int n = 0; n <= 6; n++)
            {
                float y = n * FH;
                // flight A: landing (z -12.5) up to the half landing (z -20.5)
                b.Solid(Carpet, P(LaneA, y + FH * 0.25f - 0.11f, (StairNear + StairFar) * 0.5f), new Vector3(2.6f, 0.2f, len), face * Quaternion.Euler(ang, 0f, 0f), 3f, true);
                // flight B: half landing back up to the next landing
                b.Solid(Carpet, P(LaneB, y + FH * 0.75f - 0.11f, (StairNear + StairFar) * 0.5f), new Vector3(2.6f, 0.2f, len), face * Quaternion.Euler(-ang, 0f, 0f), 3f, true);
                // the half landing
                S(Carpet, 15f, y + FH * 0.5f - 0.1f, -21.15f, 5.6f, 0.2f, 1.3f);
                // visible steps (the walkable surface is the ramp underneath)
                for (int k = 0; k < 8; k++)
                {
                    float rise = FH * 0.5f / 8f;
                    float ta = y + (k + 0.55f) * rise;
                    V(step, LaneA, ta - 0.09f, StairNear - k - 0.5f, 2.6f, 0.18f, 1.0f);
                    float tb = y + FH * 0.5f + (k + 0.55f) * rise;
                    V(step, LaneB, tb - 0.09f, StairFar + k + 0.5f, 2.6f, 0.18f, 1.0f);
                }
                // floor sign on each landing
                if (n >= 1)
                    BuildingKit.Sign(props, "FLOOR " + n + "   Rooms " + n + "01-" + n + "06", P(15f, y + 2.9f, -9.62f), face * Quaternion.Euler(0f, 180f, 0f), 0.42f, new Color(1f, 0.85f, 0.5f));
                else
                    BuildingKit.Sign(props, "LOBBY - STAIRS UP", P(15f, y + 2.9f, -9.62f), face * Quaternion.Euler(0f, 180f, 0f), 0.42f, new Color(1f, 0.85f, 0.5f));
                V(BuildingKit.Neon(new Color(1f, 0.95f, 0.85f)), 15f, y + FH - 0.33f, -16.5f, 1.2f, 0.04f, 1.2f);
            }
            // walls of the stair core: the divider between the lanes, the wall to the back rooms, the void in front
            WallZ(Facade, 15f, StairNear, StairFar, 0f, 28f + 1.1f, 0.4f);
            WallZ(Facade, 12f, StairNear, -22f, 0f, 31.6f, 0.3f);
            WallX(Facade, -9.5f, 12f, 18f, 0f, 28f, 0.3f);
            // stair head house on the roof
            WallZ(Facade, 18f, StairNear, -22f, 28f, 31.6f, 0.3f);
            WallX(Facade, -22f, 12f, 18f, 28f, 31.6f, 0.3f);
            S(Trim, 15f, 31.7f, (StairNear - 22f) * 0.5f, 6.3f, 0.3f, 9.8f);
            // a rail at the top of lane A on the roof (nothing to climb there)
            S(BuildingKit.Steel, LaneA, 28.55f, StairNear - 0.1f, 2.6f, 1.1f, 0.1f);
        }

        // ---------------------------------------------------------------- the suites

        static readonly float[] RoomCx = { -13f, -3f, 7f };

        void BuildRoomFloor(int f)
        {
            float y = f * FH, yTop = y + FH - 0.3f;
            Material wall = BuildingKit.Stucco(new Color(0.95f, 0.92f, 0.86f));
            // corridor walls with a door gap per room
            float[] gF = new float[6], gB = new float[6];
            for (int i = 0; i < 3; i++)
            {
                float dF = RoomCx[i] + 3f, dB = RoomCx[i] - 3f;
                gF[i * 2] = dF - 0.65f; gF[i * 2 + 1] = dF + 0.65f;
                gB[i * 2] = dB - 0.65f; gB[i * 2 + 1] = dB + 0.65f;
            }
            System.Array.Sort(gB);
            WallX(wall, -9.5f, -18f, 12f, y, yTop, 0.2f, gF);
            WallX(wall, -12.5f, -18f, 12f, y, yTop, 0.2f, gB);
            // headers over the doors
            for (int i = 0; i < 3; i++)
            {
                S(wall, RoomCx[i] + 3f, y + 2.6f + (yTop - y - 2.6f) * 0.5f, -9.5f, 1.3f, yTop - y - 2.6f, 0.2f);
                S(wall, RoomCx[i] - 3f, y + 2.6f + (yTop - y - 2.6f) * 0.5f, -12.5f, 1.3f, yTop - y - 2.6f, 0.2f);
            }
            // walls between the suites, and between the front suites and the stair void
            foreach (float x in new[] { -8f, 2f })
            {
                WallZ(wall, x, 0f, -9.5f, y, yTop, 0.2f);
                WallZ(wall, x, -12.5f, -22f, y, yTop, 0.2f);
            }
            WallZ(wall, 12f, 0f, -9.5f, y, yTop, 0.2f);
            // corridor lights + a runner
            for (int k = 0; k < 5; k++) V(BuildingKit.Neon(new Color(1f, 0.92f, 0.78f)), -15f + k * 6.5f, yTop - 0.03f, -11f, 0.8f, 0.04f, 0.8f);
            V(BuildingKit.Painted(new Color(0.75f, 0.6f, 0.35f)), -3f, y + 0.01f, -11f, 29f, 0.02f, 1.6f);

            for (int i = 0; i < 3; i++)
            {
                BuildSuite(f, i + 1, RoomCx[i], true);
                BuildSuite(f, 6 - i, RoomCx[i], false);
            }
        }

        /// <summary>One suite. Room frame: x' across (-5..5), z' from the corridor door wall (0) to the window (9.4).</summary>
        void BuildSuite(int floor, int room, float cx, bool front)
        {
            int number = floor * 100 + room;
            float y = floor * FH;
            float zDoor = front ? -9.5f : -12.5f;
            Quaternion rr = front ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            System.Func<float, float, float, Vector3> R = (x, yy, z) => new Vector3(cx, y, zDoor) + rr * new Vector3(x, yy, z);
            var rnd = new System.Random(number * 977);
            Color[] fabrics = { new Color(0.2f, 0.28f, 0.42f), new Color(0.48f, 0.2f, 0.2f), new Color(0.28f, 0.36f, 0.26f), new Color(0.55f, 0.48f, 0.38f), new Color(0.18f, 0.18f, 0.2f) };
            Material fabric = BuildingKit.Painted(fabrics[rnd.Next(fabrics.Length)]);
            Material white = BuildingKit.White, wood = BuildingKit.Wood, dark = BuildingKit.Painted(new Color(0.1f, 0.1f, 0.11f));
            Material tile = BuildingKit.Painted(new Color(0.86f, 0.88f, 0.9f));
            Material marble = Marble, steel = BuildingKit.Steel;
            Material wall = BuildingKit.Stucco(new Color(0.95f, 0.92f, 0.86f));

            System.Action<Material, float, float, float, float, float, float, bool> Bx = (m, x, yy, z, sx, sy, sz, solid) =>
            {
                Vector3 c = R(x, yy, z);
                Vector3 size = new Vector3(sx, sy, sz);
                if (solid) S(m, c.x, c.y, c.z, size.x, size.y, size.z); else V(m, c.x, c.y, c.z, size.x, size.y, size.z);
            };
            // NB: sizes are given in the room frame; the 180 degree turn of back rooms keeps them axis-aligned

            // wooden floor over the corridor carpet
            Bx(wood, 0f, 0.01f, 4.7f, 9.8f, 0.02f, 9.2f, false);
            // ---- bathroom (front-left corner)
            Bx(wall, -1.6f, 1.85f, 1.7f, 0.12f, 3.7f, 3.4f, true);
            Bx(wall, -4.1f, 1.85f, 3.4f, 1.8f, 3.7f, 0.12f, true);       // x' -5..-3.2
            Bx(wall, -1.85f, 1.85f, 3.4f, 0.5f, 3.7f, 0.12f, true);      // x' -2.1..-1.6 (door gap -3.2..-2.1)
            Bx(wall, -2.65f, 3.15f, 3.4f, 1.1f, 1.1f, 0.12f, true);      // over the door
            Bx(tile, -3.3f, 0.02f, 1.7f, 3.3f, 0.03f, 3.3f, false);
            Bx(white, -4.6f, 0.22f, 0.45f, 0.42f, 0.44f, 0.6f, true);    // toilet
            Bx(white, -4.6f, 0.65f, 0.2f, 0.45f, 0.5f, 0.18f, false);
            Bx(wood, -2.4f, 0.42f, 0.35f, 1.1f, 0.84f, 0.55f, true);     // vanity
            Bx(white, -2.4f, 0.87f, 0.35f, 0.6f, 0.06f, 0.4f, false);
            Bx(steel, -2.4f, 1.05f, 0.12f, 0.04f, 0.25f, 0.04f, false);
            Bx(BuildingKit.Neon(new Color(0.85f, 0.92f, 1f)), -2.4f, 1.65f, 0.08f, 1.0f, 0.8f, 0.02f, false); // mirror
            Bx(tile, -4.3f, 0.05f, 2.5f, 1.3f, 0.08f, 1.5f, false);      // shower tray
            Bx(BuildingKit.Painted(new Color(0.7f, 0.82f, 0.9f)), -3.62f, 1.1f, 2.5f, 0.03f, 2.1f, 1.5f, false); // glass
            Bx(steel, -4.85f, 2.1f, 2.5f, 0.1f, 0.1f, 0.3f, false);
            // ---- kitchen along the door wall
            Bx(BuildingKit.White, -1.05f, 1.0f, 0.4f, 0.75f, 2.0f, 0.7f, true);   // fridge
            Bx(BuildingKit.Painted(new Color(0.22f, 0.2f, 0.18f)), 0.6f, 0.45f, 0.35f, 2.5f, 0.9f, 0.62f, true);
            Bx(marble, 0.6f, 0.92f, 0.35f, 2.6f, 0.05f, 0.68f, false);
            Bx(dark, 1.3f, 0.95f, 0.35f, 0.6f, 0.02f, 0.5f, false);       // hob
            Bx(steel, -0.1f, 0.95f, 0.35f, 0.5f, 0.02f, 0.4f, false);     // sink
            Bx(BuildingKit.Painted(new Color(0.22f, 0.2f, 0.18f)), 0.6f, 2.05f, 0.2f, 2.5f, 0.7f, 0.35f, false);
            // breakfast table + two stools
            Bx(marble, 0.4f, 0.75f, 2.4f, 1.2f, 0.05f, 0.8f, true);
            Bx(steel, 0.4f, 0.37f, 2.4f, 0.08f, 0.74f, 0.08f, false);
            for (int s = -1; s <= 1; s += 2) Bx(fabric, 0.4f + s * 0.85f, 0.32f, 2.4f, 0.4f, 0.64f, 0.4f, true);
            // ---- living corner: sofa against the left wall, TV unit facing it
            Bx(fabric, -4.45f, 0.25f, 5.6f, 0.9f, 0.5f, 2.4f, true);
            Bx(fabric, -4.85f, 0.75f, 5.6f, 0.2f, 0.6f, 2.4f, false);
            Bx(BuildingKit.Painted(Color.HSVToRGB((float)rnd.NextDouble(), 0.4f, 0.6f)), -3.3f, 0.01f, 5.6f, 2.4f, 0.02f, 2.6f, false);
            Bx(wood, -3.3f, 0.22f, 5.6f, 0.8f, 0.44f, 1.2f, true);
            Bx(dark, -1.85f, 0.3f, 5.6f, 0.5f, 0.6f, 1.8f, true);
            Bx(dark, -1.75f, 1.25f, 5.6f, 0.06f, 0.85f, 1.5f, false);
            Bx(BuildingKit.Neon(new Color(0.3f, 0.5f, 0.9f)), -1.78f, 1.25f, 5.6f, 0.02f, 0.75f, 1.4f, false);
            // ---- bedroom: king bed against the right wall, side tables, wardrobe, desk by the window
            Bx(wood, 3.8f, 0.25f, 6.2f, 2.2f, 0.5f, 2.0f, true);
            Bx(white, 3.75f, 0.58f, 6.2f, 2.1f, 0.18f, 1.9f, false);
            Bx(fabric, 3.4f, 0.7f, 6.2f, 1.4f, 0.08f, 1.95f, false);
            Bx(white, 4.6f, 0.75f, 6.2f, 0.4f, 0.15f, 1.5f, false);
            Bx(BuildingKit.Painted(new Color(0.3f, 0.2f, 0.14f)), 4.84f, 1.0f, 6.2f, 0.1f, 1.6f, 2.3f, false);
            for (int s = -1; s <= 1; s += 2)
            {
                Bx(wood, 4.6f, 0.3f, 6.2f + s * 1.35f, 0.5f, 0.6f, 0.5f, true);
                Bx(BuildingKit.Neon(new Color(1f, 0.85f, 0.6f)), 4.6f, 0.78f, 6.2f + s * 1.35f, 0.22f, 0.32f, 0.22f, false);
            }
            Bx(wood, 4.65f, 1.1f, 2.9f, 0.65f, 2.2f, 1.6f, true);          // wardrobe
            Bx(Gold, 4.3f, 1.1f, 2.9f, 0.03f, 0.4f, 0.04f, false);
            Bx(wood, 1.2f, 0.75f, 8.8f, 1.6f, 0.05f, 0.6f, true);          // desk
            Bx(dark, 1.2f, 0.45f, 8.1f, 0.5f, 0.9f, 0.5f, true);
            // pictures, ceiling lights
            Bx(BuildingKit.Painted(Color.HSVToRGB((float)rnd.NextDouble(), 0.5f, 0.7f)), 4.86f, 2.4f, 6.2f, 0.03f, 0.8f, 1.4f, false);
            Bx(BuildingKit.Painted(Color.HSVToRGB((float)rnd.NextDouble(), 0.5f, 0.7f)), -4.86f, 2f, 5.6f, 0.03f, 0.7f, 1.2f, false);
            Bx(BuildingKit.Neon(new Color(1f, 0.93f, 0.82f)), 0f, 3.67f, 4.5f, 1.2f, 0.03f, 1.2f, false);
            Bx(BuildingKit.Neon(new Color(1f, 0.93f, 0.82f)), 3.5f, 3.67f, 6.5f, 0.9f, 0.03f, 0.9f, false);

            beds[number] = o + face * R(2.1f, 0.05f, 6.2f);
            roomFrames[number] = new Vector4(cx, y, zDoor, front ? 1f : 0f);
            roomCenters[number] = o + face * R(0f, 0.05f, 4.7f);

            // the door (opens into the suite) and its number plate on the corridor side
            float dx = front ? cx + 3f : cx - 3f;
            float hingeX = dx - 0.6f;
            var pivot = new GameObject("Door_" + number).transform;
            pivot.SetParent(props, false);
            pivot.position = P(hingeX, y, zDoor);
            pivot.rotation = face;
            Material doorM = BuildingKit.Painted(new Color(0.35f, 0.2f, 0.12f));
            Prim(pivot, doorM, new Vector3(0.6f, 1.25f, 0f), new Vector3(1.2f, 2.5f, 0.07f), true, true);
            Prim(pivot, Gold, new Vector3(1.05f, 1.1f, front ? -0.06f : 0.06f), new Vector3(0.05f, 0.2f, 0.05f), false, true);
            Doors.Add(new Door { Name = "Room " + number, Pivot = pivot, OpenAngle = front ? -95f : 95f, Center = P(dx, y + 1f, zDoor), Reach = 1.9f, Room = number });
            Quaternion toCorr = front ? face * Quaternion.Euler(0f, 180f, 0f) : face;
            float plateZ = front ? zDoor - 0.13f : zDoor + 0.13f;
            BuildingKit.Sign(props, number.ToString(), P(dx, y + 2.85f, plateZ), toCorr, 0.3f, new Color(1f, 0.85f, 0.45f));
        }

        // ---------------------------------------------------------------- roof terrace

        void BuildTerrace()
        {
            float y = 28f;
            // pool with a marble rim
            S(Marble, -8f, y + 0.25f, -3.6f, 13f, 0.5f, 0.4f);
            S(Marble, -8f, y + 0.25f, -12.4f, 13f, 0.5f, 0.4f);
            S(Marble, -14.3f, y + 0.25f, -8f, 0.4f, 0.5f, 9.2f);
            S(Marble, -1.7f, y + 0.25f, -8f, 0.4f, 0.5f, 9.2f);
            V(BuildingKit.Pool, -8f, y + 0.4f, -8f, 12.2f, 0.04f, 8.4f, 4f);
            V(BuildingKit.Painted(new Color(0.2f, 0.55f, 0.75f)), -8f, y + 0.02f, -8f, 12.2f, 0.02f, 8.4f);
            // loungers + umbrellas
            for (int k = 0; k < 5; k++)
            {
                float x = -14f + k * 2.6f;
                S(BuildingKit.White, x, y + 0.25f, -15.2f, 0.8f, 0.3f, 2f);
                V(BuildingKit.White, x, y + 0.55f, -16f, 0.8f, 0.5f, 0.3f);
                if (k % 2 == 0)
                {
                    V(BuildingKit.Steel, x + 1.3f, y + 1.2f, -15.2f, 0.06f, 2.4f, 0.06f);
                    V(BuildingKit.Painted(new Color(0.95f, 0.45f, 0.2f)), x + 1.3f, y + 2.4f, -15.2f, 2.4f, 0.1f, 2.4f);
                }
            }
            // bar with stools, plants, string lights
            S(BuildingKit.Wood, 5f, y + 0.55f, -19.5f, 8f, 1.1f, 0.8f);
            V(Marble, 5f, y + 1.13f, -19.5f, 8.2f, 0.06f, 1f);
            V(BuildingKit.Neon(new Color(0.3f, 0.8f, 1f)), 5f, y + 0.3f, -19.08f, 8f, 0.06f, 0.04f);
            for (int k = 0; k < 5; k++) S(BuildingKit.Painted(new Color(0.15f, 0.15f, 0.16f)), 1.8f + k * 1.6f, y + 0.4f, -18.3f, 0.45f, 0.8f, 0.45f);
            BuildingKit.Sign(props, "SKY BAR", P(5f, y + 2.3f, -21.6f), face, 0.6f, new Color(0.4f, 0.9f, 1f));
            for (int k = 0; k < 6; k++)
            {
                float x = -16.5f + k * 5.2f;
                S(BuildingKit.Painted(new Color(0.55f, 0.3f, 0.2f)), x, y + 0.4f, -1.2f, 0.8f, 0.8f, 0.8f);
                V(BuildingKit.Painted(new Color(0.15f, 0.45f, 0.18f)), x, y + 1.3f, -1.2f, 1.1f, 1.2f, 1.1f);
            }
            for (int k = 0; k < 18; k++)
                V(BuildingKit.Neon(new Color(1f, 0.85f, 0.5f)), -17f + k * 1.7f, y + 3.2f - Mathf.Abs(Mathf.Sin(k * 0.9f)) * 0.3f, -13.8f, 0.12f, 0.12f, 0.12f);
            for (int k = 0; k < 2; k++) V(BuildingKit.Steel, k == 0 ? -17.5f : 11.5f, y + 1.6f, -13.8f, 0.08f, 3.2f, 0.08f);
            BuildingKit.Sign(props, "ROOFTOP TERRACE", P(15f, y + 3.2f, -12.45f), face, 0.45f, new Color(1f, 0.85f, 0.5f));
        }

        // ================================================================== play

        void OnDestroy() { if (Instance == this) Instance = null; }

        Vector3 Local(Vector3 world) { return Quaternion.Inverse(face) * (world - o); }

        public bool IsInsideBuilding(Vector3 p)
        {
            Vector3 l = Local(p);
            return l.x > -18f && l.x < 18f && l.z < 0f && l.z > -22f && l.y > -1f && l.y < 33f;
        }

        public int FloorAt(Vector3 p)
        {
            return Mathf.Clamp(Mathf.FloorToInt(Local(p).y / FH + 0.25f), 0, 7);
        }

        public Vector3 RoomCenter(int number) { Vector3 v; return roomCenters.TryGetValue(number, out v) ? v : o; }
        public Vector3 BedSpot(int number) { Vector3 v; return beds.TryGetValue(number, out v) ? v : o; }
        public Door DoorOf(int number) { return Doors.Find(d => d.Room == number); }
        public Door GateLeaf { get { return Doors.Find(d => d.Gate); } }

        void Prompt(string text)
        {
            if (promptCooldown > 0f || HUD.Instance == null) return;
            HUD.Instance.ShowMessage(text, 0.35f);
            promptCooldown = 0.25f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            promptCooldown -= dt;
            // swing the doors
            foreach (Door d in Doors)
            {
                float target = d.Open ? d.OpenAngle : 0f;
                if (Mathf.Abs(d.Angle - target) > 0.01f)
                {
                    d.Angle = Mathf.MoveTowards(d.Angle, target, (d.Gate ? 60f : 160f) * dt);
                    d.Pivot.rotation = face * Quaternion.Euler(0f, d.Angle, 0f);
                }
            }

            VehicleInteraction vi = VehicleInteraction.Instance;
            if (vi == null || PauseMenu.IsPaused || GameMenu.IsOpen || Time.frameCount == GameMenu.ClosedFrame) return;
            Transform pt = vi.PlayerTransform;
            if (pt == null) return;
            Vector3 p = pt.position;
            float far = (p - o).sqrMagnitude;

            // doors left open swing shut by themselves once you are well away
            foreach (Door d in Doors)
                if (d.Open && Time.time - d.OpenTime > 20f && (d.Center - p).sqrMagnitude > 14f * 14f) d.Open = false;

            // the receptionist turns up when you are near
            if (far < 90f * 90f && clerk == null && NpcManager.Instance != null)
            {
                Physics.SyncTransforms();
                clerk = NpcManager.Instance.SpawnScripted(clerkSpot, face, new Interiors.StandStill());
            }
            else if (far > 200f * 200f && clerk != null && NpcManager.Instance != null)
            {
                NpcManager.Instance.Despawn(clerk);
                clerk = null;
            }

            bool inside = IsInsideBuilding(p);
            UpdateLight(inside, p);
            if (inside)
            {
                int fl = FloorAt(p);
                if (fl != lastFloor)
                {
                    lastFloor = fl;
                    string what = fl == 0 ? "Lobby" : fl == 7 ? "Rooftop terrace" : "Floor " + fl;
                    if (HUD.Instance != null) HUD.Instance.ShowMessage(what + (BookedNumber > 0 ? "      (your room: " + BookedNumber + ", floor " + BookedFloor + ")" : ""), 2.2f);
                    promptCooldown = 1.5f;
                }
            }
            else lastFloor = -99;

            if (far > 120f * 120f) return;
            if (ServiceInteraction.ClaimsE) return;
            if (HotelDate.Instance != null && (HotelDate.Instance.Busy || HotelDate.Instance.Near)) return;

            // in a car: Enter opens / closes the gate
            if (!vi.IsOnFoot)
            {
                if (RideSystem.Current == null && (GateCenter - p).sqrMagnitude < 16f * 16f)
                {
                    Door g = GateLeaf;
                    Prompt("Press  ENTER  to " + (g.Open ? "close" : "open") + " the gate");
                    if (GameInput.Down(KeyCode.Return)) ToggleGate();
                }
                return;
            }
            if (vi.IsTransitioning || RideSystem.Current != null) return;

            // reception desk
            if (Flat(p, DeskSpot) < 2.2f && Mathf.Abs(p.y - DeskSpot.y) < 2f)
            {
                Prompt("Press  E  to talk to the receptionist");
                if (GameInput.HouseDoorPressed) OpenReception();
                return;
            }
            // your bed
            if (BookedNumber > 0 && Flat(p, BedSpot(BookedNumber)) < 1.6f && Mathf.Abs(p.y - BedSpot(BookedNumber).y) < 1.5f)
            {
                Prompt("Press  E  to sleep / freshen up");
                if (GameInput.HouseDoorPressed) OpenRoomMenu();
                return;
            }
            // the nearest door
            Door best = null;
            float bd = float.MaxValue;
            foreach (Door d in Doors)
            {
                if (Mathf.Abs(p.y + 1f - d.Center.y) > 1.8f) continue;
                float dist = Flat(p, d.Center);
                if (dist < d.Reach && dist < bd) { bd = dist; best = d; }
            }
            if (best == null) return;
            if (best.Room != 0 && best.Room != BookedNumber)
            {
                Prompt(BookedNumber == 0 ? "Room " + best.Room + " is locked - book a room at the reception"
                                         : "Room " + best.Room + " is locked - your room is " + BookedNumber + " (floor " + BookedFloor + ")");
                return;
            }
            Prompt("Press  E  to " + (best.Open ? "close " : "open ") + best.Name);
            if (GameInput.HouseDoorPressed) TryToggle(best);
        }

        static float Flat(Vector3 a, Vector3 c) { return new Vector2(a.x - c.x, a.z - c.z).magnitude; }

        void Toggle(Door d, bool open)
        {
            // both leaves of the gate / lobby door move together
            foreach (Door x in Doors)
                if (x == d || (x.Room == 0 && x.Name == d.Name))
                {
                    x.Open = open;
                    x.OpenTime = Time.time;
                }
        }

        /// <summary>Opens / closes a door the way the player does; suites other than yours stay locked.</summary>
        public bool TryToggle(Door d)
        {
            if (d.Room != 0 && d.Room != BookedNumber) return false;
            Toggle(d, !d.Open);
            return true;
        }

        public void ToggleGate()
        {
            Door g = GateLeaf;
            if (g != null) Toggle(g, !g.Open);
        }

        void UpdateLight(bool inside, Vector3 p)
        {
            if (followLight == null)
            {
                var lg = new GameObject("HotelIndoorLight");
                lg.transform.SetParent(transform, false);
                followLight = lg.AddComponent<Light>();
                followLight.type = LightType.Point;
                followLight.color = new Color(1f, 0.92f, 0.8f);
                followLight.range = 11f;
                followLight.intensity = 1.1f;
                followLight.shadows = LightShadows.None;
            }
            bool on = inside && FloorAt(p) < 7;
            if (followLight.enabled != on) followLight.enabled = on;
            if (on) followLight.transform.position = p + Vector3.up * 2.4f;
        }

        // ---------------------------------------------------------------- reception & room

        void OpenReception()
        {
            var items = new List<GameMenu.Item>();
            if (BookedNumber == 0)
                items.Add(new GameMenu.Item { Label = "Book a luxury suite for the night", Price = Price, KeepOpen = false, Act = () => Book() });
            else
            {
                items.Add(new GameMenu.Item { Label = "Your key: Room " + BookedNumber + "  -  Floor " + BookedFloor + ", Room " + BookedRoom, Enabled = () => false, Act = () => { } });
                items.Add(new GameMenu.Item { Label = "Change to another suite", Price = 100, KeepOpen = false, Act = () => Book() });
                HotelDate hd = HotelDate.Get(this);
                if (!hd.Booked)
                    items.Add(new GameMenu.Item { Label = "Extra service: a date for tonight (she waits in your suite)", Price = HotelDate.Price, KeepOpen = false, Act = () => hd.BookDate() });
                else
                    items.Add(new GameMenu.Item { Label = "Your date " + hd.GirlName + " is waiting in suite " + BookedNumber, Enabled = () => false, Act = () => { } });
                items.Add(new GameMenu.Item { Label = "Check out", KeepOpen = false, Act = () => { Msg("Thank you for staying at the " + HotelName + "!"); SetBooking(0, 0); } });
            }
            items.Add(new GameMenu.Item { Label = "Ask the way to the rooms", KeepOpen = false, Act = () => Msg("Stairs are on the right side of the lobby - every landing shows its floor number.") });
            GameMenu.Open(HotelName.ToUpperInvariant() + " - RECEPTION", items);
        }

        public void Book()
        {
            int f = Random.Range(1, Floors + 1), r = Random.Range(1, RoomsPerFloor + 1);
            if (f * 100 + r == BookedNumber) r = r % RoomsPerFloor + 1;
            SetBooking(f, r);
            Msg("Your room: FLOOR " + f + ", ROOM " + r + "  (Room " + BookedNumber + ").  Take the stairs on the right.");
        }

        public void SetBooking(int floor, int room)
        {
            Door old = BookedNumber > 0 ? DoorOf(BookedNumber) : null;
            if (old != null) old.Open = false;
            BookedFloor = floor;
            BookedRoom = room;
            if (HotelDate.Instance != null) HotelDate.Instance.EndDate(false);
        }

        void OpenRoomMenu()
        {
            PlayerHealth hp = PlayerHealth.Instance;
            var items = new List<GameMenu.Item>
            {
                new GameMenu.Item { Label = "Sleep 8 h & save the game", KeepOpen = false, Act = () =>
                {
                    if (DayNightCycle.Instance != null) DayNightCycle.Instance.timeOfDay = Mathf.Repeat(DayNightCycle.Instance.timeOfDay + 8f, 24f);
                    if (hp != null) hp.Heal(100f);
                    if (GameBootstrap.Instance != null) GameBootstrap.Instance.SaveGame(false);
                    Msg("You slept 8 hours in suite " + BookedNumber + ".  Game saved.");
                } },
                new GameMenu.Item { Label = "Take a shower (full health)", Enabled = () => hp != null && hp.Health < 99f, Act = () => { hp.Heal(100f); Msg("Fresh as new"); } },
                new GameMenu.Item { Label = "Room service: dinner", Price = 40, Act = () => { if (hp != null) hp.Heal(60f); Msg("Room service delivered"); } },
            };
            GameMenu.Open("SUITE " + BookedNumber, items);
        }

        static void Msg(string s) { if (HUD.Instance != null) HUD.Instance.ShowMessage(s, 4f); }
    }
}
