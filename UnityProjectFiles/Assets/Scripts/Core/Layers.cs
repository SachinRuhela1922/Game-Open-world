using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Physics layer indices used by the game (unnamed user layers work fine from code).</summary>
    public static class Layers
    {
        public const int Default = 0;
        public const int IgnoreRaycast = 2;
        public const int PlayerCar = 8;
        public const int Traffic = 9;
        public const int Pedestrian = 10;

        public static int CameraCollisionMask
        {
            get { return ~((1 << PlayerCar) | (1 << IgnoreRaycast) | (1 << Pedestrian) | (1 << Traffic)); }
        }

        public static int GroundMask { get { return 1 << Default; } }

        public static int TrafficObstacleMask { get { return (1 << PlayerCar) | (1 << Traffic); } }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }

        public static void ConfigurePhysics()
        {
            Physics.IgnoreLayerCollision(Pedestrian, Default, true);
            Physics.IgnoreLayerCollision(Pedestrian, Traffic, true);
            Physics.IgnoreLayerCollision(Pedestrian, Pedestrian, true);
            Physics.IgnoreLayerCollision(Traffic, Traffic, true);
            Physics.IgnoreLayerCollision(Traffic, Default, true);
        }
    }
}
