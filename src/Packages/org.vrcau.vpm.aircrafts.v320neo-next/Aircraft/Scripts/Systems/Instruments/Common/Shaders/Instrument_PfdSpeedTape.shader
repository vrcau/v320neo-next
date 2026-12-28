Shader "V320neo/Instruments/PfdSpeedTape"
{
    Properties
    {
        [PerRendererData] _MainTex ("Speed Tape", 2D) = "black" {}
        _BgColor ("Background Color", Color) = (0.4705882, 0.4705882, 0.4705882, 1.0)
        _BorderColor ("Border Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Params0 ("Params0 (centerV, visibleSpanV, uvAtMin, uvAtMax)", Vector) = (0.5, 0.13443848, 0.09765625, 0.90282385)
        _Params1 ("Params1 (uMin, uMax, halfTexelU, flags)", Vector) = (0.5703125, 1.0, 0.00390625, 0)
        _BandParams0 ("BandParams0 (iasKt, vmaxKt, vlsKt, vAlphaProtKt)", Vector) = (250.0, 350.0, 130.0, 120.0)
        _BandParams1 ("BandParams1 (vAlphaMaxKt, vswKt, spdMinKt, spdUvPerKt)", Vector) = (110.0, 115.0, 30.0, 0.00157876)
        _BandFlags ("BandFlags (spdValid, onGround, isAltLaw, stripWidthPx)", Vector) = (1.0, 0.0, 0.0, 5.0)
        _BorderParams ("BorderParams (tapeW, tapeH, borderPx, unused)", Vector) = (55.0, 275.33, 1.5, 0.0)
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
            float4 _Params1;
            float4 _BandParams0;
            float4 _BandParams1;
            float4 _BandFlags;
            float4 _BorderParams;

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
                float tapeW = max(_BorderParams.x, 1.0);
                float tapeH = max(_BorderParams.y, 1.0);
                float borderPx = max(_BorderParams.z, 0.5);
                float pxX = i.uv.x * tapeW;
                float pxY = i.uv.y * tapeH;

                fixed4 col = _BgColor;

                bool spdValid = (_BandFlags.x > 0.5) && (_Params1.w < 0.5);
                if (spdValid)
                {
                    float sampleV = _Params0.x + (i.uv.y - 0.5) * _Params0.y;
                    float inRange = step(_Params0.z, sampleV) * step(sampleV, _Params0.w);

                    float uMin = _Params1.x;
                    float uMax = _Params1.y;
                    float halfTexelU = _Params1.z;
                    float sampleU = clamp(lerp(uMin, uMax, i.uv.x), uMin + halfTexelU, uMax - halfTexelU);

                    fixed4 tex = tex2D(_MainTex, float2(sampleU, clamp(sampleV, 0.0, 1.0)));
                    tex.a *= inRange;
                    col = CompositeOver(tex, col);

                    float stripW = max(_BandFlags.w, 1.0);
                    float stripRightX = tapeW;
                    float stripLeftX = stripRightX - stripW;
                    if (pxX >= stripLeftX)
                    {
                        float spdUvPerKt = max(_BandParams1.w, 1e-6);
                        float kt = _BandParams1.z + (sampleV - _Params0.z) / spdUvPerKt;

                        float vmaxKt = _BandParams0.y;
                        float vlsKt = _BandParams0.z;
                        float vAlphaProtKt = _BandParams0.w;
                        float vAlphaMaxKt = _BandParams1.x;
                        float vswKt = _BandParams1.y;
                        bool onGround = _BandFlags.y > 0.5;
                        bool isAltLaw = _BandFlags.z > 0.5;

                        float vmaxFloor = vmaxKt;
                        if (!onGround)
                        {
                            float protTop = isAltLaw ? vswKt : vAlphaProtKt;
                            if (protTop > 0.0 && vmaxFloor < protTop)
                            {
                                vmaxFloor = protTop;
                            }
                        }

                        if (vmaxFloor > 0.0 && kt >= vmaxFloor && kt <= 540.0)
                        {
                            float ptn = frac((pxY + pxX * 0.4) / 11.0);
                            fixed4 bandCol = ptn < 0.5
                                ? fixed4(1.0, 0.0, 0.0, 1.0)
                                : fixed4(0.0, 0.0, 0.0, 1.0);
                            col = CompositeOver(bandCol, col);
                        }
                        else if (!onGround && kt >= _BandParams1.z)
                        {
                            if (isAltLaw)
                            {
                                if (vswKt > 0.0 && kt <= vswKt)
                                {
                                    float ptn = frac((pxY - pxX * 0.4) / 11.0);
                                    fixed4 bandCol = ptn < 0.5
                                        ? fixed4(1.0, 0.0, 0.0, 1.0)
                                        : fixed4(0.0, 0.0, 0.0, 1.0);
                                    col = CompositeOver(bandCol, col);
                                }
                            }
                            else
                            {
                                if (vAlphaMaxKt > 0.0 && kt <= vAlphaMaxKt)
                                {
                                    col = CompositeOver(fixed4(1.0, 0.0, 0.0, 1.0), col);
                                }
                                else if (vAlphaProtKt > 0.0 && kt <= vAlphaProtKt)
                                {
                                    float ptn = frac((pxY - pxX * 0.4) / 10.0);
                                    fixed4 bandCol = ptn < 0.5
                                        ? fixed4(1.0, 0.627451, 0.0, 1.0)
                                        : fixed4(0.0, 0.0, 0.0, 1.0);
                                    col = CompositeOver(bandCol, col);
                                }
                                else if (vlsKt > 0.0 && kt <= vlsKt && pxX >= stripRightX - 3.0)
                                {
                                    col = CompositeOver(fixed4(1.0, 0.627451, 0.0, 1.0), col);
                                }
                            }
                        }
                    }
                }

                float rightMask = smoothstep(tapeW - borderPx - 0.5, tapeW - borderPx + 0.5, pxX);
                float topMask = smoothstep(tapeH - borderPx - 0.5, tapeH - borderPx + 0.5, pxY);
                float botMask = 1.0 - smoothstep(borderPx - 0.5, borderPx + 0.5, pxY);
                float borderMask = saturate(max(rightMask, max(topMask, botMask)));
                if (borderMask > 0.001)
                {
                    col = CompositeOver(fixed4(_BorderColor.rgb, _BorderColor.a * borderMask), col);
                }

                return col * i.color;
            }
            ENDCG
        }
    }
}
