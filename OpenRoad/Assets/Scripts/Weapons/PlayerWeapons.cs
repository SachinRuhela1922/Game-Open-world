using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The player's weapons: pistol (user GLB), assault rifle, pump shotgun, RPG launcher and frag grenades.
    ///  - 1-5 select, X holsters, left mouse fires, right mouse aims, R reloads
    ///    (touch: GUN cycles, FIRE, AIM toggle, RELOAD).
    ///  - Bullets go where the crosshair points: a camera ray finds the target, a second ray from the
    ///    muzzle checks nothing is in the way. Head / body / leg damage, range falloff, shotgun pellets.
    ///  - The body turns with the camera, the spine leans into the aim, and two-bone IK puts both
    ///    hands on the weapon (long guns butt into the shoulder). Recoil kicks the view and the gun.
    /// Runs after the character's own posing (execution order 200).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class PlayerWeapons : MonoBehaviour
    {
        public static PlayerWeapons Instance { get; private set; }

        PlayerCharacterController body;
        VehicleInteraction interaction;
        CarCameraController camCtrl;
        Camera cam;

        WeaponDef[] defs;
        WeaponModel[] models;
        int[] mag, reserve;
        Transform rHand, lHand;
        Quaternion rHandBase, lHandBase;

        public int Current { get; private set; }
        int lastWeapon = 1;
        int pending = -1;
        float drawBlend, aimBlend, shoulderBlend;
        bool aimToggle, prevFire;
        float cooldown, bloom, kick, kickRot, flashTimer, pumpTimer;
        bool reloading;
        float reloadTimer, reloadTotal;
        int shellsToLoad;
        float sprintLower;
        readonly RaycastHit[] hits = new RaycastHit[24];

        // ---- read by the HUD ----
        public WeaponDef CurrentDef { get { return Current > 0 ? defs[Current] : null; } }
        public int Mag { get { return Current > 0 ? mag[Current] : 0; } }
        public int Reserve { get { return Current > 0 ? reserve[Current] : 0; } }
        public bool Reloading { get { return reloading; } }
        public float ReloadProgress { get { return reloading && reloadTotal > 0f ? 1f - reloadTimer / reloadTotal : 0f; } }
        public bool ShowCrosshair { get { return Current > 0 && drawBlend > 0.5f && interaction != null && interaction.IsOnFoot && RideSystem.Current == null; } }
        public float AimBlend { get { return aimBlend; } }
        public float SpreadDegrees { get { return CurrentSpread(); } }
        public float HitMarkerTime { get; private set; } = -10f;
        public bool HitMarkerKill { get; private set; }
        public bool HitMarkerHead { get; private set; }
        public int Kills { get; private set; }

        public void Init(PlayerCharacterController character, VehicleInteraction vi, CarCameraController cc, Camera c)
        {
            Instance = this;
            body = character;
            interaction = vi;
            camCtrl = cc;
            cam = c;
            defs = WeaponDef.All();
            models = new WeaponModel[6];
            mag = new int[6];
            reserve = new int[6];
            var holder = new GameObject("PlayerWeaponModels").transform;
            for (int k = 1; k <= 5; k++)
            {
                models[k] = WeaponModels.Build((WeaponKind)k, holder);
                mag[k] = defs[k].magSize;
                reserve[k] = defs[k].reserveMax;
            }
            rHand = Ragdoll.Hand(body.BoneRForearm);
            lHand = Ragdoll.Hand(body.BoneLForearm);
            if (rHand != null) rHandBase = rHand.localRotation;
            if (lHand != null) lHandBase = lHand.localRotation;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GameInput.WeaponDrawn = false;
            if (slowActive) { Time.timeScale = 1f; Time.fixedDeltaTime = 0.02f; }
        }

        // ------------------------------------------------------------------ input & state

        void Update()
        {
            if (body == null) return;
            UpdateSlowMo();
            if (GameInput.Down(KeyCode.F9))
            {
                Career.Unlimited = !Career.Unlimited;
                if (HUD.Instance != null) HUD.Instance.ShowMessage(Career.Unlimited ? "CHEAT ON: unlimited money, all guns, endless ammo" : "CHEAT OFF", 3f);
            }
            if (Career.Unlimited)
            {
                Career.TopUp();
                for (int k = 1; k <= 5; k++) reserve[k] = Mathf.Max(reserve[k], defs[k].reserveMax);
            }
            float dt = Time.deltaTime;
            bool onFoot = interaction != null && interaction.IsOnFoot && RideSystem.Current == null;
            bool blocked = PauseMenu.IsPaused || GameMenu.IsOpen || (HUD.Instance != null && HUD.Instance.FullMapOpen) || (PlayerHealth.Instance != null && PlayerHealth.Instance.Down);

            if (!onFoot)
            {
                // Back in the car: guns away, ammo restocked from the boot
                if (Current != 0 || drawBlend > 0f)
                {
                    SwitchTo(0);
                    drawBlend = aimBlend = 0f;
                }
                pending = -1;
                aimToggle = false;
                for (int k = 1; k <= 5; k++) reserve[k] = Mathf.Max(reserve[k], defs[k].reserveMax);
                if (arc != null) arc.enabled = false;
                ApplyToBody(dt, false);
                return;
            }

            // Lying down: guns away. Picking one stands the player back up first.
            if (body.IsProne)
            {
                if (CurrentOrPending() != 0) Select(0);
                aimToggle = false;
            }

            if (!blocked)
            {
                int key = GameInput.WeaponKeyPressed;
                if (key > 0 && body.IsProne) body.SetProne(false);
                if (key >= 0 && !body.IsProne) Select(key);
                if (GameInput.NextWeaponPressed)
                {
                    int n = CurrentOrPending();
                    for (int i = 0; i < 6; i++) { n = (n + 1) % 6; if (Career.OwnsWeapon(n)) break; }
                    Select(n);
                }
                if (GameInput.AimTogglePressed && !body.IsProne) { if (Current == 0) Select(lastWeapon); aimToggle = !aimToggle; }
                if (GameInput.ReloadPressed) StartReload();
            }

            cooldown -= dt;
            bool wantUp = Current > 0 && pending < 0;
            drawBlend = Mathf.MoveTowards(drawBlend, wantUp ? 1f : 0f, dt / (wantUp ? 0.32f : 0.22f));
            if (pending >= 0 && drawBlend <= 0.001f) { SwitchTo(pending); pending = -1; }

            bool aiming = Current > 0 && !blocked && !reloading && (GameInput.AimHeld || aimToggle);
            aimBlend = Mathf.MoveTowards(aimBlend, aiming && drawBlend > 0.6f ? 1f : 0f, dt * 6f);
            bool sprinting = body.PlanarSpeed > body.walkSpeed + 1.2f && aimBlend < 0.1f;
            sprintLower = Mathf.MoveTowards(sprintLower, sprinting ? 1f : 0f, dt * 4f);
            ApplyToBody(dt, Current > 0);

            bloom = Mathf.MoveTowards(bloom, 0f, dt * (Current > 0 ? Mathf.Max(2f, defs[Current].bloomMax * 2.5f) : 5f));
            kick = Mathf.Lerp(kick, 0f, dt * 16f);
            kickRot = Mathf.Lerp(kickRot, 0f, dt * 12f);
            if (flashTimer > 0f) flashTimer -= dt;
            if (throwAnim > 0f) throwAnim -= dt;
            UpdateReload(dt);
            UpdatePump(dt);

            // Firing
            bool fireHeld = !blocked && GameInput.FireHeld;
            bool firePressed = fireHeld && !prevFire;
            prevFire = fireHeld;
            if (Current == 0)
            {
                // Bare hands: a punch
                punchCooldown -= dt;
                if (firePressed && pending < 0 && !body.IsProne && punchCooldown <= 0f) { punchCooldown = 0.55f; Fists.Punch(body); }
                return;
            }
            if (reloading && defs[Current].perShellReload && firePressed && mag[Current] > 0) reloading = false;
            if (reloading || drawBlend < 0.85f || cooldown > 0f || pumpTimer > 0f) return;
            WeaponDef def = defs[Current];
            if (def.automatic ? fireHeld : firePressed)
            {
                if (mag[Current] > 0) Fire();
                else
                {
                    cooldown = 0.25f;
                    WeaponAudio.PlayAt(WeaponAudio.DryFire(), transform.position, 0.6f, 0f);
                    if (reserve[Current] > 0) StartReload();
                }
            }
        }

        int CurrentOrPending() { return pending >= 0 ? pending : Current; }

        void ApplyToBody(float dt, bool armed)
        {
            shoulderBlend = Mathf.MoveTowards(shoulderBlend, armed ? 1f : 0f, dt * 3.5f);
            if (camCtrl != null)
            {
                camCtrl.ShoulderBlend = Mathf.SmoothStep(0f, 1f, shoulderBlend);
                camCtrl.AimBlend = Mathf.SmoothStep(0f, 1f, aimBlend);
            }
            body.StrafeMode = armed && drawBlend > 0.2f;
            if (cam != null) body.StrafeYaw = freezeAim ? frozenYaw : cam.transform.eulerAngles.y;
            body.SpeedScale = Mathf.Lerp(1f, 0.55f, aimBlend);
            body.BlockSprint = aimBlend > 0.3f;
            GameInput.WeaponDrawn = armed;
        }

        float punchCooldown;

        /// <summary>Full ammo for every gun (bought at a gun shop).</summary>
        public void RefillAmmo()
        {
            for (int k = 1; k <= 5; k++) { reserve[k] = Mathf.Max(reserve[k], defs[k].reserveMax); mag[k] = defs[k].magSize; }
        }

        public string WeaponName(int k) { return k > 0 && k <= 5 ? defs[k].name : "Fists"; }

        public void Select(int k)
        {
            if (k < 0 || k > 5) return;
            if (!Career.OwnsWeapon(k))
            {
                if (HUD.Instance != null) HUD.Instance.ShowMessage("You don't own the " + defs[k].name + " - buy it at a Gun Shop", 2f);
                return;
            }
            if (k == CurrentOrPending()) return;
            reloading = false;
            pumpTimer = 0f;
            if (k == 0) aimToggle = false;
            if (Current == 0 && drawBlend <= 0.001f) { SwitchTo(k); return; }
            pending = k;
        }

        void SwitchTo(int k)
        {
            for (int i = 1; i <= 5; i++) if (models[i] != null) models[i].root.SetActive(false);
            Current = k;
            reloading = false;
            if (k > 0)
            {
                lastWeapon = k;
                models[k].root.SetActive(true);
                WeaponAudio.PlayAt(WeaponAudio.Draw(), transform.position, 0.6f, 0f);
                if (HUD.Instance != null) HUD.Instance.ShowMessage(defs[k].name, 1.2f);
            }
            else RestoreHands();
        }

        // ------------------------------------------------------------------ reload

        void StartReload()
        {
            if (Current == 0 || reloading || pending >= 0) return;
            WeaponDef def = defs[Current];
            if (mag[Current] >= def.magSize || reserve[Current] <= 0) return;
            reloading = true;
            if (def.perShellReload)
            {
                shellsToLoad = Mathf.Min(def.magSize - mag[Current], reserve[Current]);
                reloadTotal = 0.3f + shellsToLoad * def.reloadTime;
                reloadTimer = reloadTotal;
                shellTimer = 0.3f + def.reloadTime;
            }
            else
            {
                reloadTotal = reloadTimer = def.reloadTime;
                AudioClip rc = def.thrown ? WeaponAudio.PinPull() : (def.kind == WeaponKind.Pistol ? WeaponAudio.PistolReload() : WeaponAudio.RifleReload());
                WeaponAudio.PlayAt(rc, transform.position, 0.8f, 0f);
            }
        }

        float shellTimer;

        void UpdateReload(float dt)
        {
            if (!reloading || Current == 0) return;
            WeaponDef def = defs[Current];
            reloadTimer -= dt;
            if (def.perShellReload)
            {
                shellTimer -= dt;
                if (shellTimer <= 0f && shellsToLoad > 0)
                {
                    mag[Current]++;
                    reserve[Current]--;
                    shellsToLoad--;
                    shellTimer = def.reloadTime;
                    WeaponAudio.PlayAt(WeaponAudio.ShellInsert(), transform.position, 0.75f, 0f, Random.Range(0.95f, 1.05f));
                }
                if (shellsToLoad <= 0 || mag[Current] >= def.magSize || reserve[Current] <= 0)
                {
                    reloading = false;
                    pumpTimer = 0.05f;
                }
            }
            else if (reloadTimer <= 0f)
            {
                int take = Mathf.Min(def.magSize - mag[Current], reserve[Current]);
                mag[Current] += take;
                reserve[Current] -= take;
                reloading = false;
                ShowLoaded();
            }
        }

        void UpdatePump(float dt)
        {
            if (pumpTimer <= 0f) return;
            pumpTimer -= dt;
            if (pumpTimer <= 0f && Current == (int)WeaponKind.Shotgun)
            {
                WeaponModel m = models[Current];
                WeaponAudio.PlayAt(WeaponAudio.Pump(), transform.position, 0.8f, 0f);
                Transform t = m.root.transform;
                CombatFX.EjectShell(t.TransformPoint(m.ejectPort), t.right, t.up, t.forward, true);
                Invoke("ShellClink", 0.55f);
            }
        }

        void ShellClink()
        {
            WeaponAudio.PlayAt(WeaponAudio.ShellDrop(), transform.position + transform.right * 0.6f, 0.4f, 0.8f, Random.Range(0.9f, 1.15f), 2f);
        }

        // ------------------------------------------------------------------ shooting

        float CurrentSpread()
        {
            if (Current == 0) return 0f;
            WeaponDef def = defs[Current];
            float s = Mathf.Lerp(def.spreadHip, def.spreadAim, aimBlend);
            float move = Mathf.Clamp01(body.PlanarSpeed / 3f);
            s *= 1f + move * (1f - aimBlend * 0.5f);
            return s + bloom;
        }

        void Fire()
        {
            WeaponDef def = defs[Current];
            WeaponModel m = models[Current];
            if (def.projectile) { FireRocket(def, m); return; }
            if (def.thrown) { ThrowGrenade(def, m); return; }
            mag[Current]--;
            cooldown = def.fireInterval;
            Transform gt = m.root.transform;
            Vector3 muzzle = gt.TransformPoint(m.muzzle);
            Vector3 camPos = cam.transform.position, camFwd = cam.transform.forward;
            // Start the camera ray at the player, so nothing between the camera and the player is hit
            float skip = Mathf.Max(0f, Vector3.Dot(body.transform.position + Vector3.up * 1.4f - camPos, camFwd) - 0.5f);
            float spread = CurrentSpread();

            bool anyHit = false, kill = false, head = false;
            for (int p = 0; p < def.pellets; p++)
            {
                Vector3 dir = Spread(camFwd, spread);
                Vector3 target = camPos + dir * (def.range + skip);
                RaycastHit h;
                if (Cast(camPos + dir * skip, dir, def.range, out h)) target = h.point;
                Vector3 md = target - muzzle;
                float len = md.magnitude;
                if (len < 0.01f) continue;
                md /= len;
                Vector3 end = target;
                if (Cast(muzzle, md, len + 0.25f, out h))
                {
                    end = h.point;
                    Impact(h, md, def, Vector3.Distance(muzzle, h.point), ref anyHit, ref kill, ref head);
                }
                if (def.pellets == 1 || p % 3 == 0) CombatFX.Tracer(muzzle, end, def.kind == WeaponKind.Shotgun ? 0.012f : 0.018f);
            }

            // Flash, smoke, brass, sound, recoil
            flashTimer = 0.045f;
            m.flash.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float fs = def.kind == WeaponKind.Shotgun ? 0.24f : (def.kind == WeaponKind.Rifle ? 0.17f : 0.12f);
            m.flash.localScale = Vector3.one * fs * Random.Range(0.8f, 1.2f);
            CombatFX.MuzzleSmoke(muzzle, gt.forward, def.kind == WeaponKind.Shotgun ? 2.5f : 1f);
            if (def.kind == WeaponKind.Shotgun) pumpTimer = 0.32f;
            else
            {
                CombatFX.EjectShell(gt.TransformPoint(m.ejectPort), gt.right, gt.up, gt.forward, false);
                if (Random.value < 0.5f) Invoke("ShellClink", 0.5f);
            }
            AudioClip clip = def.kind == WeaponKind.Shotgun ? WeaponAudio.ShotgunShot() : (def.kind == WeaponKind.Rifle ? WeaponAudio.RifleShot() : WeaponAudio.PistolShot());
            WeaponAudio.PlayAt(clip, muzzle, 1f, 0.25f, Random.Range(0.95f, 1.05f), 8f);
            float aimK = Mathf.Lerp(1f, 0.65f, aimBlend);
            if (camCtrl != null) camCtrl.AddRecoil(def.recoilPitch * aimK * Random.Range(0.85f, 1.15f), Random.Range(-1f, 1f) * def.recoilYaw * aimK);
            kick += def.kickBack;
            kickRot += def.kickAngle;
            bloom = Mathf.Min(bloom + def.bloomPerShot, def.bloomMax);
            if (NpcManager.Instance != null) NpcManager.Instance.OnGunshot(transform.position, 65f);

            if (anyHit)
            {
                HitMarkerTime = Time.time;
                HitMarkerKill = kill;
                HitMarkerHead = head;
                WeaponAudio.PlayAt(WeaponAudio.HitTick(kill), transform.position, kill ? 0.5f : 0.35f, 0f);
                if (kill && head) StartSlowMo(0.55f, 0.3f);
            }
            if (mag[Current] == 0 && reserve[Current] > 0) Invoke("AutoReload", 0.35f);
        }

        void AutoReload() { if (Current > 0 && mag[Current] == 0) StartReload(); }

        // ------------------------------------------------------------------ RPG & grenades

        float throwAnim;
        LineRenderer arc;
        readonly Vector3[] arcPts = new Vector3[48];

        void FireRocket(WeaponDef def, WeaponModel m)
        {
            mag[Current]--;
            cooldown = def.fireInterval;
            Transform gt = m.root.transform;
            Vector3 muzzle = gt.TransformPoint(m.muzzle);
            Vector3 camPos = cam.transform.position;
            Vector3 fwd = Spread(cam.transform.forward, CurrentSpread());
            float skip = Mathf.Max(0f, Vector3.Dot(body.transform.position + Vector3.up * 1.4f - camPos, fwd) - 0.5f);
            Vector3 target = camPos + fwd * 300f;
            RaycastHit h;
            if (Cast(camPos + fwd * skip, fwd, 300f, out h)) target = h.point;
            Vector3 dir = (target - muzzle).normalized;
            Rocket.Launch(muzzle + dir * 0.15f, dir, body.transform);
            if (m.warhead != null) m.warhead.gameObject.SetActive(false);

            // Back-blast: fire and a big cloud out of the rear of the tube
            Vector3 back = gt.TransformPoint(m.backblast);
            for (int i = 0; i < 16; i++)
                CombatFX.EmitSmoke(back + Random.insideUnitSphere * 0.1f, Random.Range(0.6f, 1.5f), -gt.forward * Random.Range(3f, 9f) + Random.insideUnitSphere * 1.2f, Random.Range(1.5f, 3.2f), 205, 170);
            for (int i = 0; i < 5; i++)
                CombatFX.EmitFire(back, Random.Range(0.4f, 0.8f), -gt.forward * Random.Range(4f, 8f) + Random.insideUnitSphere, 0.15f);
            flashTimer = 0.06f;
            if (m.flash != null) m.flash.localScale = Vector3.one * 0.32f;
            WeaponAudio.PlayAt(WeaponAudio.RocketLaunch(), muzzle, 1f, 0.3f, Random.Range(0.95f, 1.05f), 10f);
            if (camCtrl != null) { camCtrl.AddRecoil(def.recoilPitch, Random.Range(-1f, 1f) * def.recoilYaw); camCtrl.Shake(0.35f); }
            kick += def.kickBack;
            kickRot += def.kickAngle;
            if (NpcManager.Instance != null) NpcManager.Instance.OnGunshot(transform.position, 70f);
            if (reserve[Current] > 0) Invoke("AutoReload", 0.45f);
        }

        Vector3 ThrowVelocity(Vector3 aimDir)
        {
            return aimDir * Mathf.Lerp(13f, 17f, aimBlend) + Vector3.up * 3.4f;
        }

        void ThrowGrenade(WeaponDef def, WeaponModel m)
        {
            mag[Current]--;
            cooldown = def.fireInterval;
            throwAnim = 0.35f;
            Vector3 aimDir = cam.transform.forward;
            Vector3 pos = m.root.transform.position + aimDir * 0.2f;
            Grenade.Throw(pos, ThrowVelocity(aimDir), body.GetComponent<CharacterController>());
            ShowLoaded();
            WeaponAudio.PlayAt(WeaponAudio.Throw(), transform.position, 0.6f, 0f);
            if (reserve[Current] > 0) Invoke("AutoReload", 0.5f);
        }

        /// <summary>Shows the rocket on the launcher / the grenade in the hand when one is loaded.</summary>
        void ShowLoaded()
        {
            for (int k = 4; k <= 5; k++)
            {
                WeaponModel m = models[k];
                if (m == null) continue;
                bool loaded = mag[k] > 0;
                if (m.warhead != null) m.warhead.gameObject.SetActive(loaded);
                if (k == (int)WeaponKind.Grenade && m.root.transform.childCount > 0) m.root.transform.GetChild(0).gameObject.SetActive(loaded);
            }
        }

        /// <summary>Dotted throw arc with gravity, stopping where it lands.</summary>
        void DrawArc(Vector3 start, Vector3 v)
        {
            if (arc == null)
            {
                var go = new GameObject("GrenadeArc");
                arc = go.AddComponent<LineRenderer>();
                Shader add = Shader.Find("Legacy Shaders/Particles/Additive");
                var mat = add != null ? new Material(add) : MaterialLibrary.Particle("FxSoft", null, Color.white);
                if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", new Color(1f, 0.85f, 0.5f, 0.35f));
                arc.sharedMaterial = mat;
                arc.widthMultiplier = 0.035f;
                arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                arc.receiveShadows = false;
                arc.numCapVertices = 2;
            }
            Vector3 p = start, vel = v;
            int n = 0;
            arcPts[n++] = p;
            int mask = Layers.GroundMask | (1 << Layers.Traffic) | (1 << Layers.PlayerCar);
            for (int i = 0; i < arcPts.Length - 1; i++)
            {
                Vector3 next = p + vel * 0.05f;
                vel += Physics.gravity * 0.05f;
                RaycastHit h;
                if (Physics.Linecast(p, next, out h, mask, QueryTriggerInteraction.Ignore)) { arcPts[n++] = h.point; break; }
                p = next;
                arcPts[n++] = p;
            }
            arc.positionCount = n;
            arc.SetPositions(arcPts);
            arc.enabled = true;
        }

        public void CountExplosionKill()
        {
            Kills++;
            HitMarkerTime = Time.time;
            HitMarkerKill = true;
            HitMarkerHead = false;
        }

        // ------------------------------------------------------------------ slow motion on headshot kills

        float slowUntil, slowScale = 1f;
        bool slowActive;

        void StartSlowMo(float realSeconds, float scale)
        {
            if (PauseMenu.IsPaused) return;
            slowUntil = Time.unscaledTime + realSeconds;
            slowScale = scale;
            slowActive = true;
            Time.timeScale = scale;
            Time.fixedDeltaTime = 0.02f * scale;
        }

        void UpdateSlowMo()
        {
            if (!slowActive || PauseMenu.IsPaused) return;
            if (Time.unscaledTime >= slowUntil || Time.timeScale >= 0.999f)
            {
                if (Mathf.Abs(Time.timeScale - slowScale) < 0.001f) Time.timeScale = 1f;
                Time.fixedDeltaTime = 0.02f;
                slowActive = false;
            }
        }

        Vector3 Spread(Vector3 fwd, float deg)
        {
            if (deg <= 0f) return fwd;
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(deg * Mathf.Deg2Rad);
            return (fwd + cam.transform.right * r.x + cam.transform.up * r.y).normalized;
        }

        /// <summary>Nearest bullet hit, skipping the player and any trigger that is not an NPC hitbox.</summary>
        bool Cast(Vector3 origin, Vector3 dir, float dist, out RaycastHit best)
        {
            best = default(RaycastHit);
            int n = Physics.RaycastNonAlloc(origin, dir, hits, dist, Layers.ShotMask, QueryTriggerInteraction.Collide);
            float bd = float.MaxValue;
            bool found = false;
            Transform self = body.transform;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(self)) continue;
                if (c.isTrigger && c.GetComponent<NpcHitbox>() == null) continue;
                if (hits[i].distance < bd) { bd = hits[i].distance; best = hits[i]; found = true; }
            }
            return found;
        }

        void Impact(RaycastHit h, Vector3 dir, WeaponDef def, float dist, ref bool anyHit, ref bool kill, ref bool head)
        {
            float falloff = dist <= def.falloffStart ? 1f : Mathf.Lerp(1f, 0.35f, (dist - def.falloffStart) / Mathf.Max(1f, def.range - def.falloffStart));
            NpcHitbox hb = h.collider.GetComponent<NpcHitbox>();
            if (hb != null && hb.Owner != null && !hb.Owner.Dead)
            {
                NpcWalker w = hb.Owner;
                bool isHead = hb.IsHead;
                bool legs = !isHead && h.point.y - w.transform.position.y < w.Height * 0.47f;
                float dmg = def.damage * (isHead ? 4f : (legs ? 0.6f : 1f)) * falloff;
                w.TakeHit(dmg, h.point, dir, def.impulse * (isHead ? 1.15f : 1f), isHead);
                CombatFX.BloodHit(h.point, dir, h.normal, isHead ? 1.7f : 1f, w.transform);
                WeaponAudio.PlayAt(WeaponAudio.ImpactFlesh(), h.point, 0.75f, 1f, Random.Range(0.9f, 1.1f), 3f);
                anyHit = true;
                if (w.Dead)
                {
                    if (!kill) Kills++;
                    kill = true;
                    head |= isHead;
                }
                return;
            }
            if (h.collider.gameObject.layer == Layers.Ragdoll)
            {
                Corpse c = h.collider.GetComponentInParent<Corpse>();
                if (c != null) c.Wake();
                if (h.rigidbody != null) h.rigidbody.AddForceAtPosition(dir * def.impulse * 0.8f, h.point, ForceMode.Impulse);
                CombatFX.BloodHit(h.point, dir, h.normal, 0.8f, c != null ? c.transform : null);
                WeaponAudio.PlayAt(WeaponAudio.ImpactFlesh(), h.point, 0.6f, 1f, Random.Range(0.9f, 1.1f), 3f);
                return;
            }
            int layer = h.collider.gameObject.layer;
            CarDamage cd = h.collider.GetComponentInParent<CarDamage>();
            if (cd != null) { cd.ApplyDamage(def.damage * 0.55f * falloff, h.point, false); anyHit = true; }
            bool metal = cd != null || h.rigidbody != null || layer == Layers.Traffic || layer == Layers.PlayerCar;
            CombatFX.SurfaceHit(h, dir, metal);
            if (h.rigidbody != null && !h.rigidbody.isKinematic) h.rigidbody.AddForceAtPosition(dir * def.impulse * 0.25f, h.point, ForceMode.Impulse);
            WeaponAudio.PlayAt(metal ? WeaponAudio.ImpactMetal() : WeaponAudio.ImpactGround(), h.point, 0.55f, 1f, Random.Range(0.9f, 1.12f), 3f);
        }

        // ------------------------------------------------------------------ posing (after the body animation)

        void LateUpdate()
        {
            if (body == null || models == null) return;
            for (int k = 1; k <= 5; k++)
                if (models[k] != null && models[k].flash != null)
                {
                    bool on = k == Current && flashTimer > 0f;
                    if (models[k].flash.gameObject.activeSelf != on) models[k].flash.gameObject.SetActive(on);
                    if (models[k].flashLight != null) { models[k].flashLight.enabled = on; models[k].flashLight.intensity = on ? 3.5f : 0f; }
                }
            if (arc != null) arc.enabled = false;
            if (Current == 0 || drawBlend <= 0.001f || !body.HasBoneRig || cam == null) return;
            if (rHand != null) rHand.localRotation = rHandBase;
            if (lHand != null) lHand.localRotation = lHandBase;

            WeaponDef def = defs[Current];
            WeaponModel m = models[Current];
            Transform root = body.transform;
            Vector3 up = Vector3.up;
            Vector3 cf = root.forward, cr = root.right;
            Vector3 aimDir = freezeAim ? frozenDir : cam.transform.forward;
            float w = Mathf.SmoothStep(0f, 1f, drawBlend);

            // Aim point (so the gun converges on what the crosshair is on)
            Vector3 camPos = freezeAim ? frozenPos : cam.transform.position;
            float skip = Mathf.Max(0f, Vector3.Dot(root.position + up * 1.4f - camPos, aimDir) - 0.5f);
            Vector3 aimPoint = camPos + aimDir * 80f;
            RaycastHit ah;
            if (Cast(camPos + aimDir * skip, aimDir, 200f, out ah)) aimPoint = ah.point;

            // 1. Spine and head lean into the aim; twist makes up for the body lagging the camera
            float pitchDown = -Mathf.Asin(Mathf.Clamp(aimDir.y, -1f, 1f)) * Mathf.Rad2Deg;
            float yawDiff = Mathf.DeltaAngle(root.eulerAngles.y, freezeAim ? frozenYaw : cam.transform.eulerAngles.y);
            if (body.BoneSpine != null)
                body.BoneSpine.rotation = Quaternion.AngleAxis(yawDiff * 0.85f * w, up) * Quaternion.AngleAxis(pitchDown * 0.55f * w, cr) * body.BoneSpine.rotation;
            if (body.BoneHead != null)
                body.BoneHead.rotation = Quaternion.AngleAxis(pitchDown * 0.3f * w, cr) * body.BoneHead.rotation;
            if (body.BoneRArm == null || body.BoneLArm == null) return;

            // 2. Weapon placement
            Vector3 rSh = body.BoneRArm.position, lSh = body.BoneLArm.position;
            Vector3 shMid = (rSh + lSh) * 0.5f;
            Vector3 aimRight = Vector3.Cross(up, aimDir).normalized;
            float lower = Mathf.Lerp(10f, 0f, aimBlend) + sprintLower * 35f;
            Vector3 gunPos;
            Quaternion gunRot;
            if (def.thrown)
            {
                // Grenade: held at the chest, cocked back over the shoulder while aiming
                Vector3 ready = rSh + cf * 0.22f - up * 0.22f + cr * 0.02f;
                Vector3 cocked = rSh - aimDir * 0.12f + up * 0.16f + cr * 0.06f;
                gunPos = Vector3.Lerp(ready, cocked, aimBlend);
                if (throwAnim > 0f) gunPos = Vector3.Lerp(rSh + aimDir * 0.55f + up * 0.05f, gunPos, throwAnim / 0.35f);
                gunRot = Quaternion.LookRotation(aimDir, up);
            }
            else if (def.longGun)
            {
                Vector3 pocket = rSh + (shMid - rSh) * 0.3f - up * Mathf.Lerp(0.07f, 0.04f, aimBlend) + cf * 0.03f;
                if (def.projectile) pocket = rSh + (shMid - rSh) * 0.12f + up * 0.11f;
                Vector3 dir = (aimPoint - pocket).normalized;
                dir = Quaternion.AngleAxis(lower, aimRight) * dir;
                gunRot = Quaternion.LookRotation(dir, up);
                gunPos = pocket - gunRot * m.butt;
            }
            else
            {
                Vector3 grip = shMid + aimDir * Mathf.Lerp(0.36f, 0.45f, aimBlend) - up * Mathf.Lerp(0.12f, 0.05f, aimBlend) + aimRight * 0.03f;
                grip -= up * sprintLower * 0.2f;
                Vector3 dir = (aimPoint - grip).normalized;
                dir = Quaternion.AngleAxis(lower * 1.6f, aimRight) * dir;
                gunRot = Quaternion.LookRotation(dir, up);
                gunPos = grip;
            }

            // Reload: tilt the gun toward the chest
            if (reloading)
            {
                float rw = Mathf.Sin(Mathf.Clamp01(ReloadProgress) * Mathf.PI);
                gunRot = gunRot * Quaternion.Euler(-28f * rw, 0f, 32f * rw);
                gunPos = Vector3.Lerp(gunPos, shMid + cf * 0.32f - up * 0.2f, 0.35f * rw);
            }
            // Recoil
            Vector3 gf = gunRot * Vector3.forward;
            gunPos -= gf * kick;
            gunRot = Quaternion.AngleAxis(-kickRot, gunRot * Vector3.right) * gunRot;

            // Drawing: come up from the right hip
            Vector3 hipPos = root.position + up * 0.92f + cr * 0.2f + cf * 0.05f;
            Quaternion hipRot = Quaternion.LookRotation(-up * 0.9f + cf * 0.3f, cf);
            gunPos = Vector3.Lerp(hipPos, gunPos, w);
            gunRot = Quaternion.Slerp(hipRot, gunRot, w);
            m.root.transform.SetPositionAndRotation(gunPos, gunRot);

            // 3. Hands on the weapon (two-bone IK)
            Transform gt = m.root.transform;
            Vector3 rTarget = gt.TransformPoint(m.rightWrist);
            Vector3 lTarget = gt.TransformPoint(m.leftWrist);
            if (reloading && !def.perShellReload)
            {
                // Support hand drops to the magazine and back
                float p = Mathf.Clamp01(ReloadProgress);
                float down = Mathf.Sin(Mathf.Clamp01((p - 0.1f) / 0.6f) * Mathf.PI);
                lTarget = Vector3.Lerp(lTarget, gt.TransformPoint(m.magWell) - up * 0.18f, down);
            }
            else if (reloading && def.perShellReload)
            {
                float cyc = Mathf.Repeat(Time.time / def.reloadTime, 1f);
                lTarget = Vector3.Lerp(lTarget, gt.TransformPoint(m.magWell + new Vector3(-0.02f, -0.06f, 0f)), Mathf.Sin(cyc * Mathf.PI));
            }
            else if (pumpTimer > 0f || (Current == (int)WeaponKind.Shotgun && cooldown > defs[Current].fireInterval - 0.6f && cooldown > 0f))
            {
                // Pump action: slide the support hand back and forward
                float t = Mathf.Clamp01(1f - (cooldown - (def.fireInterval - 0.6f)) / 0.6f);
                lTarget -= gt.forward * Mathf.Sin(t * Mathf.PI) * 0.09f;
            }
            Vector3 rHint = rSh - up * 0.6f + cr * 0.35f - cf * 0.15f;
            Vector3 lHint = lSh - up * 0.6f - cr * (def.longGun ? 0.05f : 0.35f) + cf * (def.longGun ? 0.2f : -0.1f);
            if (def.thrown)
            {
                rHint = rSh - up * 0.5f + cr * 0.5f - aimDir * 0.2f;
                lTarget = lSh + aimDir * 0.5f + up * 0.05f - cr * 0.05f;
                lHint = lSh - up * 0.6f - cr * 0.4f;
            }
            SolveTwoBone(body.BoneRArm, body.BoneRForearm, rHand, rTarget, rHint, w);
            SolveTwoBone(body.BoneLArm, body.BoneLForearm, lHand, lTarget, lHint, def.thrown ? w * aimBlend : w);
            if (def.thrown && aimBlend > 0.3f && mag[Current] > 0) DrawArc(gt.position, ThrowVelocity(aimDir));

            // Wrap the fingers round the grip / handguard
            Vector3 gu = gt.up, gr = gt.right;
            AlignHand(rHand, gf * 0.45f - gu * 0.85f - gr * 0.15f, w);
            AlignHand(lHand, def.longGun ? (gr * 0.7f + gu * 0.45f + gf * 0.35f) : (gf * 0.3f + gr * 0.6f - gu * 0.5f), w);
        }

        static void AlignHand(Transform hand, Vector3 desired, float w)
        {
            if (hand == null || hand.childCount == 0 || w <= 0f) return;
            Vector3 c = Vector3.zero;
            int n = 0;
            foreach (Transform ch in hand) { c += ch.position; n++; }
            Vector3 fingers = c / n - hand.position;
            if (fingers.sqrMagnitude < 1e-8f) return;
            Quaternion q = Quaternion.FromToRotation(fingers, desired.normalized);
            hand.rotation = Quaternion.Slerp(Quaternion.identity, q, w * 0.85f) * hand.rotation;
        }

        /// <summary>Analytic two-bone IK: bend the elbow to the right length, swing the chain onto the target, roll the elbow toward the hint.</summary>
        static void SolveTwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 hint, float weight)
        {
            if (a == null || b == null || c == null || weight <= 0f) return;
            target = Vector3.Lerp(c.position, target, weight);
            Vector3 ap = a.position, bp = b.position, cp = c.position;
            float lab = (bp - ap).magnitude, lbc = (cp - bp).magnitude;
            if (lab < 1e-4f || lbc < 1e-4f) return;
            float lat = Mathf.Clamp((target - ap).magnitude, Mathf.Abs(lab - lbc) + 1e-3f, lab + lbc - 1e-3f);

            float cur = Vector3.Angle(ap - bp, cp - bp);
            float want = Mathf.Acos(Mathf.Clamp((lab * lab + lbc * lbc - lat * lat) / (2f * lab * lbc), -1f, 1f)) * Mathf.Rad2Deg;
            Vector3 n = Vector3.Cross(ap - bp, cp - bp);
            if (n.sqrMagnitude < 1e-10f) n = Vector3.Cross(ap - bp, hint - bp);
            if (n.sqrMagnitude < 1e-10f) n = Vector3.up;
            b.rotation = Quaternion.AngleAxis(want - cur, n.normalized) * b.rotation;

            cp = c.position;
            a.rotation = Quaternion.FromToRotation(cp - ap, target - ap) * a.rotation;

            Vector3 axis = (target - ap).normalized;
            Vector3 pb = Vector3.ProjectOnPlane(b.position - ap, axis);
            Vector3 ph = Vector3.ProjectOnPlane(hint - ap, axis);
            if (pb.sqrMagnitude > 1e-8f && ph.sqrMagnitude > 1e-8f)
                a.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(pb, ph, axis), axis) * a.rotation;
        }

        void RestoreHands()
        {
            if (rHand != null) rHand.localRotation = rHandBase;
            if (lHand != null) lHand.localRotation = lHandBase;
        }

        // ------------------------------------------------------------------ automated checks

        /// <summary>Aims the camera at a world point (used by the weapon screenshot test).</summary>
        public void DebugAimAt(Vector3 point)
        {
            if (camCtrl == null || cam == null) return;
            Vector3 d = point - cam.transform.position;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            camCtrl.SetFootLook(yaw, pitch);
        }

        public void DebugSetAim(bool on) { aimToggle = on; }

        bool freezeAim;
        Vector3 frozenDir, frozenPos;
        float frozenYaw;

        /// <summary>Keeps the current aim while the camera is moved away for a side view.</summary>
        public void DebugFreezeAim(bool on)
        {
            if (on && cam != null) { frozenDir = cam.transform.forward; frozenPos = cam.transform.position; frozenYaw = cam.transform.eulerAngles.y; }
            freezeAim = on;
        }

        public void DebugFire()
        {
            if (Current > 0 && mag[Current] > 0 && drawBlend > 0.85f && !reloading) { pumpTimer = 0f; cooldown = 0f; Fire(); }
        }
    }
}
