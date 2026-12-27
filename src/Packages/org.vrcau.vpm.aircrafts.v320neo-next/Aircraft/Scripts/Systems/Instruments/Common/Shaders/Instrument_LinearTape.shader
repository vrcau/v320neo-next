Shader "V320neo/Instruments/LinearTape"
{
    Properties
    {
        [PerRendererData] _MainTex ("Tape Texture", 2D) = "black" {}
        _BgColor ("Background Color", Color) = (0.0, 0.0, 0.0, 0.0)
        _Params0 ("Params0 (centerV, visibleSpanV, clipMinV, clipMaxV)", Vector) = (0.5, 0.15625, 0.0, 1.0)
        _Params1 ("Params1 (uMin, uMax, halfTexelU, flags)", Vector) = (0.0, 1.0, 0.001953125, 0)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
            "CanUseSpriteAtlas"="False"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _BgColor;
            float4 _Params0;
            float4 _Params1;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Params1.w > 0.5)
                {
                    return _BgColor * i.color;
                }

                float sampleV = _Params0.x + (i.uv.y - 0.5) * _Params0.y;
                float inRange = step(_Params0.z, sampleV) * step(sampleV, _Params0.w);

                float uMin = _Params1.x;
                float uMax = _Params1.y;
                float halfTexelU = _Params1.z;
                float sampleU = lerp(uMin, uMax, i.uv.x);
                sampleU = clamp(sampleU, uMin + halfTexelU, uMax - halfTexelU);

                fixed4 tex = tex2D(_MainTex, float2(sampleU, clamp(sampleV, 0.0, 1.0)));
                float texA = tex.a * inRange;

                // Porter-Duff straight-alpha composite over _BgColor to avoid dark edges.
                float bgA = _BgColor.a;
                float outA = texA + bgA * (1.0 - texA);
                float3 outRgb = outA > 0.0001
                    ? (tex.rgb * texA + _BgColor.rgb * bgA * (1.0 - texA)) / outA
                    : _BgColor.rgb;

                return fixed4(outRgb, outA) * i.color;
            }
            ENDCG
        }
    }
}
