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

        public Transform target;
        public Rigidbody targetBody;
        public Mode mode = Mode.Chase;
        public bool OnFootMode;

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

        public string ModeName { get { return ModeNames[(int)mode]; } }

        void Awake()
        {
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
            if (!paused && Cursor.lockState == CursorLockMode.Locked)
                md = GameInput.MouseDelta * GameSettings.MouseSensitivity * 2.5f;

            bool mouseActive = md.sqrMagnitude > 0.0004f;
            if (mouseActive)
            {
                idleTimer = 0f;
                if (OnFootMode) { footYaw += md.x; orbitYaw = footYaw; }
                else if (mode == Mode.Orbit) orbitYaw += md.x;
                else yawOffset += md.x;
                pitchOffset = Mathf.Clamp(pitchOffset - md.y, -20f, 55f);
            }
            else
            {
                idleTimer += dt;
            }

            if (mode == Mode.Orbit)
            {
                if (!paused) orbitDistance = Mathf.Clamp(orbitDistance - GameInput.MouseScroll * 1.5f, 4f, 25f);
            }
            else if (!OnFootMode && idleTimer > 1.5f)
            {
                yawOffset = Mathf.LerpAngle(yawOffset, 0f, dt * 2.5f);
                pitchOffset = Mathf.Lerp(pitchOffset, 0f, dt * 2.5f);
            }

            float speed = targetBody != null ? Compat.GetVelocity(targetBody).magnitude : 0f;
            if (cam != null)
            {
                float fov = (mode == Mode.Hood && !OnFootMode ? 68f : 60f) + Mathf.Clamp01(speed / 50f) * 12f;
                cam.fieldOfView = dt > 0f ? Mathf.Lerp(cam.fieldOfView, fov, dt * 3f) : fov;
            }

            if (mode == Mode.Hood && !OnFootMode)
            {
                yawOffset = Mathf.Clamp(yawOffset, -120f, 120f);
                transform.position = target.TransformPoint(new Vector3(0f, 1.22f, 0.3f));
                transform.rotation = target.rotation * Quaternion.Euler(Mathf.Clamp(pitchOffset * 0.6f, -20f, 30f), yawOffset, 0f);
                return;
            }

            float desiredYaw = OnFootMode ? footYaw : (mode == Mode.Orbit ? orbitYaw : target.eulerAngles.y + yawOffset);
            float smooth = (OnFootMode || mode == Mode.Orbit) ? 0.04f : 0.12f;
            yaw = dt > 0f ? Mathf.SmoothDampAngle(yaw, desiredYaw, ref yawVelocity, smooth) : desiredYaw;

            float[] activeDists = OnFootMode ? FootDistances : Distances;
            float distance = mode == Mode.Orbit ? (OnFootMode ? Mathf.Clamp(orbitDistance, 2.5f, 9f) : orbitDistance) : activeDists[(int)mode];
            float basePitch = (OnFootMode && mode == Mode.Hood) ? 10f : Pitches[(int)mode];
            float pitch = Mathf.Clamp(basePitch + pitchOffset, -10f, 75f);
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = target.position + Vector3.up * (OnFootMode ? 1.48f : 1.3f);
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
            if (look.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(look, Vector3.up);
        }
    }
}
