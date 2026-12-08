using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Which model the player car is currently wearing (see CarSwap).</summary>
    public class PlayerCarLook : MonoBehaviour
    {
        public ModelSpec Spec;            // null = the built-in procedural body
        public GameObject Visual;          // the swapped-in model (child of the car)
        public List<Renderer> Procedural;  // the built-in body, hidden while a model is worn
        public Vector3[] ColSize, ColCenter;
    }
}
