using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Pooled combat effects: blood spray and mist, exit splatter on walls and ground, growing blood
    /// pools under bodies, bullet holes, dust / sparks on impact, tracers and ejected brass.
    /// Everything is generated in code (textures included) and recycled, so it stays cheap on phones.
    /// </summary>
    public class CombatFX : MonoBehaviour
    {
        static CombatFX inst;

        ParticleSystem blood, mist, dust, sparks, shells, smoke;
        ParticleSystem fire, bigSmoke, debris;
        Material scorchMat, ringMat;
        readonly List<Transform> rings = new List<Transform>();
        readonly List<float> ringAge = new List<float>();
        readonly List<float> ringSize = new List<float>();
        readonly List<Light> flashes = new List<Light>();
        readonly List<float> flashLife = new List<float>();
        readonly List<float> flashPeak = new List<float>();
        readonly List<Transform> decals = new List<Transform>();
        int decalNext;
        readonly List<LineRenderer> tracers = new List<LineRenderer>();
        readonly List<float> tracerTime = new List<float>();
        readonly List<Pool> pools = new List<Pool>();
        Material bloodMat, holeMat, poolMat;
        Mesh quad;

        class Pool
        {
            public Transform t;
            public Material mat;
            public float age, grow, size;
        }

        int MaxDecals { get { return Application.isMobilePlatform ? 48 : 120; } }

        static CombatFX I
        {
            get
            {
                if (inst == null) inst = new GameObject("CombatFX").AddComponent<CombatFX>();
                return inst;
            }
        }

        void Awake()
        {
            inst = this;
            // Legacy particle shaders double the tint: 0.5 grey = neutral
            Material particle = MaterialLibrary.Particle("FxSoft", SoftTexture(), new Color(0.5f, 0.5f, 0.5f, 0.5f));
            blood = MakeSystem("BloodSpray", particle, 1.3f, 0.0f, ParticleSystemRenderMode.Billboard, 600);
            mist = MakeSystem("BloodMist", particle, 0f, 0.6f, ParticleSystemRenderMode.Billboard, 200);
            dust = MakeSystem("ImpactDust", particle, 0.15f, 0.9f, ParticleSystemRenderMode.Billboard, 300);
            smoke = MakeSystem("GunSmoke", particle, -0.05f, 1.2f, ParticleSystemRenderMode.Billboard, 200);

            Shader add = Shader.Find("Legacy Shaders/Particles/Additive");
            Material sparkMat = add != null ? new Material(add) : particle;
            sparkMat.mainTexture = SoftTexture();
            sparks = MakeSystem("Sparks", sparkMat, 1.4f, 0f, ParticleSystemRenderMode.Stretch, 300);
            var sr = sparks.GetComponent<ParticleSystemRenderer>();
            sr.velocityScale = 0.035f;
            sr.lengthScale = 1f;

            shells = MakeSystem("Shells", WeaponModels.Brass, 1f, 0f, ParticleSystemRenderMode.Mesh, 120);
            var shr = shells.GetComponent<ParticleSystemRenderer>();
            shr.mesh = ShellMesh();
            shr.alignment = ParticleSystemRenderSpace.Local;
            var shMain = shells.main;
            shMain.startRotation3D = true;
            var col = shells.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = Layers.GroundMask;
            col.bounce = 0.35f;
            col.dampen = 0.45f;
            col.quality = Application.isMobilePlatform ? ParticleSystemCollisionQuality.Low : ParticleSystemCollisionQuality.Medium;
            var rot = shells.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-12f, 12f);
            rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.z = new ParticleSystem.MinMaxCurve(-12f, 12f);

            bloodMat = MaterialLibrary.Transparent("FxBloodDecal", new Color(0.42f, 0.02f, 0.02f, 0.95f), 0.55f);
            bloodMat.mainTexture = SplatTexture();
            holeMat = MaterialLibrary.Transparent("FxBulletHole", new Color(1f, 1f, 1f, 1f), 0.1f);
            holeMat.mainTexture = HoleTexture();
            poolMat = MaterialLibrary.Transparent("FxBloodPool", new Color(0.3f, 0.01f, 0.01f, 0.97f), 0.85f);
            poolMat.mainTexture = PoolTexture();

            var mb = new MeshBuilder(1);
            mb.AddQuad(0, new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), Vector2.zero, Vector2.one);
            quad = mb.ToMesh("FxQuad");

            // Explosions & burning wrecks
            Material fireMat = add != null ? new Material(add) : particle;
            fireMat.mainTexture = FireTexture();
            if (fireMat.HasProperty("_TintColor")) fireMat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            fire = MakeSystem("Fire", fireMat, -0.25f, 0.5f, ParticleSystemRenderMode.Billboard, 700);
            var fcol = fire.colorOverLifetime;
            var fg = new Gradient();
            fg.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.15f), 0.3f), new GradientColorKey(new Color(0.6f, 0.12f, 0.03f), 1f) },
                       new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fcol.color = fg;
            Material smokeMat = MaterialLibrary.Particle("FxSmoke", SmokeTexture(), new Color(0.5f, 0.5f, 0.5f, 0.5f));
            bigSmoke = MakeSystem("BigSmoke", smokeMat, -0.04f, 1.1f, ParticleSystemRenderMode.Billboard, 500);
            var srot = bigSmoke.rotationOverLifetime;
            srot.enabled = true;
            srot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            debris = MakeSystem("Debris", MaterialLibrary.Lit("FxDebris", new Color(0.12f, 0.11f, 0.1f), null, 0.1f), 1f, 0f, ParticleSystemRenderMode.Mesh, 200);
            debris.GetComponent<ParticleSystemRenderer>().mesh = DebrisMesh();
            var dmain = debris.main;
            dmain.startRotation3D = true;
            var dcol = debris.collision;
            dcol.enabled = true;
            dcol.type = ParticleSystemCollisionType.World;
            dcol.mode = ParticleSystemCollisionMode.Collision3D;
            dcol.collidesWith = Layers.GroundMask;
            dcol.bounce = 0.3f;
            dcol.dampen = 0.5f;
            dcol.quality = ParticleSystemCollisionQuality.Low;
            var drot = debris.rotationOverLifetime;
            drot.enabled = true;
            drot.separateAxes = true;
            drot.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
            drot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            drot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            scorchMat = MaterialLibrary.Transparent("FxScorch", new Color(0.02f, 0.02f, 0.02f, 0.85f), 0.05f);
            scorchMat.mainTexture = PoolTexture();
            ringMat = add != null ? new Material(add) : particle;
            ringMat.mainTexture = RingTexture();
            if (ringMat.HasProperty("_TintColor")) ringMat.SetColor("_TintColor", new Color(0.6f, 0.5f, 0.4f, 0.35f));
        }

        // ------------------------------------------------------------------ fire, smoke, explosions

        public static void EmitFire(Vector3 pos, float size, Vector3 vel, float life)
        {
            Emit(I.fire, pos, vel, size, life, new Color32(255, 255, 255, 255));
        }

        public static void EmitSmoke(Vector3 pos, float size, Vector3 vel, float life, byte shade, byte alpha)
        {
            Emit(I.bigSmoke, pos, vel, size, life, new Color32(shade, shade, shade, alpha));
        }

        /// <summary>The visual part of an explosion: fireball, smoke column, sparks, debris, shock ring, flash and scorch.</summary>
        public static void ExplosionFX(Vector3 pos, float radius, Vector3 groundNormal)
        {
            CombatFX f = I;
            bool mobile = Application.isMobilePlatform;
            float s = radius / 7f;
            int nFire = mobile ? 26 : 48;
            for (int i = 0; i < nFire; i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y) * 0.8f + 0.2f;
                Emit(f.fire, pos + d * Random.Range(0.2f, 1.2f) * s, d * Random.Range(2f, 9f) * s, Random.Range(1.2f, 3.2f) * s, Random.Range(0.35f, 0.9f), new Color32(255, 255, 255, 255));
            }
            for (int i = 0; i < (mobile ? 18 : 34); i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y);
                byte shade = (byte)Random.Range(25, 60);
                Emit(f.bigSmoke, pos + d * Random.Range(0.3f, 1.8f) * s + Vector3.up * 0.5f, (d * Random.Range(0.8f, 3f) + Vector3.up * Random.Range(1.5f, 4f)) * s,
                     Random.Range(2.2f, 4.5f) * s, Random.Range(3.5f, 7f), new Color32(shade, shade, shade, 210));
            }
            for (int i = 0; i < (mobile ? 30 : 60); i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y) + 0.2f;
                Emit(f.sparks, pos, d.normalized * Random.Range(8f, 26f) * s, Random.Range(0.03f, 0.07f), Random.Range(0.4f, 1.4f), new Color32(255, 190, 90, 255));
            }
            for (int i = 0; i < (mobile ? 10 : 22); i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y) + 0.4f;
                Emit(f.debris, pos + Vector3.up * 0.3f, d.normalized * Random.Range(5f, 14f) * s, Random.Range(0.6f, 2.2f), Random.Range(3f, 6f), new Color32(255, 255, 255, 255),
                     new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)));
            }
            for (int i = 0; i < 14; i++)
                Emit(f.dust, pos + Random.insideUnitSphere * radius * 0.4f, (Random.insideUnitSphere + Vector3.up) * 3f, Random.Range(1.5f, 3f) * s, Random.Range(1.5f, 3f), new Color32(120, 108, 92, 120));

            // Shock ring along the ground
            Transform ring = null;
            for (int i = 0; i < f.rings.Count; i++) if (!f.rings[i].gameObject.activeSelf) { ring = f.rings[i]; f.ringAge[i] = 0f; f.ringSize[i] = radius * 2.6f; break; }
            if (ring == null)
            {
                var go = new GameObject("ShockRing");
                go.transform.SetParent(f.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = f.quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = f.ringMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                ring = go.transform;
                f.rings.Add(ring);
                f.ringAge.Add(0f);
                f.ringSize.Add(radius * 2.6f);
            }
            ring.gameObject.SetActive(true);
            ring.position = pos + groundNormal * 0.3f;
            ring.rotation = Quaternion.LookRotation(-groundNormal);
            ring.localScale = Vector3.one * 0.5f;

            // Flash
            Light l = null;
            for (int i = 0; i < f.flashes.Count; i++) if (!f.flashes[i].enabled) { l = f.flashes[i]; f.flashLife[i] = 0.55f; f.flashPeak[i] = 9f; break; }
            if (l == null)
            {
                var lg = new GameObject("ExplosionLight");
                lg.transform.SetParent(f.transform, false);
                l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.color = new Color(1f, 0.62f, 0.3f);
                f.flashes.Add(l);
                f.flashLife.Add(0.55f);
                f.flashPeak.Add(9f);
            }
            l.transform.position = pos + Vector3.up * 1.5f;
            l.range = radius * 4.5f;
            l.intensity = 9f;
            l.enabled = true;

            // Scorch mark
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out hit, 4f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                f.PlaceDecal(f.scorchMat, hit.point, hit.normal, radius * 0.9f, hit.collider);
        }

        ParticleSystem MakeSystem(string name, Material mat, float gravity, float sizeGrow, ParticleSystemRenderMode mode, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = Application.isMobilePlatform ? max / 2 : max;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = false;
            if (sizeGrow > 0f)
            {
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 1f + sizeGrow * 3f));
            }
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = mode;
            r.shadowCastingMode = mode == ParticleSystemRenderMode.Mesh ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = mode == ParticleSystemRenderMode.Mesh;
            ps.Play();
            return ps;
        }

        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, float life, Color32 color, Vector3 rot3 = default(Vector3))
        {
            var ep = new ParticleSystem.EmitParams();
            ep.position = pos;
            ep.velocity = vel;
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = color;
            if (rot3 != Vector3.zero) ep.rotation3D = rot3;
            else ep.rotation = Random.Range(0f, 360f);
            ps.Emit(ep, 1);
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Bullet entering a body: spray + mist toward the shooter, exit spray + splatter behind.</summary>
        public static void BloodHit(Vector3 point, Vector3 dir, Vector3 normal, float amount, Transform ignoreRoot)
        {
            CombatFX f = I;
            int n = Mathf.RoundToInt((Application.isMobilePlatform ? 10 : 18) * amount);
            for (int i = 0; i < n; i++)
            {
                // Mostly out of the exit side, some back toward the shooter
                Vector3 d = (i % 3 == 0 ? -dir : dir) + Random.insideUnitSphere * 0.55f;
                Vector3 v = d.normalized * Random.Range(1.2f, 4.5f) + Vector3.up * Random.Range(0.2f, 1.2f);
                byte r = (byte)Random.Range(80, 125);
                Emit(f.blood, point + Random.insideUnitSphere * 0.03f, v, Random.Range(0.018f, 0.05f), Random.Range(0.35f, 0.85f), new Color32(r, 4, 4, 255));
            }
            for (int i = 0; i < Mathf.Max(2, n / 4); i++)
                Emit(f.mist, point + dir * 0.05f, dir * Random.Range(0.4f, 1.4f) + Random.insideUnitSphere * 0.4f,
                     Random.Range(0.12f, 0.26f) * amount, Random.Range(0.25f, 0.5f), new Color32(120, 8, 8, 150));

            // Exit splatter on whatever is behind the target
            RaycastHit hit;
            Vector3 start = point + dir * 0.35f;
            for (int k = 0; k < (amount > 1.2f ? 2 : 1); k++)
            {
                Vector3 d = (dir + Random.insideUnitSphere * 0.25f + Vector3.down * 0.25f).normalized;
                if (Physics.Raycast(start, d, out hit, 3.2f, Layers.GroundMask, QueryTriggerInteraction.Ignore) && !IsUnder(hit.transform, ignoreRoot))
                    f.PlaceDecal(f.bloodMat, hit.point, hit.normal, Random.Range(0.35f, 0.75f) * Mathf.Lerp(1.2f, 0.6f, hit.distance / 3.2f), hit.collider);
            }
            // Drips on the ground below
            if (Physics.Raycast(point + Vector3.up * 0.1f, Vector3.down, out hit, 2.5f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                f.PlaceDecal(f.bloodMat, hit.point + Vector3.ProjectOnPlane(dir, Vector3.up) * Random.Range(0.1f, 0.5f), hit.normal, Random.Range(0.15f, 0.32f), hit.collider);
        }

        /// <summary>Bullet hitting the world: dust or sparks, and a hole on static surfaces.</summary>
        public static void SurfaceHit(RaycastHit hit, Vector3 dir, bool metal)
        {
            CombatFX f = I;
            Vector3 n = hit.normal;
            Vector3 refl = Vector3.Reflect(dir, n);
            if (metal)
            {
                for (int i = 0; i < 9; i++)
                    Emit(f.sparks, hit.point, (refl + Random.insideUnitSphere * 0.6f).normalized * Random.Range(3f, 9f), Random.Range(0.012f, 0.025f), Random.Range(0.1f, 0.3f), new Color32(255, 200, 120, 255));
            }
            else
            {
                Color32 c = GroundColor(hit);
                for (int i = 0; i < 6; i++)
                    Emit(f.dust, hit.point + n * 0.03f, (n + Random.insideUnitSphere * 0.5f).normalized * Random.Range(0.4f, 1.8f), Random.Range(0.08f, 0.2f), Random.Range(0.5f, 1.1f), c);
                for (int i = 0; i < 4; i++)
                    Emit(f.blood, hit.point + n * 0.02f, (refl + n + Random.insideUnitSphere * 0.4f).normalized * Random.Range(1.5f, 3.5f), Random.Range(0.01f, 0.025f), Random.Range(0.25f, 0.5f), new Color32((byte)(c.r * 0.6f), (byte)(c.g * 0.6f), (byte)(c.b * 0.6f), 255));
            }
            if (hit.rigidbody == null)
                f.PlaceDecal(f.holeMat, hit.point, n, Random.Range(0.07f, 0.1f), hit.collider);
        }

        public static void MuzzleSmoke(Vector3 pos, Vector3 dir, float amount)
        {
            CombatFX f = I;
            for (int i = 0; i < Mathf.RoundToInt(3 * amount); i++)
                Emit(f.smoke, pos + dir * 0.03f, dir * Random.Range(0.3f, 1.1f) + Random.insideUnitSphere * 0.15f + Vector3.up * 0.15f,
                     Random.Range(0.06f, 0.14f), Random.Range(0.6f, 1.3f), new Color32(200, 200, 200, 70));
        }

        public static void EjectShell(Vector3 pos, Vector3 right, Vector3 up, Vector3 fwd, bool shotgunShell)
        {
            CombatFX f = I;
            Vector3 v = right * Random.Range(1.6f, 2.6f) + up * Random.Range(1.2f, 2.2f) - fwd * Random.Range(0.1f, 0.6f);
            Emit(f.shells, pos, v, shotgunShell ? 1.9f : 1f, 4f, shotgunShell ? new Color32(200, 30, 30, 255) : new Color32(255, 255, 255, 255),
                 new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)));
        }

        public static void Tracer(Vector3 from, Vector3 to, float width)
        {
            CombatFX f = I;
            LineRenderer lr = null;
            for (int i = 0; i < f.tracers.Count; i++)
                if (!f.tracers[i].enabled) { lr = f.tracers[i]; f.tracerTime[i] = 0.06f; break; }
            if (lr == null)
            {
                var go = new GameObject("Tracer");
                go.transform.SetParent(f.transform, false);
                lr = go.AddComponent<LineRenderer>();
                Shader add = Shader.Find("Legacy Shaders/Particles/Additive");
                var m = add != null ? new Material(add) : MaterialLibrary.Particle("FxSoft", SoftTexture(), Color.white);
                m.mainTexture = TracerTexture();
                if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(1f, 0.75f, 0.4f, 0.6f));
                lr.sharedMaterial = m;
                lr.positionCount = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.textureMode = LineTextureMode.Stretch;
                f.tracers.Add(lr);
                f.tracerTime.Add(0.06f);
            }
            // Only a short streak of the path, starting a little in front of the muzzle
            Vector3 d = to - from;
            float len = d.magnitude;
            Vector3 a = from + d.normalized * Mathf.Min(len * 0.1f, 2f);
            Vector3 b = from + d.normalized * Mathf.Min(len, Random.Range(6f, 18f));
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = width;
            lr.endWidth = width * 0.6f;
            lr.enabled = true;
        }

        /// <summary>Starts a blood pool that slowly spreads under a body.</summary>
        public static void BloodPool(Vector3 pos, float maxSize)
        {
            CombatFX f = I;
            RaycastHit hit;
            if (!Physics.Raycast(pos + Vector3.up * 0.6f, Vector3.down, out hit, 2.5f, Layers.GroundMask, QueryTriggerInteraction.Ignore)) return;
            var go = new GameObject("BloodPool");
            go.transform.SetParent(f.transform, false);
            go.transform.position = hit.point + hit.normal * 0.014f;
            go.transform.rotation = Quaternion.LookRotation(-hit.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            go.transform.localScale = Vector3.one * 0.05f;
            go.AddComponent<MeshFilter>().sharedMesh = f.quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = f.poolMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            f.pools.Add(new Pool { t = go.transform, size = maxSize, grow = Random.Range(7f, 11f) });
            int maxPools = Application.isMobilePlatform ? 6 : 14;
            while (f.pools.Count > maxPools) { Destroy(f.pools[0].t.gameObject); f.pools.RemoveAt(0); }
        }

        // ------------------------------------------------------------------ internals

        void PlaceDecal(Material m, Vector3 pos, Vector3 normal, float size, Collider on)
        {
            Transform t;
            if (decals.Count < MaxDecals)
            {
                var go = new GameObject("Decal");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                t = go.transform;
                decals.Add(t);
            }
            else
            {
                t = decals[decalNext];
                decalNext = (decalNext + 1) % decals.Count;
                t.SetParent(transform, false);
            }
            t.GetComponent<MeshRenderer>().sharedMaterial = m;
            t.position = pos + normal * 0.012f;
            t.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            t.localScale = Vector3.one * size;
            // Stick to moving things (cars, bodies) instead of floating in the air
            if (on != null && on.attachedRigidbody != null) t.SetParent(on.transform, true);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < tracers.Count; i++)
            {
                if (!tracers[i].enabled) continue;
                tracerTime[i] -= dt;
                if (tracerTime[i] <= 0f) tracers[i].enabled = false;
            }
            for (int i = 0; i < rings.Count; i++)
            {
                if (!rings[i].gameObject.activeSelf) continue;
                ringAge[i] += dt;
                float k = ringAge[i] / 0.45f;
                if (k >= 1f) { rings[i].gameObject.SetActive(false); continue; }
                rings[i].localScale = Vector3.one * Mathf.Lerp(0.5f, ringSize[i], 1f - (1f - k) * (1f - k));
            }
            for (int i = 0; i < flashes.Count; i++)
            {
                if (!flashes[i].enabled) continue;
                flashLife[i] -= dt;
                if (flashLife[i] <= 0f) { flashes[i].enabled = false; continue; }
                float k = flashLife[i] / 0.55f;
                flashes[i].intensity = flashPeak[i] * k * k * (0.85f + Random.value * 0.3f);
            }
            for (int i = pools.Count - 1; i >= 0; i--)
            {
                Pool p = pools[i];
                if (p.t == null) { pools.RemoveAt(i); continue; }
                p.age += dt;
                float k = 1f - Mathf.Exp(-p.age / p.grow * 2.2f);
                p.t.localScale = Vector3.one * Mathf.Max(0.05f, p.size * k);
            }
        }

        static bool IsUnder(Transform t, Transform root)
        {
            return root != null && t != null && t.IsChildOf(root);
        }

        static Color32 GroundColor(RaycastHit hit)
        {
            if (hit.collider is TerrainCollider) return new Color32(120, 104, 80, 160);
            return new Color32(150, 148, 142, 150);
        }

        // ------------------------------------------------------------------ procedural textures & meshes

        static Texture2D soft, splat, hole, pool, tracer;
        static Mesh shellMesh;

        static Texture2D SoftTexture()
        {
            if (soft != null) return soft;
            const int S = 64;
            soft = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f + 0.5f) / (S * 0.5f), dy = (y - S * 0.5f + 0.5f) / (S * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    px[y * S + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            soft.SetPixels(px);
            soft.Apply(true);
            soft.wrapMode = TextureWrapMode.Clamp;
            return soft;
        }

        /// <summary>Irregular blood splatter: a blotchy centre, radial streaks and loose droplets.</summary>
        static Texture2D SplatTexture()
        {
            if (splat != null) return splat;
            const int S = 128;
            splat = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var a = new float[S * S];
            var rnd = new System.Random(91);
            System.Action<float, float, float> blob = (cx, cy, rad) =>
            {
                for (int y = Mathf.Max(0, (int)(cy - rad - 2)); y < Mathf.Min(S, (int)(cy + rad + 2)); y++)
                    for (int x = Mathf.Max(0, (int)(cx - rad - 2)); x < Mathf.Min(S, (int)(cx + rad + 2)); x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        float n = Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * rad * 0.45f;
                        float v = Mathf.Clamp01((rad + n - d) * 0.6f);
                        a[y * S + x] = Mathf.Max(a[y * S + x], v);
                    }
            };
            blob(S * 0.5f, S * 0.5f, S * 0.2f);
            for (int i = 0; i < 7; i++)
                blob(S * 0.5f + (float)(rnd.NextDouble() - 0.5) * S * 0.3f, S * 0.5f + (float)(rnd.NextDouble() - 0.5) * S * 0.3f, S * (0.06f + (float)rnd.NextDouble() * 0.08f));
            for (int i = 0; i < 14; i++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float len = S * (0.22f + (float)rnd.NextDouble() * 0.24f);
                for (float t = 0.15f; t < 1f; t += 0.04f)
                    blob(S * 0.5f + Mathf.Cos(ang) * len * t, S * 0.5f + Mathf.Sin(ang) * len * t, Mathf.Lerp(S * 0.035f, S * 0.008f, t));
                blob(S * 0.5f + Mathf.Cos(ang) * len * 1.08f, S * 0.5f + Mathf.Sin(ang) * len * 1.08f, S * (0.01f + (float)rnd.NextDouble() * 0.015f));
            }
            var px = new Color[S * S];
            for (int i = 0; i < px.Length; i++)
            {
                float shade = 0.75f + Mathf.PerlinNoise((i % S) * 0.1f, (i / S) * 0.1f) * 0.35f;
                px[i] = new Color(shade, shade, shade, a[i]);
            }
            splat.SetPixels(px);
            splat.Apply(true);
            splat.wrapMode = TextureWrapMode.Clamp;
            return splat;
        }

        static Texture2D PoolTexture()
        {
            if (pool != null) return pool;
            const int S = 128;
            pool = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = 0.78f + (Mathf.PerlinNoise(x * 0.05f + 3f, y * 0.05f + 7f) - 0.5f) * 0.45f;
                    float a = Mathf.Clamp01((edge - r) * 9f);
                    float shade = 0.8f + Mathf.PerlinNoise(x * 0.12f, y * 0.12f) * 0.25f;
                    px[y * S + x] = new Color(shade, shade, shade, a);
                }
            pool.SetPixels(px);
            pool.Apply(true);
            pool.wrapMode = TextureWrapMode.Clamp;
            return pool;
        }

        /// <summary>Bullet hole: dark centre, chipped grey ring, fading cracks.</summary>
        static Texture2D HoleTexture()
        {
            if (hole != null) return hole;
            const int S = 64;
            hole = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float chip = Mathf.PerlinNoise(Mathf.Cos(ang) * 3f + 5f, Mathf.Sin(ang) * 3f + 5f);
                    Color c;
                    if (r < 0.16f) c = new Color(0.03f, 0.03f, 0.03f, 1f);
                    else if (r < 0.3f + chip * 0.25f) c = new Color(0.22f, 0.21f, 0.2f, Mathf.Clamp01((0.55f + chip * 0.25f - r) * 4f));
                    else
                    {
                        float crack = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 5f + chip * 4f)), 40f);
                        c = new Color(0.2f, 0.2f, 0.2f, crack * Mathf.Clamp01(1f - r) * 0.7f);
                    }
                    px[y * S + x] = c;
                }
            hole.SetPixels(px);
            hole.Apply(true);
            hole.wrapMode = TextureWrapMode.Clamp;
            return hole;
        }

        static Texture2D TracerTexture()
        {
            if (tracer != null) return tracer;
            tracer = new Texture2D(32, 8, TextureFormat.RGBA32, false);
            var px = new Color[32 * 8];
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 32; x++)
                {
                    float v = 1f - Mathf.Abs(y - 3.5f) / 4f;
                    float along = Mathf.Sin(x / 31f * Mathf.PI);
                    px[y * 32 + x] = new Color(1f, 1f, 1f, v * v * along);
                }
            tracer.SetPixels(px);
            tracer.Apply(false);
            tracer.wrapMode = TextureWrapMode.Clamp;
            return tracer;
        }

        static Texture2D fireTex, smokeTex, ringTex;
        static Mesh debrisMesh;

        /// <summary>Soft flame puff with a noisy edge.</summary>
        static Texture2D FireTexture()
        {
            if (fireTex != null) return fireTex;
            const int S = 64;
            fireTex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float n = Mathf.PerlinNoise(x * 0.12f + 3f, y * 0.12f + 9f);
                    float a = Mathf.Clamp01((1f - r) * 1.6f - 0.25f + (n - 0.5f) * 0.8f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a * a);
                }
            fireTex.SetPixels(px);
            fireTex.Apply(true);
            fireTex.wrapMode = TextureWrapMode.Clamp;
            return fireTex;
        }

        /// <summary>Billowing smoke puff (several overlapping soft blobs).</summary>
        static Texture2D SmokeTexture()
        {
            if (smokeTex != null) return smokeTex;
            const int S = 128;
            smokeTex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var a = new float[S * S];
            var rnd = new System.Random(55);
            for (int k = 0; k < 9; k++)
            {
                float cx = S * (0.3f + (float)rnd.NextDouble() * 0.4f), cy = S * (0.3f + (float)rnd.NextDouble() * 0.4f);
                float rad = S * (0.16f + (float)rnd.NextDouble() * 0.14f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / rad;
                        float v = Mathf.Clamp01(1f - d);
                        a[y * S + x] = Mathf.Max(a[y * S + x], v * v * (3f - 2f * v));
                    }
            }
            var px = new Color[S * S];
            for (int i = 0; i < px.Length; i++)
            {
                float n = Mathf.PerlinNoise((i % S) * 0.07f, (i / S) * 0.07f);
                float shade = 0.75f + n * 0.4f;
                px[i] = new Color(shade, shade, shade, a[i] * (0.7f + n * 0.3f));
            }
            smokeTex.SetPixels(px);
            smokeTex.Apply(true);
            smokeTex.wrapMode = TextureWrapMode.Clamp;
            return smokeTex;
        }

        static Texture2D RingTexture()
        {
            if (ringTex != null) return ringTex;
            const int S = 128;
            ringTex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float v = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.16f);
                    px[y * S + x] = new Color(1f, 1f, 1f, v * v);
                }
            ringTex.SetPixels(px);
            ringTex.Apply(true);
            ringTex.wrapMode = TextureWrapMode.Clamp;
            return ringTex;
        }

        static Mesh DebrisMesh()
        {
            if (debrisMesh != null) return debrisMesh;
            var mb = new MeshBuilder(1);
            mb.AddBox(0, Vector3.zero, new Vector3(0.12f, 0.04f, 0.09f), Quaternion.Euler(12f, 30f, 7f));
            mb.AddBox(0, new Vector3(0.03f, 0.02f, 0f), new Vector3(0.07f, 0.05f, 0.05f), Quaternion.Euler(40f, 10f, 25f));
            debrisMesh = mb.ToMesh("Debris");
            return debrisMesh;
        }

        static Mesh ShellMesh()
        {
            if (shellMesh != null) return shellMesh;
            var mb = new MeshBuilder(1);
            mb.AddCylinder(0, new Vector3(0f, -0.0095f, 0f), 0.0048f, 0.019f, 8, Quaternion.identity);
            shellMesh = mb.ToMesh("Shell");
            return shellMesh;
        }
    }
}
