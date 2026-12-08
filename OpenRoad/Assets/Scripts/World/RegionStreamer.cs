using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Switches the outer cities' buildings off while the camera is far away (they are beyond the
    /// draw distance anyway), so their thousands of renderers and colliders cost nothing.
    /// Parked cars and loose props stay active: the player may have driven one away.
    /// </summary>
    public class RegionStreamer : MonoBehaviour
    {
        const float OnDistance = 1050f;
        const float OffDistance = 1200f;
        float nextCheck;

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.25f;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 p = cam.transform.position;
            foreach (CityDef c in WorldLayout.Cities)
            {
                if (c.Root == null) continue;
                float d = WorldLayout.DistanceToCity(c, p.x, p.z);
                for (int i = 0; i < c.Root.childCount; i++)
                {
                    Transform t = c.Root.GetChild(i);
                    if (t.name == "Props") continue;
                    bool active = t.gameObject.activeSelf;
                    if (active && d > OffDistance) t.gameObject.SetActive(false);
                    else if (!active && d < OnDistance) t.gameObject.SetActive(true);
                }
            }
        }
    }
}
