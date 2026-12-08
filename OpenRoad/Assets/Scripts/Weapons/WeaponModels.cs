using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    public enum WeaponKind { None = 0, Pistol = 1, Rifle = 2, Shotgun = 3, Rocket = 4, Grenade = 5 }

    /// <summary>Ballistics, handling and ammo of one weapon.</summary>
    public class WeaponDef
    {
        public WeaponKind kind;
        public string name;
        public bool automatic;
        public float fireInterval;
        public int pellets = 1;
        public float damage;
        public float range;
        public float falloffStart;
        public float spreadHip, spreadAim;   // degrees
        public float bloomPerShot, bloomMax; // degrees
        public int magSize, reserveMax;
        public float reloadTime;             // magazine weapons
        public bool perShellReload;          // shotgun: one shell at a time
        public float recoilPitch, recoilYaw; // camera kick (degrees)
        public float kickBack, kickAngle;    // weapon model kick
        public float impulse;                // push on bodies
        public bool longGun;                 // stock to the shoulder
        public bool projectile;              // fires a rocket
        public bool thrown;                  // grenade

        public static WeaponDef[] All()
        {
            return new[]
            {
                null,
                new WeaponDef
                {
                    kind = WeaponKind.Pistol, name = "PISTOL 9MM", automatic = false, fireInterval = 0.16f, damage = 34f,
                    range = 140f, falloffStart = 35f, spreadHip = 1.6f, spreadAim = 0.35f, bloomPerShot = 0.9f, bloomMax = 3.5f,
                    magSize = 15, reserveMax = 120, reloadTime = 1.45f, recoilPitch = 2.1f, recoilYaw = 0.5f,
                    kickBack = 0.035f, kickAngle = 9f, impulse = 38f, longGun = false,
                },
                new WeaponDef
                {
                    kind = WeaponKind.Rifle, name = "ASSAULT RIFLE", automatic = true, fireInterval = 0.092f, damage = 29f,
                    range = 260f, falloffStart = 90f, spreadHip = 2.2f, spreadAim = 0.25f, bloomPerShot = 0.45f, bloomMax = 4f,
                    magSize = 30, reserveMax = 240, reloadTime = 2.15f, recoilPitch = 1.15f, recoilYaw = 0.45f,
                    kickBack = 0.022f, kickAngle = 2.5f, impulse = 48f, longGun = true,
                },
                new WeaponDef
                {
                    kind = WeaponKind.Shotgun, name = "PUMP SHOTGUN", automatic = false, fireInterval = 0.85f, pellets = 9, damage = 17f,
                    range = 70f, falloffStart = 12f, spreadHip = 5.5f, spreadAim = 4f, bloomPerShot = 0f, bloomMax = 0f,
                    magSize = 6, reserveMax = 48, reloadTime = 0.5f, perShellReload = true, recoilPitch = 5.5f, recoilYaw = 1.2f,
                    kickBack = 0.07f, kickAngle = 12f, impulse = 26f, longGun = true,
                },
                new WeaponDef
                {
                    kind = WeaponKind.Rocket, name = "RPG LAUNCHER", automatic = false, fireInterval = 1f, damage = 0f,
                    range = 400f, falloffStart = 400f, spreadHip = 1.2f, spreadAim = 0.15f, bloomPerShot = 0f, bloomMax = 0f,
                    magSize = 1, reserveMax = 10, reloadTime = 2.6f, recoilPitch = 6f, recoilYaw = 1.5f,
                    kickBack = 0.13f, kickAngle = 7f, impulse = 0f, longGun = true, projectile = true,
                },
                new WeaponDef
                {
                    kind = WeaponKind.Grenade, name = "GRENADE", automatic = false, fireInterval = 0.9f, damage = 0f,
                    range = 40f, falloffStart = 40f, spreadHip = 0f, spreadAim = 0f, bloomPerShot = 0f, bloomMax = 0f,
                    magSize = 1, reserveMax = 9, reloadTime = 0.55f, recoilPitch = 0f, recoilYaw = 0f,
                    kickBack = 0f, kickAngle = 0f, impulse = 0f, longGun = false, thrown = true,
                },
            };
        }
    }

    /// <summary>
    /// A weapon model. The root is the right-hand grip point; +Z points out of the muzzle, +Y up.
    /// The local points tell the posing code where the hands and the shoulder go.
    /// </summary>
    public class WeaponModel
    {
        public GameObject root;
        public Vector3 rightWrist;   // where the right wrist sits while holding the grip
        public Vector3 leftWrist;    // support hand
        public Vector3 butt;         // stock butt (long guns) - goes into the shoulder
        public Vector3 muzzle;
        public Vector3 ejectPort;
        public Vector3 magWell;
        public Transform flash;      // muzzle flash (hidden between shots)
        public Transform warhead;    // RPG: the loaded rocket (hidden while empty)
        public Vector3 backblast;    // RPG: rear of the tube
        public Light flashLight;
    }

    public static class WeaponModels
    {
        static Material metal, polymer, wood, rubber, brass, dot, flashMat;

        static void EnsureMaterials()
        {
            if (metal != null) return;
            metal = MaterialLibrary.Lit("GunMetal", new Color(0.13f, 0.135f, 0.145f), null, 0.62f, 0.8f);
            polymer = MaterialLibrary.Lit("GunPolymer", new Color(0.075f, 0.075f, 0.08f), null, 0.3f, 0f);
            wood = MaterialLibrary.Lit("GunWood", new Color(0.62f, 0.4f, 0.24f), WoodTexture(), 0.42f, 0f);
            rubber = MaterialLibrary.Lit("GunRubber", new Color(0.035f, 0.035f, 0.035f), null, 0.08f, 0f);
            brass = MaterialLibrary.Lit("GunBrass", new Color(0.78f, 0.58f, 0.24f), null, 0.75f, 0.9f);
            dot = MaterialLibrary.Emissive("GunRedDot", new Color(0.3f, 0f, 0f), new Color(4f, 0.2f, 0.1f));
            flashMat = MaterialLibrary.Particle("MuzzleFlash", FlashTexture(), new Color(1f, 0.85f, 0.6f, 1f));
            Shader add = Shader.Find("Legacy Shaders/Particles/Additive");
            if (add != null) { flashMat = new Material(add); flashMat.mainTexture = FlashTexture(); flashMat.SetColor("_TintColor", new Color(1f, 0.8f, 0.55f, 1f)); }
        }

        public static Material Brass { get { EnsureMaterials(); return brass; } }

        public static WeaponModel Build(WeaponKind kind, Transform parent)
        {
            EnsureMaterials();
            WeaponModel m;
            switch (kind)
            {
                case WeaponKind.Rifle: m = BuildRifle(); break;
                case WeaponKind.Shotgun: m = BuildShotgun(); break;
                case WeaponKind.Rocket: m = BuildLauncher(); break;
                case WeaponKind.Grenade: m = BuildHandGrenade(); break;
                default: m = BuildPistolFromGlb() ?? BuildPistolProcedural(); break;
            }
            m.root.transform.SetParent(parent, false);
            if (kind != WeaponKind.Grenade) AddFlash(m);
            foreach (Renderer r in m.root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            foreach (Collider c in m.root.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            Layers.SetLayerRecursive(m.root, Layers.IgnoreRaycast);
            m.root.SetActive(false);
            return m;
        }

        // ------------------------------------------------------------------ pistol (user GLB)

        /// <summary>
        /// Loads Resources/weapons/9_mm.glb, hides the display ground plane and the loose magazine,
        /// works out which way the barrel and the grip point from the mesh itself, and normalises it
        /// to a 19.5 cm pistol with the grip at the origin.
        /// </summary>
        static WeaponModel BuildPistolFromGlb()
        {
            GameObject src = ModelLoader.Load("weapons/9_mm");
            if (src == null) return null;

            GameObject inner = Object.Instantiate(src);
            inner.name = "9mm";
            inner.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            inner.transform.localScale = Vector3.one;
            foreach (Camera c in inner.GetComponentsInChildren<Camera>(true)) Object.Destroy(c);
            foreach (Light l in inner.GetComponentsInChildren<Light>(true)) Object.Destroy(l);

            // Main body = the renderer with the most vertices; hide planes and parts lying apart from it
            MeshFilter main = null;
            foreach (MeshFilter mf in inner.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (mf.name.ToLowerInvariant().Contains("plane")) { mf.gameObject.SetActive(false); continue; }
                if (main == null || mf.sharedMesh.vertexCount > main.sharedMesh.vertexCount) main = mf;
            }
            if (main == null) { Object.Destroy(inner); return null; }
            Bounds mainB = main.GetComponent<Renderer>().bounds;
            Bounds near = mainB;
            near.Expand(mainB.size.magnitude * 0.05f);
            var keep = new List<MeshFilter>();
            foreach (MeshFilter mf in inner.GetComponentsInChildren<MeshFilter>(false))
            {
                Renderer r = mf.GetComponent<Renderer>();
                if (r == null || mf.sharedMesh == null) continue;
                if (!near.Intersects(r.bounds) || r.bounds.size.magnitude > mainB.size.magnitude * 3f) { mf.gameObject.SetActive(false); continue; }
                keep.Add(mf);
            }

            // Collect vertices in the main part's own space: the model may be tilted in the file
            // (this one is rotated 28 degrees), but its parts are modelled axis-aligned.
            Transform frame = main.transform;
            Matrix4x4 toFrame = frame.worldToLocalMatrix;
            var pts = new List<Vector3>();
            foreach (MeshFilter mf in keep)
            {
                if (!mf.sharedMesh.isReadable) continue;
                Matrix4x4 m = toFrame * mf.transform.localToWorldMatrix;
                foreach (Vector3 v in mf.sharedMesh.vertices) pts.Add(m.MultiplyPoint3x4(v));
            }
            if (pts.Count == 0) { Object.Destroy(inner); return null; }
            Bounds b = new Bounds(pts[0], Vector3.zero);
            foreach (Vector3 p in pts) b.Encapsulate(p);

            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float[] ext = { b.size.x, b.size.y, b.size.z };
            int li = 0;
            for (int i = 1; i < 3; i++) if (ext[i] > ext[li]) li = i;
            int hi = -1;
            for (int i = 0; i < 3; i++) if (i != li && (hi < 0 || ext[i] > ext[hi])) hi = i;
            Vector3 aL = axes[li], aH = axes[hi];
            Vector3 up = aH, fwd = aL;
            if (pts.Count > 50)
            {
                float midH = Vector3.Dot(b.center, aH);
                float topMin = float.MaxValue, topMax = float.MinValue, botMin = float.MaxValue, botMax = float.MinValue, botSum = 0f;
                int botN = 0;
                foreach (Vector3 p in pts)
                {
                    float h = Vector3.Dot(p, aH), l = Vector3.Dot(p, aL);
                    if (h > midH) { topMin = Mathf.Min(topMin, l); topMax = Mathf.Max(topMax, l); }
                    else { botMin = Mathf.Min(botMin, l); botMax = Mathf.Max(botMax, l); botSum += l; botN++; }
                }
                // The slide runs the whole length on top; the grip only covers the rear underneath
                bool flipUp = (botMax - botMin) > (topMax - topMin) * 1.02f;
                if (flipUp)
                {
                    up = -aH;
                    // swap halves
                    botSum = 0f; botN = 0;
                    foreach (Vector3 p in pts) if (Vector3.Dot(p, aH) > midH) { botSum += Vector3.Dot(p, aL); botN++; }
                }
                float centerL = Vector3.Dot(b.center, aL);
                float gripL = botN > 0 ? botSum / botN : centerL;
                fwd = gripL > centerL ? -aL : aL;   // the muzzle is away from the grip
            }

            // Rotate so the muzzle points +Z and the top +Y, scale to a real pistol length.
            // Points are in frame space; 'align' maps frame space onto the gun frame.
            Quaternion toLocal = Quaternion.Inverse(Quaternion.LookRotation(fwd, up));
            float frameScale = frame.lossyScale.x;
            float scale = 0.195f / Mathf.Max(0.0001f, ext[li]);
            Vector3 c0 = b.center;
            var holder = new GameObject("Pistol");
            var model = new GameObject("Model").transform;
            model.SetParent(holder.transform, false);
            // Put the frame's space at the model origin, then hang the GLB under it
            var align = new GameObject("FrameAlign").transform;
            align.SetParent(model, false);
            align.SetPositionAndRotation(frame.position, frame.rotation);
            align.localScale = Vector3.one * frameScale;
            inner.transform.SetParent(align, true);
            align.SetParent(null, true);
            align.position = Vector3.zero;
            align.rotation = Quaternion.identity;
            align.localScale = Vector3.one;
            align.SetParent(model, false);
            model.localRotation = toLocal;
            model.localScale = Vector3.one * scale;
            model.localPosition = -(toLocal * c0) * scale;

            // Measure in the new frame
            float minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue, sumZ = 0f;
            int nLow = 0;
            var local = new List<Vector3>(pts.Count);
            foreach (Vector3 p in pts)
            {
                Vector3 q = toLocal * (p - c0) * scale;
                local.Add(q);
                minY = Mathf.Min(minY, q.y); maxY = Mathf.Max(maxY, q.y);
                minZ = Mathf.Min(minZ, q.z); maxZ = Mathf.Max(maxZ, q.z);
            }
            if (local.Count == 0) { minY = -0.065f; maxY = 0.065f; minZ = -0.0975f; maxZ = 0.0975f; }
            float height = maxY - minY;
            foreach (Vector3 q in local) if (q.y < minY + height * 0.35f) { sumZ += q.z; nLow++; }
            float gripZ = nLow > 0 ? sumZ / nLow : minZ + (maxZ - minZ) * 0.25f;
            var grip = new Vector3(0f, minY + height * 0.6f, gripZ + 0.006f);

            model.localPosition -= grip;
            var wm = new WeaponModel
            {
                root = holder,
                rightWrist = new Vector3(0.016f, -0.012f, -0.058f),
                leftWrist = new Vector3(-0.035f, -0.06f, -0.035f),
                butt = new Vector3(0f, 0f, minZ - grip.z),
                muzzle = new Vector3(0f, minY + height * 0.86f - grip.y, maxZ - grip.z + 0.004f),
                ejectPort = new Vector3(0.012f, maxY - grip.y - 0.01f, (maxZ - grip.z) * 0.35f),
                magWell = new Vector3(0f, minY - grip.y, -0.005f),
            };
            return wm;
        }

        static WeaponModel BuildPistolProcedural()
        {
            var mb = new MeshBuilder(2); // 0 metal slide, 1 polymer frame
            mb.AddBox(0, new Vector3(0f, 0.03f, 0.035f), new Vector3(0.026f, 0.03f, 0.19f));
            mb.AddBox(1, new Vector3(0f, 0.008f, 0.04f), new Vector3(0.024f, 0.018f, 0.16f));
            mb.AddBox(1, new Vector3(0f, -0.045f, -0.012f), new Vector3(0.027f, 0.1f, 0.045f), Quaternion.Euler(-14f, 0f, 0f));
            mb.AddBox(1, new Vector3(0f, -0.012f, 0.04f), new Vector3(0.006f, 0.006f, 0.05f));
            var root = new GameObject("Pistol");
            mb.ToGameObject("Body", root.transform, new[] { metal, polymer }, true);
            return new WeaponModel
            {
                root = root,
                rightWrist = new Vector3(0.016f, -0.012f, -0.058f),
                leftWrist = new Vector3(-0.035f, -0.06f, -0.035f),
                butt = new Vector3(0f, 0f, -0.06f),
                muzzle = new Vector3(0f, 0.03f, 0.132f),
                ejectPort = new Vector3(0.012f, 0.04f, 0.05f),
                magWell = new Vector3(0f, -0.1f, -0.01f),
            };
        }

        // ------------------------------------------------------------------ rifle

        static readonly Quaternion AlongZ = Quaternion.Euler(90f, 0f, 0f);

        static WeaponModel BuildRifle()
        {
            var mb = new MeshBuilder(5); // 0 metal, 1 polymer, 2 rubber, 3 red dot, 4 brass
            // Receivers
            mb.AddBox(0, new Vector3(0f, 0.052f, 0.06f), new Vector3(0.034f, 0.042f, 0.25f));          // upper
            mb.AddBox(0, new Vector3(0f, 0.016f, 0.045f), new Vector3(0.031f, 0.034f, 0.18f));         // lower
            mb.AddBox(0, new Vector3(0f, 0.079f, 0.06f), new Vector3(0.022f, 0.009f, 0.24f));          // top rail
            for (int i = 0; i < 12; i++)
                mb.AddBox(0, new Vector3(0f, 0.0855f, -0.045f + i * 0.019f), new Vector3(0.024f, 0.004f, 0.009f));
            mb.AddBox(0, new Vector3(0.0185f, 0.052f, 0.075f), new Vector3(0.003f, 0.02f, 0.055f));    // ejection port cover
            mb.AddBox(0, new Vector3(0.022f, 0.045f, 0.0f), new Vector3(0.008f, 0.012f, 0.03f));       // forward assist
            mb.AddBox(0, new Vector3(0f, 0.072f, -0.075f), new Vector3(0.034f, 0.01f, 0.02f));         // charging handle
            // Mag well + curved magazine
            mb.AddBox(0, new Vector3(0f, -0.012f, 0.09f), new Vector3(0.033f, 0.04f, 0.075f));
            mb.AddBox(1, new Vector3(0f, -0.07f, 0.098f), new Vector3(0.024f, 0.09f, 0.064f), Quaternion.Euler(-9f, 0f, 0f));
            mb.AddBox(1, new Vector3(0f, -0.145f, 0.118f), new Vector3(0.025f, 0.07f, 0.064f), Quaternion.Euler(-20f, 0f, 0f));
            mb.AddBox(1, new Vector3(0f, -0.181f, 0.132f), new Vector3(0.028f, 0.012f, 0.07f), Quaternion.Euler(-20f, 0f, 0f));
            // Pistol grip + trigger guard + trigger
            mb.AddBox(1, new Vector3(0f, -0.045f, -0.022f), new Vector3(0.03f, 0.1f, 0.036f), Quaternion.Euler(-20f, 0f, 0f));
            mb.AddBox(0, new Vector3(0f, -0.012f, 0.03f), new Vector3(0.006f, 0.006f, 0.065f));
            mb.AddBox(0, new Vector3(0f, -0.0f, 0.022f), new Vector3(0.005f, 0.022f, 0.006f), Quaternion.Euler(12f, 0f, 0f));
            // Buffer tube + stock + butt pad
            mb.AddCylinder(0, new Vector3(0f, 0.045f, -0.26f), 0.015f, 0.18f, 12, AlongZ);
            mb.AddBox(1, new Vector3(0f, 0.032f, -0.255f), new Vector3(0.042f, 0.072f, 0.13f));
            mb.AddBox(1, new Vector3(0f, 0.004f, -0.21f), new Vector3(0.03f, 0.03f, 0.08f), Quaternion.Euler(18f, 0f, 0f));
            mb.AddBox(2, new Vector3(0f, 0.027f, -0.326f), new Vector3(0.044f, 0.105f, 0.014f));
            // Handguard (octagonal, with rails), barrel, gas block, front sight, flash hider
            mb.AddCylinder(1, new Vector3(0f, 0.05f, 0.185f), 0.027f, 0.25f, 8, AlongZ);
            mb.AddBox(0, new Vector3(0f, 0.078f, 0.31f), new Vector3(0.02f, 0.006f, 0.24f));
            mb.AddBox(0, new Vector3(0.028f, 0.05f, 0.31f), new Vector3(0.006f, 0.016f, 0.2f));
            mb.AddBox(0, new Vector3(-0.028f, 0.05f, 0.31f), new Vector3(0.006f, 0.016f, 0.2f));
            mb.AddCylinder(0, new Vector3(0f, 0.05f, 0.435f), 0.0085f, 0.2f, 12, AlongZ);
            mb.AddBox(0, new Vector3(0f, 0.052f, 0.47f), new Vector3(0.02f, 0.024f, 0.02f));
            mb.AddBox(0, new Vector3(0f, 0.083f, 0.47f), new Vector3(0.006f, 0.04f, 0.008f));
            mb.AddCylinder(0, new Vector3(0f, 0.05f, 0.635f), 0.0115f, 0.055f, 10, AlongZ);
            // Red-dot sight
            mb.AddBox(0, new Vector3(0f, 0.094f, 0.03f), new Vector3(0.03f, 0.012f, 0.045f));
            mb.AddCylinder(1, new Vector3(0f, 0.115f, 0.0f), 0.018f, 0.065f, 14, AlongZ, false);
            mb.AddCylinder(1, new Vector3(0f, 0.115f, 0.0f), 0.0165f, 0.065f, 14, AlongZ, false);
            mb.AddBox(3, new Vector3(0f, 0.115f, 0.04f), new Vector3(0.0025f, 0.0025f, 0.001f));
            var root = new GameObject("Rifle");
            mb.ToGameObject("Body", root.transform, new[] { metal, polymer, rubber, dot, brass }, true);
            return new WeaponModel
            {
                root = root,
                rightWrist = new Vector3(0.02f, -0.012f, -0.072f),
                leftWrist = new Vector3(-0.035f, -0.01f, 0.24f),
                butt = new Vector3(0f, 0.027f, -0.333f),
                muzzle = new Vector3(0f, 0.05f, 0.695f),
                ejectPort = new Vector3(0.02f, 0.052f, 0.075f),
                magWell = new Vector3(0f, -0.06f, 0.095f),
            };
        }

        // ------------------------------------------------------------------ shotgun

        static WeaponModel BuildShotgun()
        {
            var mb = new MeshBuilder(4); // 0 metal, 1 wood, 2 rubber, 3 brass
            mb.AddBox(0, new Vector3(0f, 0.038f, 0.06f), new Vector3(0.034f, 0.056f, 0.2f));             // receiver
            mb.AddBox(0, new Vector3(0.0175f, 0.045f, 0.07f), new Vector3(0.002f, 0.022f, 0.07f));       // ejection port
            mb.AddCylinder(0, new Vector3(0f, 0.052f, 0.155f), 0.0115f, 0.53f, 14, AlongZ);              // barrel
            mb.AddCylinder(0, new Vector3(0f, 0.024f, 0.155f), 0.0115f, 0.455f, 12, AlongZ);             // tube magazine
            mb.AddCylinder(0, new Vector3(0f, 0.024f, 0.61f), 0.0125f, 0.018f, 12, AlongZ);              // mag cap
            mb.AddBox(0, new Vector3(0f, 0.038f, 0.6f), new Vector3(0.008f, 0.03f, 0.014f));             // barrel clamp
            mb.AddSphere(3, new Vector3(0f, 0.066f, 0.675f), new Vector3(0.003f, 0.003f, 0.003f), 8, 6, Quaternion.identity); // bead
            // Pump forend with grooves
            mb.AddCylinder(1, new Vector3(0f, 0.027f, 0.27f), 0.021f, 0.19f, 14, AlongZ);
            for (int i = 0; i < 6; i++)
                mb.AddCylinder(0, new Vector3(0f, 0.027f, 0.29f + i * 0.026f), 0.0215f, 0.004f, 14, AlongZ, false);
            // Trigger guard + trigger
            mb.AddBox(0, new Vector3(0f, -0.002f, 0.03f), new Vector3(0.006f, 0.006f, 0.07f));
            mb.AddBox(0, new Vector3(0f, 0.008f, 0.025f), new Vector3(0.005f, 0.02f, 0.006f), Quaternion.Euler(12f, 0f, 0f));
            // Wooden wrist + stock + butt pad
            mb.AddBox(1, new Vector3(0f, -0.006f, -0.07f), new Vector3(0.032f, 0.055f, 0.12f), Quaternion.Euler(-14f, 0f, 0f));
            mb.AddBox(1, new Vector3(0f, 0.006f, -0.235f), new Vector3(0.033f, 0.038f, 0.24f), Quaternion.Euler(-3f, 0f, 0f));
            mb.AddBox(1, new Vector3(0f, -0.03f, -0.255f), new Vector3(0.034f, 0.055f, 0.2f), Quaternion.Euler(-11f, 0f, 0f));
            mb.AddBox(2, new Vector3(0f, -0.012f, -0.357f), new Vector3(0.042f, 0.125f, 0.016f), Quaternion.Euler(-6f, 0f, 0f));
            var root = new GameObject("Shotgun");
            mb.ToGameObject("Body", root.transform, new[] { metal, wood, rubber, brass }, true);
            return new WeaponModel
            {
                root = root,
                rightWrist = new Vector3(0.02f, -0.008f, -0.1f),
                leftWrist = new Vector3(-0.035f, -0.025f, 0.3f),
                butt = new Vector3(0f, 0.0f, -0.366f),
                muzzle = new Vector3(0f, 0.052f, 0.69f),
                ejectPort = new Vector3(0.02f, 0.045f, 0.07f),
                magWell = new Vector3(0f, 0.0f, 0.13f),
            };
        }

        // ------------------------------------------------------------------ RPG launcher, rocket, grenade

        static Material olive, warheadMat;
        static Mesh rocketMesh, grenadeMesh;

        static void EnsureOrdnance()
        {
            EnsureMaterials();
            if (olive != null) return;
            olive = MaterialLibrary.Lit("GunOlive", new Color(0.23f, 0.26f, 0.17f), null, 0.3f, 0.15f);
            warheadMat = MaterialLibrary.Lit("GunWarhead", new Color(0.2f, 0.25f, 0.16f), null, 0.4f, 0.35f);
        }

        public static Material[] RocketMaterials() { EnsureOrdnance(); return new[] { metal, warheadMat, olive }; }
        public static Material[] GrenadeMaterials() { EnsureOrdnance(); return new[] { olive, metal }; }

        /// <summary>RPG rocket, nose along +Z: motor tube with fins, fat warhead and a pointed fuse.</summary>
        public static Mesh RocketMesh()
        {
            if (rocketMesh != null) return rocketMesh;
            var mb = new MeshBuilder(3);
            mb.AddCylinder(0, new Vector3(0f, 0f, -0.4f), 0.028f, 0.5f, 12, AlongZ);
            for (int i = 0; i < 4; i++)
                mb.AddBox(0, Quaternion.Euler(0f, 0f, 45f + i * 90f) * new Vector3(0f, 0.045f, 0f) + new Vector3(0f, 0f, -0.36f), new Vector3(0.004f, 0.04f, 0.08f), Quaternion.Euler(0f, 0f, 45f + i * 90f));
            mb.AddCylinder(2, new Vector3(0f, 0f, 0.1f), 0.032f, 0.05f, 12, AlongZ);
            mb.AddCylinder(1, new Vector3(0f, 0f, 0.15f), 0.055f, 0.13f, 16, AlongZ);
            mb.AddCone(1, new Vector3(0f, 0f, 0.28f), 0.055f, 0.17f, 16, AlongZ, true);
            mb.AddCylinder(0, new Vector3(0f, 0f, 0.43f), 0.008f, 0.06f, 8, AlongZ);
            rocketMesh = mb.ToMesh("Rocket", true);
            return rocketMesh;
        }

        public static Mesh GrenadeMesh()
        {
            if (grenadeMesh != null) return grenadeMesh;
            var mb = new MeshBuilder(2);
            mb.AddSphere(0, Vector3.zero, new Vector3(0.033f, 0.042f, 0.033f), 14, 10, Quaternion.identity);
            mb.AddCylinder(1, new Vector3(0f, 0.035f, 0f), 0.014f, 0.025f, 10, Quaternion.identity);
            mb.AddBox(1, new Vector3(0.016f, 0.03f, 0f), new Vector3(0.006f, 0.06f, 0.012f), Quaternion.Euler(0f, 0f, 12f));
            mb.AddCylinder(1, new Vector3(-0.012f, 0.058f, 0f), 0.009f, 0.003f, 10, Quaternion.Euler(0f, 0f, 90f), false);
            grenadeMesh = mb.ToMesh("Grenade", true);
            return grenadeMesh;
        }

        static WeaponModel BuildLauncher()
        {
            EnsureOrdnance();
            var mb = new MeshBuilder(4); // 0 metal, 1 wood, 2 olive, 3 polymer
            const float y = 0.078f;
            mb.AddCylinder(0, new Vector3(0f, y, -0.52f), 0.04f, 0.98f, 16, AlongZ);           // tube
            mb.AddCylinder(1, new Vector3(0f, y, -0.12f), 0.05f, 0.34f, 16, AlongZ);            // wooden heat shield
            mb.AddCylinder(0, new Vector3(0f, y, -0.66f), 0.058f, 0.14f, 16, AlongZ, false);    // venturi flare
            mb.AddCylinder(0, new Vector3(0f, y, -0.66f), 0.052f, 0.14f, 16, AlongZ, false);
            mb.AddCylinder(0, new Vector3(0f, y, 0.42f), 0.046f, 0.04f, 16, AlongZ);            // muzzle ring
            mb.AddBox(3, new Vector3(0f, -0.045f, -0.01f), new Vector3(0.03f, 0.1f, 0.036f), Quaternion.Euler(-15f, 0f, 0f)); // trigger grip
            mb.AddBox(0, new Vector3(0f, 0.022f, 0.02f), new Vector3(0.022f, 0.03f, 0.1f));     // trigger housing
            mb.AddBox(0, new Vector3(0f, -0.004f, 0.03f), new Vector3(0.005f, 0.006f, 0.06f));
            mb.AddBox(3, new Vector3(0f, -0.04f, 0.17f), new Vector3(0.03f, 0.09f, 0.034f), Quaternion.Euler(-8f, 0f, 0f)); // front grip
            mb.AddBox(0, new Vector3(0f, 0.022f, 0.17f), new Vector3(0.022f, 0.03f, 0.05f));
            mb.AddBox(2, new Vector3(-0.065f, 0.13f, 0.06f), new Vector3(0.03f, 0.05f, 0.13f));  // optical sight
            mb.AddCylinder(0, new Vector3(-0.065f, 0.14f, -0.02f), 0.012f, 0.03f, 10, AlongZ);
            mb.AddBox(0, new Vector3(-0.042f, 0.105f, 0.06f), new Vector3(0.02f, 0.012f, 0.05f));
            mb.AddBox(0, new Vector3(0f, y + 0.05f, 0.34f), new Vector3(0.006f, 0.025f, 0.006f)); // iron sight
            var root = new GameObject("RPG");
            mb.ToGameObject("Body", root.transform, new[] { metal, wood, olive, polymer }, true);
            var war = new GameObject("Warhead");
            war.transform.SetParent(root.transform, false);
            war.transform.localPosition = new Vector3(0f, y, 0.4f);
            war.AddComponent<MeshFilter>().sharedMesh = RocketMesh();
            war.AddComponent<MeshRenderer>().sharedMaterials = RocketMaterials();
            return new WeaponModel
            {
                root = root,
                rightWrist = new Vector3(0.02f, -0.012f, -0.075f),
                leftWrist = new Vector3(-0.02f, -0.015f, 0.105f),
                butt = new Vector3(0f, y - 0.05f, -0.22f),
                muzzle = new Vector3(0f, y, 0.47f),
                ejectPort = new Vector3(0f, y, -0.6f),
                magWell = new Vector3(0f, y, 0.5f),
                warhead = war.transform,
                backblast = new Vector3(0f, y, -0.72f),
            };
        }

        static WeaponModel BuildHandGrenade()
        {
            EnsureOrdnance();
            var root = new GameObject("HandGrenade");
            var g = new GameObject("Grenade");
            g.transform.SetParent(root.transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = GrenadeMesh();
            g.AddComponent<MeshRenderer>().sharedMaterials = GrenadeMaterials();
            return new WeaponModel
            {
                root = root,
                rightWrist = new Vector3(0.025f, -0.035f, -0.075f),
                leftWrist = new Vector3(-0.05f, -0.03f, -0.02f),
                butt = Vector3.zero,
                muzzle = Vector3.zero,
                ejectPort = Vector3.zero,
                magWell = Vector3.zero,
            };
        }

        // ------------------------------------------------------------------ muzzle flash

        static Mesh flashMesh;

        static void AddFlash(WeaponModel m)
        {
            if (flashMesh == null)
            {
                // Three crossed quads: one facing the camera along the barrel, two side "petals"
                var mb = new MeshBuilder(1);
                mb.AddQuad(0, new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f));
                mb.AddQuad(0, new Vector3(0f, -0.35f, 0f), new Vector3(0f, 0.35f, 0f), new Vector3(0f, 0.35f, 1.2f), new Vector3(0f, -0.35f, 1.2f));
                mb.AddQuad(0, new Vector3(-0.35f, 0f, 0f), new Vector3(0.35f, 0f, 0f), new Vector3(0.35f, 0f, 1.2f), new Vector3(-0.35f, 0f, 1.2f));
                flashMesh = mb.ToMesh("MuzzleFlash");
            }
            var go = new GameObject("MuzzleFlash");
            go.transform.SetParent(m.root.transform, false);
            go.transform.localPosition = m.muzzle;
            go.AddComponent<MeshFilter>().sharedMesh = flashMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = flashMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            m.flash = go.transform;

            var lg = new GameObject("FlashLight");
            lg.transform.SetParent(m.root.transform, false);
            lg.transform.localPosition = m.muzzle + Vector3.forward * 0.05f;
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.38f);
            l.range = 9f;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            m.flashLight = l;
        }

        // ------------------------------------------------------------------ textures

        static Texture2D flashTex, woodTex;

        static Texture2D FlashTexture()
        {
            if (flashTex != null) return flashTex;
            const int S = 128;
            flashTex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            var rnd = new System.Random(77);
            float[] spikes = new float[9];
            for (int i = 0; i < spikes.Length; i++) spikes[i] = 0.55f + (float)rnd.NextDouble() * 0.45f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 0.5f) * spikes.Length;
                    int k = (int)a % spikes.Length;
                    float f = a - Mathf.Floor(a);
                    float spike = Mathf.Lerp(spikes[k], spikes[(k + 1) % spikes.Length], f);
                    float star = Mathf.Clamp01(1f - r / (0.25f + 0.75f * spike * Mathf.Pow(Mathf.Abs(Mathf.Cos(f * Mathf.PI)), 3f)));
                    float core = Mathf.Clamp01(1f - r * 2.2f);
                    float v = Mathf.Clamp01(star * 0.85f + core);
                    px[y * S + x] = new Color(1f, Mathf.Lerp(0.55f, 1f, core), Mathf.Lerp(0.2f, 0.9f, core * core), v * v);
                }
            flashTex.SetPixels(px);
            flashTex.Apply(true);
            flashTex.wrapMode = TextureWrapMode.Clamp;
            return flashTex;
        }

        static Texture2D WoodTexture()
        {
            if (woodTex != null) return woodTex;
            const int W = 64, H = 256;
            woodTex = new Texture2D(W, H, TextureFormat.RGBA32, true);
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.08f, y * 0.012f);
                    float grain = Mathf.Sin((x * 0.35f + n * 9f) * 2.2f) * 0.5f + 0.5f;
                    float v = Mathf.Lerp(0.72f, 1.05f, grain * 0.6f + n * 0.4f);
                    px[y * W + x] = new Color(v, v * 0.93f, v * 0.86f, 1f);
                }
            woodTex.SetPixels(px);
            woodTex.Apply(true);
            return woodTex;
        }
    }
}
