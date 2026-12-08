using System.Collections;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Coordinates switching between Driving and On-Foot modes with real-life choreography:
    /// Enter: walk (around the car if needed) to the driver door -> reach for the handle while the door
    ///        swings open -> step into the door opening -> turn, sit down and swing the legs in ->
    ///        reach out, pull the door shut -> drive.
    /// Exit:  car stops -> driver reaches for the handle and pushes the door open -> swings the legs out,
    ///        stands up and steps out -> turns round and pushes the door shut -> walk.
    /// All waypoints are in car-local space (x = right, z = forward).
    /// </summary>
    public class VehicleInteraction : MonoBehaviour
    {
        public enum State { Driving, Exiting, OnFoot, Entering }

        public static VehicleInteraction Instance { get; private set; }

        public State CurrentState { get; private set; }
        public bool IsOnFoot { get { return CurrentState == State.OnFoot; } }
        public bool IsTransitioning { get { return CurrentState == State.Entering || CurrentState == State.Exiting; } }
        public Transform PlayerTransform { get { return player != null ? player.transform : null; } }
        public PlayerCharacterController Player { get { return player; } }
        public CarController PlayerCar { get { return car; } }
        public bool CanEnterNearbyCar
        {
            get
            {
                if (CurrentState != State.OnFoot || car == null || player == null) return false;
                CarDamage dmg = car.GetComponent<CarDamage>();
                if (dmg != null && dmg.Destroyed) return false;
                Vector3 anchor = carDoors != null && carDoors.standPoint != null ? carDoors.standPoint.position : car.transform.position;
                return Vector3.Distance(player.transform.position, anchor) <= 4.0f || Vector3.Distance(player.transform.position, car.transform.position) <= 4.8f;
            }
        }

        /// <summary>Another car (traffic / parked) close enough to take, or null. Refreshed a few times a second.</summary>
        public VehicleLook TakeableCar
        {
            get
            {
                if (CurrentState != State.OnFoot || player == null) return null;
                if (Time.time - takeableAt > 0.15f || (takeable != null && !takeable.gameObject.activeInHierarchy))
                {
                    takeableAt = Time.time;
                    takeable = CarSwap.FindNear(player.transform.position, car);
                }
                return takeable;
            }
        }
        VehicleLook takeable;
        float takeableAt = -1f;

        // Car-local choreography points (left-hand drive, driver door on the left / -X side)
        static readonly Vector3 HandlePoint = new Vector3(-1.70f, 0f, -0.62f);   // stand here, facing the car, to pull the handle
        static readonly Vector3 DoorwayPoint = new Vector3(-1.22f, 0f, 0.02f);   // inside the open door, beside the seat
        static readonly Vector3 StepAwayPoint = new Vector3(-2.05f, 0f, -0.55f); // where you stand after climbing out
        const float WalkPace = 1.55f;

        CarController car;
        CarDoorController carDoors;
        PlayerCharacterController player;
        CarCameraController camController;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GameInput.IsOnFoot = false;
        }

        public void Init(CarController playerCar, PlayerCharacterController character, CarCameraController camCtrl)
        {
            car = playerCar;
            carDoors = playerCar != null ? playerCar.GetComponent<CarDoorController>() : null;
            player = character;
            camController = camCtrl;

            SeatImmediate();
        }

        Transform SeatAnchor { get { return carDoors != null && carDoors.seatPoint != null ? carDoors.seatPoint : car.transform; } }

        public void SeatImmediate()
        {
            if (player == null || car == null) return;
            StopAllCoroutines();
            CurrentState = State.Driving;
            GameInput.IsOnFoot = false;

            player.ControlEnabled = false;
            player.SetCollisionEnabled(false);
            player.SetSeated(true, true);
            player.ReachWeight = 0f;
            player.SeatTwist = 0f;
            SetDriverHidden(CarSwap.WearsModel(car));

            player.transform.SetParent(SeatAnchor, false);
            player.transform.localPosition = Vector3.zero;
            player.transform.localRotation = Quaternion.identity;

            if (carDoors != null) carDoors.SetOpenImmediate(0f);
            car.InputEnabled = true;

            if (camController != null)
            {
                camController.OnFootMode = false;
                camController.SetTarget(car.transform, car.Body);
            }
        }

        public void PlaceOnFootAt(Vector3 pos, Quaternion rot)
        {
            if (player == null) return;
            StopAllCoroutines();
            player.transform.SetParent(null, true);
            player.SetCollisionEnabled(false);
            SetDriverHidden(false);
            player.transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();
            player.SetSeated(false, true);
            player.StandUpNow();
            player.ReachWeight = 0f;
            player.SeatTwist = 0f;
            player.SetCollisionEnabled(true);
            player.ControlEnabled = true;
            CurrentState = State.OnFoot;
            GameInput.IsOnFoot = true;
            if (car != null) car.InputEnabled = false;
            if (carDoors != null) carDoors.SetOpenImmediate(0f);
            if (camController != null)
            {
                camController.OnFootMode = true;
                camController.SetTarget(player.transform, null);
            }
        }

        void Update()
        {
            if (PauseMenu.IsPaused || IsTransitioning) return;
            if (HUD.Instance != null && HUD.Instance.FullMapOpen) return;
            if (RideSystem.Current != null) return;
            if (!GameInput.EnterExitPressed) return;
            RequestToggle();
        }

        /// <summary>Same as pressing F (also used by automated checks).</summary>
        public void RequestToggle()
        {
            if (IsTransitioning) return;
            if (CurrentState == State.Driving)
            {
                if (car != null && car.SpeedKmh > 22f)
                {
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("Slow down (< 20 km/h) before exiting the car", 2.2f);
                    return;
                }
                StartCoroutine(ExitCarRoutine());
            }
            else if (CurrentState == State.OnFoot)
            {
                // Any other car next to us (and our own isn't): take it - our car moves into its place wearing its look
                takeableAt = -1f;
                VehicleLook other = CanEnterNearbyCar ? null : TakeableCar;
                if (other != null && car != null)
                {
                    if (!CarSwap.IsDrivable(other))
                    {
                        if (HUD.Instance != null) HUD.Instance.ShowMessage("Too big to drive - find a car", 1.8f);
                        return;
                    }
                    CarSwap.TakeOver(car, other);
                    takeable = null;
                    if (carDoors != null) carDoors.SetOpenImmediate(0f);
                    StartCoroutine(EnterCarRoutine());
                    return;
                }
                CarDamage dmg = car != null ? car.GetComponent<CarDamage>() : null;
                if (dmg != null && dmg.Destroyed)
                {
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("The car is wrecked - a new one is on the way", 1.8f);
                    return;
                }
                if (!CanEnterNearbyCar)
                {
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("Walk closer to the car to get in", 1.8f);
                    return;
                }
                StartCoroutine(EnterCarRoutine());
            }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Another car's model has its seat elsewhere: the driver is hidden inside it (as behind tinted glass).</summary>
        void SetDriverHidden(bool hidden)
        {
            if (player == null) return;
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hidden;
        }

        Vector3 CarPoint(Vector3 local)
        {
            Vector3 p = car.transform.TransformPoint(local);
            return Grounded(p);
        }

        Quaternion CarYaw(float localYawDeg)
        {
            Vector3 f = Quaternion.Euler(0f, localYawDeg, 0f) * Vector3.forward;
            Vector3 wf = car.transform.TransformDirection(f);
            wf.y = 0f;
            if (wf.sqrMagnitude < 1e-4f) wf = Vector3.forward;
            return Quaternion.LookRotation(wf.normalized, Vector3.up);
        }

        static Vector3 Grounded(Vector3 p)
        {
            RaycastHit hit;
            if (Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out hit, 6f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.02f;
            if (WorldGenerator.Instance != null)
                return new Vector3(p.x, WorldGenerator.Instance.SampleHeight(p.x, p.z) + 0.03f, p.z);
            return p;
        }

        /// <summary>Walks the character with a proper gait to a world point, turning along the way.</summary>
        IEnumerator WalkTo(Vector3 target, Quaternion? finalFacing, float pace)
        {
            Vector3 start = player.transform.position;
            float dist = Vector3.Distance(new Vector3(start.x, 0f, start.z), new Vector3(target.x, 0f, target.z));
            if (dist > 0.03f)
            {
                float dur = dist / pace;
                float t = 0f;
                while (t < dur)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    Vector3 pos = Vector3.Lerp(start, target, u);
                    Vector3 dir = target - pos;
                    dir.y = 0f;
                    Quaternion want = dir.sqrMagnitude > 0.0025f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : (finalFacing ?? player.transform.rotation);
                    if (finalFacing.HasValue && u > 0.7f) want = Quaternion.Slerp(want, finalFacing.Value, (u - 0.7f) / 0.3f);
                    player.transform.position = pos;
                    player.transform.rotation = Quaternion.RotateTowards(player.transform.rotation, want, 400f * Time.deltaTime);
                    player.SetForcedWalk(u < 0.85f ? pace : pace * 0.5f);
                    yield return null;
                }
            }
            player.transform.position = target;
            if (finalFacing.HasValue)
                yield return TurnTo(finalFacing.Value, 0.25f);
            player.SetForcedWalk(0f);
        }

        IEnumerator TurnTo(Quaternion facing, float dur)
        {
            Quaternion from = player.transform.rotation;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                player.transform.rotation = Quaternion.Slerp(from, facing, Mathf.SmoothStep(0f, 1f, t / dur));
                player.SetForcedWalk(0.6f);
                yield return null;
            }
            player.transform.rotation = facing;
        }

        IEnumerator Reach(bool left, float from, float to, float dur)
        {
            player.ReachLeft = left;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                player.ReachWeight = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / dur));
                yield return null;
            }
            player.ReachWeight = to;
        }

        IEnumerator WaitDoor(bool open, float timeout)
        {
            if (carDoors == null) yield break;
            carDoors.SetDoorOpen(open);
            float t = 0f;
            while ((open ? !carDoors.IsDoorMostlyOpen : !carDoors.IsDoorClosed) && t < timeout)
            {
                t += Time.deltaTime;
                yield return null;
            }
        }

        // ------------------------------------------------------------------ exit

        IEnumerator ExitCarRoutine()
        {
            CurrentState = State.Exiting;
            car.InputEnabled = false;
            SetDriverHidden(false);

            // 1. Let the handbrake bring the car to rest
            float stopWait = 0f;
            while (car.SpeedKmh > 1.5f && stopWait < 1.2f)
            {
                stopWait += Time.deltaTime;
                yield return null;
            }

            // 2. Still seated: left hand reaches for the inner handle and pushes the door open
            yield return Reach(true, 0f, 1f, 0.3f);
            yield return WaitDoor(true, 1.2f);
            StartCoroutine(Reach(true, 1f, 0f, 0.35f));

            // 3. Swing the legs out toward the door while still sitting, then rise and step out
            player.transform.SetParent(null, true);
            Vector3 seatPos = player.transform.position;
            Quaternion seatRot = player.transform.rotation;
            Vector3 doorway = CarPoint(DoorwayPoint);
            Quaternion faceOut = CarYaw(-90f);

            float t = 0f;
            const float swingDur = 0.55f;
            while (t < swingDur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / swingDur);
                player.transform.position = seatPos;
                player.transform.rotation = Quaternion.Slerp(seatRot, faceOut, u);
                yield return null;
            }

            player.SetSeated(false);
            t = 0f;
            const float riseDur = 0.7f;
            while (t < riseDur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / riseDur);
                Vector3 p = Vector3.Lerp(seatPos, doorway, u);
                // lift slightly over the door sill
                p.y += Mathf.Sin(u * Mathf.PI) * 0.12f;
                player.transform.position = p;
                player.transform.rotation = faceOut;
                player.SetForcedWalk(u > 0.45f ? 1.0f : 0f);
                yield return null;
            }

            // 4. Step clear of the door, turn round and push it shut
            yield return WalkTo(CarPoint(StepAwayPoint), CarYaw(15f), WalkPace);
            yield return Reach(false, 0f, 1f, 0.25f);
            yield return WaitDoor(false, 1.0f);
            yield return Reach(false, 1f, 0f, 0.25f);

            player.SetForcedWalk(0f);
            player.SetCollisionEnabled(true);
            player.ControlEnabled = true;
            CurrentState = State.OnFoot;
            GameInput.IsOnFoot = true;

            if (camController != null)
            {
                camController.OnFootMode = true;
                camController.SetTarget(player.transform, null);
            }
        }

        // ------------------------------------------------------------------ enter

        IEnumerator EnterCarRoutine()
        {
            CurrentState = State.Entering;
            player.StandUpNow();
            player.ControlEnabled = false;
            player.SetCollisionEnabled(false);
            GameInput.IsOnFoot = false;

            // 1. Walk to the driver door - around the bonnet or the boot if we are on the other side
            Vector3 local = car.transform.InverseTransformPoint(player.transform.position);
            if (local.x > -1.1f)
            {
                float endZ = local.z >= 0f ? 3.1f : -3.1f;
                if (local.x > 0f) yield return WalkTo(CarPoint(new Vector3(1.55f, 0f, endZ)), null, WalkPace * 1.25f);
                yield return WalkTo(CarPoint(new Vector3(-1.55f, 0f, endZ)), null, WalkPace * 1.25f);
            }
            yield return WalkTo(CarPoint(HandlePoint), CarYaw(80f), WalkPace);

            // 2. Pull the handle (just ahead-left of us) with the left hand; the door swings toward us so take a half step back
            yield return Reach(true, 0f, 1f, 0.3f);
            if (carDoors != null) carDoors.SetDoorOpen(true);
            Vector3 hp = player.transform.position;
            Vector3 back = CarPoint(HandlePoint + new Vector3(-0.22f, 0f, -0.22f));
            float t = 0f;
            while (carDoors != null && !carDoors.IsDoorMostlyOpen && t < 1.2f)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / 0.6f);
                player.transform.position = Vector3.Lerp(hp, back, u);
                player.ReachWeight = 1f - u * 0.6f;
                yield return null;
            }
            yield return Reach(true, player.ReachWeight, 0f, 0.2f);

            // 3. Step into the door opening
            yield return WalkTo(CarPoint(DoorwayPoint), CarYaw(-60f), 1.2f);

            if (camController != null)
            {
                camController.OnFootMode = false;
                camController.SetTarget(car.transform, car.Body);
            }

            // 4. Lower into the seat (back to the seat), then swing the legs in and face forward
            if (CarSwap.WearsModel(car)) SetDriverHidden(true);
            Transform seat = SeatAnchor;
            Vector3 boardStart = player.transform.position;
            Quaternion boardRot = player.transform.rotation;
            Quaternion faceOut = CarYaw(-90f);
            player.SetSeated(true);
            t = 0f;
            const float sitDur = 0.75f;
            while (t < sitDur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / sitDur);
                Vector3 p = Vector3.Lerp(boardStart, seat.position, u);
                p.y += Mathf.Sin(u * Mathf.PI) * 0.1f;
                player.transform.position = p;
                player.transform.rotation = Quaternion.Slerp(boardRot, faceOut, Mathf.Clamp01(u * 1.6f));
                player.SetForcedWalk(0f);
                yield return null;
            }
            t = 0f;
            const float swingDur = 0.55f;
            while (t < swingDur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / swingDur);
                player.transform.position = seat.position;
                player.transform.rotation = Quaternion.Slerp(faceOut, seat.rotation, u);
                yield return null;
            }

            player.SetSeated(true, true);
            player.transform.SetParent(seat, false);
            player.transform.localPosition = Vector3.zero;
            player.transform.localRotation = Quaternion.identity;

            // 5. Reach out with the left hand and pull the door shut
            yield return Reach(true, 0f, 1f, 0.3f);
            yield return WaitDoor(false, 1.0f);
            yield return Reach(true, 1f, 0f, 0.3f);

            car.InputEnabled = true;
            CurrentState = State.Driving;
        }
    }
}
