using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Forest tree prototypes pre-baked in the editor (meshes for 3 LODs, impostor texture, materials),
    /// so phones skip reading the 138 MB forest GLB, simplifying meshes and rendering impostors at load.
    /// Saved as Resources/Mobile/ForestBake.asset by MobileAssetBaker.
    /// </summary>
    public class ForestBakeData : ScriptableObject
    {
        [System.Serializable]
        public class Entry
        {
            public string name;
            public int kind; // 0 tree, 1 bush, 2 log
            public float height, radius, trunkRadius;
            public Mesh lod0, lod1, lod2;
            public Material bark, leaves, impostor;
        }

        public Entry[] entries;
    }
}
