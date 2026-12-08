using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// One wandering NPC. Road walkers stroll along the road shoulder (turning round at the road end),
    /// area walkers wander between random points around downtown, the villa, the forest or the fields,
    /// pausing now and then. They feel the ground with raycasts, steer around walls / trunks, and jump
    /// aside when the player's car comes at them.
    /// </summary>
    public class NpcWalker : MonoBehaviour
    {
        public enum Mode { Road, Area }

        public PlayerCharacterController Body { get; private set; }
        public string Place { get; private set; }
        /// <summary>Scripted behaviour (mission enemies, someone talking to the player): when set, it decides how the NPC moves.</summary>
        public NpcBrain Brain;
        /// <summary>Spawned by a mission: not recycled by the crowd and not replaced when killed.</summary>
        public bool Scripted;
        Renderer[] renderers;
        WorldGenerator world;

        Mode mode;
        RoadPath road;
        float roadDist;
        int roadDir;
        float roadSide;

        Rect area;
        Vector3 target;
        float idle;
        float walkSpeed;
        float curSpeed;
        float blockedTimer;

        Vector3 dodgeVel;
        float dodgeTimer;
        bool visible = true, posing = true, shadowsOn = true;
        float groundY;
        int frameOffset;

        // ---- Combat ----
        public float Health { get; private set; } = 100f;
        public void SetHealth(float h) { Health = h; }
        public bool Dead { get; private set; }
        public float Height { get; private set; } = 1.75f;
        public bool Panicking { get { return panicTimer > 0f; } }
        readonly List<Collider> hitboxes = new List<Collider>();
        Transform headBox;
        float panicTimer, panicSpeed, panicAngle;
        Vector3 panicFrom;

        /// <summary>Trigger hitboxes on the Pedestrian layer: body capsule + head sphere that follows the head bone.</summary>
        public void SetupHitboxes(float height)
        {
            Height = height;
            float hs = height / 1.75f;
            var body = new GameObject("Hitbox_Body");
            body.transform.SetParent(transform, false);
            body.layer = Layers.Pedestrian;
            var cap = body.AddComponent<CapsuleCollider>();
            cap.isTrigger = true;
            cap.radius = 0.23f * hs;
            cap.height = height - 0.24f * hs;
            cap.center = new Vector3(0f, cap.height * 0.5f + 0.02f, 0f);
            body.AddComponent<NpcHitbox>().Init(this, false);
            hitboxes.Add(cap);

            var head = new GameObject("Hitbox_Head");
            head.transform.SetParent(transform, false);
            head.transform.localPosition = new Vector3(0f, height - 0.11f * hs, 0.02f);
            head.layer = Layers.Pedestrian;
            var sc = head.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.115f * hs;
            head.AddComponent<NpcHitbox>().Init(this, true);
            hitboxes.Add(sc);
            headBox = head.transform;
        }

        void LateUpdate()
        {
            // Keep the head hitbox on the animated head
            if (headBox != null && posing && Body != null && Body.BoneHead != null)
                headBox.position = Body.BoneHead.position + transform.up * 0.07f * (Height / 1.75f);
        }

        /// <summary>Hit by a bullet. Kills (ragdoll) when health runs out, otherwise staggers and flees.</summary>
        public void TakeHit(float damage, Vector3 point, Vector3 dir, float impulse, bool head)
        {
            if (Dead) return;
            Health -= damage;
            if (Health <= 0f) { Die(point, dir, impulse); return; }
            Vector3 push = new Vector3(dir.x, 0f, dir.z).normalized;
            dodgeVel = push * 1.8f;
            dodgeTimer = 0.25f;
            Panic(point - dir * 12f, Random.Range(10f, 16f));
        }

        /// <summary>Killed by a blast: ragdoll thrown up and away from the explosion, with blood.</summary>
        public void KillByExplosion(Vector3 pos, float force, float radius)
        {
            if (Dead) return;
            Health = 0f;
            Vector3 center = transform.position + Vector3.up * Height * 0.55f;
            Vector3 dir = center - pos;
            dir.y = Mathf.Max(dir.y, 0f) + dir.magnitude * 0.6f;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
            Die(center, dir, force * 0.04f);
            CombatFX.BloodHit(center, dir, -dir, 2f, transform);
            Corpse corpse = GetComponent<Corpse>();
            if (corpse != null && corpse.rag != null)
            {
                foreach (Rigidbody rb in corpse.rag.bodies)
                    if (rb != null) rb.AddExplosionForce(force * rb.mass * 0.011f, pos, radius * 1.3f, 1.4f, ForceMode.Impulse);
                if (corpse.rag.pelvis != null)
                    corpse.rag.pelvis.AddTorque(Random.insideUnitSphere * 18f, ForceMode.VelocityChange);
            }
        }

        /// <summary>Stands the NPC still at a spot (automated checks).</summary>
        public void DebugHold(Vector3 p, Quaternion rot)
        {
            mode = Mode.Area;
            area = new Rect(p.x - 0.5f, p.z - 0.5f, 1f, 1f);
            Teleport(p, rot);
            target = p;
            idle = 9999f;
        }

        /// <summary>Run away from a threat (gunshots nearby).</summary>
        public void Panic(Vector3 threat, float seconds)
        {
            if (Dead || Scripted) return;
            panicFrom = threat;
            if (panicTimer <= 0f)
            {
                panicSpeed = Random.Range(3.5f, 4.6f);
                panicAngle = Random.Range(-35f, 35f);
            }
            panicTimer = Mathf.Max(panicTimer, seconds);
            if (mode == Mode.Road)
            {
                Vector3 p = transform.position;
                mode = Mode.Area;
                area = new Rect(p.x - 70f, p.z - 70f, 140f, 140f);
            }
            idle = 0f;
        }

        void Die(Vector3 point, Vector3 dir, float impulse)
        {
            Dead = true;
            panicTimer = 0f;
            foreach (Collider c in hitboxes) if (c != null) c.enabled = false;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (System.Array.IndexOf(renderers, r) < 0) continue;
                r.enabled = true;
                var smr = r as SkinnedMeshRenderer;
                if (smr != null) { smr.updateWhenOffscreen = true; smr.quality = SkinQuality.Auto; }
            }
            Body.enabled = false;
            enabled = false;
            if (NpcManager.Instance != null) NpcManager.Instance.OnKilled(this);
            transform.SetParent(null, true);

            Ragdoll.Result rag = Ragdoll.Build(transform, Body.Humanoid, Height);
            if (rag != null)
            {
                Vector3 walk = new Vector3(transform.forward.x, 0f, transform.forward.z) * curSpeed;
                Rigidbody nearest = rag.pelvis;
                float best = float.MaxValue;
                foreach (Rigidbody rb in rag.bodies)
                {
                    Compat.SetVelocity(rb, walk);
                    float d = (rb.worldCenterOfMass - point).sqrMagnitude;
                    if (d < best) { best = d; nearest = rb; }
                }
                nearest.AddForceAtPosition(dir * impulse, point, ForceMode.Impulse);
                rag.pelvis.AddForce(dir * impulse * 0.35f, ForceMode.Impulse);
            }
            else
            {
                gameObject.AddComponent<FallOver>().Init(dir);
            }
            gameObject.AddComponent<Corpse>().rag = rag;
        }

        public void Init(PlayerCharacterController body, WorldGenerator w)
        {
            Body = body;
            world = w;
            renderers = GetComponentsInChildren<Renderer>(true);
            var enabledList = new List<Renderer>();
            foreach (Renderer r in renderers) if (r.enabled) enabledList.Add(r);
            renderers = enabledList.ToArray();
            body.ControlEnabled = false;
            body.SetCollisionEnabled(false);
            frameOffset = Random.Range(0, 4);
        }

        public void SpawnOnRoad(RoadPath r, int pointIndex, System.Random rng)
        {
            mode = Mode.Road;
            road = r;
            roadDist = r.Distances[pointIndex];
            roadDir = rng.NextDouble() < 0.5 ? 1 : -1;
            roadSide = (rng.NextDouble() < 0.5 ? -1f : 1f) * (r.HalfWidth - 0.55f);
            walkSpeed = RandomSpeed(rng);
            Place = r.Name;
            Vector3 p, f;
            r.Sample(roadDist, out p, out f);
            Vector3 right = new Vector3(f.z, 0f, -f.x).normalized;
            Teleport(p + right * roadSide, Quaternion.LookRotation(new Vector3(f.x, 0f, f.z).normalized * roadDir, Vector3.up));
        }

        public void SpawnInArea(Vector3 pos, Rect bounds, string place, System.Random rng)
        {
            mode = Mode.Area;
            area = bounds;
            walkSpeed = RandomSpeed(rng);
            Place = place;
            idle = (float)rng.NextDouble() * 3f;
            Teleport(pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            PickTarget();
        }

        static float RandomSpeed(System.Random rng)
        {
            // Mostly strollers, a few brisk walkers and the occasional jogger
            double r = rng.NextDouble();
            if (r < 0.08) return 3.4f + (float)rng.NextDouble() * 0.8f;
            return 1.05f + (float)rng.NextDouble() * 0.55f;
        }

        void Teleport(Vector3 p, Quaternion rot)
        {
            gameObject.SetActive(true);
            panicTimer = 0f;
            p.y = Ground(p);
            groundY = p.y;
            transform.SetPositionAndRotation(p, rot);
            dodgeTimer = 0f;
            curSpeed = 0f;
            blockedTimer = 0f;
        }

        /// <summary>When set (not NaN) the NPC stands at this height instead of probing the ground (upper floors of buildings).</summary>
        public float PinY = float.NaN;

        float Ground(Vector3 p)
        {
            if (!float.IsNaN(PinY)) return PinY;
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, p.y + 3f, p.z), Vector3.down, out hit, 10f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return world != null ? world.SampleHeight(p.x, p.z) : p.y;
        }

        void PickTarget()
        {
            for (int i = 0; i < 12; i++)
            {
                Vector3 t = new Vector3(Random.Range(area.xMin, area.xMax), 0f, Random.Range(area.yMin, area.yMax));
                if (world != null && world.IsInLake(t.x, t.z, 3f)) continue;
                if (world != null && world.SlopeDegrees(t.x, t.z) > 30f) continue;
                target = t;
                return;
            }
            target = transform.position;
        }

        /// <summary>Jump out of the way of a car coming at us.</summary>
        public void Dodge(Vector3 carPos, Vector3 carVel)
        {
            if (dodgeTimer > 0f) return;
            Vector3 away = transform.position - carPos;
            away.y = 0f;
            Vector3 v = new Vector3(carVel.x, 0f, carVel.z);
            Vector3 side = Vector3.Cross(Vector3.up, v.normalized);
            if (Vector3.Dot(side, away) < 0f) side = -side;
            dodgeVel = side * 4.6f;
            dodgeTimer = 0.9f;
        }

        public void UpdateLod(Vector3 camPos)
        {
            float d2 = (transform.position - camPos).sqrMagnitude;
            bool vis = d2 < 115f * 115f;
            bool pose = d2 < 55f * 55f;
            bool shadow = d2 < 25f * 25f && GameSettings.Shadows && !Application.isMobilePlatform;
            if (shadow != shadowsOn)
            {
                shadowsOn = shadow;
                foreach (Renderer r in renderers)
                    if (r != null) r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (vis != visible)
            {
                visible = vis;
                foreach (Renderer r in renderers) if (r != null) r.enabled = vis;
            }
            if (pose != posing)
            {
                posing = pose;
                Body.enabled = pose;
            }
        }

        void Update()
        {
            if (PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            Vector3 pos = transform.position;
            Vector3 move = Vector3.zero;
            float wantSpeed = 0f;

            if (dodgeTimer > 0f)
            {
                dodgeTimer -= dt;
                move = dodgeVel;
                wantSpeed = dodgeVel.magnitude;
            }
            else if (Brain != null && Brain.Drive(this, dt, ref move, ref wantSpeed))
            {
            }
            else if (panicTimer > 0f)
            {
                // Flee from the gunfire, steering round obstacles
                panicTimer -= dt;
                Vector3 away = new Vector3(pos.x - panicFrom.x, 0f, pos.z - panicFrom.z);
                if (away.sqrMagnitude < 0.01f) away = transform.forward;
                Vector3 fwd = Quaternion.Euler(0f, panicAngle, 0f) * away.normalized;
                if ((Time.frameCount + frameOffset) % 3 == 0 && Physics.Raycast(pos + Vector3.up * 1.0f, fwd, 2.2f, Layers.GroundMask | (1 << Layers.PlayerCar), QueryTriggerInteraction.Ignore))
                    panicAngle += panicAngle >= 0f ? 50f : -50f;
                if (world != null && world.IsInLake(pos.x + fwd.x * 4f, pos.z + fwd.z * 4f, 1f)) panicAngle += 90f;
                move = fwd * panicSpeed;
                wantSpeed = panicSpeed;
                if (panicTimer <= 0f) { area = new Rect(pos.x - 40f, pos.z - 40f, 80f, 80f); PickTarget(); idle = Random.Range(2f, 5f); }
            }
            else if (mode == Mode.Road && road != null)
            {
                roadDist += roadDir * walkSpeed * dt;
                if (roadDist < 2f || roadDist > road.Length - 2f)
                {
                    roadDir = -roadDir;
                    roadDist = Mathf.Clamp(roadDist, 2f, road.Length - 2f);
                }
                Vector3 p, f;
                road.Sample(roadDist, out p, out f);
                Vector3 right = new Vector3(f.z, 0f, -f.x).normalized;
                Vector3 want = p + right * roadSide;
                move = new Vector3(want.x - pos.x, 0f, want.z - pos.z) / Mathf.Max(dt, 0.001f);
                if (move.magnitude > walkSpeed * 3f) move = move.normalized * walkSpeed * 3f;
                wantSpeed = walkSpeed;
            }
            else
            {
                if (idle > 0f)
                {
                    idle -= dt;
                }
                else
                {
                    Vector3 to = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
                    if (to.magnitude < 0.8f)
                    {
                        PickTarget();
                        if (Random.value < 0.4f) idle = Random.Range(1.5f, 5f);
                    }
                    else
                    {
                        Vector3 fwd = to.normalized;
                        // Steer round walls, trunks and parked cars
                        if ((Time.frameCount + frameOffset) % 4 == 0 && Physics.Raycast(pos + Vector3.up * 1.0f, fwd, 1.4f, Layers.GroundMask | (1 << Layers.PlayerCar), QueryTriggerInteraction.Ignore))
                        {
                            blockedTimer += dt * 4f;
                            if (blockedTimer > 0.5f) { PickTarget(); blockedTimer = 0f; }
                            fwd = Quaternion.Euler(0f, 70f, 0f) * fwd;
                        }
                        move = fwd * walkSpeed;
                        wantSpeed = walkSpeed;
                    }
                }
            }

            curSpeed = Mathf.MoveTowards(curSpeed, wantSpeed, dt * 6f);
            if (move.sqrMagnitude > 0.0001f)
            {
                Vector3 step = move.normalized * Mathf.Min(move.magnitude, Mathf.Max(curSpeed, 0.3f)) * dt;
                pos += step;
                Quaternion look = Quaternion.LookRotation(dodgeTimer > 0f ? new Vector3(-move.z, 0f, move.x) * -1f : move.normalized, Vector3.up);
                if (dodgeTimer > 0f) look = transform.rotation;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, 260f * dt);
            }

            // Follow the ground (every other frame is plenty)
            if (((Time.frameCount + frameOffset) & 1) == 0) groundY = Ground(pos);
            pos.y = Mathf.Lerp(pos.y, groundY, Mathf.Clamp01(dt * 14f));
            transform.position = pos;
            if (posing) Body.SetForcedWalk(curSpeed);
        }

        /// <summary>Someone is walking inside us: walk beside them instead, or head somewhere else.</summary>
        public void Separate(System.Random rng)
        {
            if (mode == Mode.Road && road != null)
            {
                float sign = Mathf.Sign(roadSide);
                float inner = Mathf.Abs(roadSide) - 0.85f;
                if (inner < road.HalfWidth - 2.4f) { roadDir = -roadDir; inner = road.HalfWidth - 0.55f; }
                roadSide = sign * inner;
                walkSpeed *= 0.9f + (float)rng.NextDouble() * 0.2f;
            }
            else PickTarget();
        }

        public bool NeedsRespawn
        {
            get
            {
                if (world == null) return false;
                Vector3 p = transform.position;
                return world.IsUnderwater(p) || p.y < -10f;
            }
        }
    }

    /// <summary>Scripted NPC behaviour. Drive returns true when it has set the movement for this frame.</summary>
    public abstract class NpcBrain
    {
        public abstract bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed);
        public virtual void OnKilled(NpcWalker w) { }
    }

    /// <summary>Marks an NPC hitbox collider (head or body) for the weapon code.</summary>
    public class NpcHitbox : MonoBehaviour
    {
        public NpcWalker Owner { get; private set; }
        public bool IsHead { get; private set; }
        public void Init(NpcWalker owner, bool head) { Owner = owner; IsHead = head; }
    }

    /// <summary>Fallback death for a model without a usable skeleton: topple over.</summary>
    public class FallOver : MonoBehaviour
    {
        Quaternion from, to;
        float t;
        public void Init(Vector3 dir)
        {
            Vector3 flat = new Vector3(dir.x, 0f, dir.z).normalized;
            if (flat.sqrMagnitude < 0.01f) flat = -transform.forward;
            from = transform.rotation;
            to = Quaternion.AngleAxis(88f, Vector3.Cross(Vector3.up, flat)) * from;
        }
        void Update()
        {
            t += Time.deltaTime * 1.8f;
            float k = Mathf.Clamp01(t);
            transform.rotation = Quaternion.Slerp(from, to, k * k);
            if (t >= 1f) enabled = false;
        }
    }

    /// <summary>
    /// Keeps a crowd of NPCs (built from every character GLB in Resources/Characters except the
    /// player's own model) around the player: on road shoulders, downtown between the towers,
    /// around the Tuscan villa, in the forests and on the open fields. Far-away NPCs are recycled
    /// into new spots ahead of you.
    /// </summary>
    public class NpcManager : MonoBehaviour
    {
        // Realistic people (scanned / photo-textured). The old stylised avatars are only a fallback.
        const string Npc = "Realistic/NPC/Characters/";
        static readonly string[] RealModels =
        {
            Npc + "eric_rigged_001_-_rigged_3d_business_man",
            Npc + "xander_model_character_man_rigged_realisitc",
            Npc + "black_boy_rigged_ready_for_ue4",
            Npc + "businessman_character_ankit_rigged",
            Npc + "valery_tpose_blender_rigged_woman",
            Npc + "human_3d_model_scanned_with_iphone_x",
            Npc + "hight_quality_realistic_girl_character",
        };
        static readonly float[] RealHeights = { 1.80f, 1.82f, 1.72f, 1.78f, 1.68f, 1.75f, 1.66f };
        // Lighter models more often, the 80k-triangle women a bit less
        static readonly float[] RealWeights = { 0.17f, 0.17f, 0.14f, 0.14f, 0.14f, 0.13f, 0.11f };

        static readonly string[] OldModels =
        {
            "Characters/avatar_2",
            "Characters/character_avatar",
            "Characters/elaina_-_wandering_witch__vrchatquest_avatar",
            "Characters/wiz_-_konosuba",
        };
        static readonly float[] OldHeights = { 1.76f, 1.80f, 1.58f, 1.70f };
        static readonly float[] OldWeights = { 0.38f, 0.38f, 0.08f, 0.16f };
        float[] Weights = OldWeights;

        WorldGenerator world;
        CarController car;
        Transform player;
        readonly List<NpcWalker> walkers = new List<NpcWalker>();
        System.Random rng = new System.Random(4242);
        float checkTimer;

        public int Count { get { return walkers.Count; } }
        public static NpcManager Instance { get; private set; }
        public int Kills { get; private set; }
        List<KeyValuePair<GameObject, float>> prefabs;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Init(WorldGenerator w, CarController playerCar, Transform playerCharacter)
        {
            world = w;
            car = playerCar;
            player = playerCharacter;
            if (!GameSettings.Pedestrians) return;

            prefabs = new List<KeyValuePair<GameObject, float>>();
            var weights = new List<float>();
            for (int i = 0; i < RealModels.Length; i++)
            {
                GameObject p = ModelLoader.Load(RealModels[i]);
                if (p == null) continue;
                prefabs.Add(new KeyValuePair<GameObject, float>(p, RealHeights[i]));
                weights.Add(RealWeights[i]);
            }
            if (prefabs.Count == 0)
            {
                for (int i = 0; i < OldModels.Length; i++)
                {
                    GameObject p = ModelLoader.Load(OldModels[i]);
                    if (p == null) continue;
                    prefabs.Add(new KeyValuePair<GameObject, float>(p, OldHeights[i]));
                    weights.Add(OldWeights[i]);
                }
            }
            float sum = 0f;
            foreach (float wgt in weights) sum += wgt;
            Weights = new float[weights.Count];
            for (int i = 0; i < weights.Count; i++) Weights[i] = weights[i] / Mathf.Max(0.001f, sum);
            if (prefabs.Count == 0) return;

            StartCoroutine(BuildCrowd());
        }

        /// <summary>An NPC was shot dead: it leaves the crowd, and a new one walks in from far away a bit later.</summary>
        public void OnKilled(NpcWalker w)
        {
            walkers.Remove(w);
            Kills++;
            if (w.Brain != null) w.Brain.OnKilled(w);
            if (w.Scripted) return;
            WantedSystem.Report(2f);
            if (prefabs != null && prefabs.Count > 0) StartCoroutine(Replace());
        }

        System.Collections.IEnumerator Replace()
        {
            yield return new WaitForSeconds(Random.Range(6f, 12f));
            NpcWalker nw = Spawn(RandomPick(), false);
            if (nw != null) Respawn(nw, 50f, 95f);
        }

        /// <summary>Gunfire: people nearby run for it (the closer, the more certain).</summary>
        public void OnGunshot(Vector3 pos, float radius)
        {
            foreach (NpcWalker w in walkers)
            {
                if (w == null || !w.gameObject.activeSelf) continue;
                float d = Vector3.Distance(w.transform.position, pos);
                if (d > radius) continue;
                if (d < radius * 0.5f || Random.value < 0.6f) w.Panic(pos, Random.Range(8f, 15f));
            }
        }

        int RandomPick()
        {
            float r = (float)rng.NextDouble(), acc = 0f;
            int pick = 0;
            for (int k = 0; k < prefabs.Count; k++) { acc += Weights[Mathf.Min(k, Weights.Length - 1)]; pick = k; if (r <= acc) break; }
            return pick;
        }

        /// <summary>A mission character standing at a spot (enemies, a contact): kept until the mission removes it.</summary>
        public NpcWalker SpawnScripted(Vector3 pos, Quaternion rot, NpcBrain brain) { return SpawnScripted(pos, rot, brain, 0); }

        /// <summary>As above; gender 1 = a man, 2 = a woman (when such a model is loaded), 0 = anyone.</summary>
        public NpcWalker SpawnScripted(Vector3 pos, Quaternion rot, NpcBrain brain, int gender)
        {
            if (prefabs == null || prefabs.Count == 0) return null;
            int pick = RandomPick();
            if (gender != 0)
            {
                var ok = new List<int>();
                for (int k = 0; k < prefabs.Count; k++)
                {
                    string n = prefabs[k].Key != null ? prefabs[k].Key.name.ToLowerInvariant() : "";
                    bool female = n.Contains("woman") || n.Contains("girl");
                    bool male = n.Contains("man") && !female || n.Contains("boy") || n.Contains("eric") || n.Contains("xander");
                    if ((gender == 2 && female) || (gender == 1 && male)) ok.Add(k);
                }
                if (ok.Count > 0) pick = ok[Random.Range(0, ok.Count)];
            }
            NpcWalker w = Spawn(pick, false);
            if (w == null) return null;
            w.Scripted = true;
            w.Brain = brain;
            w.DebugHold(pos, rot);
            return w;
        }

        /// <summary>A scripted character built from the model whose name contains the token (e.g. "girl").</summary>
        public NpcWalker SpawnScriptedModel(Vector3 pos, Quaternion rot, NpcBrain brain, string token)
        {
            if (prefabs == null || prefabs.Count == 0) return null;
            int pick = -1;
            for (int k = 0; k < prefabs.Count; k++)
                if (prefabs[k].Key != null && prefabs[k].Key.name.ToLowerInvariant().Contains(token)) { pick = k; break; }
            if (pick < 0) return SpawnScripted(pos, rot, brain, 2);
            NpcWalker w = Spawn(pick, false);
            if (w == null) return null;
            w.Scripted = true;
            w.Brain = brain;
            w.DebugHold(pos, rot);
            return w;
        }

        /// <summary>Removes a mission character that is still alive.</summary>
        public void Despawn(NpcWalker w)
        {
            if (w == null) return;
            walkers.Remove(w);
            Destroy(w.gameObject);
        }

        /// <summary>The nearest living, visible pedestrian within range (talking, punching).</summary>
        public NpcWalker Nearest(Vector3 p, float range)
        {
            NpcWalker best = null;
            float bd = range * range;
            foreach (NpcWalker w in walkers)
            {
                if (w == null || w.Dead || !w.gameObject.activeSelf) continue;
                float d = (w.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = w; }
            }
            return best;
        }

        NpcWalker Spawn(int pick, bool logStats)
        {
            var pf = prefabs[pick];
            float h = pf.Value * (0.95f + (float)rng.NextDouble() * 0.08f);
            float t0 = Time.realtimeSinceStartup;
            PlayerCharacterController body = CharacterBuilder.BuildNpc(pf.Key, h);
            if (body == null) return null;
            if (logStats)
            {
                int tris = 0, rends = 0;
                foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled) continue;
                    rends++;
                    Mesh m = r is SkinnedMeshRenderer sm ? sm.sharedMesh : (r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null);
                    if (m != null) for (int k = 0; k < m.subMeshCount; k++) tris += (int)m.GetIndexCount(k) / 3;
                }
                Debug.Log("[Open World Driver] NPC model " + pf.Key.name + ": " + rends + " renderers, " + tris + " tris, build " + ((Time.realtimeSinceStartup - t0) * 1000f).ToString("0") + " ms");
            }
            body.transform.SetParent(transform, true);
            var walker = body.gameObject.AddComponent<NpcWalker>();
            walker.Init(body, world);
            walker.SetupHitboxes(h);
            walkers.Add(walker);
            return walker;
        }

        /// <summary>Builds the NPCs one per frame after the world has loaded, so loading stays fast.</summary>
        System.Collections.IEnumerator BuildCrowd()
        {
            int q = GameSettings.Quality;
            int count = Application.isMobilePlatform ? 12 : (q == 0 ? 18 : (q == 1 ? 28 : 44));
            for (int i = 0; i < count; i++)
            {
                yield return null;
                int pick = i < prefabs.Count ? i : RandomPick();
                NpcWalker walker = Spawn(pick, i < prefabs.Count);
                if (walker == null) continue;
                Respawn(walker, 12f, 85f);
            }
            Debug.Log("[Open World Driver] Crowd: " + walkers.Count + " NPCs from " + prefabs.Count + " character models.");
        }

        Vector3 Focus
        {
            get
            {
                if (player != null && GameInput.IsOnFoot) return player.position;
                return car != null ? car.transform.position : Vector3.zero;
            }
        }

        void Respawn(NpcWalker w, float minR, float maxR)
        {
            Vector3 c = Focus;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = Mathf.Lerp(minR, maxR, (float)rng.NextDouble());
                float x = c.x + Mathf.Cos(a) * r, z = c.z + Mathf.Sin(a) * r;
                if (Mathf.Abs(x) > WorldGenerator.Half - 60f || Mathf.Abs(z) > WorldGenerator.Half - 60f) continue;
                if (world.IsInLake(x, z, 4f)) continue;

                // Downtown streets between the towers
                if (world.IsInDowntownPlaza(x, z, 0f))
                {
                    if (Physics.CheckSphere(new Vector3(x, world.CityHeight + 1.2f, z), 0.6f, Layers.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    w.SpawnInArea(new Vector3(x, world.CityHeight, z), Rect.MinMaxRect(20f, 22f, 320f, 318f), "Downtown", rng);
                    return;
                }
                // Around the Tuscan villa and its driveway
                if (world.IsNearVilla(x, z, 20f))
                {
                    Vector2 v = WorldGenerator.VillaPos;
                    w.SpawnInArea(new Vector3(x, 0f, z), Rect.MinMaxRect(8f, v.y - 26f, 78f, v.y + 26f), "Tuscan Villa", rng);
                    return;
                }
                // Forest hikers
                if (world.IsInBigForest(x, z, 0f) || world.IsInForestZone(x, z, 0f))
                {
                    if (world.SlopeDegrees(x, z) > 26f || rng.NextDouble() < 0.5) continue;
                    w.SpawnInArea(new Vector3(x, 0f, z), new Rect(x - 45f, z - 45f, 90f, 90f), "Forest", rng);
                    return;
                }
                // Roadside walkers (most common)
                RoadPath road;
                int idx;
                float dist;
                if (world.RoadIndex != null && world.RoadIndex.FindNearest(new Vector3(x, 0f, z), 60f, out road, out idx, out dist)
                    && !world.IsNearInterchange(road.Points[idx].x, road.Points[idx].z, 60f))
                {
                    w.SpawnOnRoad(road, idx, rng);
                    return;
                }
                // People out on the fields
                if (world.SlopeDegrees(x, z) < 18f && attempt > 12 && rng.NextDouble() < 0.4)
                {
                    w.SpawnInArea(new Vector3(x, 0f, z), new Rect(x - 35f, z - 35f, 70f, 70f), "Fields", rng);
                    return;
                }
            }
            w.gameObject.SetActive(false);
        }

        void Update()
        {
            if (walkers.Count == 0 || PauseMenu.IsPaused) return;
            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Focus;
            foreach (NpcWalker w in walkers) if (w.gameObject.activeSelf) w.UpdateLod(camPos);

            // Get out of the way of the player's car
            if (car != null && !GameInput.IsOnFoot && car.SpeedKmh > 8f)
            {
                Vector3 cp = car.transform.position;
                Vector3 cv = Compat.GetVelocity(car.Body);
                foreach (NpcWalker w in walkers)
                {
                    if (!w.gameObject.activeSelf) continue;
                    Vector3 rel = w.transform.position - cp;
                    rel.y = 0f;
                    float d = rel.magnitude;
                    if (d > 16f) continue;
                    Vector3 v = new Vector3(cv.x, 0f, cv.z);
                    float ahead = Vector3.Dot(rel, v.normalized);
                    float lateral = Vector3.Cross(v.normalized, rel).magnitude;
                    if (ahead > 0f && ahead < Mathf.Max(6f, v.magnitude * 1.1f) && lateral < 2.6f) w.Dodge(cp, v);
                }
            }

            checkTimer -= Time.deltaTime;
            if (checkTimer > 0f) return;
            checkTimer = 0.5f;
            Vector3 f = Focus;
            for (int i = 0; i < walkers.Count; i++)
            {
                NpcWalker a = walkers[i];
                if (!a.gameObject.activeSelf) continue;
                for (int j = i + 1; j < walkers.Count; j++)
                {
                    NpcWalker b = walkers[j];
                    if (!b.gameObject.activeSelf) continue;
                    Vector3 d = a.transform.position - b.transform.position;
                    if (d.x * d.x + d.z * d.z < 0.8f * 0.8f) { b.Separate(rng); break; }
                }
            }
            foreach (NpcWalker w in walkers)
            {
                if (w.Scripted) continue;
                float d = Vector3.Distance(w.transform.position, f);
                if (!w.gameObject.activeSelf || d > 115f || w.NeedsRespawn) Respawn(w, 45f, 95f);
            }
        }
    }
}
