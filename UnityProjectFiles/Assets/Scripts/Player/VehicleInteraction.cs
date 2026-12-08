using System.Collections;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Coordinates switching between Driving and On-Foot modes with realistic choreography:
    /// Exit: brake to rest -> swing driver door open -> step out smoothly facing doorway & turn forward -> close door -> walk control.
    /// Enter: walk to door -> stop & swing door open -> step inside & sit down cleanly -> close door -> drive control.
    /// </summary>
    public class VehicleInteraction : MonoBehaviour
    {
        public enum State { Driving, Exiting, OnFoot, Entering }

        public static VehicleInteraction Instance { get; private set; }

        public State CurrentState { get; private set; }
        public bool IsOnFoot { get { return CurrentState == State.OnFoot; } }
        public bool IsTransitioning { get { return CurrentState == State.Entering || CurrentState == State.Exiting; } }
        public bool CanEnterNearbyCar
        {
            get
            {
                if (CurrentState != State.OnFoot || car == null || player == null) return false;
                Vector3 anchor = carDoors != null && carDoors.standPoint != null ? carDoors.standPoint.position : car.transform.position;
                return Vector3.Distance(player.transform.position, anchor) <= 3.8f || Vector3.Distance(player.transform.position, car.transform.position) <= 4.5f;
            }
        }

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

        public void SeatImmediate()
        {
            if (player == null || car == null) return;
            StopAllCoroutines();
            CurrentState = State.Driving;
            GameInput.IsOnFoot = false;

            player.ControlEnabled = false;
            player.SetCollisionEnabled(false);
            player.SetSeated(true, true);

            Transform anchor = carDoors != null && carDoors.seatPoint != null ? carDoors.seatPoint : car.transform;
            player.transform.SetParent(anchor, false);
            player.transform.localPosition = Vector3.zero;
            player.transform.localRotation = Quaternion.identity;

            if (carDoors != null) carDoors.SetDoorOpen(false);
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
            player.transform.SetPositionAndRotation(pos, rot);
            Physics.SyncTransforms();
            player.SetSeated(false, true);
            player.SetCollisionEnabled(true);
            player.ControlEnabled = true;
            CurrentState = State.OnFoot;
            GameInput.IsOnFoot = true;
            if (car != null) car.InputEnabled = false;
            if (carDoors != null) carDoors.SetDoorOpen(false);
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
            if (!GameInput.EnterExitPressed) return;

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
                if (!CanEnterNearbyCar)
                {
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("Walk closer to the driver door to enter", 1.8f);
                    return;
                }
                StartCoroutine(EnterCarRoutine());
            }
        }

        IEnumerator ExitCarRoutine()
        {
            CurrentState = State.Exiting;
            car.InputEnabled = false;

            // 1. Wait briefly for car handbrake to bring rolling car to a clean stop
            float stopWait = 0f;
            while (car.SpeedKmh > 1.8f && stopWait < 0.65f)
            {
                stopWait += Time.deltaTime;
                yield return null;
            }

            // 2. Swing driver door fully open while still seated
            if (carDoors != null)
            {
                carDoors.SetDoorOpen(true);
                float wait = 0f;
                while (!carDoors.IsDoorMostlyOpen && wait < 0.45f)
                {
                    wait += Time.deltaTime;
                    yield return null;
                }
            }

            // 3. Unparent, step out smoothly toward left open doorway and rise out of seat
            Vector3 startPos = player.transform.position;
            Quaternion startRot = player.transform.rotation;
            Vector3 exitTarget = ComputeGroundedStandPoint();
            Vector3 stepOutDir = exitTarget - startPos;
            stepOutDir.y = 0f;
            Quaternion midRot = stepOutDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(stepOutDir.normalized, Vector3.up) : car.transform.rotation;
            Quaternion endRot = Quaternion.LookRotation(car.transform.forward, Vector3.up);

            player.transform.SetParent(null, true);
            player.SetSeated(false);

            float t = 0f;
            const float dur = 0.52f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / dur);
                player.transform.position = Vector3.Lerp(startPos, exitTarget, u);
                player.transform.rotation = u < 0.55f
                    ? Quaternion.Slerp(startRot, midRot, u / 0.55f)
                    : Quaternion.Slerp(midRot, endRot, (u - 0.55f) / 0.45f);
                player.SetForcedWalk(2.8f);
                yield return null;
            }

            player.transform.SetPositionAndRotation(exitTarget, endRot);
            player.SetForcedWalk(0f);

            // 4. Close door cleanly after character steps out, then enable third-person walking
            if (carDoors != null)
            {
                carDoors.SetDoorOpen(false);
                float wait = 0f;
                while (!carDoors.IsDoorClosed && wait < 0.35f)
                {
                    wait += Time.deltaTime;
                    yield return null;
                }
            }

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

        IEnumerator EnterCarRoutine()
        {
            CurrentState = State.Entering;
            player.ControlEnabled = false;
            player.SetCollisionEnabled(false);
            GameInput.IsOnFoot = false;

            if (camController != null)
            {
                camController.OnFootMode = false;
                camController.SetTarget(car.transform, car.Body);
            }

            // 1. Walk cleanly up to standPoint outside the driver door before opening door
            Vector3 standPos = ComputeGroundedStandPoint();
            Vector3 fromPos = player.transform.position;
            Quaternion fromRot = player.transform.rotation;
            Vector3 doorPos = carDoors != null && carDoors.seatPoint != null ? carDoors.seatPoint.position : car.transform.position;
            Vector3 toDoorDir = doorPos - standPos;
            toDoorDir.y = 0f;
            Quaternion faceDoor = toDoorDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toDoorDir.normalized, Vector3.up) : car.transform.rotation;

            float dist = Vector3.Distance(fromPos, standPos);
            float walkDur = Mathf.Clamp(dist / 3.8f, 0.16f, 0.55f);
            float t = 0f;
            while (t < walkDur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / walkDur);
                player.transform.position = Vector3.Lerp(fromPos, standPos, u);
                player.transform.rotation = Quaternion.Slerp(fromRot, faceDoor, u);
                player.SetForcedWalk(3.4f);
                yield return null;
            }
            player.transform.SetPositionAndRotation(standPos, faceDoor);
            player.SetForcedWalk(0f);

            // 2. Open the driver door completely while standing beside it
            if (carDoors != null)
            {
                carDoors.SetDoorOpen(true);
                float wait = 0f;
                while (!carDoors.IsDoorMostlyOpen && wait < 0.45f)
                {
                    wait += Time.deltaTime;
                    yield return null;
                }
            }

            // 3. Step inside through the open door, then lower smoothly into the driver seat
            Transform seatAnchor = carDoors != null && carDoors.seatPoint != null ? carDoors.seatPoint : car.transform;
            Vector3 boardStart = player.transform.position;
            Quaternion boardRot = player.transform.rotation;
            bool startedSit = false;

            t = 0f;
            const float sitDur = 0.54f;
            while (t < sitDur)
            {
                t += Time.deltaTime;
                float p = t / sitDur;
                float u = Mathf.SmoothStep(0f, 1f, p);
                if (!startedSit && p >= 0.32f)
                {
                    startedSit = true;
                    player.SetSeated(true);
                }
                if (!startedSit) player.SetForcedWalk(2.4f);
                else player.SetForcedWalk(0f);

                player.transform.position = Vector3.Lerp(boardStart, seatAnchor.position, u);
                player.transform.rotation = p < 0.35f
                    ? boardRot
                    : Quaternion.Slerp(boardRot, seatAnchor.rotation, (p - 0.35f) / 0.65f);
                yield return null;
            }

            player.SetSeated(true, true);
            player.transform.SetParent(seatAnchor, false);
            player.transform.localPosition = Vector3.zero;
            player.transform.localRotation = Quaternion.identity;

            // 4. Close the driver door completely before enabling driving throttle
            if (carDoors != null)
            {
                carDoors.SetDoorOpen(false);
                float wait = 0f;
                while (!carDoors.IsDoorClosed && wait < 0.42f)
                {
                    wait += Time.deltaTime;
                    yield return null;
                }
            }

            car.InputEnabled = true;
            CurrentState = State.Driving;
        }

        Vector3 ComputeGroundedStandPoint()
        {
            Vector3 leftWorld = carDoors != null && carDoors.standPoint != null
                ? carDoors.standPoint.position
                : car.transform.TransformPoint(new Vector3(-1.78f, 0f, -0.22f));

            // If left side of car is parked tightly against a wall/tree/rock, fall back to right side
            Vector3 p0 = leftWorld + Vector3.up * 0.55f;
            Vector3 p1 = leftWorld + Vector3.up * 1.55f;
            if (Physics.CheckCapsule(p0, p1, 0.28f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                leftWorld = car.transform.TransformPoint(new Vector3(1.78f, 0f, -0.22f));

            RaycastHit hit;
            if (Physics.Raycast(leftWorld + Vector3.up * 2.5f, Vector3.down, out hit, 6f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.04f;

            if (WorldGenerator.Instance != null)
                return new Vector3(leftWorld.x, WorldGenerator.Instance.SampleHeight(leftWorld.x, leftWorld.z) + 0.05f, leftWorld.z);

            return leftWorld;
        }
    }
}
