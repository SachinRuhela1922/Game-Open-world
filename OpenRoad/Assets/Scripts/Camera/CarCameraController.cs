using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Smooth third-person car camera. C cycles: Chase -> Far Chase -> Hood -> Free Orbit.
    /// Move the mouse to look around the car (auto-returns behind the car in chase modes),
    /// mouse wheel zooms in orbit mode. Avoids clipping through buildings and terrain.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CarCameraController : MonoBehaviour
    {
        public enum Mode { Chase = 0, FarChase = 1, Hood = 2, Orbit = 3 }
        public static CarCameraController Instance { get; private set; }

        public Transform target;
        public Rigidbody targetBody;
        public Mode mode = Mode.Chase;
        public bool OnFootMode;
        /// <summary>Riding a big vehicle (train, yacht): chase distance multiplier and extra pivot height.</summary>
        public float RideScale = 1f, RideLift = 0f;
        /// <summary>Keep the mouse-look where it was (no swinging back behind the vehicle): tank turrets.</summary>
        public bool HoldAim;

        static readonly float[] Distances = { 6.3f, 10.5f, 0f, 9f };
        static readonly float[] FootDistances = { 3.6f, 5.6f, 2.1f, 4.8f };
        static readonly float[] Pitches = { 11f, 14f, 0f, 18f };
        static readonly string[] ModeNames = { "Chase camera", "Far chase camera", "Close / Hood camera", "Free orbit camera (mouse wheel to zoom)" };

        Camera cam;
        float yaw, yawVelocity;
        float yawOffset, pitchOffset;
        float orbitYaw, orbitDistance = 9f;
        float footYaw;
        float idleTimer;
        float currentDistance = 6f;
        bool prevOnFoot;

        /// <summary>0..1 while a gun is out: over-the-shoulder framing. Set by PlayerWeapons.</summary>
        public float ShoulderBlend { get; set; }
        /// <summary>0..1 while aiming down the sights: closer, narrower view. Set by PlayerWeapons.</summary>
        public float AimBlend { get; set; }

        public string ModeName { get { return ModeNames[(int)mode]; } }

        /// <summary>Gun recoil: kicks the view up (degrees) and a little sideways.</summary>
        public void AddRecoil(float up, float side)
        {
            pitchOffset = Mathf.Clamp(pitchOffset - up, OnFootMode ? -48f : -20f, 55f);
            footYaw += side;
            orbitYaw = footYaw;
        }

        float shake, shakeSeed;

        /// <summary>Camera shake (explosions, RPG launch). 0..~2, fades out over about a second.</summary>
        public void Shake(float amount)
        {
            if (amount <= 0f) return;
            shake = Mathf.Min(2f, Mathf.Max(shake, amount));
            shakeSeed = Random.Range(0f, 100f);
        }

        void ApplyShake()
        {
            if (shake <= 0.001f) { shake = 0f; return; }
            float t = Time.unscaledTime * 22f;
            float k = shake * shake;
            Vector3 jolt = new Vector3(Mathf.PerlinNoise(shakeSeed, t) - 0.5f, Mathf.PerlinNoise(shakeSeed + 7f, t) - 0.5f, Mathf.PerlinNoise(shakeSeed + 13f, t) - 0.5f);
            transform.position += transform.rotation * (jolt * 0.35f * k);
            transform.rotation = transform.rotation * Quaternion.Euler(jolt.x * 7f * k, jolt.y * 7f * k, jolt.z * 9f * k);
            shake = Mathf.MoveTowards(shake, 0f, Time.unscaledDeltaTime * 1.4f);
        }

        /// <summary>Points the on-foot camera along a yaw / pitch (used by automated checks).</summary>
        public void SetFootLook(float yawDeg, float pitchDeg)
        {
            footYaw = yawDeg;
            orbitYaw = yawDeg;
            yaw = yawDeg;
            yawVelocity = 0f;
            float basePitch = mode == Mode.Hood ? 10f : Pitches[(int)mode];
            pitchOffset = Mathf.Clamp(pitchDeg - basePitch, -48f, 55f);
        }

        void Awake()
        {
            Instance = this;
            cam = GetComponent<Camera>();
        }

        public void SetTarget(Transform t, Rigidbody body)
        {
            target = t;
            targetBody = body;
            if (OnFootMode && !prevOnFoot)
            {
                // Preserve current viewing angle cleanly when stepping out of the car
                footYaw = yaw;
                orbitYaw = yaw;
                yawOffset = 0f;
            }
            prevOnFoot = OnFootMode;
            if (!OnFootMode) SnapBehind();
        }

        public void SnapBehind()
        {
            if (target == null) return;
            yaw = target.eulerAngles.y;
            orbitYaw = yaw;
            footYaw = yaw;
            yawOffset = 0f;
            pitchOffset = 0f;
            yawVelocity = 0f;
            currentDistance = (OnFootMode ? FootDistances[(int)mode] : Distances[(int)mode]) > 0f
                ? (OnFootMode ? FootDistances[(int)mode] : Distances[(int)mode]) : 6f;
            LateUpdate();
        }

        public void NextMode()
        {
            mode = (Mode)(((int)mode + 1) % 4);
            yawOffset = 0f;
            pitchOffset = 0f;
            if (mode == Mode.Orbit && target != null) orbitYaw = target.eulerAngles.y;
            if (HUD.Instance != null) HUD.Instance.ShowMessage(ModeName, 1.5f);
        }

        void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.deltaTime;
            bool paused = PauseMenu.IsPaused;

            if (!paused && GameInput.CameraPressed) NextMode();

            Vector2 md = Vector2.zero;
            if (MobileControls.Active)
            {
                if (!paused) md = GameInput.TouchLook * GameSettings.MouseSensitivity;
                GameInput.TouchLook = Vector2.zero;
            }
            else if (!paused && Cursor.lockState == CursorLockMode.Locked)
                md = GameInput.MouseDelta * GameSettings.MouseSensitivity * 2.5f;

            bool mouseActive = md.sqrMagnitude > 0.0004f;
            if (mouseActive)
            {
                idleTimer = 0f;
                if (OnFootMode) { footYaw += md.x; orbitYaw = footYaw; }
                else if (mode == Mode.Orbit) orbitYaw += md.x;
                else yawOffset += md.x;
                pitchOffset = Mathf.Clamp(pitchOffset - md.y * (1f - 0.35f * AimBlend), OnFootMode ? -48f : -20f, 55f);
                if (OnFootMode && AimBlend > 0f) { footYaw -= md.x * 0.35f * AimBlend; orbitYaw = footYaw; }
            }
            else
            {
                idleTimer += dt;
            }

            if (mode == Mode.Orbit)
            {
                if (!paused) orbitDistance = Mathf.Clamp(orbitDistance - GameInput.MouseScroll * 1.5f, 4f, 25f);
            }
            else if (!OnFootMode && idleTimer > 1.5f && !HoldAim)
            {
                yawOffset = Mathf.LerpAngle(yawOffset, 0f, dt * 2.5f);
                pitchOffset = Mathf.Lerp(pitchOffset, 0f, dt * 2.5f);
            }

            float speed = targetBody != null ? Compat.GetVelocity(targetBody).magnitude : 0f;
            if (cam != null)
            {
                float fov = OnFootMode ? Mathf.Lerp(60f, 42f, AimBlend) + Mathf.Clamp01(speed / 50f) * 12f * (1f - ShoulderBlend)
                                       : (mode == Mode.Hood ? 68f : 60f) + Mathf.Clamp01(speed / 50f) * 12f;
                cam.fieldOfView = dt > 0f ? Mathf.Lerp(cam.fieldOfView, fov, dt * 3f) : fov;
            }

            if (mode == Mode.Hood && !OnFootMode)
            {
                yawOffset = Mathf.Clamp(yawOffset, -120f, 120f);
                transform.position = target.TransformPoint(new Vector3(0f, 1.22f, 0.3f));
                transform.rotation = target.rotation * Quaternion.Euler(Mathf.Clamp(pitchOffset * 0.6f, -20f, 30f), yawOffset, 0f);
                ApplyShake();
                return;
            }

            float desiredYaw = OnFootMode ? footYaw : (mode == Mode.Orbit ? orbitYaw : target.eulerAngles.y + yawOffset);
            float smooth = (OnFootMode || mode == Mode.Orbit) ? Mathf.Lerp(0.04f, 0.012f, ShoulderBlend) : 0.12f;
            yaw = dt > 0f ? Mathf.SmoothDampAngle(yaw, desiredYaw, ref yawVelocity, smooth) : desiredYaw;

            float[] activeDists = OnFootMode ? FootDistances : Distances;
            float distance = mode == Mode.Orbit ? (OnFootMode ? Mathf.Clamp(orbitDistance, 2.5f, 9f) : orbitDistance) : activeDists[(int)mode];
            if (OnFootMode) distance = Mathf.Lerp(distance, Mathf.Lerp(2.6f, 1.45f, AimBlend), ShoulderBlend);
            if (OnFootMode) distance *= Mathf.Lerp(1f, 0.85f, PlayerCharacterController.ProneBlend);
            else distance *= RideScale;
            float basePitch = (OnFootMode && mode == Mode.Hood) ? 10f : Pitches[(int)mode];
            float pitch = Mathf.Clamp(basePitch + pitchOffset, OnFootMode ? -38f : -10f, 75f);
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = target.position + Vector3.up * (OnFootMode ? Mathf.Lerp(1.38f + 0.1f * ShoulderBlend, 0.6f, PlayerCharacterController.ProneBlend) : 1.3f + RideLift);
            if (OnFootMode && ShoulderBlend > 0.001f)
            {
                // Over the right shoulder, kept out of walls
                Vector3 side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                float want = Mathf.Lerp(0.42f, 0.55f, AimBlend) * ShoulderBlend;
                RaycastHit sh;
                if (Physics.SphereCast(pivot, 0.2f, side, out sh, want, Layers.CameraCollisionMask, QueryTriggerInteraction.Ignore))
                    want = Mathf.Max(0f, sh.distance - 0.05f);
                pivot += side * want;
            }
            Vector3 dir = rot * Vector3.back;

            // keep the camera out of walls / terrain
            float allowed = distance;
            RaycastHit hit;
            if (Physics.SphereCast(pivot, 0.3f, dir, out hit, distance, Layers.CameraCollisionMask, QueryTriggerInteraction.Ignore))
                allowed = Mathf.Max(1.2f, hit.distance - 0.1f);
            if (allowed < currentDistance || dt <= 0f) currentDistance = allowed;
            else currentDistance = Mathf.Lerp(currentDistance, allowed, dt * 3f);

            Vector3 pos = pivot + dir * currentDistance;
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                float ground = terrain.SampleHeight(pos) + terrain.transform.position.y + 0.4f;
                if (pos.y < ground) pos.y = ground;
            }
            transform.position = pos;
            Vector3 look = pivot + Vector3.up * 0.2f - pos;
            if (look.sqrMagnitude > 0.0001f)
            {
                Quaternion lookRot = Quaternion.LookRotation(look, Vector3.up);
                // With a gun out the view looks exactly along yaw/pitch, so the crosshair is where you aim
                transform.rotation = OnFootMode && ShoulderBlend > 0f ? Quaternion.Slerp(lookRot, rot, ShoulderBlend) : lookRot;
            }
            ApplyShake();
        }
    }
}
