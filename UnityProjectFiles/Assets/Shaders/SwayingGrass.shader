Shader "OpenWorldDriver/SwayingGrass"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.14, 0.28, 0.09, 1)
        _TipColor ("Tip Color", Color) = (0.44, 0.64, 0.20, 1)
        _WindSpeed ("Wind Speed", Float) = 1.9
        _WindStrength ("Wind Strength", Float) = 0.26
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100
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
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed3 lit : COLOR0;
                UNITY_FOG_COORDS(1)
            };

            fixed4 _BaseColor;
            fixed4 _TipColor;
            float _WindSpeed;
            float _WindStrength;

            float4 _OwdCarPos;
            float4 _OwdCarFwd;

            v2f vert(appdata v)
            {
                v2f o;
                float4 worldPos = mul(unity_ObjectToWorld, v.vertex);
                float bend = v.uv.y * v.uv.y;

                // Wind wave animation
                float phase = worldPos.x * 0.28 + worldPos.z * 0.22;
                float wave1 = sin(_Time.y * _WindSpeed + phase);
                float wave2 = cos(_Time.y * (_WindSpeed * 1.65) + worldPos.x * 0.65 - worldPos.z * 0.45) * 0.45;
                float gust = (wave1 + wave2) * _WindStrength * bend;

                worldPos.x += gust;
                worldPos.z += gust * 0.65;
                worldPos.y -= abs(gust) * 0.22;

                // Interactive car bending: flatten & push grass outward around the car body
                float2 fwd = normalize(_OwdCarFwd.xz + float2(0.0, 0.0001));
                float2 toGrass = worldPos.xz - _OwdCarPos.xz;
                float along = clamp(dot(toGrass, fwd), -2.05, 2.05);
                float2 closest = _OwdCarPos.xz + fwd * along;
                float2 pushVec = worldPos.xz - closest;
                float dist = length(pushVec);
                float carPush = smoothstep(1.65, 0.35, dist) * v.uv.y;
                if (carPush > 0.001)
                {
                    float2 dir = pushVec / max(dist, 0.05);
                    worldPos.xz += dir * (carPush * 0.85);
                    worldPos.y -= carPush * 0.88;
                }

                o.pos = mul(UNITY_MATRIX_VP, worldPos);
                o.uv = v.uv;

                float3 n = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
                float ndl = saturate(abs(dot(n, _WorldSpaceLightPos0.xyz)) * 0.6 + 0.4);
                o.lit = UNITY_LIGHTMODEL_AMBIENT.rgb + _LightColor0.rgb * ndl;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 col = lerp(_BaseColor.rgb, _TipColor.rgb, saturate(i.uv.y * 1.15));
                col *= i.lit;
                fixed4 finalCol = fixed4(col, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, finalCol);
                return finalCol;
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
