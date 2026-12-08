using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The motor yacht moored at Viceholow Marina. Walk onto the pier and press E to take the helm:
    /// W/S throttle, A/D steer, E to step ashore (onto a pier or a beach within ~40 m). It rides the
    /// swell, lifts its bow when it planes, and stops when the water gets too shallow.
    /// </summary>
    public class YachtController : Rideable
    {
        public static YachtController Instance { get; private set; }

        WorldGenerator world;
        Transform helm;
        float speed, yaw, steer;
        Vector3 pos;
        float bobT;

        const float MaxFwd = 17f, MaxRev = 3.5f;

        public static YachtController Spawn(WorldGenerator w, Transform parent, Vector3 mooring, float heading)
        {
            GameObject go = VehicleModels.Yacht(parent, "Yacht_SeaBreeze");
            var y = go.AddComponent<YachtController>();
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            y.world = w;
            y.pos = new Vector3(mooring.x, WorldGenerator.WaterLevel, mooring.z);
            y.yaw = heading;
            y.helm = new GameObject("Helm").transform;
            y.helm.SetParent(go.transform, false);
            y.helm.localPosition = new Vector3(0f, 2.4f + 2.4f, 0.1f);
            y.helm.localRotation = Quaternion.identity;
            y.FitHelmToDeck(go);
            Instance = y;
            y.Apply(0f);
            w.Landmarks.Add(new MapLandmark { Name = "Yacht", Pos = new Vector2(mooring.x, mooring.z), Kind = 4 });
            return y;
        }

        /// <summary>
        /// For the downloaded hull: give its meshes colliders (so the deck can be found and stood on
        /// when stepping aboard) and put the helm on the aft deck, found by casting down onto it.
        /// </summary>
        void FitHelmToDeck(GameObject go)
        {
            if (go.transform.Find(go.name + "_Model") == null) return;   // procedural yacht: helm already right
            int added = 0;
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                added++;
            }
            Physics.SyncTransforms();
            float deck = 1.7f, z = -7.5f;
            if (added > 0)
            {
                // the open aft deck: the first spot from the stern forward with a surface 1-3 m above the water
                for (float tz = -10.5f; tz <= -3f; tz += 0.5f)
                {
                    Vector3 from = go.transform.TransformPoint(new Vector3(0f, 14f, tz));
                    RaycastHit hit;
                    if (Physics.Raycast(from, Vector3.down, out hit, 20f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(go.transform))
                    {
                        float h = go.transform.InverseTransformPoint(hit.point).y;
                        if (h > 0.6f && h < 3.2f) { deck = h; z = tz; break; }
                    }
                }
            }
            helm.localPosition = new Vector3(0f, deck + 0.05f, z);
            Debug.Log("[Open World Driver] Yacht model: " + added + " mesh colliders, helm at deck " + deck.ToString("0.0") + " m, z " + z.ToString("0.0"));
        }

        public override string Title { get { return "yacht"; } }
        public override Transform Seat { get { return helm; } }
        public override float SpeedMs { get { return Mathf.Abs(speed); } }
        public override float CamScale { get { return 5.2f; } }
        public override float CamLift { get { return 7.5f; } }
        public override string BoardPrompt { get { return "Press  E  to take the yacht's helm"; } }
        public override string RidePrompt { get { return speed < 1f ? "W/S throttle, A/D steer - press  E  near the shore to step off" : ""; } }

        public override bool CanBoardFrom(Vector3 p)
        {
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 7f && new Vector2(d.x, d.z).magnitude < 15f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            rot = Quaternion.Euler(0f, yaw, 0f);
            at = Vector3.zero;
            if (Mathf.Abs(speed) > 3f) { reason = "Slow down before stepping off"; return false; }
            float best = float.MaxValue;
            bool found = false;
            Vector3 c = transform.position;
            for (float r = 6f; r <= 42f; r += 4f)
                for (int a = 0; a < 16; a++)
                {
                    Vector3 dir = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward;
                    Vector3 from = c + dir * r + Vector3.up * 40f;
                    RaycastHit hit;
                    if (!Physics.Raycast(from, Vector3.down, out hit, 90f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.transform.IsChildOf(transform)) continue;
                    if (hit.point.y < WorldGenerator.WaterLevel + 0.3f || Vector3.Angle(hit.normal, Vector3.up) > 35f) continue;
                    if (r < best) { best = r; at = hit.point + Vector3.up * 0.15f; rot = Quaternion.LookRotation(dir, Vector3.up); found = true; }
                }
            if (!found) reason = "Steer closer to the shore or a pier to step off";
            return found;
        }

        public override void OnBoard() { steer = 0f; }
        public override void OnLeave() { speed = 0f; }

        bool Navigable(Vector3 p)
        {
            if (Mathf.Abs(p.x) > WorldGenerator.Half + 1900f || Mathf.Abs(p.z) > WorldGenerator.Half + 1900f) return false;
            if (Mathf.Abs(p.x) >= WorldGenerator.Half - 4f || Mathf.Abs(p.z) >= WorldGenerator.Half - 4f) return true; // open sea past the terrain
            return world.SampleHeight(p.x, p.z) < WorldGenerator.WaterLevel - 0.7f;
        }

        void Update()
        {
            if (world == null) return;
            float dt = Time.deltaTime;
            bobT += dt;
            if (Aboard && !PauseMenu.IsPaused)
            {
                float thr = 0f, st = 0f;
                if (GameInput.Held(KeyCode.W) || GameInput.Held(KeyCode.UpArrow)) thr += 1f;
                if (GameInput.Held(KeyCode.S) || GameInput.Held(KeyCode.DownArrow)) thr -= 1f;
                if (GameInput.Held(KeyCode.D) || GameInput.Held(KeyCode.RightArrow)) st += 1f;
                if (GameInput.Held(KeyCode.A) || GameInput.Held(KeyCode.LeftArrow)) st -= 1f;
                if (Mathf.Abs(GameInput.TouchVertical) > 0.2f) thr += GameInput.TouchVertical;
                if (Mathf.Abs(GameInput.TouchHorizontal) > 0.2f) st += GameInput.TouchHorizontal;
                steer = Mathf.MoveTowards(steer, Mathf.Clamp(st, -1f, 1f), dt * 2.5f);
                float target = thr > 0.05f ? MaxFwd * thr : (thr < -0.05f ? -MaxRev : 0f);
                float a = Mathf.Abs(target) > Mathf.Abs(speed) ? 2.4f : 1.4f;
                speed = Mathf.MoveTowards(speed, target, a * dt);
            }
            else
            {
                speed = Mathf.MoveTowards(speed, 0f, 1.5f * dt);
                steer = Mathf.MoveTowards(steer, 0f, dt);
            }

            float turnRate = steer * 24f * Mathf.Clamp01(Mathf.Abs(speed) / 5f + 0.15f) * Mathf.Sign(speed == 0f ? 1f : speed);
            yaw += turnRate * dt;
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 next = pos + fwd * speed * dt;
            Vector3 bow = next + fwd * (speed >= 0f ? 13f : -13f);
            if (Navigable(bow) && Navigable(next)) pos = next;
            else
            {
                if (Mathf.Abs(speed) > 4f && HUD.Instance != null) HUD.Instance.ShowMessage("Too shallow!", 1.2f);
                speed = -speed * 0.2f;
            }
            Apply(dt);
        }

        void Apply(float dt)
        {
            float plane = Mathf.Clamp01(Mathf.Abs(speed) / MaxFwd);
            float swell = Mathf.Sin(bobT * 1.1f) * 0.12f + Mathf.Sin(bobT * 0.63f + 1.3f) * 0.08f;
            float y = WorldGenerator.WaterLevel + swell + plane * 0.35f;
            float pitch = -plane * 3.5f + Mathf.Sin(bobT * 0.9f) * 0.8f;
            float roll = -steer * plane * 6f + Mathf.Sin(bobT * 0.7f + 0.4f) * 1.2f;
            transform.SetPositionAndRotation(new Vector3(pos.x, y, pos.z), Quaternion.Euler(pitch, yaw, roll));
        }
    }
}
