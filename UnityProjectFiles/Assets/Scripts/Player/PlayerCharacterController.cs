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
        public float walkSpeed = 4.6f;
        public float sprintSpeed = 8.4f;
        public float jumpSpeed = 6.2f;
        public float gravity = -18.5f;
        public float turnSpeed = 540f;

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

        public void InitBoneRig(Transform holder, Transform hips, Transform spine, Transform head,
            Transform lArm, Transform rArm, Transform lForearm, Transform rForearm,
            Transform lLeg, Transform rLeg, Transform lKnee, Transform rKnee, Transform lFoot, Transform rFoot)
        {
            boneHolder = holder;
            boneHolderBasePos = holder.localPosition;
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
            hasBoneRig = true;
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
            isSprintingNow = canAct && GameInput.SprintHeld;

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

            float targetSpeed = moveMag * (isSprintingNow ? sprintSpeed : walkSpeed);
            PlanarSpeed = Mathf.MoveTowards(PlanarSpeed, targetSpeed, Time.deltaTime * 18f);

            if (moveMag > 0.05f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
            }

            isGroundedNow = cc != null && cc.enabled && cc.isGrounded;
            if (isGroundedNow && verticalVel < 0f) verticalVel = -2.0f;

            if (canAct && isGroundedNow && GameInput.JumpPressed)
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

            if (hasBoneRig) PoseBones(PlanarSpeed, sitWeight, airWeight, dt);
            else PoseProcedural(PlanarSpeed, sitWeight > 0.5f, grounded, dt);
        }

        void PoseBones(float speed, float sit, float air, float dt)
        {
            ResetBone(bHips); ResetBone(bSpine); ResetBone(bHead);
            ResetBone(bLArm); ResetBone(bRArm);
            ResetBone(bLForearm); ResetBone(bRForearm);
            ResetBone(bLLeg); ResetBone(bRLeg);
            ResetBone(bLKnee); ResetBone(bRKnee);
            ResetBone(bLFoot); ResetBone(bRFoot);

            float moveW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, walkSpeed * 0.9f, speed));
            float sprintW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(walkSpeed + 0.3f, sprintSpeed * 0.95f, speed));

            if (speed > 0.15f)
                stridePhase += dt * (1.7f + speed * 1.45f);
            else if (moveW > 0.01f)
                stridePhase += dt * 4.5f;

            float sinP = Mathf.Sin(stridePhase);
            float cosP = Mathf.Cos(stridePhase);
            float breath = Mathf.Sin(Time.time * 2.0f) * 1.4f;

            // 1. Standing / Idle / Walk / Sprint biomechanics
            float thighAmp = Mathf.Lerp(26f, 46f, sprintW) * moveW;
            float kneeMax = Mathf.Lerp(44f, 68f, sprintW);
            float armAmp = Mathf.Lerp(22f, 44f, sprintW) * moveW;

            float hipBob = ((1f - Mathf.Cos(stridePhase * 2f)) * 0.5f * Mathf.Lerp(0.032f, 0.065f, sprintW)) * moveW;
            float hipsYaw = sinP * Mathf.Lerp(4.5f, 7.5f, sprintW) * moveW;
            float hipsRoll = sinP * 2.4f * moveW;
            float spinePitch = Mathf.Lerp(breath, Mathf.Lerp(3.5f, 11f, sprintW), moveW);
            float spineYaw = -sinP * Mathf.Lerp(6f, 10f, sprintW) * moveW;
            float headPitch = -spinePitch * 0.55f;
            float headYaw = -spineYaw * 0.45f;

            float legLPitch = -sinP * thighAmp;
            float legRPitch = sinP * thighAmp;
            float kneeLPitch = (Mathf.Pow(Mathf.Max(0f, cosP), 0.75f) * kneeMax + 6f) * moveW;
            float kneeRPitch = (Mathf.Pow(Mathf.Max(0f, -cosP), 0.75f) * kneeMax + 6f) * moveW;
            float footLPitch = (-sinP * 13f) * moveW;
            float footRPitch = (sinP * 13f) * moveW;

            float armLPitch = Mathf.Lerp(3f, sinP * armAmp, moveW);
            float armRPitch = Mathf.Lerp(3f, -sinP * armAmp, moveW);
            float foreLPitch = Mathf.Lerp(-12f, -18f - Mathf.Max(0f, -sinP) * (24f + 26f * sprintW), moveW);
            float foreRPitch = Mathf.Lerp(-12f, -18f - Mathf.Max(0f, sinP) * (24f + 26f * sprintW), moveW);
            float armRoll = Mathf.Lerp(23f, 19f, moveW);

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

            // 3. Smoothly blend into Seated car driving pose (zero snap during enter/exit)
            float s = Mathf.SmoothStep(0f, 1f, sit);
            float holderOffsetY = Mathf.Lerp(hipBob, -0.94f, s);
            float holderOffsetZ = Mathf.Lerp(0f, -0.04f, s);
            if (boneHolder != null)
                boneHolder.localPosition = boneHolderBasePos + new Vector3(0f, holderOffsetY, holderOffsetZ);

            RotateBone(bHips, 0f, Mathf.Lerp(hipsYaw, 0f, s), Mathf.Lerp(hipsRoll, 0f, s));
            RotateBone(bSpine, Mathf.Lerp(spinePitch, -8f, s), Mathf.Lerp(spineYaw, 0f, s), 0f);
            RotateBone(bHead, Mathf.Lerp(headPitch, 6f, s), Mathf.Lerp(headYaw, 0f, s), 0f);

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
