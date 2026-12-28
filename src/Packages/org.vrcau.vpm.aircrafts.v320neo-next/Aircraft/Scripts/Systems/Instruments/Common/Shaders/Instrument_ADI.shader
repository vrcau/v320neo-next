Shader "V320neo/Instruments/ADI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Pitch Ladder", 2D) = "black" {}
        _SkyColor ("Sky Color", Color) = (0.0235294, 0.5960784, 1.0, 1.0)
        _GroundColor ("Ground Color", Color) = (0.6117647, 0.2823529, 0.0470588, 1.0)
        _HorizonColor ("Horizon Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Params0 ("Params0 (pitchDeg, rollRad, horizonThicknessPx, flags)", Vector) = (0, 0, 2.0, 0)
        _PitchUv ("PitchUv (uvAtZero, uvPerDeg, pivotOffsetNormX, pivotOffsetNormY)", Vector) = (0.5, 0.00359717, 0, 0)
        _ClipParams ("ClipParams (halfW, halfH, arcRadius, edgeAA)", Vector) = (149.5, 166.5, 583.0, 1.25)
        _LadderParams ("LadderParams (ladderTexW, ladderTexH, ladderTopClipPx, protMode)", Vector) = (512, 2048, 60.0, 0)
        _CapParams ("CapParams (enableMode, capTopPx, capBottomPx, capLinePx)", Vector) = (0, 1000.0, 1000.0, 1.3)
        _HdgTickParams ("HdgTickParams (hdgPhase10Deg, hdgPxPerDeg, tickHeightPx, tickWidthPx)", Vector) = (0, 4.8667, 6.0, 1.5)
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
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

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
            fixed4 _SkyColor;
            fixed4 _GroundColor;
            fixed4 _HorizonColor;
            float4 _Params0;
            float4 _PitchUv;
            float4 _ClipParams;
            float4 _LadderParams;
            float4 _CapParams;
            float4 _HdgTickParams;

            float PfdPitchToPx(float deg)
            {
                if (deg >= 0.0)
                {
                    if (deg <= 20.0) return deg * (115.33 / 20.0);
                    if (deg <= 25.0) return 115.33 + (deg - 20.0) * ((141.33 - 115.33) / 5.0);
                    if (deg <= 30.0) return 141.33 + (deg - 25.0) * ((160.67 - 141.33) / 5.0);
                    return 160.67 + (deg - 30.0) * ((354.67 - 160.67) / 60.0);
                }
                else
                {
                    if (deg >= -7.5) return deg * (-42.67 / -7.5);
                    if (deg >= -10.0) return -42.67 + (deg + 7.5) * ((-54.67 + 42.67) / -2.5);
                    if (deg >= -15.0) return -54.67 + (deg + 10.0) * ((-74.00 + 54.67) / -5.0);
                    if (deg >= -20.0) return -74.00 + (deg + 15.0) * ((-90.33 + 74.00) / -5.0);
                    return -90.33 + (deg + 20.0) * ((-316.67 + 90.33) / -70.0);
                }
            }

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
                float halfW = max(_ClipParams.x, 1.0);
                float halfH = max(_ClipParams.y, 1.0);
                float arcR = max(_ClipParams.z, 1.0);
                float edgeAA = max(_ClipParams.w, 0.5);

                float2 rectSize = float2(halfW * 2.0, halfH * 2.0);
                float2 p = (i.uv - 0.5) * rectSize;

                // Barrel / circle-cropped SDF matching ISIS/PFD curved bezel aperture.
                float arcYOffset = max(0.0, arcR - halfH);
                float dx = abs(p.x) - halfW;
                float dy = length(float2(p.x, abs(p.y) + arcYOffset)) - arcR;
                float d = max(dx, dy);
                float clipAlpha = 1.0 - smoothstep(-edgeAA * 0.5, edgeAA * 0.5, d);
                if (clipAlpha <= 0.001)
                {
                    discard;
                }

                // flags bit 0 (> 0.5): blank sphere to black (self-test / ATT invalid).
                if (_Params0.w > 0.5)
                {
                    return fixed4(0.0, 0.0, 0.0, clipAlpha) * i.color;
                }

                float2 pivotPx = float2(_PitchUv.z * rectSize.x, _PitchUv.w * rectSize.y);
                float2 rel = p - pivotPx;

                float rollRad = _Params0.y;
                float s = sin(rollRad);
                float c = cos(rollRad);
                // Positive rollRad (right bank) tilts horizon CCW in screen space.
                float2 h = float2(c * rel.x + s * rel.y, -s * rel.x + c * rel.y);

                float uvPerDeg = max(_PitchUv.y, 1e-6);
                float ladderH = max(_LadderParams.y, 1.0);
                float pxPerDeg = uvPerDeg * ladderH;

                float pitchDeg = _Params0.x;
                bool pfdMode = _CapParams.x > 0.5;
                float horizonPx = pfdMode ? PfdPitchToPx(pitchDeg) : (pitchDeg * pxPerDeg);
                float signedHorizonPx = h.y + horizonPx;

                float skyMask = smoothstep(-0.75, 0.75, signedHorizonPx);
                fixed4 col = lerp(_GroundColor, _SkyColor, skyMask);

                float halfHoriz = max(_Params0.z, 0.5) * 0.5;
                float horizMask = 1.0 - smoothstep(halfHoriz - 0.5, halfHoriz + 0.5, abs(signedHorizonPx));
                col.rgb = lerp(col.rgb, _HorizonColor.rgb, horizMask);

                if (pfdMode)
                {
                    float tickH = max(_HdgTickParams.z, 1.0);
                    float tickHalfW = max(_HdgTickParams.w, 0.5) * 0.5;
                    if (signedHorizonPx <= 0.5 && signedHorizonPx >= -tickH - 0.5)
                    {
                        float hdgPxPerDeg = max(_HdgTickParams.y, 0.1);
                        float spacing = 10.0 * hdgPxPerDeg;
                        float xShifted = h.x + _HdgTickParams.x * hdgPxPerDeg;
                        float modX = xShifted - floor(xShifted / spacing + 0.5) * spacing;
                        float tickXMask = 1.0 - smoothstep(tickHalfW - 0.5, tickHalfW + 0.5, abs(modX));
                        float tickYMask = smoothstep(-tickH - 0.5, -tickH + 0.5, signedHorizonPx) * (1.0 - smoothstep(-0.5, 0.5, signedHorizonPx));
                        col.rgb = lerp(col.rgb, _HorizonColor.rgb, tickXMask * tickYMask);
                    }
                }

                float topFade = 1.0;
                if (!pfdMode && _LadderParams.z > 0.001)
                {
                    float topClipLimitY = halfH - _LadderParams.z;
                    float inCenterX = 1.0 - smoothstep(90.5, 92.5, abs(p.x));
                    float aboveTopClip = smoothstep(topClipLimitY - 1.5, topClipLimitY + 0.5, p.y);
                    topFade = 1.0 - inCenterX * aboveTopClip;
                }

                float ladderW = max(_LadderParams.x, 1.0);
                float ladderU = 0.5 + h.x / ladderW;
                float ladderV = pfdMode
                    ? (_PitchUv.x + (horizonPx + h.y) / ladderH)
                    : (_PitchUv.x + (pitchDeg + h.y / pxPerDeg) * uvPerDeg);

                if (topFade > 0.001 && ladderU > 0.001 && ladderU < 0.999 && ladderV > 0.001 && ladderV < 0.999)
                {
                    fixed4 lad = tex2D(_MainTex, float2(ladderU, ladderV));
                    float ladA = lad.a * topFade;
                    col.rgb = lerp(col.rgb, lad.rgb, ladA);
                }

                if (pfdMode)
                {
                    float protMode = _LadderParams.w;
                    if (protMode > 0.5)
                    {
                        bool isAltProt = protMode > 2.5;
                        bool showDnProt = (protMode < 1.5) || (protMode > 2.5 && protMode < 3.5);
                        float3 protCol = isAltProt ? float3(0.9019608, 0.5019608, 0.0) : float3(0.0, 1.0, 0.0);
                        float ax = abs(h.x);

                        float pMask = 0.0;
                        float dxUp = ax - 49.7;
                        float dyUp = h.y - (160.67 - horizonPx);
                        if (isAltProt)
                        {
                            float bUp = 1.0 - smoothstep(5.25, 5.75, max(abs(dxUp), abs(dyUp)));
                            float dUp = min(abs(dxUp - dyUp), abs(dxUp + dyUp)) * 0.70710678;
                            pMask = max(pMask, bUp * (1.0 - smoothstep(0.95, 1.45, dUp)));
                        }
                        else
                        {
                            float mxUp = 1.0 - smoothstep(5.75, 6.25, abs(dxUp));
                            float myUp = 1.0 - smoothstep(0.65, 1.15, abs(abs(dyUp) - 1.82));
                            pMask = max(pMask, mxUp * myUp);
                        }

                        if (showDnProt)
                        {
                            float dxDn = ax - 22.5;
                            float dyDn = h.y - (-74.00 - horizonPx);
                            if (isAltProt)
                            {
                                float bDn = 1.0 - smoothstep(5.25, 5.75, max(abs(dxDn), abs(dyDn)));
                                float dDn = min(abs(dxDn - dyDn), abs(dxDn + dyDn)) * 0.70710678;
                                pMask = max(pMask, bDn * (1.0 - smoothstep(0.95, 1.45, dDn)));
                            }
                            else
                            {
                                float mxDn = 1.0 - smoothstep(5.75, 6.25, abs(dxDn));
                                float myDn = 1.0 - smoothstep(0.65, 1.15, abs(abs(dyDn) - 1.82));
                                pMask = max(pMask, mxDn * myDn);
                            }
                        }

                        col.rgb = lerp(col.rgb, protCol, pMask);
                    }

                    float capLineHalf = max(_CapParams.w, 0.5) * 0.5;
                    float capTopPx = _CapParams.y;
                    float capBotPx = _CapParams.z;

                    if (capTopPx < 999.0)
                    {
                        float topMask = smoothstep(capTopPx - 0.5, capTopPx + 0.5, h.y);
                        col.rgb = lerp(col.rgb, _SkyColor.rgb, topMask);

                        float shdDist = abs(h.y - (capTopPx - capLineHalf - 1.0));
                        float shdMask = (1.0 - smoothstep(0.5, 2.0, shdDist)) * 0.47;
                        col.rgb = lerp(col.rgb, float3(0.0, 0.0, 0.0), shdMask);

                        float lineMask = 1.0 - smoothstep(capLineHalf - 0.5, capLineHalf + 0.5, abs(h.y - capTopPx));
                        col.rgb = lerp(col.rgb, _HorizonColor.rgb, lineMask);
                    }

                    if (capBotPx < 999.0)
                    {
                        float botY = -capBotPx;
                        float botMask = 1.0 - smoothstep(botY - 0.5, botY + 0.5, h.y);
                        col.rgb = lerp(col.rgb, _GroundColor.rgb, botMask);

                        float shdDist = abs(h.y - (botY + capLineHalf + 1.0));
                        float shdMask = (1.0 - smoothstep(0.5, 2.0, shdDist)) * 0.47;
                        col.rgb = lerp(col.rgb, float3(0.0, 0.0, 0.0), shdMask);

                        float lineMask = 1.0 - smoothstep(capLineHalf - 0.5, capLineHalf + 0.5, abs(h.y - botY));
                        col.rgb = lerp(col.rgb, _HorizonColor.rgb, lineMask);
                    }
                }

                col.a *= clipAlpha;
                return col * i.color;
            }
            ENDCG
        }
    }
}
