Shader "OpenWorldDriver/FlowingWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.12, 0.52, 0.68, 0.78)
        _DeepColor ("Deep Color", Color) = (0.04, 0.24, 0.44, 0.88)
        _FoamColor ("Ripple Highlight", Color) = (0.75, 0.90, 0.96, 1.0)
        _FlowDir ("Flow Direction (XY)", Vector) = (0.6, 0.8, 0, 0)
        _FlowSpeed ("Flow Speed", Float) = 1.4
        _UseUvFlow ("Use UV as flow direction (rivers)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        LOD 100
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                float2 flowDir : TEXCOORD2;
            };

            fixed4 _ShallowColor;
            fixed4 _DeepColor;
            fixed4 _FoamColor;
            float4 _FlowDir;
            float _FlowSpeed;
            float _UseUvFlow;

            v2f vert(appdata v)
            {
                v2f o;
                float4 wp = mul(unity_ObjectToWorld, v.vertex);
                float t = _Time.y * _FlowSpeed;
                wp.y += sin(wp.x * 0.35 + wp.z * 0.25 + t * 2.0) * 0.05;
                o.worldPos = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                UNITY_TRANSFER_FOG(o, o.pos);
                o.flowDir = lerp(_FlowDir.xy, v.uv, _UseUvFlow);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = _Time.y * _FlowSpeed;
                float2 flow = normalize(i.flowDir + float2(0.001, 0.001));
                // Pattern in flow-aligned space: ripples stretch along the current and travel downstream
                float2 fp = float2(dot(i.worldPos.xz, flow), dot(i.worldPos.xz, float2(-flow.y, flow.x)));
                float stretch = lerp(1.0, 0.45, _UseUvFlow);
                float2 p1 = float2(fp.x * 0.22 * stretch - t, fp.y * 0.22);
                float2 p2 = float2(fp.x * 0.37 * stretch - t * 1.45, fp.y * 0.37) + float2(3.1, 7.4);

                float w1 = sin(p1.x * 2.1 + cos(p1.y * 1.7)) * 0.5 + 0.5;
                float w2 = sin(p2.y * 2.5 - sin(p2.x * 1.9)) * 0.5 + 0.5;
                float ripple = w1 * 0.55 + w2 * 0.45;

                fixed4 col = lerp(_DeepColor, _ShallowColor, ripple);
                float crest = smoothstep(0.76, 0.96, ripple);
                col.rgb = lerp(col.rgb, _FoamColor.rgb, crest * 0.42);

                fixed3 sunLit = saturate(UNITY_LIGHTMODEL_AMBIENT.rgb + _LightColor0.rgb * 0.75);
                col.rgb *= max(sunLit, fixed3(0.22, 0.25, 0.32));

                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    Fallback "Transparent/Diffuse"
}
