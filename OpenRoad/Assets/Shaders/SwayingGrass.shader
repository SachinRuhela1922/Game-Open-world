Shader "OpenWorldDriver/SwayingGrass"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.10, 0.16, 0.05, 1)
        _TipColor ("Tip Color", Color) = (0.36, 0.46, 0.17, 1)
        _DryColor ("Dry Tip Color", Color) = (0.55, 0.50, 0.27, 1)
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
                float3 wpos : TEXCOORD2;
                UNITY_FOG_COORDS(1)
            };

            fixed4 _BaseColor;
            fixed4 _TipColor;
            fixed4 _DryColor;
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
                o.wpos = worldPos.xyz;

                float3 n = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
                float ndl = saturate(abs(dot(n, _WorldSpaceLightPos0.xyz)) * 0.55 + 0.35);
                // light shining through the blades when looking towards the sun
                float3 view = normalize(_WorldSpaceCameraPos - worldPos.xyz);
                float trans = pow(saturate(dot(-view, _WorldSpaceLightPos0.xyz)), 4.0) * 0.45 * v.uv.y;
                o.lit = UNITY_LIGHTMODEL_AMBIENT.rgb * 0.9 + _LightColor0.rgb * (ndl + trans);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // patchy natural colour: lush and dry patches, per-tuft hue jitter, a midrib along each blade
                float2 q = i.wpos.xz;
                float patch = sin(q.x * 0.071 + sin(q.y * 0.053) * 2.1) * sin(q.y * 0.067 + sin(q.x * 0.049) * 1.7);
                float dry = saturate(patch * 0.9 + 0.25);
                float jitter = frac(sin(dot(floor(q * 1.7), float2(12.9898, 78.233))) * 43758.5453);
                fixed3 tip = lerp(_TipColor.rgb, _DryColor.rgb, dry * (0.55 + 0.45 * jitter));
                tip *= 0.85 + 0.3 * jitter;
                float h = saturate(i.uv.y * 1.1);
                fixed3 col = lerp(_BaseColor.rgb, tip, h * h * (3.0 - 2.0 * h));
                float rib = 1.0 - abs(i.uv.x - 0.5) * 2.0;
                col *= 0.82 + 0.25 * rib;
                col *= lerp(0.55, 1.0, saturate(i.uv.y * 2.2)); // self-shadowed roots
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
