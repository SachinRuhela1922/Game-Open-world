using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Loads a model prefab from Resources. On phones it first tries the light copy baked by the
    /// editor (Resources/Mobile/...: 512-1024 px compressed textures, lighter meshes), which is the
    /// only copy shipped in the Android build. The PC build keeps the original GLBs.
    /// </summary>
    public static class ModelLoader
    {
        public const string MobilePrefix = "Mobile/";

        public static GameObject Load(string path)
        {
            if (Application.isMobilePlatform)
            {
                GameObject m = Resources.Load<GameObject>(MobilePrefix + path);
                if (m != null) return m;
            }
            return Resources.Load<GameObject>(path);
        }
    }
}
