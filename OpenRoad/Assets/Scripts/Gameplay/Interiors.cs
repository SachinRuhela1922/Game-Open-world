using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Walk-in interiors for shops, restaurants, the police station, hospital, bank, hotel and mall.
    /// The room is built when the player goes in, high above the building it belongs to (so the city
    /// around stays streamed in and the map still shows where you are), and removed when they leave.
    /// Inside: E at the counter opens that place's menu, E at the door goes back out to the street.
    /// </summary>
    public static class Interiors
    {
        public const float Lift = 900f;

        public static ServicePoint Inside { get; private set; }
        public static bool IsInside { get { return Inside != null; } }
        public static Vector3 CounterPos { get; private set; }
        public static Vector3 DoorPos { get; private set; }

        static GameObject room;
        static NpcWalker clerk;
        static readonly List<NpcWalker> extras = new List<NpcWalker>();
        /// <summary>The club's sound system (null outside a nightclub).</summary>
        public static AudioSource Music { get; private set; }
        public static Vector3 DanceFloor { get; private set; }
        public static int Dancers { get { extras.RemoveAll(e => e == null); return extras.Count; } }

        public static bool HasInterior(ServiceKind k)
        {
            return k != ServiceKind.Garage && k != ServiceKind.GasStation && k != ServiceKind.CarDealer;
        }

        public static void Enter(ServicePoint sp)
        {
            if (sp == null || VehicleInteraction.Instance == null) return;
            Leave(false);
            Inside = sp;
            Quaternion f = Quaternion.Euler(0f, sp.Facing.eulerAngles.y, 0f);
            Vector3 o = new Vector3(sp.Entrance.x, sp.Entrance.y + Lift, sp.Entrance.z);
            room = Build(sp.Kind, o, f);
            // Stand just inside the door, looking in (the room lies behind the door, away from the street)
            Vector3 stand = o + f * new Vector3(0f, 0.1f, -1.8f);
            VehicleInteraction.Instance.PlaceOnFootAt(stand, f * Quaternion.Euler(0f, 180f, 0f));
            if (CarCameraController.Instance != null) CarCameraController.Instance.SnapBehind();
            if (HUD.Instance != null) HUD.Instance.ShowMessage(sp.Name, 2.5f);
        }

        /// <summary>Back out onto the street (or just tidy up when the player was moved away by force).</summary>
        public static void Leave(bool placeOutside)
        {
            ServicePoint sp = Inside;
            Inside = null;
            if (clerk != null && NpcManager.Instance != null) NpcManager.Instance.Despawn(clerk);
            clerk = null;
            foreach (NpcWalker e in extras) if (e != null && NpcManager.Instance != null) NpcManager.Instance.Despawn(e);
            extras.Clear();
            Music = null;
            if (room != null) Object.Destroy(room);
            room = null;
            if (placeOutside && sp != null && VehicleInteraction.Instance != null)
            {
                Vector3 p = OutsideSpot(sp);
                VehicleInteraction.Instance.PlaceOnFootAt(p, sp.Facing);
                if (CarCameraController.Instance != null) CarCameraController.Instance.SnapBehind();
            }
        }

        public static void ForceOutside() { Leave(false); }

        /// <summary>Where the player stands after coming out: in front of the door, on whatever is there
        /// (porch, step, pavement), never on a roof or inside the terrain.</summary>
        public static Vector3 OutsideSpot(ServicePoint sp)
        {
            Vector3 p = sp.Entrance + sp.Facing * Vector3.forward * 1.2f;
            RaycastHit hit;
            if (Physics.Raycast(p + Vector3.up * 2.2f, Vector3.down, out hit, 7f, ~0, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.6f)
                return hit.point + Vector3.up * 0.08f;
            if (WorldGenerator.Instance != null) return WorldGenerator.Instance.GroundedPosition(p, 0.1f);
            return p;
        }

        // ------------------------------------------------------------------ the rooms

        static GameObject Build(ServiceKind kind, Vector3 o, Quaternion f)
        {
            var root = new GameObject("Interior_" + kind);
            bool club = kind == ServiceKind.Nightclub;
            bool home = kind == ServiceKind.House;
            float w = kind == ServiceKind.Mall || club ? 26f : 16f, d = kind == ServiceKind.Mall || club ? 22f : 14f, h = kind == ServiceKind.Mall ? 6f : (club ? 6.5f : 3.8f);
            if (home) { w = 14f; d = 12f; h = 3.2f; }
            Color wall, floorTint;
            Material floor;
            switch (kind)
            {
                case ServiceKind.Police: wall = new Color(0.72f, 0.76f, 0.82f); floor = BuildingKit.Concrete; floorTint = Color.white; break;
                case ServiceKind.Hospital: wall = new Color(0.9f, 0.93f, 0.92f); floor = BuildingKit.White; floorTint = Color.white; break;
                case ServiceKind.Restaurant: wall = new Color(0.78f, 0.55f, 0.38f); floor = BuildingKit.Wood; floorTint = Color.white; break;
                case ServiceKind.GunShop: wall = new Color(0.35f, 0.33f, 0.3f); floor = BuildingKit.Concrete; floorTint = Color.white; break;
                case ServiceKind.Bank: wall = new Color(0.86f, 0.82f, 0.72f); floor = BuildingKit.Painted(new Color(0.55f, 0.15f, 0.12f)); floorTint = Color.white; break;
                case ServiceKind.Clothing: wall = new Color(0.95f, 0.9f, 0.92f); floor = BuildingKit.Wood; floorTint = Color.white; break;
                case ServiceKind.Hotel: case ServiceKind.RealEstate: wall = new Color(0.85f, 0.78f, 0.62f); floor = BuildingKit.Wood; floorTint = Color.white; break;
                case ServiceKind.House: wall = HomeWall(o); floor = BuildingKit.Wood; floorTint = Color.white; break;
                case ServiceKind.Nightclub: wall = new Color(0.07f, 0.05f, 0.1f); floor = BuildingKit.Painted(new Color(0.04f, 0.04f, 0.05f)); floorTint = Color.white; break;
                default: wall = new Color(0.9f, 0.9f, 0.86f); floor = BuildingKit.Sidewalk; floorTint = Color.white; break;
            }
            Material wallM = BuildingKit.Painted(wall);
            Material dark = BuildingKit.Painted(new Color(0.2f, 0.2f, 0.22f));
            Material wood = BuildingKit.Wood;
            // Shell: the door wall is at local z = 0, the room extends to -d
            Box(root, floor, o, f, new Vector3(0f, -0.1f, -d * 0.5f), new Vector3(w, 0.2f, d));
            Box(root, BuildingKit.White, o, f, new Vector3(0f, h + 0.1f, -d * 0.5f), new Vector3(w, 0.2f, d));
            Box(root, wallM, o, f, new Vector3(0f, h * 0.5f, -d - 0.1f), new Vector3(w, h, 0.2f));
            Box(root, wallM, o, f, new Vector3(-w * 0.5f - 0.1f, h * 0.5f, -d * 0.5f), new Vector3(0.2f, h, d));
            Box(root, wallM, o, f, new Vector3(w * 0.5f + 0.1f, h * 0.5f, -d * 0.5f), new Vector3(0.2f, h, d));
            Box(root, wallM, o, f, new Vector3(-w * 0.25f - 0.8f, h * 0.5f, 0.1f), new Vector3(w * 0.5f - 1.6f, h, 0.2f));
            Box(root, wallM, o, f, new Vector3(w * 0.25f + 0.8f, h * 0.5f, 0.1f), new Vector3(w * 0.5f - 1.6f, h, 0.2f));
            Box(root, wallM, o, f, new Vector3(0f, (h + 2.6f) * 0.5f, 0.1f), new Vector3(3.2f, h - 2.6f, 0.2f));
            // The door itself (closed glass, the way out)
            Box(root, BuildingKit.DarkGlass, o, f, new Vector3(0f, 1.3f, 0.15f), new Vector3(3.2f, 2.6f, 0.08f));
            // Ceiling lights
            for (int i = 0; i < (club ? 0 : 2); i++)
            {
                var lg = new GameObject("Light");
                lg.transform.SetParent(root.transform, false);
                lg.transform.position = o + f * new Vector3(0f, h - 0.4f, -d * (0.3f + 0.4f * i));
                Light l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = Mathf.Max(w, d) * (home ? 0.7f : 0.9f);
                l.intensity = home ? 0.85f : 2.2f;
                l.color = new Color(1f, 0.95f, 0.86f);
                l.shadows = LightShadows.None;
                Box(root, BuildingKit.Neon(new Color(1f, 0.97f, 0.9f)), o, f, new Vector3(0f, h - 0.03f, -d * (0.3f + 0.4f * i)), new Vector3(3f, 0.05f, 0.5f));
            }

            // Counter across the back, the clerk behind it
            Vector3 counter = new Vector3(0f, 0f, -d + 3.2f);
            if (!home)
            {
                Box(root, kind == ServiceKind.Police || kind == ServiceKind.Bank ? dark : wood, o, f, counter + new Vector3(0f, 0.55f, 0f), new Vector3(6f, 1.1f, 0.9f));
                Box(root, BuildingKit.White, o, f, counter + new Vector3(0f, 1.12f, 0f), new Vector3(6.2f, 0.05f, 1.0f));
            }
            CounterPos = o + f * (counter + new Vector3(0f, 0f, 1.4f));
            DoorPos = o + f * new Vector3(0f, 0f, -0.8f);

            switch (kind)
            {
                case ServiceKind.Restaurant:
                    for (int x = -1; x <= 1; x += 2)
                        for (int z = 0; z < 2; z++)
                        {
                            Vector3 t = new Vector3(x * w * 0.28f, 0f, -3.2f - z * 3.4f);
                            Box(root, wood, o, f, t + new Vector3(0f, 0.75f, 0f), new Vector3(1.6f, 0.06f, 1.2f));
                            Box(root, dark, o, f, t + new Vector3(0f, 0.37f, 0f), new Vector3(0.12f, 0.74f, 0.12f));
                            for (int c = -1; c <= 1; c += 2) Box(root, BuildingKit.Painted(new Color(0.7f, 0.12f, 0.1f)), o, f, t + new Vector3(c * 1.1f, 0.45f, 0f), new Vector3(0.5f, 0.9f, 0.9f));
                        }
                    break;
                case ServiceKind.GunShop:
                    for (int k = 0; k < 5; k++) Box(root, dark, o, f, new Vector3(-w * 0.5f + 0.25f, 1.4f + k * 0.35f, -d * 0.5f), new Vector3(0.1f, 0.08f, d * 0.7f));
                    for (int k = 0; k < 5; k++) Box(root, dark, o, f, new Vector3(w * 0.5f - 0.25f, 1.4f + k * 0.35f, -d * 0.5f), new Vector3(0.1f, 0.08f, d * 0.7f));
                    Box(root, BuildingKit.Painted(new Color(0.15f, 0.15f, 0.15f)), o, f, new Vector3(0f, 0.5f, -d * 0.45f), new Vector3(3f, 1f, 1.2f));
                    break;
                case ServiceKind.Police:
                    // A holding cell with bars on one side
                    for (float z = -2f; z > -d + 5f; z -= 0.35f) Box(root, BuildingKit.Steel, o, f, new Vector3(w * 0.5f - 4f, h * 0.5f, z), new Vector3(0.06f, h, 0.06f));
                    Box(root, dark, o, f, new Vector3(-w * 0.3f, 0.4f, -5f), new Vector3(2.4f, 0.8f, 1.2f));
                    Box(root, dark, o, f, new Vector3(-w * 0.3f, 0.4f, -8f), new Vector3(2.4f, 0.8f, 1.2f));
                    break;
                case ServiceKind.Hospital:
                    for (int k = 0; k < 3; k++)
                    {
                        Box(root, BuildingKit.White, o, f, new Vector3(-w * 0.5f + 1.3f, 0.55f, -2.5f - k * 3f), new Vector3(2f, 0.25f, 1f));
                        Box(root, BuildingKit.Steel, o, f, new Vector3(-w * 0.5f + 1.3f, 0.25f, -2.5f - k * 3f), new Vector3(1.9f, 0.5f, 0.1f));
                    }
                    break;
                case ServiceKind.Clothing: case ServiceKind.Mall:
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 r = new Vector3((k % 2 == 0 ? -1f : 1f) * w * 0.3f, 0f, -3f - (k / 2) * 3.5f);
                        Box(root, BuildingKit.Steel, o, f, r + new Vector3(0f, 1.6f, 0f), new Vector3(2.4f, 0.05f, 0.05f));
                        for (int c = 0; c < 6; c++)
                            Box(root, BuildingKit.Painted(Color.HSVToRGB((k * 6 + c) * 0.07f % 1f, 0.6f, 0.75f)), o, f, r + new Vector3(-1f + c * 0.4f, 1.15f, 0f), new Vector3(0.08f, 0.85f, 0.55f));
                    }
                    break;
                case ServiceKind.Nightclub:
                    BuildClub(root, o, f, w, d, h, counter);
                    break;
                case ServiceKind.House:
                    BuildHome(root, o, f, w, d, h);
                    CounterPos = o + f * new Vector3(w * 0.5f - 3.2f, 0f, -d + 3.6f);
                    break;
                default:
                    // shelves
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 r = new Vector3(-w * 0.3f + k * w * 0.3f, 0f, -5.5f);
                        Box(root, wood, o, f, r + new Vector3(0f, 0.9f, 0f), new Vector3(0.8f, 1.8f, 3.5f));
                        for (int c = 0; c < 8; c++)
                            Box(root, BuildingKit.Painted(Color.HSVToRGB((k * 8 + c) * 0.11f % 1f, 0.55f, 0.85f)), o, f, r + new Vector3(0.45f, 0.4f + (c % 4) * 0.45f, -1.2f + (c / 4) * 2.4f), new Vector3(0.1f, 0.3f, 0.8f));
                    }
                    break;
            }

            // The clerk (the new floor has to be in the physics scene before they are put on it)
            Physics.SyncTransforms();
            if (NpcManager.Instance != null && !home)
            {
                Vector3 cp = o + f * (counter + new Vector3(0f, 0f, -1.1f));
                clerk = NpcManager.Instance.SpawnScripted(cp, f, new StandStill());
                Debug.Log("[Interior] clerk=" + (clerk != null ? clerk.name + " at " + clerk.transform.position.ToString("F1") + " active=" + clerk.gameObject.activeInHierarchy : "none") + " want " + cp.ToString("F1"));
            }
            return root;
        }

        // ------------------------------------------------------------------ a home

        static Color HomeWall(Vector3 o)
        {
            Color[] tints = { new Color(0.93f, 0.89f, 0.8f), new Color(0.82f, 0.88f, 0.9f), new Color(0.9f, 0.84f, 0.76f), new Color(0.86f, 0.9f, 0.82f), new Color(0.95f, 0.93f, 0.9f) };
            int i = Mathf.Abs(Mathf.FloorToInt(o.x * 0.37f + o.z * 0.61f)) % tints.Length;
            return tints[i];
        }

        /// <summary>Living room by the door (sofa, TV, rug, coffee table), a kitchen corner and dining table on the
        /// left, the bedroom (bed + wardrobe: E there to sleep or change) at the back right.</summary>
        static void BuildHome(GameObject root, Vector3 o, Quaternion f, float w, float d, float h)
        {
            var rng = new System.Random(Mathf.FloorToInt(o.x * 13f + o.z * 7f));
            Color[] fabrics = { new Color(0.25f, 0.3f, 0.45f), new Color(0.45f, 0.2f, 0.18f), new Color(0.3f, 0.38f, 0.28f), new Color(0.5f, 0.45f, 0.38f), new Color(0.2f, 0.2f, 0.22f) };
            Material fabric = BuildingKit.Painted(fabrics[rng.Next(fabrics.Length)]);
            Material wood = BuildingKit.Wood;
            Material dark = BuildingKit.Painted(new Color(0.1f, 0.1f, 0.11f));
            Material white = BuildingKit.White;
            Material steel = BuildingKit.Steel;
            Material rug = BuildingKit.Painted(Color.HSVToRGB((float)rng.NextDouble(), 0.45f, 0.55f));

            // partition wall between living room and bedroom (with a doorway)
            Material wallM = BuildingKit.Painted(HomeWall(o) * 0.95f);
            Box(root, wallM, o, f, new Vector3(w * 0.5f - 3.5f, h * 0.5f, -d * 0.55f + 2.2f), new Vector3(7f, h, 0.15f));
            Box(root, wallM, o, f, new Vector3(-0.1f, h * 0.5f, -d * 0.8f + 0.2f), new Vector3(0.15f, h, d * 0.38f));

            // living room: sofa facing a TV on the right-hand wall
            Vector3 sofa = new Vector3(w * 0.5f - 5.2f, 0f, -3.2f);
            Box(root, fabric, o, f, sofa + new Vector3(0f, 0.25f, 0f), new Vector3(0.95f, 0.5f, 2.6f));
            Box(root, fabric, o, f, sofa + new Vector3(-0.38f, 0.75f, 0f), new Vector3(0.2f, 0.6f, 2.6f));
            Box(root, fabric, o, f, sofa + new Vector3(0f, 0.45f, 1.35f), new Vector3(0.95f, 0.4f, 0.15f));
            Box(root, fabric, o, f, sofa + new Vector3(0f, 0.45f, -1.35f), new Vector3(0.95f, 0.4f, 0.15f));
            Box(root, rug, o, f, new Vector3(w * 0.5f - 3.4f, 0.01f, -3.2f), new Vector3(2.6f, 0.02f, 3.2f));
            Box(root, wood, o, f, new Vector3(w * 0.5f - 3.6f, 0.22f, -3.2f), new Vector3(0.8f, 0.44f, 1.4f));
            Box(root, dark, o, f, new Vector3(w * 0.5f - 0.35f, 0.35f, -3.2f), new Vector3(0.5f, 0.7f, 2.2f));     // TV unit
            Box(root, dark, o, f, new Vector3(w * 0.5f - 0.2f, 1.35f, -3.2f), new Vector3(0.06f, 0.8f, 1.5f));    // TV
            Box(root, BuildingKit.Neon(new Color(0.35f, 0.55f, 0.9f)), o, f, new Vector3(w * 0.5f - 0.24f, 1.35f, -3.2f), new Vector3(0.02f, 0.7f, 1.4f));
            // floor lamp + plant
            Box(root, steel, o, f, new Vector3(w * 0.5f - 6f, 0.8f, -1.2f), new Vector3(0.05f, 1.6f, 0.05f));
            Box(root, BuildingKit.Neon(new Color(1f, 0.9f, 0.7f)), o, f, new Vector3(w * 0.5f - 6f, 1.7f, -1.2f), new Vector3(0.4f, 0.3f, 0.4f));
            Box(root, BuildingKit.Painted(new Color(0.55f, 0.3f, 0.2f)), o, f, new Vector3(w * 0.5f - 0.6f, 0.25f, -1f), new Vector3(0.4f, 0.5f, 0.4f));
            Box(root, BuildingKit.Painted(new Color(0.15f, 0.45f, 0.18f)), o, f, new Vector3(w * 0.5f - 0.6f, 0.85f, -1f), new Vector3(0.6f, 0.8f, 0.6f));

            // kitchen along the left wall
            for (int k = 0; k < 4; k++)
                Box(root, white, o, f, new Vector3(-w * 0.5f + 0.35f, 0.45f, -1.6f - k * 0.9f), new Vector3(0.65f, 0.9f, 0.88f));
            Box(root, BuildingKit.Painted(new Color(0.25f, 0.25f, 0.27f)), o, f, new Vector3(-w * 0.5f + 0.35f, 0.92f, -2.95f), new Vector3(0.7f, 0.04f, 3.7f));
            Box(root, steel, o, f, new Vector3(-w * 0.5f + 0.35f, 0.95f, -2.2f), new Vector3(0.45f, 0.03f, 0.6f));      // sink
            Box(root, dark, o, f, new Vector3(-w * 0.5f + 0.35f, 0.95f, -3.6f), new Vector3(0.5f, 0.03f, 0.6f));       // hob
            Box(root, white, o, f, new Vector3(-w * 0.5f + 0.4f, 1f, -5.3f), new Vector3(0.75f, 2f, 0.8f));           // fridge
            Box(root, wood, o, f, new Vector3(-w * 0.5f + 0.25f, 1.9f, -2.95f), new Vector3(0.4f, 0.7f, 3.7f));       // wall cupboards
            // dining table with four chairs
            Vector3 dt = new Vector3(-w * 0.5f + 3.2f, 0f, -3.4f);
            Box(root, wood, o, f, dt + new Vector3(0f, 0.75f, 0f), new Vector3(1.1f, 0.06f, 1.7f));
            Box(root, wood, o, f, dt + new Vector3(0f, 0.37f, 0f), new Vector3(0.12f, 0.74f, 0.12f));
            for (int c = 0; c < 4; c++)
            {
                Vector3 cp = dt + new Vector3(c < 2 ? -0.8f : 0.8f, 0f, c % 2 == 0 ? -0.45f : 0.45f);
                Box(root, wood, o, f, cp + new Vector3(0f, 0.45f, 0f), new Vector3(0.45f, 0.06f, 0.45f));
                Box(root, wood, o, f, cp + new Vector3(c < 2 ? -0.2f : 0.2f, 0.75f, 0f), new Vector3(0.05f, 0.6f, 0.45f));
            }
            // back left: a study corner (desk, chair, bookshelf)
            Box(root, wood, o, f, new Vector3(-w * 0.5f + 1.2f, 0.75f, -d + 0.5f), new Vector3(2f, 0.06f, 0.8f));
            Box(root, dark, o, f, new Vector3(-w * 0.5f + 1.2f, 1.05f, -d + 0.35f), new Vector3(0.7f, 0.45f, 0.05f));
            Box(root, wood, o, f, new Vector3(-2.4f, 1.1f, -d + 0.3f), new Vector3(1.6f, 2.2f, 0.4f));
            for (int k = 0; k < 4; k++)
                for (int c = 0; c < 6; c++)
                    Box(root, BuildingKit.Painted(Color.HSVToRGB((k * 6 + c) * 0.13f % 1f, 0.5f, 0.6f)), o, f, new Vector3(-3.0f + c * 0.22f, 0.4f + k * 0.5f, -d + 0.42f), new Vector3(0.14f, 0.32f, 0.3f));

            // bedroom: bed, side tables, wardrobe
            Vector3 bed = new Vector3(w * 0.5f - 3.2f, 0f, -d + 1.4f);
            Box(root, wood, o, f, bed + new Vector3(0f, 0.25f, 0f), new Vector3(1.9f, 0.5f, 2.2f));
            Box(root, white, o, f, bed + new Vector3(0f, 0.58f, 0.15f), new Vector3(1.8f, 0.18f, 1.9f));
            Box(root, fabric, o, f, bed + new Vector3(0f, 0.7f, 0.45f), new Vector3(1.85f, 0.08f, 1.3f));
            Box(root, white, o, f, bed + new Vector3(0f, 0.75f, -0.75f), new Vector3(1.4f, 0.15f, 0.4f));
            Box(root, wood, o, f, bed + new Vector3(0f, 0.8f, -1.15f), new Vector3(2f, 1.6f, 0.1f));
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                Box(root, wood, o, f, bed + new Vector3(sgn * 1.35f, 0.3f, -0.8f), new Vector3(0.5f, 0.6f, 0.45f));
                Box(root, BuildingKit.Neon(new Color(1f, 0.85f, 0.6f)), o, f, bed + new Vector3(sgn * 1.35f, 0.75f, -0.8f), new Vector3(0.2f, 0.3f, 0.2f));
            }
            Box(root, wood, o, f, new Vector3(w * 0.5f - 0.4f, 1.1f, -d + 3.6f), new Vector3(0.7f, 2.2f, 1.8f));

            // windows (with daylight behind) and a few pictures
            Material win = BuildingKit.Neon(new Color(0.42f, 0.55f, 0.68f));
            Box(root, win, o, f, new Vector3(-w * 0.5f + 0.02f, 1.6f, -7f), new Vector3(0.03f, 1.2f, 1.6f));
            Box(root, win, o, f, new Vector3(w * 0.5f - 0.02f, 1.6f, -d + 1.4f), new Vector3(0.03f, 1.0f, 1.2f));
            for (int k = 0; k < 3; k++)
                Box(root, BuildingKit.Painted(Color.HSVToRGB((float)rng.NextDouble(), 0.5f, 0.7f)), o, f, new Vector3(-w * 0.5f + 3f + k * 1.4f, 1.7f, -d + 0.03f), new Vector3(0.9f, 0.7f, 0.03f));
        }

        // ------------------------------------------------------------------ the nightclub

        static void BuildClub(GameObject root, Vector3 o, Quaternion f, float w, float d, float h, Vector3 counter)
        {
            Material dark = BuildingKit.Painted(new Color(0.08f, 0.07f, 0.09f));
            Material leather = BuildingKit.Painted(new Color(0.45f, 0.05f, 0.12f));
            Material chrome = BuildingKit.Steel;
            var fx = root.AddComponent<ClubFX>();

            // Dance floor: a grid of light tiles that ClubFX animates
            DanceFloor = o + f * new Vector3(0f, 0f, -10f);
            for (int ix = 0; ix < 10; ix++)
                for (int iz = 0; iz < 8; iz++)
                {
                    GameObject t = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(t.GetComponent<Collider>());
                    t.transform.SetParent(root.transform, false);
                    t.transform.SetPositionAndRotation(o + f * new Vector3(-4.5f + ix, 0.01f, -6.5f - iz), f);
                    t.transform.localScale = new Vector3(0.96f, 0.04f, 0.96f);
                    fx.AddTile(t.GetComponent<Renderer>(), ix, iz);
                }
            // Neon strips along the walls and ceiling
            Color[] neon = { new Color(1f, 0.1f, 0.8f), new Color(0.1f, 0.6f, 1f), new Color(0.6f, 0.1f, 1f) };
            for (int s = -1; s <= 1; s += 2)
            {
                Box(root, BuildingKit.Neon(neon[0]), o, f, new Vector3(s * (w * 0.5f - 0.05f), 2.6f, -d * 0.5f), new Vector3(0.06f, 0.08f, d - 1f));
                Box(root, BuildingKit.Neon(neon[1]), o, f, new Vector3(s * (w * 0.5f - 0.05f), h - 0.3f, -d * 0.5f), new Vector3(0.06f, 0.08f, d - 1f));
            }
            Box(root, BuildingKit.Neon(neon[2]), o, f, new Vector3(0f, h - 0.3f, -d + 0.1f), new Vector3(w - 1f, 0.08f, 0.06f));
            // Bar: shelves of bottles glowing behind the counter, stools in front
            Box(root, dark, o, f, counter + new Vector3(0f, 1.6f, -2.0f), new Vector3(8f, 2.6f, 0.4f));
            for (int k = 0; k < 3; k++)
            {
                Box(root, BuildingKit.Neon(new Color(1f, 0.75f, 0.3f)), o, f, counter + new Vector3(0f, 1.0f + k * 0.75f, -1.78f), new Vector3(7.6f, 0.04f, 0.1f));
                for (int b = 0; b < 14; b++)
                    Box(root, BuildingKit.Painted(Color.HSVToRGB((b * 0.13f + k * 0.3f) % 1f, 0.7f, 0.6f)), o, f, counter + new Vector3(-3.4f + b * 0.52f, 1.22f + k * 0.75f, -1.75f), new Vector3(0.12f, 0.36f, 0.12f));
            }
            for (int k = 0; k < 6; k++)
            {
                Vector3 st = counter + new Vector3(-2.6f + k * 1.05f, 0f, 1.0f);
                Box(root, chrome, o, f, st + new Vector3(0f, 0.38f, 0f), new Vector3(0.08f, 0.76f, 0.08f));
                Box(root, leather, o, f, st + new Vector3(0f, 0.8f, 0f), new Vector3(0.45f, 0.1f, 0.45f));
            }
            // DJ booth on the left with speaker stacks, the DJ behind it
            Vector3 dj = new Vector3(-w * 0.5f + 2.6f, 0f, -10f);
            Box(root, dark, o, f, dj + new Vector3(0f, 0.55f, 0f), new Vector3(1.2f, 1.1f, 3.4f));
            Box(root, BuildingKit.Neon(neon[1]), o, f, dj + new Vector3(0.62f, 0.55f, 0f), new Vector3(0.04f, 0.9f, 3.2f));
            Box(root, chrome, o, f, dj + new Vector3(0f, 1.13f, -0.7f), new Vector3(0.6f, 0.06f, 0.6f));
            Box(root, chrome, o, f, dj + new Vector3(0f, 1.13f, 0.7f), new Vector3(0.6f, 0.06f, 0.6f));
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 2; k++)
                    Box(root, dark, o, f, dj + new Vector3(-0.2f, 0.75f + k * 1.5f, s * 2.8f), new Vector3(1.2f, 1.45f, 1.1f));
            // Stage on the right
            Vector3 stage = new Vector3(w * 0.5f - 3f, 0f, -10f);
            Box(root, dark, o, f, stage + new Vector3(0f, 0.3f, 0f), new Vector3(4.6f, 0.6f, 8f));
            Box(root, BuildingKit.Neon(neon[0]), o, f, stage + new Vector3(-2.32f, 0.3f, 0f), new Vector3(0.05f, 0.08f, 8f));
            // Round podiums by the dance floor corners
            Vector3[] podiums = { new Vector3(-6.2f, 0f, -5.5f), new Vector3(6.2f, 0f, -14.5f) };
            foreach (Vector3 p in podiums)
            {
                GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                c.transform.SetParent(root.transform, false);
                c.transform.SetPositionAndRotation(o + f * (p + new Vector3(0f, 0.4f, 0f)), f);
                c.transform.localScale = new Vector3(1.6f, 0.4f, 1.6f);
                c.GetComponent<Renderer>().sharedMaterial = BuildingKit.Neon(neon[2]);
            }
            // VIP sofas by the door
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 v = new Vector3(s * (w * 0.5f - 2.2f), 0f, -2.6f);
                Box(root, leather, o, f, v + new Vector3(0f, 0.25f, 0f), new Vector3(1.0f, 0.5f, 3.6f));
                Box(root, leather, o, f, v + new Vector3(s * 0.45f, 0.75f, 0f), new Vector3(0.2f, 1.0f, 3.6f));
                Box(root, chrome, o, f, v + new Vector3(-s * 1.2f, 0.4f, 0f), new Vector3(0.8f, 0.05f, 1.6f));
            }
            // Disco ball and the coloured moving heads
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(root.transform, false);
            ball.transform.position = o + f * new Vector3(0f, h - 1.2f, -10f);
            ball.transform.localScale = Vector3.one * 0.9f;
            ball.GetComponent<Renderer>().sharedMaterial = MaterialLibrary.Lit("DiscoBall", new Color(0.85f, 0.85f, 0.9f), null, 0.95f, 1f);
            fx.Ball = ball.transform;
            Color[] spotCols = { new Color(1f, 0.15f, 0.7f), new Color(0.15f, 0.5f, 1f), new Color(0.2f, 1f, 0.4f), new Color(1f, 0.6f, 0.1f), new Color(0.7f, 0.2f, 1f) };
            for (int i = 0; i < spotCols.Length; i++)
            {
                var lg = new GameObject("MovingHead");
                lg.transform.SetParent(root.transform, false);
                lg.transform.position = o + f * new Vector3(-8f + i * 4f, h - 0.4f, -10f + (i % 2 == 0 ? -4f : 4f));
                Light l = lg.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 38f;
                l.range = 18f;
                l.intensity = 9f;
                l.color = spotCols[i];
                l.shadows = LightShadows.None;
                fx.AddSpot(l, DanceFloor);
            }
            // dim warm fill so the room is never pitch black
            var fill = new GameObject("Fill");
            fill.transform.SetParent(root.transform, false);
            fill.transform.position = o + f * new Vector3(0f, h - 0.5f, -d * 0.5f);
            Light fl = fill.AddComponent<Light>();
            fl.type = LightType.Point;
            fl.range = 30f;
            fl.intensity = 1.1f;
            fl.color = new Color(0.75f, 0.45f, 0.9f);
            fl.shadows = LightShadows.None;
            fx.Strobe = fl;

            // The sound system
            Music = root.AddComponent<AudioSource>();
            Music.clip = RadioMusic.Station(4);
            Music.loop = true;
            Music.spatialBlend = 0f;
            Music.volume = 0.55f;
            Music.Play();

            // People: the DJ, dancers on the stage and podiums, a crowd on the floor
            if (NpcManager.Instance == null) return;
            Physics.SyncTransforms();
            Quaternion faceIn = f * Quaternion.Euler(0f, 90f, 0f);
            NpcWalker djW = NpcManager.Instance.SpawnScripted(o + f * (dj + new Vector3(-1.1f, 0f, 0f)), f * Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(0f, 180f, 0f), new Dancer(1, 0.3f, true), 1);
            if (djW != null) extras.Add(djW);
            for (int k = 0; k < 3; k++)
            {
                Vector3 sp = stage + new Vector3(0.4f, 0.62f, -2.6f + k * 2.6f);
                NpcWalker s = NpcManager.Instance.SpawnScripted(o + f * sp, f * Quaternion.Euler(0f, -90f, 0f), new Dancer(k % 2 == 0 ? 2 : 0, k * 0.37f, true), 2);
                if (s != null) extras.Add(s);
            }
            foreach (Vector3 p in podiums)
            {
                NpcWalker s = NpcManager.Instance.SpawnScripted(o + f * (p + new Vector3(0f, 0.82f, 0f)), f * Quaternion.Euler(0f, 180f, 0f), new Dancer(2, Random.value, true), 2);
                if (s != null) extras.Add(s);
            }
            var rng = new System.Random(sp0++);
            for (int k = 0; k < 9; k++)
            {
                Vector3 p = new Vector3(-4f + (float)rng.NextDouble() * 8f, 0f, -7f - (float)rng.NextDouble() * 6f);
                NpcWalker s = NpcManager.Instance.SpawnScripted(o + f * p, f * Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), new Dancer(rng.Next(4), (float)rng.NextDouble(), false), k % 3 == 0 ? 1 : 2);
                if (s != null) extras.Add(s);
            }
            fx.Crowd = extras;
        }

        static int sp0 = 7;

        /// <summary>Everyone in the club cheers (bought a round): bounce-and-clap for a few seconds.</summary>
        public static void Cheer()
        {
            foreach (NpcWalker e in extras)
            {
                Dancer dn = e != null ? e.Brain as Dancer : null;
                if (dn != null) dn.Cheer(6f);
            }
        }

        /// <summary>A club dancer: stays on their spot dancing to the beat, sways round now and then.</summary>
        public class Dancer : NpcBrain
        {
            readonly int style;
            readonly float offset;
            readonly bool fixedFacing;
            float turnTimer, cheer;
            Quaternion facing;
            bool init;

            public Dancer(int style, float offset, bool fixedFacing) { this.style = style; this.offset = offset; this.fixedFacing = fixedFacing; }

            public void Cheer(float t) { cheer = t; }

            public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
            {
                if (!init) { init = true; facing = w.transform.rotation; turnTimer = Random.Range(2f, 6f); }
                wantSpeed = 0f;
                if (w.Body == null) return true;
                cheer -= dt;
                w.Body.DanceBpm = Interiors.Music != null && Interiors.Music.clip != null && Interiors.Music.clip.name == "Radio5" ? 100f : 124f;
                w.Body.DanceOffset = offset;
                w.Body.DanceStyle = cheer > 0f ? 3 : style;
                w.Body.DanceWeight = Mathf.MoveTowards(w.Body.DanceWeight, 1f, dt * 2f);
                if (!fixedFacing)
                {
                    turnTimer -= dt;
                    if (turnTimer <= 0f) { turnTimer = Random.Range(3f, 7f); facing = facing * Quaternion.Euler(0f, Random.Range(-90f, 90f), 0f); }
                }
                w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, facing * Quaternion.Euler(0f, Mathf.Sin(Time.time * 1.3f + offset * 6f) * 12f, 0f), 120f * dt);
                return true;
            }
        }

        static void Box(GameObject root, Material m, Vector3 o, Quaternion f, Vector3 local, Vector3 size)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.transform.SetParent(root.transform, false);
            g.transform.SetPositionAndRotation(o + f * local, f);
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        /// <summary>The shopkeeper: stays put, turns to face the player when they come close.</summary>
        public class StandStill : NpcBrain
        {
            public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
            {
                Transform p = VehicleInteraction.Instance != null ? VehicleInteraction.Instance.PlayerTransform : null;
                if (p != null)
                {
                    Vector3 to = p.position - w.transform.position;
                    to.y = 0f;
                    if (to.sqrMagnitude < 100f && to.sqrMagnitude > 0.01f)
                        w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to), 180f * dt);
                }
                wantSpeed = 0f;
                return true;
            }
        }
    }
}
