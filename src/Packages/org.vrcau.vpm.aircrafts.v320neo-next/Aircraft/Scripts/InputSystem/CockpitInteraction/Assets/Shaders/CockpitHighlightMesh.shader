Shader "VAU/CockpitInteraction/HighlightMesh"
{
    Properties
    {
        _Color ("Glow Color", Color) = (0.25, 0.85, 1.0, 0.80)
        _FillAlpha ("Base Fill Alpha", Range(0.0, 0.5)) = 0.08
        _Expand ("Normal Expand (m)", Range(0.0, 0.01)) = 0.0012
        _RimPower ("Fresnel Power", Range(0.5, 6.0)) = 2.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+100"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Offset -1, -1

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 worldViewDir : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _Color;
            float _FillAlpha;
            float _Expand;
            float _RimPower;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                float4 worldPos = mul(unity_ObjectToWorld, v.vertex);
                worldPos.xyz += worldNormal * _Expand;
                o.pos = UnityWorldToClipPos(worldPos.xyz);
                o.worldNormal = worldNormal;
                o.worldViewDir = UnityWorldSpaceViewDir(worldPos.xyz);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 v = normalize(i.worldViewDir);
                float fresnel = pow(1.0 - saturate(abs(dot(n, v))), _RimPower);
                float alpha = saturate(_FillAlpha + fresnel * _Color.a);
                return fixed4(_Color.rgb, alpha);
            }
            ENDCG
        }
    }
}
