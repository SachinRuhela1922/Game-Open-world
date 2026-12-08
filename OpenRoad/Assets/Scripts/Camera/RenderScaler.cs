using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Renders the 3D world at a fraction of the screen resolution and upscales it, while the
    /// screen-space HUD stays crisp. On integrated graphics and phones this is the single biggest
    /// smoothness win. Scale follows the quality preset: Low 70%, Medium 85%, High 100% (phones 70%).
    /// </summary>
    public class RenderScaler : MonoBehaviour
    {
        Camera worldCam;
        Camera presentCam;
        RenderTexture rt;

        public static RenderScaler Attach(Camera cam)
        {
            var go = new GameObject("RenderScalePresenter");
            var rs = go.AddComponent<RenderScaler>();
            rs.worldCam = cam;
            rs.presentCam = go.AddComponent<Camera>();
            rs.presentCam.cullingMask = 0;
            rs.presentCam.clearFlags = CameraClearFlags.Nothing;
            rs.presentCam.depth = cam.depth + 1;
            rs.presentCam.allowHDR = false;
            rs.presentCam.allowMSAA = false;
            rs.presentCam.useOcclusionCulling = false;
            return rs;
        }

        Material sharpenMat;

        /// <summary>Filmic colour grade (contrast, warm/cool split, vignette) applied in the present pass.</summary>
        public static bool GradeOn = true;

        public static float CurrentScale
        {
            get
            {
                if (Application.isMobilePlatform) return GameSettings.Quality >= 2 ? 0.85f : 0.7f;
                int q = GameSettings.Quality;
                if (q >= 2) return 1f;
                if (GameSettings.IsIntegratedGpu)
                {
                    // fixed pixel budget: a 720p window renders 1:1, a 1080p screen ~0.7 (then sharpened)
                    float budget = q == 1 ? 1.0e6f : 0.62e6f;
                    float pixels = Mathf.Max(1f, (float)Screen.width * Screen.height);
                    return Mathf.Clamp(Mathf.Sqrt(budget / pixels), 0.5f, 1f);
                }
                return q == 0 ? 0.7f : 0.85f;
            }
        }

        void LateUpdate()
        {
            if (worldCam == null) { Destroy(gameObject); return; }
            float s = CurrentScale;
            // full-resolution rendering still goes through the present pass for the colour grade
            if (s >= 0.999f && !GradeOn)
            {
                if (worldCam.targetTexture != null) worldCam.targetTexture = null;
                presentCam.enabled = false;
                Release();
                return;
            }
            presentCam.enabled = true;
            s = Mathf.Min(s, 1f);
            int w = Mathf.Max(320, Mathf.RoundToInt(Screen.width * s));
            int h = Mathf.Max(180, Mathf.RoundToInt(Screen.height * s));
            int aa = worldCam.allowMSAA ? Mathf.Max(1, QualitySettings.antiAliasing) : 1;
            if (rt == null || rt.width != w || rt.height != h || rt.antiAliasing != aa)
            {
                Release();
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.Default);
                rt.antiAliasing = aa;
                rt.filterMode = FilterMode.Bilinear;
                rt.name = "WorldRender";
                rt.Create();
            }
            if (worldCam.targetTexture != rt) worldCam.targetTexture = rt;
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (rt != null && worldCam != null && worldCam.targetTexture == rt)
            {
                if (sharpenMat == null)
                {
                    Shader sh = Resources.Load<Shader>("Shaders/OWD_Sharpen");
                    if (sh != null && sh.isSupported) sharpenMat = new Material(sh) { hideFlags = HideFlags.DontSave };
                }
                if (sharpenMat != null)
                {
                    // the lower the render scale, the more the upscale softens -> sharpen harder
                    sharpenMat.SetFloat("_Sharpness", Mathf.Clamp01(1.4f - rt.width / (float)Mathf.Max(1, Screen.width)));
                    sharpenMat.SetFloat("_Grade", GradeOn ? 1f : 0f);
                    Graphics.Blit(rt, dst, sharpenMat);
                }
                else Graphics.Blit(rt, dst);
            }
            else Graphics.Blit(src, dst);
        }

        void Release()
        {
            if (rt == null) return;
            if (worldCam != null && worldCam.targetTexture == rt) worldCam.targetTexture = null;
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        void OnDestroy()
        {
            Release();
            if (sharpenMat != null) Destroy(sharpenMat);
        }
    }
}
