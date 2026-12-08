using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Third-person on-foot character movement (walk, sprint, jump, slope-aware gravity) with
    /// smooth biomechanical skeletal pose blending across Idle, Walk, Run, Jump, and Seated driving poses.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerCharacterController : MonoBehaviour
    {
        public float walkSpeed = 2.3f;
        public float sprintSpeed = 6.6f;
        public float jumpSpeed = 6.2f;
        public float gravity = -18.5f;
        public float turnSpeed = 420f;

        public Transform visualRoot;
        public Animator animator;
        public bool useProceduralLimbs;
        public Transform hipsPivot;
        public Transform headPivot;
        public Transform leftArmPivot;
        public Transform rightArmPivot;
        public Transform leftLegPivot;
        public Transform rightLegPivot;

        public bool ControlEnabled { get; set; }
        public bool IsSeated { get; private set; }
        public float PlanarSpeed { get; private set; }

        // ---- Weapon handling (set by PlayerWeapons) ----
        /// <summary>Body keeps facing StrafeYaw (the camera) while walking in any direction.</summary>
        public bool StrafeMode { get; set; }
        public float StrafeYaw { get; set; }
        public float SpeedScale { get; set; } = 1f;
        public bool BlockSprint { get; set; }
        float legYaw;
        float strideSign = 1f;

        // ---- Prone (lie flat on the ground and crawl) ----
        public float crawlSpeed = 0.95f;
        public bool IsProne { get; private set; }
        /// <summary>0 standing .. 1 lying flat (smoothed) - the camera lowers with it.</summary>
        public static float ProneBlend { get; private set; }
        float proneWeight;
        float crawlPhase;
        float ccHeight, ccRadius;
        Vector3 ccCenter;
        Quaternion boneHolderBaseRot = Quaternion.identity;

        /// <summary>Humanoid bones (hips, spine, head, l/r arm, l/r forearm, l/r up-leg, l/r leg, l/r foot) - may contain nulls.</summary>
        public Transform[] Humanoid { get; private set; }
        public bool HasBoneRig { get { return hasBoneRig; } }
        public Transform BoneHips { get { return bHips.t; } }
        public Transform BoneSpine { get { return bSpine.t; } }
        public Transform BoneHead { get { return bHead.t; } }
        public Transform BoneLArm { get { return bLArm.t; } }
        public Transform BoneRArm { get { return bRArm.t; } }
        public Transform BoneLForearm { get { return bLForearm.t; } }
        public Transform BoneRForearm { get { return bRForearm.t; } }

        CharacterController cc;
        float verticalVel;
        float stridePhase;
        bool jumpPending;
        bool isGroundedNow = true;
        bool isSprintingNow;

        float sitWeight;
        float airWeight;

        bool hasBoneRig;
        Transform boneHolder;
        Vector3 boneHolderBasePos;
        struct BoneSlot
        {
            public Transform t;
            public Quaternion baseLocalRot;
        }
        BoneSlot bHips, bSpine, bHead, bLArm, bRArm, bLForearm, bRForearm, bLLeg, bRLeg, bLKnee, bRKnee, bLFoot, bRFoot;

        static readonly int HashSpeed = Animator.StringToHash("Speed");
        static readonly int HashGrounded = Animator.StringToHash("IsGrounded");
        static readonly int HashSprint = Animator.StringToHash("IsSprinting");
        static readonly int HashSeated = Animator.StringToHash("IsSeated");
        static readonly int HashJump = Animator.StringToHash("Jump");

        void Awake()
        {
            cc = GetComponent<CharacterController>();
        }

        void Start()
        {
            if (cc != null) { ccHeight = cc.height; ccRadius = cc.radius; ccCenter = cc.center; }
        }

        /// <summary>Lie down / get up. Getting up is refused when there is no head-room (under a car, a low roof).</summary>
        public bool SetProne(bool prone, bool immediate = false)
        {
            if (prone == IsProne) return true;
            if (!prone && !HasHeadroom()) return false;
            IsProne = prone;
            if (immediate) proneWeight = prone ? 1f : 0f;
            if (cc != null && ccHeight > 0f)
            {
                if (prone)
                {
                    cc.height = 0.5f;
                    cc.radius = 0.25f;
                    cc.center = new Vector3(0f, 0.25f, 0f);
                }
                else
                {
                    cc.height = ccHeight;
                    cc.radius = ccRadius;
                    cc.center = ccCenter;
                }
            }
            return true;
        }

        /// <summary>Back on the feet at once, no head-room check (getting into a car, teleports).</summary>
        public void StandUpNow()
        {
            if (!IsProne) { proneWeight = 0f; return; }
            IsProne = false;
            proneWeight = 0f;
            if (cc != null && ccHeight > 0f) { cc.height = ccHeight; cc.radius = ccRadius; cc.center = ccCenter; }
        }

        bool HasHeadroom()
        {
            float r = ccRadius > 0f ? ccRadius * 0.9f : 0.27f;
            Vector3 p1 = transform.position + Vector3.up * 0.6f, p2 = transform.position + Vector3.up * ((ccHeight > 0f ? ccHeight : BodyHeight) - r);
            foreach (Collider c in Physics.OverlapCapsule(p1, p2, r, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == cc || c.transform.IsChildOf(transform)) continue;
                return false;
            }
            return true;
        }

        public void InitBoneRig(Transform holder, Transform hips, Transform spine, Transform head,
            Transform lArm, Transform rArm, Transform lForearm, Transform rForearm,
            Transform lLeg, Transform rLeg, Transform lKnee, Transform rKnee, Transform lFoot, Transform rFoot)
        {
            boneHolder = holder;
            boneHolderBasePos = holder.localPosition;
            boneHolderBaseRot = holder.localRotation;
            bHips = Capture(hips);
            bSpine = Capture(spine);
            bHead = Capture(head);
            bLArm = Capture(lArm);
            bRArm = Capture(rArm);
            bLForearm = Capture(lForearm);
            bRForearm = Capture(rForearm);
            bLLeg = Capture(lLeg);
            bRLeg = Capture(rLeg);
            bLKnee = Capture(lKnee);
            bRKnee = Capture(rKnee);
            bLFoot = Capture(lFoot);
            bRFoot = Capture(rFoot);
            restL = ArmRest(lArm, lForearm, -1f);
            restR = ArmRest(rArm, rForearm, 1f);
            Humanoid = new[] { hips, spine, head, lArm, rArm, lForearm, rForearm, lLeg, rLeg, lKnee, rKnee, lFoot, rFoot };
            hasBoneRig = true;
        }

        Quaternion restL = Quaternion.identity, restR = Quaternion.identity;

        /// <summary>
        /// Models rigged in a T-pose or wide A-pose get a fixed correction so their arms hang naturally
        /// at their sides (slightly outward so the hands clear the hips). Arms already down are left alone.
        /// </summary>
        Quaternion ArmRest(Transform arm, Transform fore, float side)
        {
            if (arm == null || fore == null) return Quaternion.identity;
            Vector3 dir = transform.InverseTransformDirection(fore.position - arm.position).normalized;
            Vector3 target = new Vector3(side * 0.16f, -1f, 0.05f).normalized;
            // Only correct arms spread sideways (T / wide A pose); leaves already-relaxed rigs untouched
            float spread = Mathf.Atan2(Mathf.Abs(dir.x), Mathf.Max(0.001f, -dir.y)) * Mathf.Rad2Deg;
            if (dir.y > -0.2f) spread = 90f;
            if (spread < 18f) return Quaternion.identity;
            return Quaternion.FromToRotation(dir, target);
        }

        void ApplyRest(BoneSlot slot, Quaternion rest)
        {
            if (slot.t == null || rest == Quaternion.identity) return;
            Quaternion w = transform.rotation * rest * Quaternion.Inverse(transform.rotation);
            slot.t.rotation = w * slot.t.rotation;
        }

        static BoneSlot Capture(Transform t)
        {
            return new BoneSlot { t = t, baseLocalRot = t != null ? t.localRotation : Quaternion.identity };
        }

        public void SetCollisionEnabled(bool on)
        {
            if (cc != null) cc.enabled = on;
        }

        public void SetSeated(bool seated, bool immediate = false)
        {
            IsSeated = seated;
            if (seated) StandUpNow();
            if (immediate) sitWeight = seated ? 1f : 0f;
            if (seated)
            {
                verticalVel = 0f;
                PlanarSpeed = 0f;
                isSprintingNow = false;
                isGroundedNow = true;
            }
            if (animator != null)
                SafeSetBool(HashSeated, seated);
        }

        public void SetForcedWalk(float speed)
        {
            PlanarSpeed = Mathf.MoveTowards(PlanarSpeed, speed, Time.deltaTime * 22f);
            isSprintingNow = false;
            isGroundedNow = true;
        }

        void Update()
        {
            if (PauseMenu.IsPaused) return;

            if (IsSeated || !ControlEnabled)
            {
                DriveAnimatorParams(PlanarSpeed, isSprintingNow, IsSeated, true);
                return;
            }

            bool canAct = HUD.Instance == null || !HUD.Instance.FullMapOpen;
            float inH = canAct ? GameInput.Horizontal : 0f;
            float inV = canAct ? GameInput.Vertical : 0f;
            if (canAct && isGroundedNow)
            {
                if (GameInput.PronePressed) SetProne(!IsProne);
                else if (IsProne && GameInput.JumpPressed) SetProne(false);
            }
            isSprintingNow = canAct && GameInput.SprintHeld && !BlockSprint && !IsProne;

            Vector3 camFwd = Vector3.forward;
            Vector3 camRight = Vector3.right;
            if (Camera.main != null)
            {
                camFwd = Camera.main.transform.forward;
                camFwd.y = 0f;
                if (camFwd.sqrMagnitude > 1e-4f) camFwd.Normalize();
                camRight = new Vector3(camFwd.z, 0f, -camFwd.x);
            }

            Vector3 moveDir = camRight * inH + camFwd * inV;
            float moveMag = Mathf.Clamp01(moveDir.magnitude);
            if (moveMag > 0.01f) moveDir.Normalize();

            // can't crawl until actually down, nor walk while still getting up
            float proneMove = IsProne ? Mathf.InverseLerp(0.7f, 1f, proneWeight) : Mathf.InverseLerp(0.4f, 0f, proneWeight);
            float targetSpeed = moveMag * (IsProne ? crawlSpeed : (isSprintingNow ? sprintSpeed : walkSpeed) * SpeedScale) * proneMove;
            PlanarSpeed = Mathf.MoveTowards(PlanarSpeed, targetSpeed, Time.deltaTime * (targetSpeed > PlanarSpeed ? 9f : 14f));

            float wantLegYaw = 0f;
            float wantSign = 1f;
            if (StrafeMode)
            {
                // Upper body follows the camera / aim; the legs turn toward the walking direction
                Quaternion targetRot = Quaternion.Euler(0f, StrafeYaw, 0f);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 900f * Time.deltaTime);
                if (moveMag > 0.05f)
                {
                    float a = Vector3.SignedAngle(transform.forward, moveDir, Vector3.up);
                    if (Mathf.Abs(a) > 100f) { wantSign = -1f; a -= Mathf.Sign(a) * 180f; }
                    wantLegYaw = Mathf.Clamp(a, -70f, 70f);
                }
            }
            else if (moveMag > 0.05f && (!IsProne || proneMove > 0.5f))
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, (IsProne ? 110f : turnSpeed) * Time.deltaTime);
            }
            legYaw = Mathf.MoveTowardsAngle(legYaw, wantLegYaw, 360f * Time.deltaTime);
            if (moveMag > 0.05f) strideSign = wantSign;

            isGroundedNow = cc != null && cc.enabled && cc.isGrounded;
            if (isGroundedNow && verticalVel < 0f) verticalVel = -2.0f;

            if (canAct && isGroundedNow && GameInput.JumpPressed && !IsProne && proneWeight < 0.05f)
            {
                verticalVel = jumpSpeed;
                jumpPending = true;
                isGroundedNow = false;
            }
            else
            {
                verticalVel += gravity * Time.deltaTime;
            }

            if (cc != null && cc.enabled)
            {
                Vector3 motion = moveDir * PlanarSpeed + Vector3.up * verticalVel;
                cc.Move(motion * Time.deltaTime);
            }

            Shader.SetGlobalVector("_OwdCarPos", transform.position);
            Shader.SetGlobalVector("_OwdCarFwd", transform.forward);

            DriveAnimatorParams(PlanarSpeed, isSprintingNow, false, isGroundedNow);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            sitWeight = Mathf.MoveTowards(sitWeight, IsSeated ? 1f : 0f, dt * 4.5f);
            bool grounded = (IsSeated || !ControlEnabled) ? true : isGroundedNow;
            airWeight = Mathf.MoveTowards(airWeight, grounded ? 0f : 1f, dt * 10f);
            proneWeight = Mathf.MoveTowards(proneWeight, IsProne ? 1f : 0f, dt / 0.55f);
            ProneBlend = Mathf.SmoothStep(0f, 1f, proneWeight);

            if (hasBoneRig) PoseBones(DebugPoseSpeed >= 0f ? DebugPoseSpeed : PlanarSpeed, sitWeight, airWeight, DebugPoseSpeed >= 0f ? 0f : dt);
            else PoseProcedural(PlanarSpeed, sitWeight > 0.5f, grounded, dt);
        }

        /// <summary>
        /// Door-reach gesture (0..1): the arm on the car side reaches out to the door handle.
        /// reachLeft = true uses the character's left arm.
        /// </summary>
        public float ReachWeight { get; set; }
        public bool ReachLeft { get; set; }
        /// <summary>Extra body turn while getting in/out (degrees, applied to hips/spine).</summary>
        public float SeatTwist { get; set; }

        /// <summary>Poses the skeleton for an explicit gait phase (used by automated pose checks).</summary>
        public void DebugPose(float speed, float sit, float air, float phase)
        {
            stridePhase = phase;
            PoseBones(speed, sit, air, 0f);
        }

        /// <summary>Dancing (0..1 blend): club dancers and the player on the dance floor.</summary>
        public float DanceWeight { get; set; }
        /// <summary>0 = arms up, 1 = groove / step, 2 = hip sway, 3 = bounce & clap.</summary>
        public int DanceStyle { get; set; }
        /// <summary>Beats per minute of the music the body dances to, and a per-dancer offset.</summary>
        public float DanceBpm { get; set; } = 124f;
        public float DanceOffset { get; set; }

        // ---- Embrace with a partner (hotel date): set every frame by the scene ----
        /// <summary>0..1 blend of the embrace pose.</summary>
        public float EmbraceWeight { get; set; }
        public float EmbSpinePitch, EmbSpineYaw, EmbHeadPitch, EmbHeadYaw, EmbHeadRoll, EmbHipRoll, EmbKnee;
        public bool EmbLHandOn, EmbRHandOn;
        /// <summary>World-space hand targets and elbow hints.</summary>
        public Vector3 EmbLHand, EmbRHand, EmbLPole, EmbRPole;
        /// <summary>Where the fingers point (the wrist bends so the hand lies on the partner's back / neck).</summary>
        public Vector3 EmbLAim, EmbRAim;
        public bool EmbAimOn;
        Transform lHand, rHand;
        bool handsSearched;
        public Transform BoneLHand { get { if (!handsSearched) { lHand = FindHand(bLForearm.t); rHand = FindHand(bRForearm.t); handsSearched = true; } return lHand; } }
        public Transform BoneRHand { get { if (!handsSearched) { lHand = FindHand(bLForearm.t); rHand = FindHand(bRForearm.t); handsSearched = true; } return rHand; } }

        static Transform FindHand(Transform fore)
        {
            if (fore == null) return null;
            foreach (Transform c in fore.GetComponentsInChildren<Transform>(true))
                if (c != fore && c.name.ToLowerInvariant().Contains("hand")) return c;
            Transform best = null;
            float bd = 0f;
            foreach (Transform c in fore)
            {
                float d = (c.position - fore.position).sqrMagnitude;
                if (d > bd) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>Bends the wrist (up to 80 deg) so the fingers point at the aim point.</summary>
        static void AimHand(Transform fore, Transform hand, Vector3 aim, float w)
        {
            if (fore == null || hand == null) return;
            Vector3 cur = hand.position - fore.position, want = aim - hand.position;
            if (cur.sqrMagnitude < 1e-6f || want.sqrMagnitude < 1e-6f) return;
            Quaternion q = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(cur, want), 80f * w);
            hand.rotation = q * hand.rotation;
        }

        /// <summary>Analytic two-bone IK: turns the upper arm and forearm so the hand reaches the target.</summary>
        void ArmIK(Transform arm, Transform fore, Transform hand, Vector3 target, Vector3 pole, float w)
        {
            if (arm == null || fore == null || hand == null || w <= 0.001f) return;
            Vector3 S = arm.position, E = fore.position, W = hand.position;
            target = Vector3.Lerp(W, target, w);
            float a = (E - S).magnitude, b = (W - E).magnitude;
            if (a < 1e-4f || b < 1e-4f) return;
            Vector3 toT = target - S;
            if (toT.sqrMagnitude < 1e-6f) return;
            Vector3 dirT = toT.normalized;
            float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(a - b) + 0.01f, a + b - 0.005f);
            float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            Vector3 pd = Vector3.ProjectOnPlane(Vector3.Lerp(pole, pole, 1f) - S, dirT);
            if (pd.sqrMagnitude < 1e-6f) pd = Vector3.ProjectOnPlane(-transform.up, dirT);
            pd.Normalize();
            Vector3 E2 = S + dirT * (a * cosA) + pd * (a * Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA)));
            arm.rotation = Quaternion.FromToRotation(E - S, E2 - S) * arm.rotation;
            Vector3 E1 = fore.position, W1 = hand.position;
            fore.rotation = Quaternion.FromToRotation(W1 - E1, S + dirT * d - E1) * fore.rotation;
        }

        /// <summary>Standing height the body was scaled to (poses below were tuned for 1.78 m and scale with it).</summary>
        public float BodyHeight = 1.78f;
        float ProneHipHeight { get { return 0.95f * BodyHeight / 1.78f; } }   // hips above the feet when standing
        const float ProneLieHeight = 0.17f;   // hips above the ground when lying flat

        void PoseBones(float speed, float sit, float air, float dt)
        {
            // Bones are posed in the upright frame; the whole posed body is tipped over at the end.
            if (boneHolder != null) boneHolder.localRotation = boneHolderBaseRot;
            ResetBone(bHips); ResetBone(bSpine); ResetBone(bHead);
            ResetBone(bLArm); ResetBone(bRArm);
            ResetBone(bLForearm); ResetBone(bRForearm);
            ResetBone(bLLeg); ResetBone(bRLeg);
            ResetBone(bLKnee); ResetBone(bRKnee);
            ResetBone(bLFoot); ResetBone(bRFoot);
            ApplyRest(bLArm, restL);
            ApplyRest(bRArm, restR);

            float pr = Mathf.SmoothStep(0f, 1f, proneWeight);
            float crawlSpd = speed;
            speed *= 1f - pr; // the standing gait fades out while lying down

            float moveW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, walkSpeed * 0.8f, speed));
            float sprintW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(walkSpeed + 0.4f, sprintSpeed * 0.9f, speed));

            // Stride is driven by distance travelled so the feet never slide:
            // one full gait cycle (two steps) covers ~1.45 m walking and ~2.9 m running.
            float cycleLen = Mathf.Lerp(1.45f, 2.9f, sprintW);
            if (speed > 0.05f)
                stridePhase += dt * speed / cycleLen * Mathf.PI * 2f * strideSign;
            else if (moveW > 0.01f)
                stridePhase += dt * 4f;
            stridePhase = Mathf.Repeat(stridePhase, Mathf.PI * 2f);

            float sinP = Mathf.Sin(stridePhase);
            float cosP = Mathf.Cos(stridePhase);
            float breath = Mathf.Sin(Time.time * 1.6f);

            // 1. Standing / Idle / Walk / Run biomechanics
            float thighAmp = Mathf.Lerp(24f, 36f, sprintW) * moveW;
            float kneeMax = Mathf.Lerp(44f, 82f, sprintW);
            float stanceKnee = Mathf.Lerp(5f, 22f, sprintW);
            float armAmp = Mathf.Lerp(17f, 30f, sprintW) * moveW;

            // Walking: body is highest while the legs pass each other (mid-stance).
            // Running: body is highest during the flight phase (legs spread).
            float c2 = Mathf.Cos(stridePhase * 2f);
            float hipBob = Mathf.Lerp(0.018f * (c2 - 1f), -0.035f * (c2 + 1f), sprintW) * moveW;
            float hipsYaw = sinP * Mathf.Lerp(5f, 7f, sprintW) * moveW;
            float hipsRoll = cosP * Mathf.Lerp(2.5f, 1.5f, sprintW) * moveW;
            float spinePitch = Mathf.Lerp(breath * 0.8f, Mathf.Lerp(4f, 13f, sprintW), moveW);
            float spineYaw = -sinP * Mathf.Lerp(7f, 11f, sprintW) * moveW;
            float headPitch = -spinePitch * 0.6f;
            float headYaw = -(spineYaw + hipsYaw) * 0.8f;

            // Negative pitch = limb forward. Knee flexes during the swing (thigh moving forward),
            // and stays almost straight while the foot is planted.
            float legLPitch = -sinP * thighAmp;
            float legRPitch = sinP * thighAmp;
            // Peak knee flexion comes just after the thigh passes vertical (foot stays low in swing)
            float kc = Mathf.Cos(stridePhase - 0.45f);
            cosP = kc;
            float kneeLPitch = (Mathf.Pow(Mathf.Max(0f, cosP), 1.3f) * kneeMax + stanceKnee * Mathf.Max(0f, -cosP) + 4f) * moveW;
            float kneeRPitch = (Mathf.Pow(Mathf.Max(0f, -cosP), 1.3f) * kneeMax + stanceKnee * Mathf.Max(0f, cosP) + 4f) * moveW;
            // Heel strike (toe up) in front, toe push-off behind
            float footLPitch = (sinP * 10f - Mathf.Pow(Mathf.Max(0f, cosP), 1.3f) * kneeMax * 0.55f) * moveW;
            float footRPitch = (-sinP * 10f - Mathf.Pow(Mathf.Max(0f, -cosP), 1.3f) * kneeMax * 0.55f) * moveW;

            // Arms swing opposite to the legs; elbows relaxed while walking, ~80 deg bent while running
            float armBack = Mathf.Lerp(-4f, 8f, sprintW);
            float armLPitch = Mathf.Lerp(2f, sinP * armAmp + armBack * moveW, moveW);
            float armRPitch = Mathf.Lerp(2f, -sinP * armAmp + armBack * moveW, moveW);
            float elbowBase = Mathf.Lerp(-14f, -66f, sprintW);
            float foreLPitch = Mathf.Lerp(-8f, elbowBase - Mathf.Max(0f, -sinP) * Mathf.Lerp(16f, 20f, sprintW), moveW);
            float foreRPitch = Mathf.Lerp(-8f, elbowBase - Mathf.Max(0f, sinP) * Mathf.Lerp(16f, 20f, sprintW), moveW);
            // This model's rest pose already has the arms down at its sides: roll them slightly
            // OUTWARD (negative for the left arm) so the hands clear the hips and jacket.
            float armRoll = Mathf.Lerp(-5f, -8f, moveW);

            // 2. Blend into Jump pose when airborne
            if (air > 0.001f)
            {
                hipBob = Mathf.Lerp(hipBob, 0f, air);
                spinePitch = Mathf.Lerp(spinePitch, 8f, air);
                legLPitch = Mathf.Lerp(legLPitch, -34f, air);
                legRPitch = Mathf.Lerp(legRPitch, 18f, air);
                kneeLPitch = Mathf.Lerp(kneeLPitch, 52f, air);
                kneeRPitch = Mathf.Lerp(kneeRPitch, 26f, air);
                armLPitch = Mathf.Lerp(armLPitch, -48f, air);
                armRPitch = Mathf.Lerp(armRPitch, -48f, air);
                foreLPitch = Mathf.Lerp(foreLPitch, -34f, air);
                foreRPitch = Mathf.Lerp(foreRPitch, -34f, air);
            }

            // 2b. Dancing: a beat-driven pose layered over the idle stance
            if (DanceWeight > 0.001f)
            {
                float dw = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(DanceWeight));
                float beat = (Time.time + DanceOffset) * DanceBpm / 60f * Mathf.PI * 2f;   // one cycle per beat
                float b1 = Mathf.Sin(beat), half = Mathf.Sin(beat * 0.5f), bounce = Mathf.Abs(Mathf.Sin(beat * 0.5f));
                float dHipBob = -0.045f * bounce * BodyHeight / 1.78f, dHipsYaw = 0f, dHipsRoll = 0f, dSpinePitch = 4f, dSpineYaw = 0f, dHeadPitch = -3f + b1 * 4f, dHeadYaw = 0f;
                float dLegL = 0f, dLegR = 0f, dKneeL = 10f + bounce * 14f, dKneeR = 10f + bounce * 14f, dFootL = -6f * bounce, dFootR = -6f * bounce;
                float dArmL, dArmR, dForeL, dForeR, dRoll;
                switch (DanceStyle & 3)
                {
                    case 0: // both arms up, waving with the beat
                        dArmL = -150f + half * 18f; dArmR = -150f - half * 18f; dForeL = -25f - bounce * 20f; dForeR = -25f - bounce * 20f;
                        dRoll = -14f + half * 10f; dHipsRoll = half * 7f; dSpineYaw = half * 9f; dHeadYaw = -half * 8f;
                        break;
                    case 1: // groove: step side to side, fists pumping in front
                        dLegL = half * 14f; dLegR = -half * 14f; dKneeL += Mathf.Max(0f, half) * 18f; dKneeR += Mathf.Max(0f, -half) * 18f;
                        dArmL = -55f + b1 * 22f; dArmR = -55f - b1 * 22f; dForeL = -85f; dForeR = -85f; dRoll = -8f;
                        dHipsYaw = half * 16f; dSpineYaw = -half * 10f; dSpinePitch = 8f;
                        break;
                    case 2: // hip sway, one arm high, the other on the hip
                        dArmL = -20f; dForeL = -95f; dArmR = -165f + half * 12f; dForeR = -20f; dRoll = -28f;
                        dHipsRoll = half * 12f; dHipsYaw = half * 6f; dSpineYaw = -half * 6f; dHeadYaw = half * 10f; dKneeL += Mathf.Max(0f, half) * 16f; dKneeR += Mathf.Max(0f, -half) * 16f;
                        break;
                    default: // bounce and clap overhead on every other beat
                        float clap = Mathf.Abs(Mathf.Sin(beat * 0.5f));
                        dArmL = -120f - clap * 40f; dArmR = -120f - clap * 40f; dForeL = -50f + clap * 30f; dForeR = -50f + clap * 30f; dRoll = -30f + clap * 26f;
                        dKneeL += bounce * 10f; dKneeR += bounce * 10f; dSpinePitch = 6f - bounce * 6f;
                        break;
                }
                hipBob = Mathf.Lerp(hipBob, dHipBob, dw); hipsYaw = Mathf.Lerp(hipsYaw, dHipsYaw, dw); hipsRoll = Mathf.Lerp(hipsRoll, dHipsRoll, dw);
                spinePitch = Mathf.Lerp(spinePitch, dSpinePitch, dw); spineYaw = Mathf.Lerp(spineYaw, dSpineYaw, dw);
                headPitch = Mathf.Lerp(headPitch, dHeadPitch, dw); headYaw = Mathf.Lerp(headYaw, dHeadYaw, dw);
                legLPitch = Mathf.Lerp(legLPitch, dLegL, dw); legRPitch = Mathf.Lerp(legRPitch, dLegR, dw);
                kneeLPitch = Mathf.Lerp(kneeLPitch, dKneeL, dw); kneeRPitch = Mathf.Lerp(kneeRPitch, dKneeR, dw);
                footLPitch = Mathf.Lerp(footLPitch, dFootL, dw); footRPitch = Mathf.Lerp(footRPitch, dFootR, dw);
                armLPitch = Mathf.Lerp(armLPitch, dArmL, dw); armRPitch = Mathf.Lerp(armRPitch, dArmR, dw);
                foreLPitch = Mathf.Lerp(foreLPitch, dForeL, dw); foreRPitch = Mathf.Lerp(foreRPitch, dForeR, dw);
                armRoll = Mathf.Lerp(armRoll, dRoll, dw);
            }

            // 2c. Embrace (hug / kiss / slow dance): lean in, tilt the head; the arms are placed by IK at the end
            float ew = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(EmbraceWeight));
            if (ew > 0.001f)
            {
                hipBob = Mathf.Lerp(hipBob, 0f, ew); hipsYaw = Mathf.Lerp(hipsYaw, 0f, ew);
                hipsRoll = Mathf.Lerp(hipsRoll, EmbHipRoll, ew);
                spinePitch = Mathf.Lerp(spinePitch, EmbSpinePitch, ew); spineYaw = Mathf.Lerp(spineYaw, EmbSpineYaw, ew);
                headPitch = Mathf.Lerp(headPitch, EmbHeadPitch, ew); headYaw = Mathf.Lerp(headYaw, EmbHeadYaw, ew);
                legLPitch = Mathf.Lerp(legLPitch, 0f, ew); legRPitch = Mathf.Lerp(legRPitch, 0f, ew);
                kneeLPitch = Mathf.Lerp(kneeLPitch, EmbKnee, ew); kneeRPitch = Mathf.Lerp(kneeRPitch, EmbKnee * 0.4f, ew);
                footLPitch = Mathf.Lerp(footLPitch, 0f, ew); footRPitch = Mathf.Lerp(footRPitch, 0f, ew);
            }

            // 3. Smoothly blend into Seated car driving pose (zero snap during enter/exit)
            float s = Mathf.SmoothStep(0f, 1f, sit);
            float holderOffsetY = Mathf.Lerp(hipBob, -0.94f * BodyHeight / 1.78f, s);
            float holderOffsetZ = Mathf.Lerp(0f, -0.04f, s);
            Vector3 standPos = boneHolderBasePos + new Vector3(0f, holderOffsetY, holderOffsetZ);
            if (boneHolder != null) boneHolder.localPosition = standPos;

            RotateBone(bHips, 0f, Mathf.Lerp(hipsYaw, 0f, s), Mathf.Lerp(hipsRoll, 0f, s));
            RotateBone(bSpine, Mathf.Lerp(spinePitch, -8f, s), Mathf.Lerp(spineYaw, 0f, s), 0f);
            RotateBone(bHead, Mathf.Lerp(headPitch, 6f, s), Mathf.Lerp(headYaw, 0f, s), EmbHeadRoll * ew * (1f - s));

            RotateBone(bLLeg, Mathf.Lerp(legLPitch, -86f, s), 0f, Mathf.Lerp(0f, -6f, s));
            RotateBone(bRLeg, Mathf.Lerp(legRPitch, -86f, s), 0f, Mathf.Lerp(0f, 6f, s));
            RotateBone(bLKnee, Mathf.Lerp(kneeLPitch, 28f, s), 0f, 0f);
            RotateBone(bRKnee, Mathf.Lerp(kneeRPitch, 28f, s), 0f, 0f);
            RotateBone(bLFoot, Mathf.Lerp(footLPitch, 8f, s), 0f, 0f);
            RotateBone(bRFoot, Mathf.Lerp(footRPitch, 8f, s), 0f, 0f);

            RotateBone(bLArm, Mathf.Lerp(armLPitch, -48f, s), 0f, Mathf.Lerp(armRoll, 16f, s));
            RotateBone(bRArm, Mathf.Lerp(armRPitch, -48f, s), 0f, Mathf.Lerp(-armRoll, -16f, s));
            RotateBone(bLForearm, Mathf.Lerp(foreLPitch, -26f, s), Mathf.Lerp(0f, -12f, s), 0f);
            RotateBone(bRForearm, Mathf.Lerp(foreRPitch, -26f, s), Mathf.Lerp(0f, 12f, s), 0f);

            // Strafing with a gun: hips + legs turn toward the walking direction, upper body stays on target
            if (Mathf.Abs(legYaw) > 0.1f && s < 0.01f)
            {
                RotateBone(bHips, 0f, legYaw, 0f);
                RotateBone(bSpine, 0f, -legYaw, 0f);
            }

            // 4. Getting in / out: twist the upper body toward the door and reach for the handle
            if (Mathf.Abs(SeatTwist) > 0.01f)
            {
                RotateBone(bHips, 0f, SeatTwist * 0.6f, 0f);
                RotateBone(bSpine, 0f, SeatTwist * 0.25f, 0f);
            }
            float r = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ReachWeight));
            if (r > 0.001f)
            {
                // Arm raised forward & out to the side, elbow slightly bent: hand at the door handle / door edge
                float sr = Mathf.SmoothStep(0f, 1f, sit);
                if (ReachLeft)
                {
                    // Standing: arm forward to the handle. Seated: arm out sideways to the door's inner handle.
                    RotateBone(bLArm, Mathf.Lerp(-62f, 30f, sr) * r, -18f * r * (1f - sr), Mathf.Lerp(-14f, -52f, sr) * r);
                    RotateBone(bLForearm, Mathf.Lerp(-18f, 10f, sr) * r, 0f, 0f);
                }
                else
                {
                    RotateBone(bRArm, Mathf.Lerp(-62f, 30f, sr) * r, 18f * r * (1f - sr), Mathf.Lerp(14f, 52f, sr) * r);
                    RotateBone(bRForearm, Mathf.Lerp(-18f, 10f, sr) * r, 0f, 0f);
                }
            }

            // 5. Prone: army crawl (limbs posed upright - "front" becomes the ground once tipped over)
            if (pr > 0.0001f)
            {
                // one crawl cycle (left + right pull) covers ~0.9 m
                if (crawlSpd > 0.05f) crawlPhase += dt * crawlSpd / 0.9f * Mathf.PI * 2f;
                crawlPhase = Mathf.Repeat(crawlPhase, Mathf.PI * 2f);
                float cmove = Mathf.Clamp01(crawlSpd / Mathf.Max(0.1f, crawlSpeed)) * pr;
                float cs = Mathf.Sin(crawlPhase);
                float pullL = Mathf.Max(0f, cs) * cmove, pullR = Mathf.Max(0f, -cs) * cmove;

                RotateBone(bHips, 0f, 0f, cs * 5f * cmove);
                RotateBone(bSpine, -10f * pr, -cs * 6f * cmove, 0f);
                RotateBone(bHead, -55f * pr, 0f, 0f);

                // Upper arms ahead of the shoulders and down to the elbows on the ground (-90 = front, which is
                // the ground once tipped over; -180 = overhead), forearms flat and pointing inward.
                // The arm opposite the pulling leg reaches further ahead, the other one pulls back.
                RotateBone(bLArm, (-140f - pullR * 22f + pullL * 18f) * pr, 0f, 16f * pr);
                RotateBone(bRArm, (-140f - pullL * 22f + pullR * 18f) * pr, 0f, -16f * pr);
                RotateBone(bLForearm, -32f * pr, 0f, -28f * pr);
                RotateBone(bRForearm, -32f * pr, 0f, 28f * pr);

                // Legs straight behind, slightly apart; the pulling leg draws its knee out sideways along
                // the ground (roll = the ground plane once tipped over), shin folded back in.
                RotateBone(bLLeg, 0f, 0f, (-6f - pullL * 55f) * pr);
                RotateBone(bRLeg, 0f, 0f, (6f + pullR * 55f) * pr);
                RotateBone(bLKnee, 8f * pr, 0f, pullL * 85f * pr);
                RotateBone(bRKnee, 8f * pr, 0f, -pullR * 85f * pr);
                RotateBone(bLFoot, 35f * pr, 0f, 0f);
                RotateBone(bRFoot, 35f * pr, 0f, 0f);

                if (boneHolder != null)
                {
                    // Tip the whole posed body forward 90 deg around the hips and lower it onto the ground:
                    // face down, head ahead of the root, feet behind it.
                    Vector3 pivot = new Vector3(0f, ProneHipHeight, 0f);
                    Quaternion tilt = Quaternion.Euler(90f * pr, 0f, 0f);
                    Vector3 pivotTo = new Vector3(0f, Mathf.Lerp(ProneHipHeight, ProneLieHeight, pr), 0f);
                    boneHolder.localRotation = tilt * boneHolderBaseRot;
                    boneHolder.localPosition = pivotTo + tilt * (boneHolder.localPosition - pivot);
                }
            }
            // 6. Embrace: hands reach the partner (2-bone IK), elbows towards the hints
            if (ew > 0.001f && pr < 0.01f && s < 0.01f)
            {
                if (!handsSearched) { lHand = FindHand(bLForearm.t); rHand = FindHand(bRForearm.t); handsSearched = true; }
                if (EmbLHandOn) { ArmIK(bLArm.t, bLForearm.t, lHand, EmbLHand, EmbLPole, ew); if (EmbAimOn) AimHand(bLForearm.t, lHand, EmbLAim, ew); }
                if (EmbRHandOn) { ArmIK(bRArm.t, bRForearm.t, rHand, EmbRHand, EmbRPole, ew); if (EmbAimOn) AimHand(bRForearm.t, rHand, EmbRAim, ew); }
            }
        }

        /// <summary>Lie down / stand up instantly and pose a crawl phase (automated pose checks).</summary>
        /// <summary>When >= 0 the pose is held at this speed without advancing the gait (automated pose checks).</summary>
        public float DebugPoseSpeed = -1f;

        public void DebugProne(bool on, float phase, float speed)
        {
            if (on) { SetProne(true, true); } else StandUpNow();
            crawlPhase = phase;
            proneWeight = on ? 1f : 0f;
            DebugPoseSpeed = speed;
        }

        static void ResetBone(BoneSlot slot)
        {
            if (slot.t != null) slot.t.localRotation = slot.baseLocalRot;
        }

        void RotateBone(BoneSlot slot, float pitchRightDeg, float yawUpDeg, float rollFwdDeg)
        {
            if (slot.t == null) return;
            Quaternion delta =
                Quaternion.AngleAxis(yawUpDeg, transform.up) *
                Quaternion.AngleAxis(pitchRightDeg, transform.right) *
                Quaternion.AngleAxis(rollFwdDeg, transform.forward);
            slot.t.rotation = delta * slot.t.rotation;
        }

        void PoseProcedural(float speed, bool seated, bool grounded, float dt)
        {
            if (visualRoot != null && !useProceduralLimbs)
                visualRoot.localPosition = seated ? new Vector3(0f, -0.28f, 0f) : Vector3.zero;
            if (!useProceduralLimbs || hipsPivot == null) return;

            if (seated)
            {
                hipsPivot.localPosition = new Vector3(0f, -0.02f, 0f);
                leftLegPivot.localRotation = Quaternion.Euler(-82f, 0f, 0f);
                rightLegPivot.localRotation = Quaternion.Euler(-82f, 0f, 0f);
                leftArmPivot.localRotation = Quaternion.Euler(-52f, 12f, 0f);
                rightArmPivot.localRotation = Quaternion.Euler(-52f, -12f, 0f);
                headPivot.localRotation = Quaternion.identity;
                return;
            }

            if (!grounded)
            {
                hipsPivot.localPosition = new Vector3(0f, 0.90f, 0f);
                leftLegPivot.localRotation = Quaternion.Euler(-28f, 0f, 0f);
                rightLegPivot.localRotation = Quaternion.Euler(22f, 0f, 0f);
                leftArmPivot.localRotation = Quaternion.Euler(-45f, 0f, -12f);
                rightArmPivot.localRotation = Quaternion.Euler(-45f, 0f, 12f);
                return;
            }

            if (speed > 0.15f)
            {
                stridePhase += dt * (speed * 2.15f);
                float swing = Mathf.Sin(stridePhase) * 34f;
                float bob = Mathf.Abs(Mathf.Cos(stridePhase)) * 0.035f;
                hipsPivot.localPosition = new Vector3(0f, 0.90f + bob, 0f);
                leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, -4f);
                rightArmPivot.localRotation = Quaternion.Euler(swing * 0.8f, 0f, 4f);
            }
            else
            {
                float breath = Mathf.Sin(Time.time * 2.2f) * 0.008f;
                hipsPivot.localPosition = new Vector3(0f, 0.90f + breath, 0f);
                leftLegPivot.localRotation = Quaternion.Lerp(leftLegPivot.localRotation, Quaternion.identity, dt * 10f);
                rightLegPivot.localRotation = Quaternion.Lerp(rightLegPivot.localRotation, Quaternion.identity, dt * 10f);
                leftArmPivot.localRotation = Quaternion.Lerp(leftArmPivot.localRotation, Quaternion.Euler(0f, 0f, -3f), dt * 10f);
                rightArmPivot.localRotation = Quaternion.Lerp(rightArmPivot.localRotation, Quaternion.Euler(0f, 0f, 3f), dt * 10f);
            }
        }

        void DriveAnimatorParams(float speed, bool sprinting, bool seated, bool grounded)
        {
            if (animator == null)
            {
                jumpPending = false;
                return;
            }
            SafeSetFloat(HashSpeed, speed);
            SafeSetBool(HashGrounded, grounded);
            SafeSetBool(HashSprint, sprinting);
            SafeSetBool(HashSeated, seated);
            if (jumpPending)
            {
                jumpPending = false;
                SafeSetTrigger(HashJump);
            }
        }

        void SafeSetFloat(int id, float v)
        {
            if (HasParam(id, AnimatorControllerParameterType.Float)) animator.SetFloat(id, v);
        }

        void SafeSetBool(int id, bool v)
        {
            if (HasParam(id, AnimatorControllerParameterType.Bool)) animator.SetBool(id, v);
        }

        void SafeSetTrigger(int id)
        {
            if (HasParam(id, AnimatorControllerParameterType.Trigger)) animator.SetTrigger(id);
        }

        bool HasParam(int id, AnimatorControllerParameterType type)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return false;
            var ps = animator.parameters;
            for (int i = 0; i < ps.Length; i++)
                if (ps[i].nameHash == id && ps[i].type == type) return true;
            return false;
        }
    }
}
