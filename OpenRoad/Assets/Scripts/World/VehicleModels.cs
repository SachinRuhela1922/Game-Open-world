using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Procedural big vehicles built from a handful of shared materials: an airliner, metro cars
    /// and a motor yacht. Each is built in its root's local frame (nose / bow toward +Z, ground or
    /// waterline at y = 0) and merged into one mesh per material.
    /// </summary>
    public static class VehicleModels
    {
        static Material Paint(Color c) { return BuildingKit.Painted(c); }
        static Material Rubber { get { return MaterialLibrary.Lit("Veh_Rubber", new Color(0.05f, 0.05f, 0.05f), null, 0.1f, 0f); } }
        static Material Chrome { get { return MaterialLibrary.Lit("Veh_Chrome", new Color(0.75f, 0.76f, 0.78f), null, 0.85f, 0.9f); } }
        static Material Glass { get { return MaterialLibrary.Lit("Veh_Glass", new Color(0.06f, 0.09f, 0.13f), null, 0.95f, 0.3f); } }
        static Material LitWindows { get { return MaterialLibrary.Emissive("Veh_Windows", new Color(0.1f, 0.12f, 0.15f), new Color(1.4f, 1.25f, 0.9f), null, null, true, 0.9f); } }
        static Material Gloss(Color c) { return MaterialLibrary.Lit("Veh_Gloss_" + Mathf.RoundToInt(c.r * 99) + "_" + Mathf.RoundToInt(c.g * 99) + "_" + Mathf.RoundToInt(c.b * 99), c, null, 0.8f, 0.1f); }

        // ------------------------------------------------------------------ downloaded models (Sketchfab, CC-BY; see CREDITS_Sketchfab.md)

        public static readonly ModelSpec AirlinerSpec = new ModelSpec("Vehicles/Rides/airliner787", Fit.Length, 48f) { Cull = 0.004f };
        public static readonly ModelSpec MetroSpec = new ModelSpec("Vehicles/Rides/metro_r142", Fit.Length, 19.6f) { Cull = 0.006f };
        public static readonly ModelSpec YachtSpec = new ModelSpec("Vehicles/Rides/yacht_motor", Fit.Length, 26f) { Cull = 0.006f };
        /// <summary>How deep the downloaded yacht's keel sits below the water.</summary>
        public const float YachtDraft = 2.1f;

        /// <summary>A copy of a downloaded model at the parent's origin (null if it is missing, then the procedural one is built).</summary>
        static GameObject FromModel(ModelSpec spec, Transform parent, string name)
        {
            GameObject go = RealisticAssets.Spawn(spec, parent, parent != null ? parent.position : Vector3.zero, parent != null ? parent.rotation : Quaternion.identity);
            if (go == null) return null;
            go.name = name;
            return go;
        }

        static void BoxColliderAt(GameObject go, Vector3 center, Vector3 size)
        {
            var bc = go.AddComponent<BoxCollider>();
            bc.center = center;
            bc.size = size;
        }

        // ------------------------------------------------------------------ airliner

        /// <summary>A twin-engine airliner, about 41 m long, standing on its wheels at y = 0.</summary>
        public static GameObject Airliner(Transform parent, string name, Color livery, bool collider)
        {
            GameObject real = FromModel(AirlinerSpec, parent, name);
            if (real != null)
            {
                if (collider)
                {
                    // fuselage and wings as two boxes, so cars can drive under the wing tips
                    BoxColliderAt(real, new Vector3(0f, 3.6f, 0f), new Vector3(4.6f, 5.2f, 46f));
                    BoxColliderAt(real, new Vector3(0f, 3.4f, 1.8f), new Vector3(40f, 1.4f, 8f));
                    BoxColliderAt(real, new Vector3(0f, 1.6f, 1.2f), new Vector3(18f, 3f, 6f));
                }
                return real;
            }
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var b = new KitBatch(name, root);
            Material white = Gloss(new Color(0.93f, 0.94f, 0.95f));
            Material grey = Gloss(new Color(0.62f, 0.64f, 0.67f));
            Material liv = Gloss(livery);
            Quaternion along = Quaternion.Euler(90f, 0f, 0f);
            const float cy = 3.2f, r = 2.05f;

            b.For(white).AddCylinder(0, new Vector3(0f, cy, -14f), r, 30f, 20, along, false);
            b.For(white).AddSphere(0, new Vector3(0f, cy - 0.15f, 16f), new Vector3(r, r * 0.95f, 4.2f), 18, 10, Quaternion.identity);
            b.For(white).AddCone(0, new Vector3(0f, cy, -14f), r, 7.5f, 20, Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 0f));
            // belly fairing, window band, cockpit, livery cheat line and doors
            b.Box(grey, new Vector3(0f, cy - 1.75f, 0f), new Vector3(2.6f, 0.7f, 12f), Quaternion.identity, 4f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(Glass, new Vector3(s * 1.99f, cy + 0.42f, 1f), new Vector3(0.06f, 0.32f, 27f), Quaternion.identity, 2f);
                b.Box(liv, new Vector3(s * 2.0f, cy - 0.35f, 0f), new Vector3(0.06f, 0.45f, 29f), Quaternion.identity, 2f);
                b.Box(grey, new Vector3(s * 1.98f, cy + 0.05f, 13.2f), new Vector3(0.07f, 1.9f, 0.9f), Quaternion.identity, 1f);
                b.Box(grey, new Vector3(s * 1.98f, cy + 0.05f, -11.5f), new Vector3(0.07f, 1.9f, 0.9f), Quaternion.identity, 1f);
            }
            b.Box(Glass, new Vector3(0f, cy + 1.05f, 17.9f), new Vector3(1.9f, 0.55f, 0.8f), Quaternion.Euler(-28f, 0f, 0f), 1f);

            // wings with engines, tailplane, fin
            for (int s = -1; s <= 1; s += 2)
            {
                float sweep = 27f * s;
                Quaternion wq = Quaternion.Euler(0f, sweep, -5f * s);
                b.Box(white, new Vector3(s * 9.2f, cy - 0.9f, -2.6f), new Vector3(15.5f, 0.45f, 5.2f), wq, 4f);
                b.Box(liv, new Vector3(s * 16.6f, cy + 0.2f, -6.6f), new Vector3(0.3f, 1.8f, 1.6f), Quaternion.Euler(0f, sweep, 0f), 1f); // winglet
                b.For(grey).AddCylinder(0, new Vector3(s * 5.6f, cy - 2.1f, -1.6f), 1.15f, 4.4f, 16, along, true);
                b.For(Rubber).AddCylinder(0, new Vector3(s * 5.6f, cy - 2.1f, 2.7f), 0.95f, 0.12f, 16, along, true);
                b.Box(white, new Vector3(s * 5.6f, cy - 1.3f, -0.2f), new Vector3(0.4f, 1.0f, 3.2f), Quaternion.identity, 1f);
                b.Box(white, new Vector3(s * 3.6f, cy + 0.6f, -17.6f), new Vector3(6.4f, 0.3f, 2.8f), Quaternion.Euler(0f, 30f * s, 0f), 2f);
                // main gear
                b.For(Chrome).AddCylinder(0, new Vector3(s * 2.6f, 0.6f, -1.8f), 0.14f, 1.4f, 8, Quaternion.identity, false);
                for (int k = -1; k <= 1; k += 2)
                    b.For(Rubber).AddCylinder(0, new Vector3(s * 2.6f - 0.45f, 0.6f, -1.8f + k * 0.6f), 0.6f, 0.9f, 14, Quaternion.Euler(0f, 0f, -90f), true);
            }
            b.Box(liv, new Vector3(0f, cy + 4.6f, -17.4f), new Vector3(0.35f, 7.4f, 4.4f), Quaternion.Euler(-32f, 0f, 0f), 3f);
            // nose gear
            b.For(Chrome).AddCylinder(0, new Vector3(0f, 0.45f, 13.4f), 0.12f, 1.4f, 8, Quaternion.identity, false);
            b.For(Rubber).AddCylinder(0, new Vector3(-0.35f, 0.45f, 13.4f), 0.45f, 0.7f, 12, Quaternion.Euler(0f, 0f, -90f), true);
            // navigation / anti-collision lights
            b.Box(MaterialLibrary.Emissive("Veh_NavRed", Color.red, new Color(3f, 0.1f, 0.1f)), new Vector3(-16.8f, cy + 1f, -6.9f), new Vector3(0.25f, 0.25f, 0.25f), Quaternion.identity, 1f);
            b.Box(MaterialLibrary.Emissive("Veh_NavGreen", Color.green, new Color(0.1f, 3f, 0.2f)), new Vector3(16.8f, cy + 1f, -6.9f), new Vector3(0.25f, 0.25f, 0.25f), Quaternion.identity, 1f);

            if (collider)
            {
                b.Collider(new Vector3(0f, cy, 0f), new Vector3(4f, 4.2f, 38f), Quaternion.identity);
                b.Collider(new Vector3(0f, cy - 0.9f, -3f), new Vector3(32f, 0.6f, 5f), Quaternion.identity);
            }
            b.Flush();
            return root.gameObject;
        }

        // ------------------------------------------------------------------ metro car

        /// <summary>One elevated-metro car, 20 m long, wheels on the rails at y = 0. The lead car has a cab nose.</summary>
        public static GameObject MetroCar(Transform parent, string name, bool cabFront, bool cabRear)
        {
            GameObject real = FromModel(MetroSpec, parent, name);
            if (real != null) return real;
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var b = new KitBatch(name, root);
            Material body = Gloss(new Color(0.86f, 0.87f, 0.88f));
            Material stripe = Gloss(new Color(0.85f, 0.18f, 0.12f));
            Material dark = MaterialLibrary.Lit("Veh_Underframe", new Color(0.12f, 0.12f, 0.13f), null, 0.2f, 0.3f);
            const float L = 19.6f, W = 2.9f, H = 3.4f, floor = 1.05f;

            b.Box(body, new Vector3(0f, floor + H * 0.5f, 0f), new Vector3(W, H, L), Quaternion.identity, 4f);
            b.Box(body, new Vector3(0f, floor + H + 0.12f, 0f), new Vector3(W - 0.5f, 0.25f, L - 0.6f), Quaternion.identity, 4f);
            b.Box(dark, new Vector3(0f, floor - 0.35f, 0f), new Vector3(W - 0.3f, 0.7f, L - 1f), Quaternion.identity, 4f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(LitWindows, new Vector3(s * (W * 0.5f + 0.01f), floor + 2.05f, 0f), new Vector3(0.04f, 1.05f, L - 2.4f), Quaternion.identity, 2f);
                b.Box(stripe, new Vector3(s * (W * 0.5f + 0.02f), floor + 0.75f, 0f), new Vector3(0.04f, 0.35f, L), Quaternion.identity, 2f);
                for (int d = -1; d <= 1; d++)
                    b.Box(Glass, new Vector3(s * (W * 0.5f + 0.03f), floor + 1.4f, d * 6.2f), new Vector3(0.04f, 2.2f, 1.5f), Quaternion.identity, 1f);
                // bogies
                for (int k = -1; k <= 1; k += 2)
                {
                    b.Box(dark, new Vector3(0f, 0.45f, k * (L * 0.5f - 3f)), new Vector3(2.2f, 0.5f, 2.8f), Quaternion.identity, 1f);
                    for (int a = -1; a <= 1; a += 2)
                        b.For(dark).AddCylinder(0, new Vector3(s * 0.75f, 0.42f, k * (L * 0.5f - 3f) + a * 0.9f), 0.42f, 0.12f, 12, Quaternion.Euler(0f, 0f, s * -90f), true);
                }
            }
            if (cabFront || cabRear)
                foreach (int end in cabFront && cabRear ? new[] { 1, -1 } : new[] { cabFront ? 1 : -1 })
                {
                    float z = end * (L * 0.5f + 0.7f);
                    Quaternion face = end > 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                    b.Box(stripe, new Vector3(0f, floor + 1.4f, z), new Vector3(W, 2.6f, 1.4f), face * Quaternion.Euler(-12f, 0f, 0f), 2f);
                    b.Box(Glass, new Vector3(0f, floor + 2.75f, z - end * 0.25f), new Vector3(W - 0.3f, 1.1f, 0.9f), face * Quaternion.Euler(-35f, 0f, 0f), 1f);
                    for (int s = -1; s <= 1; s += 2)
                        b.Box(MaterialLibrary.Emissive("Veh_TrainLamp", Color.white, new Color(2.5f, 2.4f, 2f)), new Vector3(s * 0.95f, floor + 0.8f, z + end * 0.72f), new Vector3(0.35f, 0.2f, 0.05f), face, 1f);
                }
            b.Flush();
            return root.gameObject;
        }

        // ------------------------------------------------------------------ motor yacht

        /// <summary>A 26 m motor yacht: lofted V-hull, teak decks, two decks of tinted saloon glass, flybridge, rails. Waterline at y = 0.</summary>
        public static GameObject Yacht(Transform parent, string name)
        {
            GameObject model = FromModel(YachtSpec, parent, name + "_Model");
            if (model != null)
            {
                // the downloaded hull stands on its keel: sink it to its waterline under an empty root
                var yroot = new GameObject(name).transform;
                yroot.SetParent(parent, false);
                model.transform.SetParent(yroot, false);
                model.transform.localPosition = new Vector3(0f, -YachtDraft, 0f);
                model.transform.localRotation = Quaternion.identity;
                return yroot.gameObject;
            }
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var b = new KitBatch(name, root);
            Material hull = Gloss(new Color(0.95f, 0.95f, 0.96f));
            Material navy = Gloss(new Color(0.06f, 0.1f, 0.2f));
            Material teak = BuildingKit.Wood;
            const float L = 26f, B = 3.0f, deck = 2.4f, draft = 1.4f;

            // lofted hull: sections from stern (-L/2) to bow (+L/2)
            var mb = b.For(hull);
            const int N = 14;
            Vector3[] prevRing = null;
            for (int i = 0; i <= N; i++)
            {
                float t = i / (float)N;
                float z = -L * 0.5f + t * L;
                float half = B * (t < 0.65f ? 1f - 0.06f * t : Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.65f) / 0.35f, 2f))) * 0.96f) + 0.02f;
                float sheer = deck + Mathf.Max(0f, t - 0.6f) * 1.6f;
                float keel = -draft * (t < 0.8f ? 1f : Mathf.Lerp(1f, 0.1f, (t - 0.8f) / 0.2f));
                var ring = new[]
                {
                    new Vector3(-half, sheer, z), new Vector3(-half * 0.92f, 0.1f, z), new Vector3(0f, keel, z),
                    new Vector3(half * 0.92f, 0.1f, z), new Vector3(half, sheer, z),
                };
                if (prevRing != null)
                    for (int k = 0; k < 4; k++)
                    {
                        // both windings: the hull reads solid from any side
                        mb.AddQuad(0, ring[k], prevRing[k], prevRing[k + 1], ring[k + 1]);
                        mb.AddQuad(0, ring[k + 1], prevRing[k + 1], prevRing[k], ring[k]);
                    }
                prevRing = ring;
                if (i == 0)
                {
                    // flat transom
                    mb.AddQuad(0, ring[0], ring[4], ring[3], ring[1]);
                    mb.AddQuad(0, ring[1], ring[3], ring[4], ring[0]);
                    mb.AddTriangle(0, ring[1], ring[3], ring[2]);
                    mb.AddTriangle(0, ring[2], ring[3], ring[1]);
                }
            }
            // hull stripe and boot top
            for (int s = -1; s <= 1; s += 2)
                b.Box(navy, new Vector3(s * (B - 0.02f), 1.25f, -1.5f), new Vector3(0.06f, 0.35f, L * 0.62f), Quaternion.Euler(0f, -s * 0.6f, 0f), 2f);
            // main deck, swim platform
            b.Box(teak, new Vector3(0f, deck + 0.05f, -0.5f), new Vector3(B * 2f - 0.2f, 0.12f, L * 0.82f), Quaternion.identity, 2f);
            b.Box(teak, new Vector3(0f, 0.55f, -L * 0.5f - 0.9f), new Vector3(B * 2f - 0.4f, 0.18f, 1.8f), Quaternion.identity, 2f);
            b.Box(teak, new Vector3(0f, deck + 0.05f, L * 0.36f), new Vector3(B * 1.3f, 0.12f, L * 0.2f), Quaternion.identity, 2f);
            // saloon (main deck) and upper deck with tinted glass
            b.Box(hull, new Vector3(0f, deck + 1.35f, -0.5f), new Vector3(B * 2f - 0.9f, 2.6f, 11f), Quaternion.identity, 3f);
            for (int s = -1; s <= 1; s += 2)
                b.Box(Glass, new Vector3(s * (B - 0.44f), deck + 1.55f, -0.5f), new Vector3(0.05f, 1.3f, 10f), Quaternion.identity, 2f);
            b.Box(Glass, new Vector3(0f, deck + 1.6f, 5.05f), new Vector3(B * 2f - 1f, 1.5f, 0.1f), Quaternion.Euler(-25f, 0f, 0f), 2f);
            b.Box(hull, new Vector3(0f, deck + 3.4f, -2f), new Vector3(B * 2f - 1.6f, 1.5f, 7.5f), Quaternion.identity, 3f);
            for (int s = -1; s <= 1; s += 2)
                b.Box(Glass, new Vector3(s * (B - 0.79f), deck + 3.45f, -2f), new Vector3(0.05f, 0.8f, 6.6f), Quaternion.identity, 2f);
            // flybridge: hardtop, helm console, radar arch
            b.Box(hull, new Vector3(0f, deck + 5.4f, -3.2f), new Vector3(B * 2f - 1.4f, 0.18f, 6.2f), Quaternion.identity, 2f);
            for (int s = -1; s <= 1; s += 2)
                b.Box(Chrome, new Vector3(s * (B - 1.0f), deck + 4.7f, -0.8f), new Vector3(0.12f, 1.4f, 0.12f), Quaternion.identity, 1f);
            b.Box(navy, new Vector3(0f, deck + 4.5f, 0.8f), new Vector3(1.6f, 0.9f, 0.7f), Quaternion.identity, 1f);
            b.Box(Chrome, new Vector3(0f, deck + 6.1f, -4.2f), new Vector3(1.4f, 0.25f, 0.4f), Quaternion.identity, 1f);
            // guard rails round the decks
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(Chrome, new Vector3(s * (B - 0.15f), deck + 0.95f, 2f), new Vector3(0.06f, 0.06f, L * 0.62f), Quaternion.identity, 1f);
                for (float z = -8f; z <= 10f; z += 2.2f)
                    b.Box(Chrome, new Vector3(s * (B - 0.15f), deck + 0.5f, z), new Vector3(0.05f, 0.9f, 0.05f), Quaternion.identity, 1f);
            }
            // tender on the swim platform cradle, nav lights
            b.Box(navy, new Vector3(0f, deck + 4.3f, -6.4f), new Vector3(2f, 0.6f, 3.2f), Quaternion.identity, 1f);
            b.Box(MaterialLibrary.Emissive("Veh_NavRed", Color.red, new Color(3f, 0.1f, 0.1f)), new Vector3(-B + 0.2f, deck + 1.1f, 7.5f), new Vector3(0.2f, 0.2f, 0.3f), Quaternion.identity, 1f);
            b.Box(MaterialLibrary.Emissive("Veh_NavGreen", Color.green, new Color(0.1f, 3f, 0.2f)), new Vector3(B - 0.2f, deck + 1.1f, 7.5f), new Vector3(0.2f, 0.2f, 0.3f), Quaternion.identity, 1f);

            b.Collider(new Vector3(0f, 0.6f, 0f), new Vector3(B * 2f, 3.6f, L), Quaternion.identity);
            b.Flush();
            return root.gameObject;
        }
    }
}
