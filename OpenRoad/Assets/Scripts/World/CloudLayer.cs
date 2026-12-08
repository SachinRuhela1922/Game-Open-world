using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Low-poly drifting clouds that follow the camera and react to weather and time of day.</summary>
    public class CloudLayer : MonoBehaviour
    {
        const int CloudCount = 40;
        Transform follow;
        Transform[] clouds;
        Vector3[] offsets;
        Material material;
        Vector3 wind = new Vector3(4f, 0f, 1.5f);
        float radius;

        public void Init(Transform cameraTransform)
        {
            follow = cameraTransform;
            material = MaterialLibrary.NewCloudMaterial();
            radius = Mathf.Max(280f, GameSettings.DrawDistance * 0.7f);
            var rng = new System.Random(77);
            clouds = new Transform[CloudCount];
            offsets = new Vector3[CloudCount];
            Mesh[] variants = new Mesh[4];
            for (int v = 0; v < variants.Length; v++) variants[v] = BuildCloudMesh(rng);

            for (int i = 0; i < CloudCount; i++)
            {
                var go = new GameObject("Cloud_" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = variants[i % variants.Length];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                float s = 0.7f + (float)rng.NextDouble() * 0.8f;
                go.transform.localScale = new Vector3(s, s * 0.8f, s);
                go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                offsets[i] = new Vector3(((float)rng.NextDouble() * 2f - 1f) * radius, 300f + (float)rng.NextDouble() * 70f, ((float)rng.NextDouble() * 2f - 1f) * radius);
                clouds[i] = go.transform;
            }
        }

        static Mesh BuildCloudMesh(System.Random rng)
        {
            var mb = new MeshBuilder(1);
            int puffs = 5 + rng.Next(4);
            for (int i = 0; i < puffs; i++)
            {
                Vector3 c = new Vector3(((float)rng.NextDouble() - 0.5f) * 90f, ((float)rng.NextDouble() - 0.5f) * 8f, ((float)rng.NextDouble() - 0.5f) * 50f);
                float r = 22f + (float)rng.NextDouble() * 25f;
                mb.AddSphere(0, c, new Vector3(r * 1.3f, r * 0.45f, r), 8, 5, Quaternion.identity);
            }
            return mb.ToMesh("Cloud");
        }

        void LateUpdate()
        {
            if (follow == null || clouds == null) return;
            float dt = Time.deltaTime;
            WeatherSystem weather = WeatherSystem.Instance;
            float cloud = weather != null ? weather.Cloudiness : 0.1f;
            float night = DayNightCycle.Instance != null ? DayNightCycle.Instance.NightFactor : 0f;

            int visible = Mathf.RoundToInt(Mathf.Lerp(10f, CloudCount, cloud));
            float brightness = Mathf.Lerp(1f, 0.12f, night) * Mathf.Lerp(1f, 0.55f, cloud * cloud);
            Color c = new Color(brightness, brightness, brightness * 1.03f, Mathf.Lerp(0.6f, 0.92f, cloud));
            if (material != null)
            {
                if (material.HasProperty("_Color")) material.SetColor("_Color", c);
            }

            Vector3 center = follow.position;
            for (int i = 0; i < clouds.Length; i++)
            {
                bool on = i < visible;
                if (clouds[i].gameObject.activeSelf != on) clouds[i].gameObject.SetActive(on);
                offsets[i] += wind * dt;
                Vector3 o = offsets[i];
                float rx = Mathf.Repeat(o.x - center.x + radius, radius * 2f) - radius;
                float rz = Mathf.Repeat(o.z - center.z + radius, radius * 2f) - radius;
                clouds[i].position = new Vector3(center.x + rx, o.y, center.z + rz);
            }
        }
    }
}
