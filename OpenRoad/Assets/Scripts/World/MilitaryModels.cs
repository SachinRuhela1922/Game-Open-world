using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Military hardware built from primitives: a main battle tank (hull, tracks, road wheels, turret,
    /// gun) and a delta-wing fighter jet. One box collider each, on the player-car layer.
    /// </summary>
    public static class MilitaryModels
    {
        public class TankParts
        {
            public GameObject Root;
            public Transform Turret, Gun, Barrel, Muzzle, Mg;
        }

        public class JetParts
        {
            public GameObject Root;
            public Transform Gear, Nose, Exhaust;
            public Light Afterburner;
            public Transform[] Pylons;
        }

        public static readonly Color Olive = new Color(0.30f, 0.34f, 0.20f);
        public static readonly Color DesertTan = new Color(0.62f, 0.54f, 0.38f);
        static readonly Color TrackDark = new Color(0.07f, 0.07f, 0.07f);

        static Transform Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Vector3 euler, Material m, string name = "Part")
        {
            GameObject g = GameObject.CreatePrimitive(type);
            Object.Destroy(g.GetComponent<Collider>());
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            return g.transform;
        }

        static Transform Pivot(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        // ------------------------------------------------------------------ tank (7.6 m long, 3.6 m wide)

        public static TankParts Tank(Transform parent, string name, Color paint)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            Transform t = root.transform;
            Material body = BuildingKit.Painted(paint);
            Material dark = BuildingKit.Painted(Color.Lerp(paint, Color.black, 0.45f));
            Material track = BuildingKit.Painted(TrackDark);
            Material steel = BuildingKit.Steel;

            // hull: lower tub, upper deck, sloped glacis at the front
            Part(t, PrimitiveType.Cube, new Vector3(0f, 0.95f, 0f), new Vector3(2.5f, 0.8f, 6.6f), Vector3.zero, body);
            Part(t, PrimitiveType.Cube, new Vector3(0f, 1.5f, -0.3f), new Vector3(3.5f, 0.35f, 6.2f), Vector3.zero, body);
            Part(t, PrimitiveType.Cube, new Vector3(0f, 1.25f, 3.25f), new Vector3(3.4f, 0.25f, 1.3f), new Vector3(-24f, 0f, 0f), body);
            Part(t, PrimitiveType.Cube, new Vector3(0f, 1.3f, -3.45f), new Vector3(3.4f, 0.7f, 0.25f), Vector3.zero, dark);
            // engine deck grilles and stowage boxes
            for (int k = 0; k < 3; k++) Part(t, PrimitiveType.Cube, new Vector3(0f, 1.69f, -1.9f - k * 0.45f), new Vector3(1.8f, 0.04f, 0.3f), Vector3.zero, dark);
            Part(t, PrimitiveType.Cube, new Vector3(-1.55f, 1.85f, -2.2f), new Vector3(0.4f, 0.35f, 1.6f), Vector3.zero, dark);
            Part(t, PrimitiveType.Cube, new Vector3(1.55f, 1.85f, -2.2f), new Vector3(0.4f, 0.35f, 1.6f), Vector3.zero, dark);
            // tracks with road wheels and side skirts
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 1.5f;
                Part(t, PrimitiveType.Cube, new Vector3(x, 0.55f, 0f), new Vector3(0.75f, 0.9f, 6.9f), Vector3.zero, track);
                Part(t, PrimitiveType.Cylinder, new Vector3(x, 0.6f, 3.35f), new Vector3(0.95f, 0.38f, 0.95f), new Vector3(0f, 0f, 90f), track);
                Part(t, PrimitiveType.Cylinder, new Vector3(x, 0.6f, -3.35f), new Vector3(0.95f, 0.38f, 0.95f), new Vector3(0f, 0f, 90f), track);
                for (int k = 0; k < 6; k++)
                    Part(t, PrimitiveType.Cylinder, new Vector3(x + s * 0.4f, 0.48f, -2.6f + k * 1.04f), new Vector3(0.78f, 0.06f, 0.78f), new Vector3(0f, 0f, 90f), steel);
                Part(t, PrimitiveType.Cube, new Vector3(x + s * 0.12f, 1.12f, 0f), new Vector3(0.55f, 0.42f, 6.4f), Vector3.zero, body);
            }
            // headlights
            Part(t, PrimitiveType.Cube, new Vector3(-1.2f, 1.45f, 3.0f), new Vector3(0.25f, 0.15f, 0.1f), Vector3.zero, BuildingKit.Neon(new Color(1f, 0.95f, 0.8f)));
            Part(t, PrimitiveType.Cube, new Vector3(1.2f, 1.45f, 3.0f), new Vector3(0.25f, 0.15f, 0.1f), Vector3.zero, BuildingKit.Neon(new Color(1f, 0.95f, 0.8f)));

            // turret
            Transform turret = Pivot(t, "Turret", new Vector3(0f, 1.7f, 0.2f));
            Part(turret, PrimitiveType.Cube, new Vector3(0f, 0.42f, -0.2f), new Vector3(2.7f, 0.8f, 3.0f), Vector3.zero, body);
            Part(turret, PrimitiveType.Cube, new Vector3(0f, 0.38f, 1.45f), new Vector3(2.2f, 0.7f, 0.9f), new Vector3(-12f, 0f, 0f), body);
            Part(turret, PrimitiveType.Cube, new Vector3(0f, 0.5f, -2.0f), new Vector3(2.5f, 0.6f, 0.9f), Vector3.zero, dark);   // bustle
            Part(turret, PrimitiveType.Cylinder, new Vector3(0.6f, 0.9f, -0.6f), new Vector3(0.75f, 0.12f, 0.75f), Vector3.zero, dark);  // commander hatch
            Part(turret, PrimitiveType.Cylinder, new Vector3(-0.7f, 0.86f, -0.2f), new Vector3(0.6f, 0.08f, 0.6f), Vector3.zero, dark);
            Part(turret, PrimitiveType.Cylinder, new Vector3(-0.9f, 1.7f, -1.9f), new Vector3(0.03f, 0.9f, 0.03f), Vector3.zero, steel); // antenna
            // smoke launchers
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 3; k++)
                    Part(turret, PrimitiveType.Cylinder, new Vector3(s * 1.25f, 0.75f, 1.0f - k * 0.18f), new Vector3(0.14f, 0.12f, 0.14f), new Vector3(-60f, 0f, 0f), dark);
            // roof machine gun
            Transform mg = Pivot(turret, "MG", new Vector3(0.6f, 1.12f, -0.4f));
            Part(mg, PrimitiveType.Cube, new Vector3(0f, 0f, 0.4f), new Vector3(0.12f, 0.14f, 1.0f), Vector3.zero, steel);

            Transform gun = Pivot(turret, "Gun", new Vector3(0f, 0.45f, 1.7f));
            Part(gun, PrimitiveType.Cube, new Vector3(0f, 0f, 0.15f), new Vector3(0.7f, 0.55f, 0.6f), Vector3.zero, dark);   // mantlet
            Transform barrel = Pivot(gun, "Barrel", Vector3.zero);
            Part(barrel, PrimitiveType.Cylinder, new Vector3(0f, 0f, 2.7f), new Vector3(0.2f, 2.5f, 0.2f), new Vector3(90f, 0f, 0f), steel);
            Part(barrel, PrimitiveType.Cylinder, new Vector3(0f, 0f, 2.6f), new Vector3(0.3f, 0.35f, 0.3f), new Vector3(90f, 0f, 0f), dark);   // fume extractor
            Part(barrel, PrimitiveType.Cylinder, new Vector3(0f, 0f, 5.15f), new Vector3(0.26f, 0.12f, 0.26f), new Vector3(90f, 0f, 0f), dark);  // muzzle brake
            Transform muzzle = Pivot(barrel, "Muzzle", new Vector3(0f, 0f, 5.35f));

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.25f, 0f);
            box.size = new Vector3(3.6f, 2.5f, 7.2f);
            Layers.SetLayerRecursive(root, Layers.PlayerCar);
            return new TankParts { Root = root, Turret = turret, Gun = gun, Barrel = barrel, Muzzle = muzzle, Mg = mg };
        }

        // ------------------------------------------------------------------ fighter jet (16 m long, 10 m span)

        public static JetParts Jet(Transform parent, string name, Color paint)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            Transform t = root.transform;
            Material body = BuildingKit.Painted(paint);
            Material dark = BuildingKit.Painted(Color.Lerp(paint, Color.black, 0.5f));
            Material glass = BuildingKit.DarkGlass;
            Material steel = BuildingKit.Steel;
            const float y = 1.9f;   // fuselage centre above the wheels

            // fuselage: long body, tapering nose, dorsal spine, intakes
            Part(t, PrimitiveType.Capsule, new Vector3(0f, y, -0.6f), new Vector3(1.55f, 6.4f, 1.45f), new Vector3(90f, 0f, 0f), body);
            Transform nose = Part(t, PrimitiveType.Capsule, new Vector3(0f, y + 0.05f, 6.0f), new Vector3(0.9f, 2.2f, 0.85f), new Vector3(90f, 0f, 0f), body);
            Part(t, PrimitiveType.Capsule, new Vector3(0f, y + 0.08f, 7.9f), new Vector3(0.35f, 0.8f, 0.35f), new Vector3(90f, 0f, 0f), dark);   // radome tip
            Part(t, PrimitiveType.Cube, new Vector3(0f, y + 0.6f, -1.5f), new Vector3(0.9f, 0.5f, 6.5f), Vector3.zero, body);
            for (int s = -1; s <= 1; s += 2)
                Part(t, PrimitiveType.Cube, new Vector3(s * 0.95f, y - 0.25f, 1.6f), new Vector3(0.7f, 0.9f, 3.2f), Vector3.zero, dark);
            // canopy
            Part(t, PrimitiveType.Capsule, new Vector3(0f, y + 0.75f, 3.6f), new Vector3(0.85f, 1.5f, 0.8f), new Vector3(90f, 0f, 0f), glass);
            // delta wings (swept slabs) and their tips
            for (int s = -1; s <= 1; s += 2)
            {
                Part(t, PrimitiveType.Cube, new Vector3(s * 2.6f, y - 0.1f, -1.6f), new Vector3(4.6f, 0.16f, 3.6f), new Vector3(0f, s * -32f, 0f), body);
                Part(t, PrimitiveType.Cube, new Vector3(s * 1.9f, y - 0.1f, -2.4f), new Vector3(2.6f, 0.17f, 3.4f), Vector3.zero, body);
                Part(t, PrimitiveType.Cube, new Vector3(s * 4.85f, y - 0.1f, -3.0f), new Vector3(0.2f, 0.2f, 1.6f), Vector3.zero, dark);
                // tailplanes
                Part(t, PrimitiveType.Cube, new Vector3(s * 2.0f, y - 0.05f, -6.3f), new Vector3(2.4f, 0.12f, 1.6f), new Vector3(0f, s * -28f, 0f), body);
                // twin fins, canted out
                Part(t, PrimitiveType.Cube, new Vector3(s * 0.9f, y + 1.35f, -5.6f), new Vector3(0.14f, 2.2f, 2.0f), new Vector3(0f, 0f, s * -18f), body);
            }
            // engine nozzles + afterburner glow
            Material burn = BuildingKit.Neon(new Color(1f, 0.55f, 0.15f));
            Transform exhaust = Pivot(t, "Exhaust", new Vector3(0f, y, -7.4f));
            for (int s = -1; s <= 1; s += 2)
            {
                Part(t, PrimitiveType.Cylinder, new Vector3(s * 0.45f, y, -7.0f), new Vector3(0.75f, 0.45f, 0.75f), new Vector3(90f, 0f, 0f), steel);
                Part(t, PrimitiveType.Cylinder, new Vector3(s * 0.45f, y, -7.47f), new Vector3(0.6f, 0.03f, 0.6f), new Vector3(90f, 0f, 0f), burn);
            }
            var lg = new GameObject("Afterburner");
            lg.transform.SetParent(exhaust, false);
            lg.transform.localPosition = new Vector3(0f, 0f, -1.5f);
            Light ab = lg.AddComponent<Light>();
            ab.type = LightType.Point;
            ab.color = new Color(1f, 0.55f, 0.2f);
            ab.range = 14f;
            ab.intensity = 0f;
            ab.shadows = LightShadows.None;

            // missiles under the wings
            var pylons = new Transform[4];
            for (int k = 0; k < 4; k++)
            {
                float x = (k < 2 ? -1f : 1f) * (k % 2 == 0 ? 2.4f : 3.6f);
                Transform p = Pivot(t, "Pylon" + k, new Vector3(x, y - 0.45f, -1.4f));
                Part(p, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.22f, 1.4f, 0.22f), new Vector3(90f, 0f, 0f), BuildingKit.White);
                Part(p, PrimitiveType.Capsule, new Vector3(0f, 0f, 1.4f), new Vector3(0.22f, 0.25f, 0.22f), new Vector3(90f, 0f, 0f), BuildingKit.Painted(new Color(0.7f, 0.1f, 0.08f)));
                pylons[k] = p;
            }

            // landing gear (retracts in flight)
            Transform gear = Pivot(t, "Gear", Vector3.zero);
            Part(gear, PrimitiveType.Cylinder, new Vector3(0f, 0.95f, 4.8f), new Vector3(0.12f, 0.75f, 0.12f), Vector3.zero, steel);
            Part(gear, PrimitiveType.Cylinder, new Vector3(0f, 0.32f, 4.8f), new Vector3(0.6f, 0.12f, 0.6f), new Vector3(0f, 0f, 90f), BuildingKit.Painted(TrackDark));
            for (int s = -1; s <= 1; s += 2)
            {
                Part(gear, PrimitiveType.Cylinder, new Vector3(s * 1.6f, 0.95f, -2.2f), new Vector3(0.14f, 0.75f, 0.14f), Vector3.zero, steel);
                Part(gear, PrimitiveType.Cylinder, new Vector3(s * 1.6f, 0.38f, -2.2f), new Vector3(0.75f, 0.15f, 0.75f), new Vector3(0f, 0f, 90f), BuildingKit.Painted(TrackDark));
            }

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, y, 0f);
            box.size = new Vector3(4f, 2.4f, 16f);
            Layers.SetLayerRecursive(root, Layers.PlayerCar);
            return new JetParts { Root = root, Gear = gear, Nose = nose, Exhaust = exhaust, Afterburner = ab, Pylons = pylons };
        }

        /// <summary>Tints every material of a loaded model (the army helicopter's olive drab).</summary>
        public static void Tint(GameObject model, Color c)
        {
            if (model == null) return;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.ToLowerInvariant();
                    if (n.Contains("glass") || n.Contains("window")) continue;
                    var m = new Material(mats[i]) { name = mats[i].name + " (army)" };
                    foreach (string p in new[] { "baseColorFactor", "_BaseColor", "_Color" })
                        if (m.HasProperty(p)) m.SetColor(p, c);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }
    }
}
