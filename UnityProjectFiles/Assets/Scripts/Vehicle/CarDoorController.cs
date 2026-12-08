using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Animates the car's hinged driver door (pivot + seat/exit anchor points) for character boarding.
    /// </summary>
    public class CarDoorController : MonoBehaviour
    {
        public Transform doorPivot;
        public Transform seatPoint;
        public Transform standPoint;
        public float openAngle = 68f;
        public float animSpeed = 210f;

        float currentAngle;
        bool wantOpen;

        public bool IsOpen { get { return wantOpen; } }
        public bool IsDoorMostlyOpen { get { return currentAngle >= openAngle - 8f; } }
        public bool IsDoorClosed { get { return currentAngle <= 2.0f; } }

        public void SetDoorOpen(bool open)
        {
            wantOpen = open;
        }

        void Update()
        {
            float target = wantOpen ? openAngle : 0f;
            if (Mathf.Approximately(currentAngle, target)) return;
            currentAngle = Mathf.MoveTowards(currentAngle, target, animSpeed * Time.deltaTime);
            if (doorPivot != null)
                doorPivot.localRotation = Quaternion.Euler(0f, currentAngle, 0f);
        }
    }
}
