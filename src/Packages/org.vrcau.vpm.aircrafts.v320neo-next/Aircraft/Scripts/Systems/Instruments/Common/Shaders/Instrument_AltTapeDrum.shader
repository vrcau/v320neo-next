Shader "V320neo/Instruments/AltTapeDrum"
{
    Properties
    {
        [PerRendererData] _MainTex ("Alt Tape & Drum Atlas", 2D) = "black" {}
        _BgColor ("Background Color", Color) = (0.0, 0.0, 0.0, 0.0)
        _WindowBgColor ("Window Background Color", Color) = (0.0, 0.0, 0.0, 1.0)
        _MdaBgColor ("Below MDA Background Color", Color) = (0.6117647, 0.2823529, 0.0470588, 1.0)
        _Params0 ("Params0 (tapePhaseV, drum20PhaseV, drum100PhaseV, flags)", Vector) = (0, 0, 0, 1)
        _StripBoundsU ("StripBoundsU (s0MinU, s0MaxU, s1MinU, s1MaxU)", Vector) = (0.0, 0.265625, 0.328125, 0.65625)
        _Strip2BoundsU ("Strip2BoundsU (s2MinU, s2MaxU, texInvW, visibleRepeatSpan)", Vector) = (0.71875, 1.0, 0.00390625, 2.71186441)
        _Drum20Rect ("Drum20Rect (minU, maxU, minV, maxV)", Vector) = (2.0, 3.0, 2.0, 3.0)
        _Drum100Rect ("Drum100Rect (minU, maxU, minV, maxV)", Vector) = (2.0, 3.0, 2.0, 3.0)
        _MdaBgParams ("MdaBgParams (enable, topV, unused0, unused1)", Vector) = (0, 0.412, 0, 0)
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
            fixed4 _WindowBgColor;
            fixed4 _MdaBgColor;
            float4 _Params0;
            float4 _StripBoundsU;
            float4 _Strip2BoundsU;
            float4 _Drum20Rect;
            float4 _Drum100Rect;
            float4 _MdaBgParams;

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

            fixed4 SampleStrip(float localU, float localV, float stripMinU, float stripMaxU, float phaseV, float spanV, float halfTexelU)
            {
                float sampleU = lerp(stripMinU, stripMaxU, saturate(localU));
                sampleU = clamp(sampleU, stripMinU + halfTexelU, stripMaxU - halfTexelU);
                float sampleV = phaseV + (localV - 0.5) * spanV;
                return tex2D(_MainTex, float2(sampleU, sampleV));
            }

            bool InRect(float2 uv, float4 r)
            {
                return uv.x >= r.x && uv.x <= r.y && uv.y >= r.z && uv.y <= r.w;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                int mode = (int)floor(_Params0.w + 0.5);
                if (mode <= 0)
                {
                    return _BgColor * i.color;
                }

                float halfTexelU = 0.5 * _Strip2BoundsU.z;
                float spanV = _Strip2BoundsU.w;

                // Standalone drum20 mode (mode == 2): entire RawImage renders Strip 1 over _WindowBgColor.
                if (mode == 2)
                {
                    fixed4 fg = SampleStrip(i.uv.x, i.uv.y, _StripBoundsU.z, _StripBoundsU.w, _Params0.y, spanV, halfTexelU);
                    return CompositeOver(fg, _WindowBgColor) * i.color;
                }

                // Standalone drum100 mode (mode == 4): entire RawImage renders Strip 2 over _WindowBgColor.
                if (mode == 4)
                {
                    fixed4 fg = SampleStrip(i.uv.x, i.uv.y, _Strip2BoundsU.x, _Strip2BoundsU.y, _Params0.z, spanV, halfTexelU);
                    return CompositeOver(fg, _WindowBgColor) * i.color;
                }

                // Combined or tape mode: optional drum sub-rects override tape ticks inside the readout box.
                if ((mode & 2) != 0 && InRect(i.uv, _Drum20Rect))
                {
                    float lu = (i.uv.x - _Drum20Rect.x) / max(_Drum20Rect.y - _Drum20Rect.x, 1e-5);
                    float lv = (i.uv.y - _Drum20Rect.z) / max(_Drum20Rect.w - _Drum20Rect.z, 1e-5);
                    fixed4 fg = SampleStrip(lu, lv, _StripBoundsU.z, _StripBoundsU.w, _Params0.y, spanV, halfTexelU);
                    return CompositeOver(fg, _WindowBgColor) * i.color;
                }

                if ((mode & 4) != 0 && InRect(i.uv, _Drum100Rect))
                {
                    float lu = (i.uv.x - _Drum100Rect.x) / max(_Drum100Rect.y - _Drum100Rect.x, 1e-5);
                    float lv = (i.uv.y - _Drum100Rect.z) / max(_Drum100Rect.w - _Drum100Rect.z, 1e-5);
                    fixed4 fg = SampleStrip(lu, lv, _Strip2BoundsU.x, _Strip2BoundsU.y, _Params0.z, spanV, halfTexelU);
                    return CompositeOver(fg, _WindowBgColor) * i.color;
                }

                if ((mode & 1) != 0)
                {
                    fixed4 bgCol = _BgColor;
                    if (_MdaBgParams.x > 0.5 && i.uv.y < _MdaBgParams.y)
                    {
                        bgCol = _MdaBgColor;
                    }
                    fixed4 fg = SampleStrip(i.uv.x, i.uv.y, _StripBoundsU.x, _StripBoundsU.y, _Params0.x, spanV, halfTexelU);
                    return CompositeOver(fg, bgCol) * i.color;
                }

                return _BgColor * i.color;
            }
            ENDCG
        }
    }
}
