Shader "V320neo/Instruments/HeadingTape"
{
    Properties
    {
        [PerRendererData] _MainTex ("Heading Tape", 2D) = "black" {}
        _BgColor ("Background Color", Color) = (0.4705882, 0.4705882, 0.4705882, 1.0)
        _BorderColor ("Border Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Params0 ("Params0 (centerU, visibleSpanU, topBorderNorm, hdgValid)", Vector) = (0.0, 0.13660295, 0.042, 1.0)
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
            fixed4 _BorderColor;
            float4 _Params0;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color;
                return o;
            }

            fixed4 CompositeOver(fixed4 fg, fixed4 bg)
            {
                float outA = fg.a + bg.a * (1.0 - fg.a);
                float3 outRgb = outA > 0.0001
                    ? (fg.rgb * fg.a + bg.rgb * bg.a * (1.0 - fg.a)) / outA
                    : bg.rgb;
                return fixed4(outRgb, outA);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Params0.w < 0.5)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                fixed4 col = _BgColor;
                float sampleU = _Params0.x + (i.uv.x - 0.5) * _Params0.y;
                fixed4 tex = tex2D(_MainTex, float2(sampleU, clamp(i.uv.y, 0.0, 1.0)));
                col = CompositeOver(tex, col);

                float topBorder = smoothstep(1.0 - _Params0.z - 0.014, 1.0 - _Params0.z + 0.014, i.uv.y);
                if (topBorder > 0.001)
                {
                    col = CompositeOver(fixed4(_BorderColor.rgb, _BorderColor.a * topBorder), col);
                }

                return col * i.color;
            }
            ENDCG
        }
    }
}
