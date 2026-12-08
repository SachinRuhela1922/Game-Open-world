using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Collects procedural geometry for one area into a single mesh with one sub-mesh per material
    /// (a handful of draw calls for a whole block), plus plain box colliders.
    /// </summary>
    public class KitBatch
    {
        readonly Dictionary<Material, MeshBuilder> parts = new Dictionary<Material, MeshBuilder>();
        readonly List<Material> order = new List<Material>();
        readonly Transform colliderRoot;
        public readonly Transform Parent;
        readonly string name;
        public bool CastShadows = true;

        public KitBatch(string name, Transform parent)
        {
            this.name = name;
            Parent = parent;
            var cr = new GameObject(name + "_Colliders");
            cr.transform.SetParent(parent, false);
            colliderRoot = cr.transform;
        }

        public MeshBuilder For(Material m)
        {
            MeshBuilder mb;
            if (!parts.TryGetValue(m, out mb))
            {
                mb = new MeshBuilder(1);
                parts[m] = mb;
                order.Add(m);
            }
            return mb;
        }

        public void Box(Material m, Vector3 center, Vector3 size, Quaternion rot, float uvScale = 3f, bool bottom = false)
        {
            For(m).AddBox(0, center, size, rot, uvScale, -1, bottom);
        }

        public void Collider(Vector3 center, Vector3 size, Quaternion rot)
        {
            var go = new GameObject("C");
            go.transform.SetParent(colliderRoot, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rot;
            go.AddComponent<BoxCollider>().size = size;
            go.layer = Layers.Default;
        }

        /// <summary>A solid box: drawn and collidable.</summary>
        public void Solid(Material m, Vector3 center, Vector3 size, Quaternion rot, float uvScale = 3f, bool bottom = false)
        {
            Box(m, center, size, rot, uvScale, bottom);
            Collider(center, size, rot);
        }

        public GameObject Flush()
        {
            if (order.Count == 0) return null;
            var combine = new List<CombineInstance>();
            var mats = new List<Material>();
            int verts = 0;
            foreach (Material m in order)
            {
                MeshBuilder mb = parts[m];
                if (mb.IsEmpty) continue;
                verts += mb.VertexCount;
                combine.Add(new CombineInstance { mesh = mb.ToMesh(name + "_" + m.name), transform = Matrix4x4.identity });
                mats.Add(m);
            }
            if (combine.Count == 0) return null;
            var mesh = new Mesh { name = name };
            if (verts > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.CombineMeshes(combine.ToArray(), false, false);
            mesh.RecalculateBounds();
            foreach (CombineInstance ci in combine) Object.Destroy(ci.mesh);

            var go = new GameObject(name);
            go.transform.SetParent(Parent, false);
            go.layer = Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats.ToArray();
            mr.shadowCastingMode = CastShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            parts.Clear();
            order.Clear();
            return go;
        }
    }

    /// <summary>
    /// Procedural buildings and street furniture for what the imported models don't cover:
    /// warehouses, factories, shipping containers, cranes, motels, fuel stations, cabins,
    /// police stations, hospitals, parking garages, piers, rail lines, palms and cacti.
    /// Everything is built on a local frame: 'origin' on the ground, 'rot' turns +Z to face the street.
    /// </summary>
    public static partial class BuildingKit
    {
        // ------------------------------------------------------------------ materials
        static Material M(string key, Color c, Texture t, float smooth = 0.12f, float metal = 0f) { return MaterialLibrary.Lit("Kit_" + key, c, t, smooth, metal); }

        public static Material Concrete { get { return M("Concrete", new Color(0.82f, 0.81f, 0.79f), TextureFactory.Concrete(), 0.1f); } }
        public static Material Asphalt { get { return M("Asphalt", new Color(0.75f, 0.75f, 0.76f), TextureFactory.Asphalt(), 0.15f); } }
        public static Material RoofFlat { get { return M("RoofFlat", Color.white, TextureFactory.FlatRoof(), 0.1f); } }
        public static Material Steel { get { return M("Steel", new Color(0.32f, 0.34f, 0.37f), null, 0.45f, 0.6f); } }
        public static Material Yellow { get { return M("Yellow", new Color(0.95f, 0.72f, 0.08f), null, 0.35f, 0.2f); } }
        public static Material White { get { return M("White", new Color(0.92f, 0.92f, 0.9f), null, 0.2f); } }
        public static Material DarkGlass { get { return M("DarkGlass", new Color(0.12f, 0.16f, 0.22f), null, 0.85f, 0.3f); } }
        public static Material Wood { get { return M("Planks", Color.white, TextureFactory.WoodPlanks(), 0.15f); } }
        public static Material LogWall { get { return M("Logs", Color.white, TextureFactory.Logs(), 0.1f); } }
        public static Material Brick { get { return M("Brick", Color.white, TextureFactory.Brick(), 0.08f); } }
        public static Material Tiles { get { return M("RoofTiles", new Color(0.62f, 0.27f, 0.18f), TextureFactory.RoofTiles(), 0.15f); } }
        public static Material DarkRoof { get { return M("DarkRoof", new Color(0.30f, 0.30f, 0.33f), TextureFactory.RoofTiles(), 0.12f); } }
        public static Material Pool { get { return M("Pool", new Color(0.15f, 0.55f, 0.75f), null, 0.92f); } }
        public static Material Sand { get { return M("SandGround", Color.white, TextureFactory.Sand(), 0.05f); } }
        public static Material Dirt { get { return M("Dirt", new Color(0.85f, 0.8f, 0.72f), TextureFactory.Gravel(), 0.05f); } }
        public static Material Lawn { get { return M("Lawn", new Color(0.62f, 0.75f, 0.5f), TextureFactory.Grass(), 0.04f); } }
        public static Material Sidewalk { get { return M("Sidewalk", new Color(0.8f, 0.79f, 0.76f), TextureFactory.Sidewalk(), 0.12f); } }
        public static Material Rail { get { return M("Rail", new Color(0.42f, 0.36f, 0.30f), null, 0.5f, 0.6f); } }
        public static Material PalmBark { get { return M("PalmBark", Color.white, TextureFactory.PalmBark(), 0.05f); } }
        public static Material CactusMat { get { return M("Cactus", Color.white, TextureFactory.Cactus(), 0.15f); } }
        public static Material DryBush { get { return M("DryBush", new Color(0.55f, 0.48f, 0.30f), TextureFactory.Soil(), 0.02f); } }
        public static Material Conifer { get { return M("Conifer", new Color(0.30f, 0.45f, 0.26f), TextureFactory.Grass(), 0.02f); } }
        public static Material Bark { get { return M("Bark", new Color(0.45f, 0.33f, 0.24f), TextureFactory.Soil(), 0.02f); } }

        public static Material Corrugated(Color tint) { return M("Corr_" + ColorKey(tint), tint, TextureFactory.Corrugated(), 0.25f, 0.15f); }
        public static Material Stucco(Color tint) { return M("Stucco_" + ColorKey(tint), tint, TextureFactory.Stucco(), 0.08f); }
        public static Material Painted(Color tint) { return M("Paint_" + ColorKey(tint), tint, null, 0.3f); }

        /// <summary>Glass-and-concrete office/apartment facade whose windows light up at night.</summary>
        public static Material Facade(int variant)
        {
            return MaterialLibrary.Emissive("Kit_Facade" + variant, Color.white, MaterialLibrary.NightWindowColor,
                TextureFactory.FacadeAlbedo(variant), TextureFactory.FacadeEmission(variant), true, 0.35f);
        }

        public static Material Neon(Color c)
        {
            return MaterialLibrary.Emissive("Kit_Neon_" + ColorKey(c), c, c * 2.6f, null, null, false, 0.4f);
        }

        static Material palmFrond;
        public static Material PalmFrond
        {
            get
            {
                if (palmFrond != null) return palmFrond;
                Material baseMat = Resources.Load<Material>("Materials/OWD_Foliage");
                Shader sh = Shader.Find("OpenWorldDriver/FoliageCutout");
                palmFrond = baseMat != null ? new Material(baseMat) : (sh != null ? new Material(sh) : new Material(Shader.Find("Standard")));
                palmFrond.name = "Kit_PalmFrond";
                palmFrond.mainTexture = TextureFactory.PalmFrond();
                palmFrond.color = Color.white;
                if (palmFrond.HasProperty("_Cutoff")) palmFrond.SetFloat("_Cutoff", 0.45f);
                if (palmFrond.HasProperty("_SwayHeight")) palmFrond.SetFloat("_SwayHeight", 9f);
                if (palmFrond.HasProperty("_Glossiness")) palmFrond.SetFloat("_Glossiness", 0.1f);
                palmFrond.enableInstancing = true;
                return palmFrond;
            }
        }

        static string ColorKey(Color c)
        {
            return Mathf.RoundToInt(c.r * 99f) + "_" + Mathf.RoundToInt(c.g * 99f) + "_" + Mathf.RoundToInt(c.b * 99f);
        }

        public static readonly Color[] ContainerColors =
        {
            new Color(0.70f, 0.16f, 0.12f), new Color(0.13f, 0.28f, 0.58f), new Color(0.16f, 0.45f, 0.24f), new Color(0.88f, 0.45f, 0.10f),
            new Color(0.55f, 0.56f, 0.58f), new Color(0.86f, 0.84f, 0.80f), new Color(0.45f, 0.18f, 0.40f), new Color(0.12f, 0.50f, 0.55f),
        };

        public static readonly Color[] WarmWalls =
        {
            new Color(0.93f, 0.86f, 0.72f), new Color(0.86f, 0.62f, 0.46f), new Color(0.95f, 0.93f, 0.88f), new Color(0.80f, 0.70f, 0.55f),
            new Color(0.94f, 0.80f, 0.62f), new Color(0.72f, 0.48f, 0.36f),
        };

        public static readonly Color[] PastelWalls =
        {
            new Color(0.98f, 0.82f, 0.78f), new Color(0.75f, 0.90f, 0.92f), new Color(0.97f, 0.95f, 0.80f), new Color(0.85f, 0.95f, 0.82f),
            new Color(0.98f, 0.98f, 0.96f), new Color(0.90f, 0.82f, 0.95f),
        };

        static Vector3 L(Vector3 origin, Quaternion rot, float x, float y, float z) { return origin + rot * new Vector3(x, y, z); }

        // ------------------------------------------------------------------ signs

        static Font font;
        static Material signMat;
        /// <summary>Big lettering on a building (TextMesh, lit at night by its own colour).</summary>
        public static void Sign(Transform parent, string text, Vector3 pos, Quaternion facing, float height, Color color)
        {
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            if (font == null) return;
            var go = new GameObject("Sign_" + text);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = facing * Quaternion.Euler(0f, 180f, 0f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = height / 6.4f; // TextMesh line height is about fontSize * characterSize / 10
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            var mr = go.GetComponent<MeshRenderer>();
            if (signMat == null)
            {
                // The font's own GUI/Text material ignores depth (letters show through walls); test it like a normal object
                Shader sh = Resources.Load<Shader>("Shaders/OWD_SignText");
                signMat = sh != null ? new Material(sh) : new Material(font.material);
                signMat.name = "Kit_SignText";
                signMat.mainTexture = font.material.mainTexture;
                Font.textureRebuilt += f => { if (f == font && signMat != null) signMat.mainTexture = f.material.mainTexture; };
            }
            mr.sharedMaterial = signMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ industrial

        /// <summary>Sheet-metal warehouse with a low pitched roof, roller doors on the street side and a loading dock.</summary>
        public static void Warehouse(KitBatch b, Vector3 o, Quaternion rot, float w, float d, float h, Color wall, System.Random rng)
        {
            Material wallM = Corrugated(wall);
            b.Solid(wallM, L(o, rot, 0f, h * 0.5f, 0f), new Vector3(w, h, d), rot, 4f);
            // pitched roof
            b.For(Corrugated(new Color(0.55f, 0.57f, 0.6f))).AddGableRoof(0, L(o, rot, 0f, h, 0f), w + 0.6f, d + 0.6f, Mathf.Min(4f, d * 0.12f), rot * Quaternion.Euler(0f, 0f, 0f), -1);
            // roller doors and a dock apron on the front (+Z)
            int doors = Mathf.Clamp(Mathf.FloorToInt(w / 9f), 1, 6);
            for (int i = 0; i < doors; i++)
            {
                float x = -w * 0.5f + (i + 0.5f) * (w / doors);
                b.Box(Steel, L(o, rot, x, 2.4f, d * 0.5f + 0.05f), new Vector3(4.2f, 4.8f, 0.12f), rot, 1f);
                b.Box(Yellow, L(o, rot, x, 5.0f, d * 0.5f + 0.1f), new Vector3(4.6f, 0.25f, 0.2f), rot, 1f);
            }
            b.Solid(Concrete, L(o, rot, 0f, 0.6f, d * 0.5f + 2f), new Vector3(w, 1.2f, 4f), rot, 3f);
            // side door + office windows strip
            b.Box(Facade(1), L(o, rot, w * 0.5f + 0.06f, h * 0.55f, d * 0.2f), new Vector3(0.1f, h * 0.35f, d * 0.4f), rot, 6f);
        }

        /// <summary>Factory hall with an office block, chimneys, tanks and pipes.</summary>
        public static void Factory(KitBatch b, Transform signParent, Vector3 o, Quaternion rot, float w, float d, System.Random rng)
        {
            float h = 12f + (float)rng.NextDouble() * 6f;
            bool brick = rng.NextDouble() < 0.5;
            Material hall = brick ? Brick : Corrugated(new Color(0.62f, 0.64f, 0.66f));
            b.Solid(hall, L(o, rot, 0f, h * 0.5f, -d * 0.1f), new Vector3(w, h, d * 0.8f), rot, 4f);
            // saw-tooth roof
            int teeth = Mathf.Max(2, Mathf.FloorToInt(w / 10f));
            for (int i = 0; i < teeth; i++)
            {
                float x = -w * 0.5f + (i + 0.5f) * (w / teeth);
                b.For(DarkRoof).AddGableRoof(0, L(o, rot, x, h, -d * 0.1f), d * 0.8f, w / teeth, 3f, rot * Quaternion.Euler(0f, 90f, 0f));
            }
            // office block in front
            float ow = Mathf.Min(w * 0.45f, 26f);
            b.Solid(Facade(1), L(o, rot, -w * 0.5f + ow * 0.5f, 5f, d * 0.3f + 0.5f), new Vector3(ow, 10f, d * 0.2f), rot, 6f);
            b.Box(RoofFlat, L(o, rot, -w * 0.5f + ow * 0.5f, 10.05f, d * 0.3f + 0.5f), new Vector3(ow, 0.1f, d * 0.2f), rot, 4f);
            // chimneys
            int chimneys = 1 + rng.Next(3);
            for (int i = 0; i < chimneys; i++)
            {
                Vector3 p = L(o, rot, w * 0.5f - 6f - i * 7f, 0f, -d * 0.4f + 4f);
                float ch = 28f + (float)rng.NextDouble() * 18f;
                b.For(Brick).AddCylinder(0, p, 2.2f, ch, 14, Quaternion.identity, false);
                b.For(Painted(new Color(0.75f, 0.12f, 0.1f))).AddCylinder(0, p + Vector3.up * (ch - 3f), 2.3f, 1.4f, 14, Quaternion.identity, false);
                b.Collider(p + Vector3.up * ch * 0.5f, new Vector3(4f, ch, 4f), Quaternion.identity);
            }
            // storage tanks and a pipe rack along the side
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = L(o, rot, w * 0.5f - 5f, 0f, d * 0.25f + i * 8f - 4f);
                if (d < 40f && i > 0) break;
                b.For(White).AddCylinder(0, p, 3.2f, 9f, 16, Quaternion.identity, true);
                b.Collider(p + Vector3.up * 4.5f, new Vector3(6.2f, 9f, 6.2f), Quaternion.identity);
            }
            b.Box(Steel, L(o, rot, 0f, 6.5f, d * 0.3f + 4f), new Vector3(w * 0.8f, 0.6f, 0.6f), rot, 2f);
            b.Box(Steel, L(o, rot, 0f, 7.2f, d * 0.3f + 4f), new Vector3(w * 0.8f, 0.4f, 0.4f), rot, 2f);
            for (float x = -w * 0.4f; x <= w * 0.4f; x += 8f)
                b.Box(Steel, L(o, rot, x, 3.4f, d * 0.3f + 4f), new Vector3(0.3f, 6.8f, 0.3f), rot, 2f);
        }

        /// <summary>A 40 ft shipping container (local frame: length along X).</summary>
        public static void Container(KitBatch b, Vector3 baseCenter, Quaternion rot, Color c, bool collider)
        {
            var size = new Vector3(12.19f, 2.59f, 2.44f);
            Vector3 center = baseCenter + Vector3.up * size.y * 0.5f;
            b.Box(Corrugated(c), center, size, rot, 2.6f);
            // door end frame
            b.Box(Steel, center + rot * new Vector3(size.x * 0.5f + 0.02f, 0f, 0f), new Vector3(0.05f, size.y - 0.1f, size.z - 0.1f), rot, 1f);
            if (collider) b.Collider(center, size, rot);
        }

        public static void ContainerStack(KitBatch b, Vector3 o, Quaternion rot, int high, System.Random rng)
        {
            for (int k = 0; k < high; k++)
                Container(b, o + Vector3.up * (k * 2.6f), rot * Quaternion.Euler(0f, rng.NextDouble() < 0.1 ? 1.5f : 0f, 0f), ContainerColors[rng.Next(ContainerColors.Length)], false);
            b.Collider(o + Vector3.up * (high * 2.6f * 0.5f), new Vector3(12.19f, high * 2.6f, 2.44f), rot);
        }

        /// <summary>Ship-to-shore gantry crane (local +Z points out over the water).</summary>
        public static void GantryCrane(KitBatch b, Vector3 o, Quaternion rot)
        {
            float span = 22f, legH = 34f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 p = L(o, rot, sx * 8f, legH * 0.5f, sz * span * 0.5f);
                    b.Box(Yellow, p, new Vector3(1.6f, legH, 1.6f), rot, 2f);
                    b.Collider(p, new Vector3(1.6f, legH, 1.6f), rot);
                }
            b.Box(Yellow, L(o, rot, -8f, legH, 0f), new Vector3(1.4f, 1.6f, span + 2f), rot, 2f);
            b.Box(Yellow, L(o, rot, 8f, legH, 0f), new Vector3(1.4f, 1.6f, span + 2f), rot, 2f);
            b.Box(Yellow, L(o, rot, 0f, legH + 4f, 8f), new Vector3(3f, 2.4f, 70f), rot, 2f); // boom out over the water
            b.Box(Steel, L(o, rot, 0f, legH + 1f, 20f), new Vector3(5f, 3.5f, 6f), rot, 2f);    // trolley
            b.Box(Yellow, L(o, rot, 0f, legH + 9f, -6f), new Vector3(2f, 10f, 2f), rot, 2f);
            b.Box(White, L(o, rot, 0f, legH + 2.5f, -14f), new Vector3(6f, 4f, 8f), rot, 2f);  // machinery house
        }

        /// <summary>Tower crane over a construction site.</summary>
        public static void TowerCrane(KitBatch b, Vector3 o, float yaw)
        {
            float h = 48f;
            Quaternion r = Quaternion.Euler(0f, yaw, 0f);
            b.Box(Yellow, o + Vector3.up * h * 0.5f, new Vector3(1.8f, h, 1.8f), r, 2f);
            b.Collider(o + Vector3.up * h * 0.5f, new Vector3(1.8f, h, 1.8f), r);
            b.Box(Yellow, o + Vector3.up * (h + 0.8f) + r * new Vector3(0f, 0f, 14f), new Vector3(1.2f, 1.4f, 50f), r, 2f);
            b.Box(Concrete, o + Vector3.up * (h + 0.4f) + r * new Vector3(0f, 0f, -12f), new Vector3(3f, 2.5f, 5f), r, 2f);
            b.Box(White, o + Vector3.up * (h - 1.5f), new Vector3(2.6f, 2.4f, 2.6f), r, 2f);
        }

        /// <summary>Concrete frame of a building under construction, with a tower crane.</summary>
        public static void ConstructionSite(KitBatch b, Vector3 o, Quaternion rot, float w, float d, System.Random rng)
        {
            int floors = 3 + rng.Next(5);
            float fh = 3.4f;
            float bw = w * 0.7f, bd = d * 0.6f;
            for (int f = 0; f <= floors; f++)
            {
                if (f > 0) b.Solid(Concrete, L(o, rot, 0f, f * fh, 0f), new Vector3(bw, 0.3f, bd), rot, 4f);
                if (f == floors) break;
                for (float x = -bw * 0.5f + 0.4f; x <= bw * 0.5f; x += bw / 4f)
                    for (float z = -bd * 0.5f + 0.4f; z <= bd * 0.5f; z += bd / 3f)
                        b.Box(Concrete, L(o, rot, x, f * fh + fh * 0.5f, z), new Vector3(0.5f, fh, 0.5f), rot, 2f);
            }
            b.Solid(Concrete, L(o, rot, bw * 0.3f, floors * fh * 0.5f, 0f), new Vector3(5f, floors * fh, 5f), rot, 3f); // lift core
            TowerCrane(b, L(o, rot, -bw * 0.5f - 4f, 0f, bd * 0.5f + 3f), rng.Next(360));
            // site hoarding
            b.Box(Painted(new Color(0.85f, 0.85f, 0.82f)), L(o, rot, 0f, 1.2f, d * 0.5f - 1f), new Vector3(w - 2f, 2.4f, 0.1f), rot, 3f);
        }

        /// <summary>A short freight rail line with sleepers and a few wagons (along local X).</summary>
        public static void RailLine(KitBatch b, Vector3 a, Vector3 c, System.Random rng)
        {
            Vector3 dir = c - a;
            dir.y = 0f;
            float len = dir.magnitude;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Vector3 mid = (a + c) * 0.5f;
            b.Box(Dirt, mid + Vector3.up * 0.15f, new Vector3(4.2f, 0.3f, len), rot, 3f);
            b.Box(Rail, mid + rot * new Vector3(-0.72f, 0.42f, 0f), new Vector3(0.08f, 0.14f, len), rot, 2f);
            b.Box(Rail, mid + rot * new Vector3(0.72f, 0.42f, 0f), new Vector3(0.08f, 0.14f, len), rot, 2f);
            for (float t = 0.5f; t < len; t += 0.9f)
                b.Box(Wood, a + rot * new Vector3(0f, 0.33f, t), new Vector3(2.4f, 0.14f, 0.22f), rot, 1f);
            // a parked freight train: container wagons
            float cur = len * 0.15f;
            int wagons = 3 + rng.Next(5);
            for (int i = 0; i < wagons && cur < len - 14f; i++, cur += 14f)
            {
                Vector3 p = a + rot * new Vector3(0f, 0.5f, cur + 7f);
                b.Box(Steel, p + Vector3.up * 0.6f, new Vector3(2.6f, 0.5f, 13.5f), rot, 2f);
                Container(b, p + Vector3.up * 0.85f, rot * Quaternion.Euler(0f, 90f, 0f), ContainerColors[rng.Next(ContainerColors.Length)], false);
                b.Collider(p + Vector3.up * 2.2f, new Vector3(2.6f, 3.4f, 13.5f), rot);
            }
        }

        // ------------------------------------------------------------------ roadside & town

        /// <summary>Fuel station: canopy over pumps, a shop and a price sign. +Z faces the street.</summary>
        public static void FuelStation(KitBatch b, Transform signParent, Vector3 o, Quaternion rot, Color brand)
        {
            // apron
            b.Box(Concrete, L(o, rot, 0f, 0.08f, 2f), new Vector3(34f, 0.16f, 30f), rot, 4f, true);
            // canopy on 6 posts
            for (int i = -1; i <= 1; i++)
                for (int k = 0; k <= 1; k++)
                {
                    Vector3 p = L(o, rot, i * 9f, 2.7f, 6f + k * 9f);
                    b.Box(White, p, new Vector3(0.5f, 5.4f, 0.5f), rot, 2f);
                    b.Collider(p, new Vector3(0.5f, 5.4f, 0.5f), rot);
                }
            b.Box(White, L(o, rot, 0f, 5.6f, 10.5f), new Vector3(24f, 0.6f, 14f), rot, 3f);
            b.Box(Painted(brand), L(o, rot, 0f, 6.2f, 10.5f), new Vector3(24.2f, 0.7f, 14.2f), rot, 3f);
            b.Box(Neon(new Color(1f, 0.95f, 0.85f)), L(o, rot, 0f, 5.25f, 10.5f), new Vector3(20f, 0.05f, 10f), rot, 3f);
            // pump islands
            for (int i = -1; i <= 1; i++)
            {
                Vector3 p = L(o, rot, i * 9f, 0.25f, 10.5f);
                b.Box(Concrete, p, new Vector3(1.4f, 0.3f, 5f), rot, 2f);
                b.Solid(Painted(brand), p + Vector3.up * 1.0f, new Vector3(0.8f, 1.7f, 1.1f), rot, 1f);
            }
            // shop at the back
            b.Solid(Stucco(new Color(0.95f, 0.95f, 0.93f)), L(o, rot, 0f, 2.2f, -9f), new Vector3(18f, 4.4f, 9f), rot, 3f);
            b.Box(DarkGlass, L(o, rot, 0f, 1.7f, -4.45f), new Vector3(12f, 2.6f, 0.1f), rot, 3f);
            b.Box(RoofFlat, L(o, rot, 0f, 4.45f, -9f), new Vector3(18.4f, 0.1f, 9.4f), rot, 3f);
            // price pylon at the kerb
            Vector3 pyl = L(o, rot, 14f, 0f, 15.5f);
            b.Solid(Painted(brand), pyl + Vector3.up * 3.5f, new Vector3(1.6f, 7f, 0.5f), rot, 1f);
            Sign(signParent, "FUEL", L(o, rot, 0f, 7.2f, 17.6f), rot, 1.3f, Color.white);
        }

        /// <summary>Two-storey roadside motel: rooms with doors along a balcony, an office and a pool.</summary>
        public static void Motel(KitBatch b, Transform signParent, Vector3 o, Quaternion rot, float w, Color wall, System.Random rng)
        {
            float d = 10f, h = 6.6f;
            Material wallM = Stucco(wall);
            Vector3 c = L(o, rot, 0f, h * 0.5f, -8f);
            b.Solid(wallM, c, new Vector3(w, h, d), rot, 3f);
            b.Box(Tiles, L(o, rot, 0f, h + 0.1f, -8f), new Vector3(w + 0.6f, 0.2f, d + 0.6f), rot, 3f);
            // balcony and walkway
            b.Solid(Concrete, L(o, rot, 0f, 3.2f, -8f + d * 0.5f + 1.2f), new Vector3(w, 0.25f, 2.4f), rot, 3f);
            b.Box(Steel, L(o, rot, 0f, 4.2f, -8f + d * 0.5f + 2.35f), new Vector3(w, 0.08f, 0.08f), rot, 2f);
            for (float x = -w * 0.5f + 1f; x < w * 0.5f; x += 4f)
            {
                b.Box(Painted(new Color(0.22f, 0.32f, 0.45f)), L(o, rot, x, 1.1f, -8f + d * 0.5f + 0.05f), new Vector3(1f, 2.1f, 0.08f), rot, 1f);
                b.Box(Painted(new Color(0.22f, 0.32f, 0.45f)), L(o, rot, x, 4.4f, -8f + d * 0.5f + 0.05f), new Vector3(1f, 2.1f, 0.08f), rot, 1f);
                b.Box(DarkGlass, L(o, rot, x + 1.8f, 1.5f, -8f + d * 0.5f + 0.05f), new Vector3(1.4f, 1.1f, 0.06f), rot, 1f);
                b.Box(DarkGlass, L(o, rot, x + 1.8f, 4.8f, -8f + d * 0.5f + 0.05f), new Vector3(1.4f, 1.1f, 0.06f), rot, 1f);
                b.Box(Steel, L(o, rot, x, 3.75f, -8f + d * 0.5f + 2.35f), new Vector3(0.08f, 1.0f, 0.08f), rot, 1f);
            }
            // pool in the forecourt
            b.Box(Concrete, L(o, rot, w * 0.25f, 0.1f, 4f), new Vector3(14f, 0.2f, 8f), rot, 3f);
            b.Box(Pool, L(o, rot, w * 0.25f, 0.21f, 4f), new Vector3(12f, 0.05f, 6f), rot, 3f);
            // sign
            Vector3 pole = L(o, rot, -w * 0.5f + 3f, 0f, 9f);
            b.Solid(Steel, pole + Vector3.up * 4f, new Vector3(0.4f, 8f, 0.4f), rot, 1f);
            b.Box(Painted(new Color(0.1f, 0.1f, 0.12f)), pole + Vector3.up * 8.5f, new Vector3(5.6f, 1.8f, 0.3f), rot, 1f);
            Sign(signParent, "MOTEL", pole + Vector3.up * 8.5f + rot * new Vector3(0f, 0f, 0.2f), rot, 1.2f, new Color(1f, 0.25f, 0.35f));
        }

        /// <summary>Flat-roofed adobe / stucco house (desert towns).</summary>
        public static void Adobe(KitBatch b, Vector3 o, Quaternion rot, float w, float d, Color wall, System.Random rng)
        {
            float h = 3.6f + (rng.NextDouble() < 0.3 ? 3.2f : 0f);
            Material m = Stucco(wall);
            b.Solid(m, L(o, rot, 0f, h * 0.5f, 0f), new Vector3(w, h, d), rot, 3f);
            b.Box(m, L(o, rot, 0f, h + 0.3f, 0f), new Vector3(w + 0.3f, 0.6f, d + 0.3f), rot, 3f); // parapet
            b.Box(RoofFlat, L(o, rot, 0f, h + 0.02f, 0f), new Vector3(w - 0.2f, 0.1f, d - 0.2f), rot, 3f);
            b.Box(Wood, L(o, rot, 0f, 1.1f, d * 0.5f + 0.04f), new Vector3(1.1f, 2.2f, 0.08f), rot, 1f);
            for (int i = -1; i <= 1; i += 2)
                b.Box(DarkGlass, L(o, rot, i * w * 0.28f, 1.7f, d * 0.5f + 0.04f), new Vector3(1.3f, 1.1f, 0.06f), rot, 1f);
            // roof beams poking out
            for (float x = -w * 0.4f; x <= w * 0.4f; x += 1.4f)
                b.Box(Wood, L(o, rot, x, h - 0.4f, d * 0.5f + 0.3f), new Vector3(0.2f, 0.2f, 0.7f), rot, 1f);
            Services.RegisterHouse(L(o, rot, 0f, 0.1f, d * 0.5f + 1.3f), rot);
        }

        /// <summary>Log cabin with a gable roof, chimney and porch (forest towns).</summary>
        public static void Cabin(KitBatch b, Vector3 o, Quaternion rot, float w, float d, System.Random rng)
        {
            float h = 3.3f;
            b.Solid(LogWall, L(o, rot, 0f, h * 0.5f + 0.4f, 0f), new Vector3(w, h, d), rot, 3f);
            b.Box(Concrete, L(o, rot, 0f, 0.2f, 0f), new Vector3(w + 0.3f, 0.4f, d + 0.3f), rot, 3f);
            b.For(rng.NextDouble() < 0.5 ? DarkRoof : Tiles).AddGableRoof(0, L(o, rot, 0f, h + 0.4f, 0f), w + 1.2f, d + 1.4f, 2.6f, rot, -1);
            // porch
            b.Solid(Wood, L(o, rot, 0f, 0.5f, d * 0.5f + 1.3f), new Vector3(w * 0.8f, 0.2f, 2.6f), rot, 2f);
            for (int i = -1; i <= 1; i += 2)
                b.Box(Wood, L(o, rot, i * w * 0.38f, 1.9f, d * 0.5f + 2.4f), new Vector3(0.22f, 2.8f, 0.22f), rot, 1f);
            b.Box(Wood, L(o, rot, 0f, 3.35f, d * 0.5f + 1.3f), new Vector3(w * 0.85f, 0.15f, 2.8f), rot, 2f);
            b.Box(Wood, L(o, rot, 0f, 1.5f, d * 0.5f + 0.04f), new Vector3(1f, 2.1f, 0.08f), rot, 1f);
            b.Box(DarkGlass, L(o, rot, w * 0.28f, 2.1f, d * 0.5f + 0.04f), new Vector3(1.2f, 1f, 0.06f), rot, 1f);
            b.Box(DarkGlass, L(o, rot, -w * 0.28f, 2.1f, d * 0.5f + 0.04f), new Vector3(1.2f, 1f, 0.06f), rot, 1f);
            // stone chimney
            b.Solid(Concrete, L(o, rot, w * 0.5f - 0.6f, 3.6f, -d * 0.2f), new Vector3(1.2f, 7.2f, 1.2f), rot, 2f);
            Services.RegisterHouse(L(o, rot, 0f, 0.65f, d * 0.5f + 1.2f), rot);
        }

        /// <summary>Red barn (ranches).</summary>
        public static void Barn(KitBatch b, Vector3 o, Quaternion rot, float w, float d)
        {
            float h = 6f;
            b.Solid(Corrugated(new Color(0.62f, 0.16f, 0.12f)), L(o, rot, 0f, h * 0.5f, 0f), new Vector3(w, h, d), rot, 3f);
            b.For(DarkRoof).AddGableRoof(0, L(o, rot, 0f, h, 0f), d + 0.8f, w + 0.8f, 4.5f, rot * Quaternion.Euler(0f, 90f, 0f), -1);
            b.Box(White, L(o, rot, 0f, 2.4f, d * 0.5f + 0.05f), new Vector3(5f, 4.8f, 0.1f), rot, 1f);
        }

        /// <summary>Generic civic building (police, hospital, school, bank, mall) with facade windows and lettering. +Z faces the street.</summary>
        public static void Civic(KitBatch b, Transform signParent, Vector3 o, Quaternion rot, float w, float d, int floors, int facade, Color stripe, string sign, Color signColor)
        {
            float fh = 3.6f, h = floors * fh;
            b.Solid(Facade(facade), L(o, rot, 0f, h * 0.5f, 0f), new Vector3(w, h, d), rot, 7.2f);
            b.Box(RoofFlat, L(o, rot, 0f, h + 0.05f, 0f), new Vector3(w, 0.1f, d), rot, 4f);
            b.Box(Painted(stripe), L(o, rot, 0f, h + 0.5f, 0f), new Vector3(w + 0.2f, 1f, d + 0.2f), rot, 2f);
            b.Box(Painted(stripe), L(o, rot, 0f, fh - 0.3f, d * 0.5f + 0.06f), new Vector3(w, 0.6f, 0.1f), rot, 2f);
            // entrance canopy
            b.Box(White, L(o, rot, 0f, 3.2f, d * 0.5f + 2f), new Vector3(Mathf.Min(14f, w * 0.5f), 0.3f, 4f), rot, 2f);
            b.Box(DarkGlass, L(o, rot, 0f, 1.4f, d * 0.5f + 0.06f), new Vector3(Mathf.Min(10f, w * 0.4f), 2.8f, 0.1f), rot, 2f);
            // roof plant
            b.Box(Steel, L(o, rot, w * 0.2f, h + 1.2f, -d * 0.15f), new Vector3(4f, 2.2f, 3f), rot, 2f);
            b.Box(Steel, L(o, rot, -w * 0.25f, h + 0.9f, d * 0.1f), new Vector3(2.5f, 1.6f, 2.5f), rot, 2f);
            if (!string.IsNullOrEmpty(sign))
                Sign(signParent, sign, L(o, rot, 0f, h - 1.2f, d * 0.5f + 0.25f), rot, Mathf.Clamp(w / sign.Length * 0.9f, 1.2f, 2.6f), signColor);
        }

        /// <summary>Multi-storey car park: open concrete decks on columns, a ramp, parapets.</summary>
        public static void ParkingGarage(KitBatch b, Transform signParent, Vector3 o, Quaternion rot, float w, float d, int levels)
        {
            float lh = 3.2f;
            for (int l = 1; l <= levels; l++)
            {
                b.Solid(Concrete, L(o, rot, 0f, l * lh, 0f), new Vector3(w, 0.35f, d), rot, 4f);
                // parapets
                b.Solid(Concrete, L(o, rot, 0f, l * lh + 0.7f, d * 0.5f - 0.15f), new Vector3(w, 1.0f, 0.3f), rot, 3f);
                b.Solid(Concrete, L(o, rot, 0f, l * lh + 0.7f, -d * 0.5f + 0.15f), new Vector3(w, 1.0f, 0.3f), rot, 3f);
                b.Box(Yellow, L(o, rot, 0f, l * lh + 1.15f, d * 0.5f - 0.15f), new Vector3(w, 0.12f, 0.32f), rot, 2f);
            }
            for (float x = -w * 0.5f + 0.5f; x <= w * 0.5f; x += 8f)
                for (float z = -d * 0.5f + 0.5f; z <= d * 0.5f; z += 8f)
                    b.Solid(Concrete, L(o, rot, x, levels * lh * 0.5f, z), new Vector3(0.6f, levels * lh, 0.6f), rot, 2f);
            Sign(signParent, "P", L(o, rot, w * 0.5f - 3f, lh * levels + 2.2f, d * 0.5f + 0.2f), rot, 3f, new Color(0.2f, 0.5f, 1f));
        }

        /// <summary>Nightclub: dark block with neon bands and lettering.</summary>
        public static void Nightclub(KitBatch b, Transform signParent, Vector3 o, Quaternion rot, float w, float d, Color neon)
        {
            float h = 9f;
            b.Solid(Painted(new Color(0.08f, 0.08f, 0.1f)), L(o, rot, 0f, h * 0.5f, 0f), new Vector3(w, h, d), rot, 3f);
            b.Box(Neon(neon), L(o, rot, 0f, h - 0.6f, d * 0.5f + 0.06f), new Vector3(w, 0.25f, 0.08f), rot, 2f);
            b.Box(Neon(neon), L(o, rot, 0f, 0.6f, d * 0.5f + 0.06f), new Vector3(w, 0.15f, 0.08f), rot, 2f);
            b.Box(Neon(new Color(0.2f, 0.6f, 1f)), L(o, rot, -w * 0.5f - 0.06f, h * 0.5f, 0f), new Vector3(0.08f, 0.2f, d), rot, 2f);
            Sign(signParent, "CLUB", L(o, rot, 0f, h * 0.55f, d * 0.5f + 0.2f), rot, 2.4f, neon);
            // the entrance: glass doors in a neon frame, a red carpet and rope posts
            b.Box(DarkGlass, L(o, rot, 0f, 1.4f, d * 0.5f + 0.08f), new Vector3(2.6f, 2.8f, 0.08f), rot, 1f);
            b.Box(Neon(neon), L(o, rot, 0f, 2.9f, d * 0.5f + 0.1f), new Vector3(3.0f, 0.12f, 0.1f), rot, 1f);
            for (int s = -1; s <= 1; s += 2)
                b.Box(Neon(neon), L(o, rot, s * 1.45f, 1.45f, d * 0.5f + 0.1f), new Vector3(0.12f, 2.9f, 0.1f), rot, 1f);
            b.Box(Painted(new Color(0.55f, 0.04f, 0.08f)), L(o, rot, 0f, 0.03f, d * 0.5f + 1.5f), new Vector3(2.2f, 0.04f, 3f), rot, 1f);
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 3; k++)
                    b.Box(Steel, L(o, rot, s * 1.5f, 0.5f, d * 0.5f + 0.6f + k * 1.1f), new Vector3(0.1f, 1f, 0.1f), rot, 1f);
        }

        // ------------------------------------------------------------------ water front

        /// <summary>Timber pier on piles, running from the shore out to sea along local +Z.</summary>
        public static void Pier(KitBatch b, Vector3 shore, Quaternion rot, float length, float width, float deckY)
        {
            Vector3 mid = shore + rot * new Vector3(0f, 0f, length * 0.5f);
            mid.y = deckY;
            b.Solid(Wood, mid, new Vector3(width, 0.35f, length), rot, 3f);
            for (float t = 2f; t < length; t += 6f)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 p = shore + rot * new Vector3(s * (width * 0.5f - 0.3f), 0f, t);
                    b.For(Wood).AddCylinder(0, new Vector3(p.x, deckY - 8f, p.z), 0.28f, 8.6f, 8, Quaternion.identity, false);
                }
            for (int s = -1; s <= 1; s += 2)
                b.Box(Wood, shore + rot * new Vector3(s * (width * 0.5f - 0.1f), 0f, length * 0.5f) + Vector3.up * (deckY + 0.6f), new Vector3(0.12f, 0.12f, length), rot, 2f);
        }

        /// <summary>Concrete quay wall along a port edge (local X along the edge, +Z toward the water).</summary>
        public static void Quay(KitBatch b, Vector3 a, Vector3 c, float topY)
        {
            Vector3 dir = c - a;
            dir.y = 0f;
            float len = dir.magnitude;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(0f, -90f, 0f);
            Vector3 mid = (a + c) * 0.5f;
            mid.y = topY - 6f;
            b.Solid(Concrete, mid, new Vector3(len, 12f, 3f), rot, 4f);
            for (float t = 4f; t < len; t += 18f)
            {
                Vector3 p = a + (c - a).normalized * t;
                p.y = topY + 0.35f;
                b.For(Steel).AddCylinder(0, p + rot * new Vector3(0f, -0.35f, 0.6f), 0.35f, 0.7f, 8, Quaternion.identity, true);
            }
        }

        public static void LifeguardTower(KitBatch b, Vector3 o, Quaternion rot)
        {
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Box(Wood, L(o, rot, sx * 1.2f, 1.5f, sz * 1.2f), new Vector3(0.2f, 3f, 0.2f), rot, 1f);
            b.Solid(Painted(new Color(0.95f, 0.85f, 0.3f)), L(o, rot, 0f, 4.2f, 0f), new Vector3(3f, 2.4f, 3f), rot, 2f);
            b.Box(Painted(new Color(0.85f, 0.15f, 0.12f)), L(o, rot, 0f, 5.6f, 0f), new Vector3(3.6f, 0.3f, 3.6f), rot, 2f);
            b.Box(Wood, L(o, rot, 0f, 1.5f, 2.2f), new Vector3(1f, 0.1f, 3.4f), rot * Quaternion.Euler(-50f, 0f, 0f), 1f);
        }

        // ------------------------------------------------------------------ vegetation (merged into the block meshes)

        /// <summary>Coconut palm: a gently curved ringed trunk and a crown of drooping fronds.</summary>
        public static void Palm(KitBatch b, Vector3 o, float height, System.Random rng, bool collider = true)
        {
            float lean = (float)rng.NextDouble() * 6f;
            float yaw = (float)rng.NextDouble() * 360f;
            Quaternion leanRot = Quaternion.Euler(lean, yaw, 0f);
            int segs = 5;
            Vector3 p = o;
            MeshBuilder trunk = b.For(PalmBark);
            for (int i = 0; i < segs; i++)
            {
                float r = Mathf.Lerp(0.26f, 0.17f, i / (float)segs);
                Quaternion segRot = Quaternion.Slerp(Quaternion.identity, leanRot, (i + 1f) / segs);
                float sh = height / segs;
                trunk.AddCylinder(0, p, r, sh + 0.05f, 7, segRot, false);
                p += segRot * Vector3.up * sh;
            }
            MeshBuilder fronds = b.For(PalmFrond);
            int n = 9;
            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * 360f + (float)rng.NextDouble() * 20f;
                float len = 3.6f + (float)rng.NextDouble() * 1.4f;
                float droop = 25f + (float)rng.NextDouble() * 35f;
                Quaternion fr = Quaternion.Euler(0f, a, 0f);
                // two quads per frond: rising then drooping
                Vector3 dir1 = fr * Quaternion.Euler(-(10f), 0f, 0f) * Vector3.forward;
                Vector3 dir2 = fr * Quaternion.Euler(droop, 0f, 0f) * Vector3.forward;
                Vector3 side = fr * Vector3.right * 0.85f;
                Vector3 m1 = p + dir1 * len * 0.5f;
                Vector3 tip = m1 + dir2 * len * 0.5f;
                AddDoubleQuad(fronds, p - side * 0.25f, p + side * 0.25f, m1 + side, m1 - side, 0f, 0.5f);
                AddDoubleQuad(fronds, m1 - side, m1 + side, tip + side * 0.15f, tip - side * 0.15f, 0.5f, 1f);
            }
            if (collider) b.Collider(o + Vector3.up * 1.5f, new Vector3(0.5f, 3f, 0.5f), Quaternion.identity);
        }

        static void AddDoubleQuad(MeshBuilder mb, Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, float v0, float v1)
        {
            Vector3 n = Vector3.Cross(tl - bl, br - bl).normalized;
            if (n.y < 0f) n = -n;
            int a = mb.AddVertex(bl, n, new Vector2(0f, v0));
            int b2 = mb.AddVertex(br, n, new Vector2(1f, v0));
            int c = mb.AddVertex(tr, n, new Vector2(1f, v1));
            int d = mb.AddVertex(tl, n, new Vector2(0f, v1));
            mb.AddTriangleIndices(0, a, d, c);
            mb.AddTriangleIndices(0, a, c, b2);
            mb.AddTriangleIndices(0, a, c, d);
            mb.AddTriangleIndices(0, a, b2, c);
        }

        /// <summary>Saguaro cactus with one to three arms.</summary>
        public static void Cactus(KitBatch b, Vector3 o, System.Random rng)
        {
            float h = 3f + (float)rng.NextDouble() * 4f;
            MeshBuilder mb = b.For(CactusMat);
            mb.AddCylinder(0, o, 0.32f, h, 10, Quaternion.identity, true);
            int arms = 1 + rng.Next(3);
            for (int i = 0; i < arms; i++)
            {
                float a = (float)rng.NextDouble() * 360f;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                float y = h * (0.35f + (float)rng.NextDouble() * 0.3f);
                float outLen = 0.8f + (float)rng.NextDouble() * 0.4f;
                mb.AddCylinder(0, o + Vector3.up * y, 0.2f, outLen, 8, Quaternion.FromToRotation(Vector3.up, dir), false);
                mb.AddCylinder(0, o + Vector3.up * y + dir * outLen, 0.22f, h * 0.35f, 8, Quaternion.identity, true);
            }
            b.Collider(o + Vector3.up * h * 0.5f, new Vector3(0.6f, h, 0.6f), Quaternion.identity);
        }

        public static void DesertShrub(KitBatch b, Vector3 o, System.Random rng)
        {
            float r = 0.5f + (float)rng.NextDouble() * 0.8f;
            b.For(DryBush).AddSphere(0, o + Vector3.up * r * 0.3f, new Vector3(r, r * 0.6f, r), 7, 4, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
        }

        /// <summary>A simple conifer for town lawns (the forests themselves use the GLB pines).</summary>
        public static void Fir(KitBatch b, Vector3 o, float h, System.Random rng)
        {
            b.For(Bark).AddCylinder(0, o, 0.25f, h * 0.3f, 6, Quaternion.identity, false);
            MeshBuilder m = b.For(Conifer);
            for (int k = 0; k < 3; k++)
            {
                float y = h * (0.2f + k * 0.25f);
                float r = h * (0.28f - k * 0.07f);
                m.AddCone(0, o + Vector3.up * y, r, h * 0.45f, 9, Quaternion.Euler(0f, (float)rng.NextDouble() * 40f, 0f), true);
            }
            b.Collider(o + Vector3.up * 1.5f, new Vector3(0.5f, 3f, 0.5f), Quaternion.identity);
        }

        /// <summary>Round broad-leaf street tree.</summary>
        public static void StreetTree(KitBatch b, Vector3 o, float h, System.Random rng)
        {
            b.For(Bark).AddCylinder(0, o, 0.2f, h * 0.55f, 6, Quaternion.identity, false);
            float r = h * 0.32f;
            b.For(Conifer).AddSphere(0, o + Vector3.up * (h * 0.65f), new Vector3(r, r * 0.85f, r), 8, 6, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            b.Collider(o + Vector3.up * 1.5f, new Vector3(0.4f, 3f, 0.4f), Quaternion.identity);
        }
    }
}
