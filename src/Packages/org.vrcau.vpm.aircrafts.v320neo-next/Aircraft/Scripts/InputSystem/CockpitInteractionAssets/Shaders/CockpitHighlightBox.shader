Shader "VAU/CockpitInteraction/HighlightBox"
{
    Properties
    {
        _FillColor ("Fill Color", Color) = (0.15, 0.72, 1.0, 0.10)
        _EdgeColor ("Edge Color", Color) = (0.25, 0.85, 1.0, 0.90)
        _EdgeWidth ("Edge Width", Range(0.005, 0.25)) = 0.06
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
        Cull Off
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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _FillColor;
            fixed4 _EdgeColor;
            float _EdgeWidth;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 d = min(i.uv, 1.0 - i.uv);
                float minEdge = min(d.x, d.y);
                float edgeMask = 1.0 - smoothstep(_EdgeWidth * 0.65, _EdgeWidth, minEdge);
                fixed4 col = lerp(_FillColor, _EdgeColor, edgeMask);
                return col;
            }
            ENDCG
        }
    }
}
