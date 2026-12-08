// Two-sided alpha-tested foliage / bark for the GLB forest: GPU instancing, gentle wind sway
// (stronger toward the tree top), soft wrap lighting so leaf cards look good from both sides.
Shader "OpenWorldDriver/FoliageCutout"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGBA)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        _Sway ("Wind Sway", Float) = 1
        _SwayHeight ("Sway Reference Height", Float) = 12
    }
    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Foliage alphatest:_Cutoff addshadow vertex:vert
        #pragma multi_compile_instancing
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        float _Sway;
        float _SwayHeight;

        struct Input
        {
            float2 uv_MainTex;
        };

        void vert(inout appdata_full v)
        {
            float4 wp = mul(unity_ObjectToWorld, float4(0, 0, 0, 1));
            float h = saturate(v.vertex.y / _SwayHeight);
            float t = _Time.y;
            float gust = sin(t * 0.9 + wp.x * 0.013 + wp.z * 0.011) * 0.5 + 0.5;
            float s = sin(t * 1.6 + wp.x * 0.11 + wp.z * 0.07) * (0.6 + gust * 0.6);
            float flutter = sin(t * 7.0 + v.vertex.x * 3.0 + v.vertex.z * 2.0) * 0.025;
            v.vertex.xz += float2(s, s * 0.55) * h * h * 0.22 * _Sway;
            v.vertex.xyz += v.normal * flutter * h * _Sway;
        }

        half4 LightingFoliage(SurfaceOutput s, half3 lightDir, half atten)
        {
            half d = abs(dot(s.Normal, lightDir)) * 0.6 + 0.4;
            half4 c;
            c.rgb = s.Albedo * _LightColor0.rgb * (d * atten);
            c.a = s.Alpha;
            return c;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
