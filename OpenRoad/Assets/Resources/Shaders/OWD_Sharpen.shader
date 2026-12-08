// Upscale + contrast-adaptive sharpen (CAS-style) used by RenderScaler when the 3D world is
// rendered below screen resolution. Bilinear upscaling alone looks soft; this restores edges.
Shader "Hidden/OpenWorldDriver/Sharpen"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Sharpness ("Sharpness", Range(0, 1)) = 0.6
        _Grade ("Colour grade amount", Range(0, 1)) = 1
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Sharpness;
            float _Grade;

            // Filmic look: gentle S-curve, warm highlights / cool shadows, a touch more colour, soft vignette
            float3 Grade(float3 c, float2 uv)
            {
                float l = dot(c, float3(0.2126, 0.7152, 0.0722));
                float3 g = lerp(l.xxx, c, 1.12);
                float3 shadowTint = float3(0.96, 1.0, 1.05);
                float3 highTint = float3(1.05, 1.0, 0.93);
                g *= lerp(shadowTint, highTint, smoothstep(0.15, 0.85, l));
                g = saturate(g);
                g = g * g * (3.0 - 2.0 * g) * 0.35 + g * 0.65;   // contrast
                g = pow(g, 1.04);
                float2 d = uv - 0.5;
                g *= 1.0 - dot(d, d) * 0.38;
                return lerp(c, saturate(g), _Grade);
            }

            fixed4 frag (v2f_img i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float3 n = tex2D(_MainTex, i.uv + float2(0, t.y)).rgb;
                float3 s = tex2D(_MainTex, i.uv - float2(0, t.y)).rgb;
                float3 e = tex2D(_MainTex, i.uv + float2(t.x, 0)).rgb;
                float3 w = tex2D(_MainTex, i.uv - float2(t.x, 0)).rgb;

                // contrast-adaptive amount: less sharpening where local contrast is already high
                float3 mn = min(c, min(min(n, s), min(e, w)));
                float3 mx = max(c, max(max(n, s), max(e, w)));
                float3 amp = saturate(min(mn, 1.0 - mx) / max(mx, 1e-4));
                amp = sqrt(amp);
                float peak = -1.0 / lerp(8.0, 5.0, _Sharpness);
                float3 wgt = amp * peak;
                float3 res = (c + (n + s + e + w) * wgt) / (1.0 + 4.0 * wgt);
                return fixed4(Grade(saturate(res), i.uv), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
