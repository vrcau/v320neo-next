Shader "V320neo/Instruments/NdRangeRings"
{
    Properties
    {
        _Params0 ("Params0 (showInnerDashed, innerDashRed, showOuterRedRing, showRedCenterCircle)", Vector) = (1.0, 0.0, 0.0, 0.0)
        _Params1 ("Params1 (showInnerTicks, tickInnerR_norm, tickOuterR_norm, unused)", Vector) = (1.0, 0.07519531, 0.08691406, 0.0)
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
                float2 p = (i.uv - 0.5) * 512.0;
                float r = length(p);
                float deg = degrees(atan2(p.x, p.y));
                if (deg < 0.0) deg += 360.0;

                fixed4 col = fixed4(0.0, 0.0, 0.0, 0.0);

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
            ENDCG
        }
    }
}
