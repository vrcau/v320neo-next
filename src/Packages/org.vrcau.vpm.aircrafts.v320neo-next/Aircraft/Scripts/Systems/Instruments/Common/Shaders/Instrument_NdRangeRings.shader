Shader "V320neo/Instruments/NdRangeRings"
{
    Properties
    {
        _Params0 ("Params0 (showInnerDashed, innerDashRed, showOuterRedRing, showRedCenterCircle)", Vector) = (1.0, 0.0, 0.0, 0.0)
        _Params1 ("Params1 (showInnerTicks, tickInnerR_norm, tickOuterR_norm, isArc)", Vector) = (1.0, 0.07519531, 0.08691406, 0.0)
        _Params2 ("Params2 (arcCx, arcCy, showQuarterRing, showArcTicks)", Vector) = (255.5, 412.83, 1.0, 1.0)
        _Params3 ("Params3 (arcTickInR, arcTickOutR, isRedFail, redCenterCy)", Vector) = (37.5, 44.5, 0.0, 417.0)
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

            float4 _Params0;
            float4 _Params1;
            float4 _Params2;
            float4 _Params3;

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

            float EvalArcDash(float r, float ang, float radiusPx, float strokePx, float dashPx, float gapPx, float phaseDeg, float spanMin, float spanMax)
            {
                float dRing = abs(r - radiusPx) - 0.5 * strokePx;
                float dashDeg = degrees(dashPx / radiusPx);
                float gapDeg = degrees(gapPx / radiusPx);
                float period = dashDeg + gapDeg;
                float u = ang - phaseDeg - 0.5 * dashDeg;
                float wrapped = u - period * floor((u + 0.5 * period) / period);
                float angDistPx = (abs(wrapped) - 0.5 * dashDeg) * 0.0174532925 * radiusPx;
                float dSpan = max(spanMin - ang, ang - spanMax) * 0.0174532925 * radiusPx;
                float dDash = max(max(dRing, angDistPx), dSpan);
                return saturate(0.5 - dDash);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = fixed4(0.0, 0.0, 0.0, 0.0);

                if (_Params1.w < 0.5)
                {
                    float2 p = (i.uv - 0.5) * 512.0;
                    float r = length(p);
                    float deg = degrees(atan2(p.x, p.y));
                    if (deg < 0.0) deg += 360.0;

                    if (_Params0.x > 0.5)
                    {
                        const float innerDashR = 83.2;
                        const float innerStrokeHalf = 0.7;
                        const float dashDeg = 6.95;
                        const float gapDeg = 4.25;
                        const float period = dashDeg + gapDeg;
                        const float phaseDeg = 4.48;

                        float dRing = abs(r - innerDashR) - innerStrokeHalf;
                        float u = deg - phaseDeg - 0.5 * dashDeg;
                        float wrapped = u - period * floor((u + 0.5 * period) / period);
                        float angDistPx = (abs(wrapped) - 0.5 * dashDeg) * 0.0174532925 * innerDashR;
                        float dDash = max(dRing, angDistPx);
                        float aDash = saturate(0.5 - dDash);
                        if (aDash > 0.001)
                        {
                            fixed3 dashRgb = _Params0.y > 0.5 ? fixed3(1.0, 0.0, 0.0) : fixed3(1.0, 1.0, 1.0);
                            col = CompositeOver(fixed4(dashRgb, aDash), col);
                        }
                    }

                    if (_Params1.x > 0.5)
                    {
                        float tickInner = _Params1.y * 512.0;
                        float tickOuter = _Params1.z * 512.0;
                        float nearest = floor(deg / 30.0 + 0.5) * 30.0;
                        float aRad = radians(nearest);
                        float2 dir = float2(sin(aRad), cos(aRad));
                        float2 tanDir = float2(cos(aRad), -sin(aRad));
                        float along = dot(p, dir);
                        float perp = abs(dot(p, tanDir));
                        float dAlong = max(tickInner - along, along - tickOuter);
                        float dTick = max(dAlong, perp - 0.75);
                        float aTick = saturate(0.5 - dTick);
                        if (aTick > 0.001)
                        {
                            col = CompositeOver(fixed4(1.0, 1.0, 1.0, aTick), col);
                        }
                    }

                    if (_Params0.z > 0.5)
                    {
                        float dOuter = abs(r - 166.5) - 0.75;
                        float aOuter = saturate(0.5 - dOuter);
                        if (aOuter > 0.001)
                        {
                            col = CompositeOver(fixed4(1.0, 0.0, 0.0, aOuter), col);
                        }
                    }

                    if (_Params0.w > 0.5)
                    {
                        float dCenter = abs(r - 5.9) - 0.75;
                        float aCenter = saturate(0.5 - dCenter);
                        if (aCenter > 0.001)
                        {
                            col = CompositeOver(fixed4(1.0, 0.0, 0.0, aCenter), col);
                        }
                    }

                    return col * i.color;
                }

                // ARC mode (top-left pixel coordinates)
                float2 pTop = float2(i.uv.x * 512.0, (1.0 - i.uv.y) * 512.0);
                float2 dp = pTop - _Params2.xy;
                float rArc = length(dp);
                float ang = degrees(atan2(dp.x, -dp.y));
                bool isRed = _Params3.z > 0.5;
                fixed3 ringRgb = isRed ? fixed3(1.0, 0.0, 0.0) : fixed3(1.0, 1.0, 1.0);

                if (_Params2.z > 0.5)
                {
                    float a25 = EvalArcDash(rArc, ang, 81.89, 1.40, 10.555, 6.095, 4.525, -88.4, 93.1);
                    if (a25 > 0.001) col = CompositeOver(fixed4(ringRgb, a25), col);
                }

                float a50 = EvalArcDash(rArc, ang, 163.94, 1.38, 10.380, 6.290, 2.872, -82.5, 82.2);
                if (a50 > 0.001) col = CompositeOver(fixed4(ringRgb, a50), col);

                float a75 = EvalArcDash(rArc, ang, 245.95, 1.40, 9.750, 7.250, 0.660, -82.3, 82.2);
                if (a75 > 0.001) col = CompositeOver(fixed4(ringRgb, a75), col);

                // 5 white radial drift ticks (-60, -30, 0, +30, +60); always white even in HDG FAIL
                if (_Params2.w > 0.5)
                {
                    float nearest = clamp(floor(ang / 30.0 + 0.5) * 30.0, -60.0, 60.0);
                    float aRad = radians(nearest);
                    float2 dir = float2(sin(aRad), -cos(aRad));
                    float2 tanDir = float2(cos(aRad), sin(aRad));
                    float along = dot(dp, dir);
                    float perp = abs(dot(dp, tanDir));
                    float dAlong = max(_Params3.x - along, along - _Params3.y);
                    float dTick = max(dAlong, perp - 0.665);
                    float aTick = saturate(0.5 - dTick);
                    if (aTick > 0.001)
                    {
                        col = CompositeOver(fixed4(1.0, 1.0, 1.0, aTick), col);
                    }
                }

                if (isRed)
                {
                    float dOuterArc = abs(rArc - 327.85) - 0.92;
                    float dOuterSpan = (abs(ang) - 50.21) * 0.0174532925 * 327.85;
                    float aOuter = saturate(0.5 - max(dOuterArc, dOuterSpan));
                    if (aOuter > 0.001)
                    {
                        col = CompositeOver(fixed4(1.0, 0.0, 0.0, aOuter), col);
                    }

                    float2 dpRed = pTop - float2(_Params2.x, _Params3.w);
                    float dCenter = abs(length(dpRed) - 5.9) - 0.72;
                    float aCenter = saturate(0.5 - dCenter);
                    if (aCenter > 0.001)
                    {
                        col = CompositeOver(fixed4(1.0, 0.0, 0.0, aCenter), col);
                    }
                }

                return col * i.color;
            }
            ENDCG
        }
    }
}
