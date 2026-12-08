using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// WheelCollider based car: automatic 5-speed gearbox, reverse, AWD torque split, brakes,
    /// handbrake (drift), speed-sensitive steering, anti-roll bars, downforce and aero drag.
    /// Controls: W/S or Up/Down (throttle / brake / reverse), A/D or Left/Right (steer), Space (handbrake), L (lights).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Header("Wheel colliders")]
        public WheelCollider wheelFL;
        public WheelCollider wheelFR;
        public WheelCollider wheelRL;
        public WheelCollider wheelRR;

        [Header("Wheel visuals (meshes)")]
        public Transform visualFL;
        public Transform visualFR;
        public Transform visualRL;
        public Transform visualRR;

        [Header("Lights")]
        public Light headlight;
        public Renderer headlightRenderer;
        public Material headlightOffMaterial;
        public Material headlightOnMaterial;
        public Renderer tailLightRenderer;
        public Material tailLightOffMaterial;
        public Material tailLightOnMaterial;
        public Renderer reverseLightRenderer;
        public Material reverseLightOffMaterial;
        public Material reverseLightOnMaterial;

        [Header("Engine & gearbox")]
        public float maxEngineTorque = 460f;
        public float idleRpm = 900f;
        public float maxRpm = 7500f;
        public float shiftUpRpm = 6700f;
        public float shiftDownRpm = 2400f;
        public float[] gearRatios = { 3.65f, 2.35f, 1.65f, 1.24f, 0.98f, 0.80f };
        public float reverseRatio = 3.4f;
        public float finalDrive = 3.7f;
        public float drivetrainEfficiency = 0.86f;
        [Range(0f, 1f)] public float frontTorqueShare = 0.35f;

        [Header("Brakes")]
        public float brakeTorque = 3200f;
        public float handbrakeTorque = 6500f;

        [Header("Steering")]
        public float maxSteerAngle = 26f;
        public float highSpeedSteerAngle = 5.5f;
        public float steerSpeed = 52f;

        [Header("Limits")]
        public float topSpeedKmh = 210f;
        public float reverseTopSpeedKmh = 40f;

        [Header("Aerodynamics & stability")]
        public float downforce = 2.0f;
        public float dragCoefficient = 0.7f;
        public float antiRollStiffness = 6500f;
        public Vector3 centerOfMass = new Vector3(0f, 0.38f, 0.1f);

        [Header("Grip")]
        public float forwardStiffness = 1.7f;
        public float frontSideStiffness = 2.0f;
        public float rearSideStiffness = 2.1f;
        public float handbrakeRearStiffness = 0.7f;

        [Header("State")]
        public bool InputEnabled = true;
        public bool ManualTransmission = false;

        public float SpeedKmh { get; private set; }
        public float ForwardSpeed { get; private set; }
        public float EngineRpm { get; private set; }
        public int Gear { get; private set; }
        public float Throttle { get; private set; }
        public float BrakeInput { get; private set; }
        public bool HandbrakeOn { get; private set; }
        public float MaxSlip { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool HeadlightsOn { get; private set; }
        public bool IsShifting { get { return shiftTimer > 0.08f; } }
        public Rigidbody Body { get { return rb; } }

        public bool IsFlipped { get { return Vector3.Dot(transform.up, Vector3.up) < 0.35f; } }

        public string GearLabel
        {
            get
            {
                if (Gear < 0) return "R";
                if (Gear == 0) return "N";
                if (!ManualTransmission && Mathf.Abs(ForwardSpeed) < 0.4f && Throttle < 0.05f) return "N";
                return Gear.ToString();
            }
        }

        Rigidbody rb;
        WheelCollider[] wheels;
        Transform[] visuals;
        float inputV, inputH;
        bool inputHandbrake;
        float steerAngle;
        float shiftTimer;
        bool initialized;
        bool brakeLightState;
        bool reverseLightState;
        bool headlightsManual;
        float lastFrontStiff = -1f, lastRearStiff = -1f;
        AnimationCurve torqueCurve;

        void Start()
        {
            Init();
        }

        void Init()
        {
            if (initialized) return;
            rb = GetComponent<Rigidbody>();
            if (wheelFL == null || wheelFR == null || wheelRL == null || wheelRR == null)
            {
                Debug.LogError("CarController: wheel colliders are not assigned on " + name);
                enabled = false;
                return;
            }
            rb.centerOfMass = centerOfMass;
            wheels = new[] { wheelFL, wheelFR, wheelRL, wheelRR };
            visuals = new[] { visualFL, visualFR, visualRL, visualRR };
            torqueCurve = new AnimationCurve(
                new Keyframe(0f, 0.55f), new Keyframe(0.15f, 0.72f), new Keyframe(0.45f, 0.95f),
                new Keyframe(0.65f, 1f), new Keyframe(0.85f, 0.92f), new Keyframe(1f, 0.75f));
            wheelFL.ConfigureVehicleSubsteps(5f, 12, 15);
            ApplyForwardFriction();
            Gear = 1;
            EngineRpm = idleRpm;
            SetHeadlights(false);
            initialized = true;
        }

        void Update()
        {
            if (!initialized) return;
            bool canDrive = InputEnabled && Time.timeScale > 0f;
            inputV = canDrive ? GameInput.Vertical : 0f;
            inputH = canDrive ? GameInput.Horizontal : 0f;
            inputHandbrake = canDrive ? GameInput.Handbrake : !InputEnabled;

            if (canDrive && GameInput.HeadlightsPressed)
            {
                headlightsManual = true;
                SetHeadlights(!HeadlightsOn);
            }
            else if (!headlightsManual && DayNightCycle.Instance != null)
            {
                bool want = DayNightCycle.Instance.NightFactor > 0.55f;
                if (want != HeadlightsOn) SetHeadlights(want);
            }

            if (canDrive)
            {
                if (GameInput.ToggleTransmissionPressed)
                {
                    ManualTransmission = !ManualTransmission;
                    if (!ManualTransmission && Gear == 0) Gear = 1;
                    if (HUD.Instance != null)
                    {
                        HUD.Instance.ShowMessage(
                            ManualTransmission ? "Transmission: MANUAL (E = Gear Up, Q = Gear Down)" : "Transmission: AUTOMATIC",
                            3f);
                    }
                }
                if (GameInput.GearUpPressed) ShiftUp();
                if (GameInput.GearDownPressed) ShiftDown();
            }

            UpdateVisuals();
            UpdateBrakeLights();
            UpdateReverseLights();
            Shader.SetGlobalVector("_OwdCarPos", transform.position);
            Shader.SetGlobalVector("_OwdCarFwd", transform.forward);
        }

        public void ShiftUp()
        {
            if (Gear >= gearRatios.Length) return;
            if (Gear < 0)
            {
                if (Mathf.Abs(ForwardSpeed) < 3.5f) { Gear = 0; shiftTimer = 0.2f; }
                return;
            }
            if (Gear == 0)
            {
                Gear = 1;
                shiftTimer = 0.2f;
                return;
            }
            int prev = Gear;
            Gear++;
            shiftTimer = 0.25f;
            EngineRpm = Mathf.Max(idleRpm, EngineRpm * (gearRatios[Gear - 1] / gearRatios[prev - 1]));
        }

        public void ShiftDown()
        {
            if (Gear <= -1) return;
            if (Gear == 0)
            {
                if (Mathf.Abs(ForwardSpeed) < 3.5f) { Gear = -1; shiftTimer = 0.2f; }
                return;
            }
            if (Gear == 1)
            {
                if (ManualTransmission && Mathf.Abs(ForwardSpeed) < 4.5f) { Gear = 0; shiftTimer = 0.2f; }
                return;
            }
            int prev = Gear;
            Gear--;
            shiftTimer = 0.25f;
            EngineRpm = Mathf.Min(maxRpm, EngineRpm * (gearRatios[Gear - 1] / gearRatios[prev - 1]));
        }

        void FixedUpdate()
        {
            if (!initialized) return;
            float dt = Time.fixedDeltaTime;
            Vector3 vel = Compat.GetVelocity(rb);
            float speed = vel.magnitude;
            ForwardSpeed = Vector3.Dot(vel, transform.forward);
            SpeedKmh = speed * 3.6f;

            // ---------------- Throttle / brake / reverse logic ----------------
            float v = inputV;
            float throttle = 0f, brake = 0f;
            if (ManualTransmission)
            {
                if (v > 0.01f) throttle = v;
                else if (v < -0.01f) brake = -v;
            }
            else
            {
                if (Gear < 0)
                {
                    if (v < -0.01f) throttle = -v;
                    else if (v > 0.01f)
                    {
                        if (ForwardSpeed < -1f) brake = v;
                        else { Gear = 1; throttle = v; }
                    }
                }
                else
                {
                    if (v > 0.01f) throttle = v;
                    else if (v < -0.01f)
                    {
                        if (ForwardSpeed > 1f) brake = -v;
                        else { Gear = -1; throttle = -v; }
                    }
                }
                if (Gear == 0) Gear = 1;
            }
            if ((throttle > 0f || Mathf.Abs(inputH) > 0f) && rb.IsSleeping()) rb.WakeUp();
            Throttle = throttle;
            BrakeInput = brake;
            HandbrakeOn = inputHandbrake;

            // ---------------- Engine rpm & gearbox ----------------
            float wheelRadius = wheelRL.radius;
            float wheelRpm = Mathf.Abs(ForwardSpeed) / (2f * Mathf.PI * wheelRadius) * 60f;
            float ratio = Gear == 0 ? 0f : (Gear > 0 ? gearRatios[Mathf.Clamp(Gear - 1, 0, gearRatios.Length - 1)] : reverseRatio);
            float targetRpm;
            if (Gear == 0)
            {
                // Free-revving in Neutral
                targetRpm = idleRpm + throttle * (maxRpm - idleRpm);
                EngineRpm = Mathf.Lerp(EngineRpm, targetRpm, dt * (throttle > 0.05f ? 9f : 4.5f));
            }
            else
            {
                targetRpm = wheelRpm * ratio * finalDrive;
                if (Gear == 1 || Gear == -1)
                {
                    float clutchRpm = idleRpm + throttle * 3000f;
                    if (targetRpm < clutchRpm) targetRpm = Mathf.Lerp(targetRpm, clutchRpm, 0.85f);
                }
                targetRpm = Mathf.Clamp(targetRpm, idleRpm, maxRpm);
                EngineRpm = Mathf.Lerp(EngineRpm, targetRpm, dt * 10f);
            }

            shiftTimer -= dt;
            if (!ManualTransmission && Gear > 0 && shiftTimer <= 0f)
            {
                float dynamicUpRpm = Mathf.Lerp(4900f, shiftUpRpm, throttle);
                if (EngineRpm > dynamicUpRpm && Gear < gearRatios.Length && ForwardSpeed > 2f)
                {
                    int prev = Gear;
                    Gear++;
                    shiftTimer = 0.35f;
                    EngineRpm *= gearRatios[Gear - 1] / gearRatios[prev - 1];
                }
                else if (Gear > 1 && (EngineRpm < shiftDownRpm || (throttle > 0.85f && EngineRpm < 4100f)))
                {
                    int prev = Gear;
                    Gear--;
                    shiftTimer = 0.35f;
                    EngineRpm = Mathf.Min(maxRpm, EngineRpm * (gearRatios[Gear - 1] / gearRatios[prev - 1]));
                }
            }

            // ---------------- Drive torque ----------------
            float torqueFactor = torqueCurve.Evaluate(EngineRpm / maxRpm);
            float shiftCut = shiftTimer > 0.16f ? 0.2f : 1f;
            float engineTorque = Gear == 0 ? 0f : maxEngineTorque * torqueFactor * throttle * shiftCut;
            if (EngineRpm >= maxRpm - 40f) engineTorque = 0f;
            float wheelTorque = engineTorque * ratio * finalDrive * drivetrainEfficiency;
            if (Gear < 0) wheelTorque = -wheelTorque;
            float kmhSigned = ForwardSpeed * 3.6f;
            if (Gear > 0 && kmhSigned > topSpeedKmh) wheelTorque = 0f;
            if (Gear < 0 && -kmhSigned > reverseTopSpeedKmh) wheelTorque = 0f;

            float front = wheelTorque * frontTorqueShare * 0.5f;
            float rear = wheelTorque * (1f - frontTorqueShare) * 0.5f;
            ApplyDrive(wheelFL, front, throttle);
            ApplyDrive(wheelFR, front, throttle);
            ApplyDrive(wheelRL, rear, throttle);
            ApplyDrive(wheelRR, rear, throttle);

            // ---------------- Brakes ----------------
            float frontBrake = brake * brakeTorque;
            float rearBrake = brake * brakeTorque * 0.7f;
            if (throttle < 0.01f && brake < 0.01f)
            {
                float hold = speed < 1.5f ? 450f : 90f; // engine braking / hold on slopes
                frontBrake += hold;
                rearBrake += hold;
            }
            if (inputHandbrake) rearBrake = Mathf.Max(rearBrake, handbrakeTorque);
            wheelFL.brakeTorque = frontBrake;
            wheelFR.brakeTorque = frontBrake;
            wheelRL.brakeTorque = rearBrake;
            wheelRR.brakeTorque = rearBrake;

            // ---------------- Steering ----------------
            float speedFactor = Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / 35f);
            float maxSteer = Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speedFactor);
            float targetSteer = inputH * maxSteer;
            float rate = Mathf.Abs(targetSteer) < Mathf.Abs(steerAngle) ? steerSpeed * 2.4f : steerSpeed;
            steerAngle = Mathf.MoveTowards(steerAngle, targetSteer, rate * dt);
            wheelFL.steerAngle = steerAngle;
            wheelFR.steerAngle = steerAngle;

            // ---------------- Grip (handbrake drift + rain) ----------------
            float wet = WeatherSystem.Instance != null ? WeatherSystem.Instance.RainAmount : 0f;
            float grip = 1f - 0.15f * wet;
            SetSideStiffness(frontSideStiffness * grip, (inputHandbrake ? handbrakeRearStiffness : rearSideStiffness) * grip);

            // ---------------- Stability & aero ----------------
            AntiRoll(wheelFL, wheelFR);
            AntiRoll(wheelRL, wheelRR);

            int grounded = 0;
            float maxSlip = 0f;
            for (int i = 0; i < wheels.Length; i++)
            {
                WheelHit hit;
                if (wheels[i].GetGroundHit(out hit))
                {
                    grounded++;
                    maxSlip = Mathf.Max(maxSlip, Mathf.Abs(hit.sidewaysSlip), Mathf.Abs(hit.forwardSlip));
                }
            }
            IsGrounded = grounded > 0;
            MaxSlip = maxSlip;

            if (grounded > 0) rb.AddForce(-transform.up * downforce * speed * speed);
            if (speed > 0.1f) rb.AddForce(-vel * speed * dragCoefficient);

            // gentle self-righting in the air so jumps don't end on the roof as often
            if (grounded == 0)
            {
                Vector3 axis = Vector3.Cross(transform.up, Vector3.up);
                rb.AddTorque(axis * 2500f);
            }

            // safety clamp so car never falls through terrain on mobile/low-end devices
            if (WorldGenerator.Instance != null && WorldGenerator.Instance.IsReady)
            {
                Vector3 rp = rb.position;
                if (Mathf.Abs(rp.x) <= WorldGenerator.Half && Mathf.Abs(rp.z) <= WorldGenerator.Half &&
                    !WorldGenerator.Instance.IsInLake(rp.x, rp.z, 10f))
                {
                    float groundY = WorldGenerator.Instance.SampleHeight(rp.x, rp.z);
                    if (rp.y < groundY - 0.35f)
                    {
                        rp.y = groundY + 0.05f;
                        rb.position = rp;
                        Vector3 cv = Compat.GetVelocity(rb);
                        if (cv.y < 0f) { cv.y = 0f; Compat.SetVelocity(rb, cv); }
                    }
                }
            }
        }

        void ApplyDrive(WheelCollider wc, float torque, float throttle)
        {
            WheelHit hit;
            if (throttle > 0.05f && wc.GetGroundHit(out hit) && Mathf.Abs(hit.forwardSlip) > 0.4f)
                torque *= 0.5f; // simple traction control
            wc.motorTorque = torque;
        }

        void AntiRoll(WheelCollider left, WheelCollider right)
        {
            WheelHit hit;
            float travelL = 1f, travelR = 1f;
            bool groundedL = left.GetGroundHit(out hit);
            if (groundedL) travelL = (-left.transform.InverseTransformPoint(hit.point).y - left.radius) / left.suspensionDistance;
            bool groundedR = right.GetGroundHit(out hit);
            if (groundedR) travelR = (-right.transform.InverseTransformPoint(hit.point).y - right.radius) / right.suspensionDistance;
            float force = (travelL - travelR) * antiRollStiffness;
            if (groundedL) rb.AddForceAtPosition(left.transform.up * -force, left.transform.position);
            if (groundedR) rb.AddForceAtPosition(right.transform.up * force, right.transform.position);
        }

        static WheelFrictionCurve Curve(float exSlip, float exVal, float asSlip, float asVal, float stiffness)
        {
            var c = new WheelFrictionCurve();
            c.extremumSlip = exSlip;
            c.extremumValue = exVal;
            c.asymptoteSlip = asSlip;
            c.asymptoteValue = asVal;
            c.stiffness = stiffness;
            return c;
        }

        void ApplyForwardFriction()
        {
            WheelFrictionCurve f = Curve(0.4f, 1f, 0.8f, 0.5f, forwardStiffness);
            foreach (WheelCollider w in wheels) w.forwardFriction = f;
            SetSideStiffness(frontSideStiffness, rearSideStiffness);
        }

        void SetSideStiffness(float frontStiff, float rearStiff)
        {
            if (Mathf.Abs(frontStiff - lastFrontStiff) > 0.01f)
            {
                WheelFrictionCurve f = Curve(0.2f, 1f, 0.5f, 0.75f, frontStiff);
                wheelFL.sidewaysFriction = f;
                wheelFR.sidewaysFriction = f;
                lastFrontStiff = frontStiff;
            }
            if (Mathf.Abs(rearStiff - lastRearStiff) > 0.01f)
            {
                WheelFrictionCurve r = Curve(0.2f, 1f, 0.5f, 0.75f, rearStiff);
                wheelRL.sidewaysFriction = r;
                wheelRR.sidewaysFriction = r;
                lastRearStiff = rearStiff;
            }
        }

        void UpdateVisuals()
        {
            for (int i = 0; i < wheels.Length; i++)
            {
                if (visuals[i] == null) continue;
                Vector3 p;
                Quaternion q;
                wheels[i].GetWorldPose(out p, out q);
                visuals[i].SetPositionAndRotation(p, q);
            }
        }

        void UpdateBrakeLights()
        {
            bool braking = BrakeInput > 0.05f || (HandbrakeOn && SpeedKmh > 2f);
            if (braking == brakeLightState) return;
            brakeLightState = braking;
            if (tailLightRenderer != null && tailLightOnMaterial != null && tailLightOffMaterial != null)
                tailLightRenderer.sharedMaterial = braking ? tailLightOnMaterial : tailLightOffMaterial;
        }

        void UpdateReverseLights()
        {
            bool reversing = Gear < 0;
            if (reversing == reverseLightState) return;
            reverseLightState = reversing;
            if (reverseLightRenderer != null && reverseLightOnMaterial != null && reverseLightOffMaterial != null)
                reverseLightRenderer.sharedMaterial = reversing ? reverseLightOnMaterial : reverseLightOffMaterial;
        }

        public void SetHeadlights(bool on)
        {
            HeadlightsOn = on;
            if (headlight != null) headlight.enabled = on;
            if (headlightRenderer != null && headlightOnMaterial != null && headlightOffMaterial != null)
                headlightRenderer.sharedMaterial = on ? headlightOnMaterial : headlightOffMaterial;
        }

        /// <summary>Teleports the car upright and stops it.</summary>
        public void ResetCar(Vector3 position, Quaternion rotation)
        {
            Init();
            if (rb == null) return;
            Compat.SetVelocity(rb, Vector3.zero);
            rb.angularVelocity = Vector3.zero;
            rb.position = position;
            rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            if (wheels != null)
            {
                foreach (WheelCollider w in wheels)
                {
                    w.motorTorque = 0f;
                    w.brakeTorque = brakeTorque;
                    w.steerAngle = 0f;
                }
            }
            steerAngle = 0f;
            Gear = 1;
            EngineRpm = idleRpm;
            Physics.SyncTransforms();
        }
    }
}
