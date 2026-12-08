// Simple unlit, fog-free transparent shader for the distant cloud layer (Built-in Render Pipeline).
Shader "OpenWorldDriver/CloudUnlit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,0.8)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
            };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float shade = 0.72 + 0.28 * saturate(i.normal.y);
                return fixed4(_Color.rgb * shade, _Color.a);
            }
            ENDCG
        }
    }
    FallBack Off
}
