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
        /// <summary>Physics bodies of shot NPCs (collide with the ground and the player's car).</summary>
        public const int Ragdoll = 11;

        public static int CameraCollisionMask
        {
            get { return ~((1 << PlayerCar) | (1 << IgnoreRaycast) | (1 << Pedestrian) | (1 << Traffic) | (1 << Ragdoll)); }
        }

        /// <summary>What bullets can hit (NPC hitboxes are triggers on the Pedestrian layer).</summary>
        public static int ShotMask
        {
            get { return (1 << Default) | (1 << PlayerCar) | (1 << Traffic) | (1 << Pedestrian) | (1 << Ragdoll); }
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
            Physics.IgnoreLayerCollision(Ragdoll, Pedestrian, true);
            Physics.IgnoreLayerCollision(Ragdoll, Traffic, true);
            Physics.IgnoreLayerCollision(Ragdoll, IgnoreRaycast, true);
        }
    }
}
