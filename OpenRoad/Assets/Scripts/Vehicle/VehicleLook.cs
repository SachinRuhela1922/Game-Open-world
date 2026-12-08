using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Marks a traffic or parked vehicle the player can take (Spec null = the procedural player-car look).</summary>
    public class VehicleLook : MonoBehaviour
    {
        public ModelSpec Spec;
        public float Length;
    }
}
