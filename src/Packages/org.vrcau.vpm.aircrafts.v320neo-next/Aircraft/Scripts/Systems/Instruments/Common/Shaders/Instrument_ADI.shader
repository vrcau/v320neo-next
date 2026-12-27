Shader "V320neo/Instruments/ADI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Pitch Ladder", 2D) = "black" {}
        _SkyColor ("Sky Color", Color) = (0.0, 0.4392157, 0.7215686, 1.0)
        _GroundColor ("Ground Color", Color) = (0.5882353, 0.2352941, 0.1019608, 1.0)
        _HorizonColor ("Horizon Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Params0 ("Params0 (pitchDeg, rollRad, horizonThicknessPx, flags)", Vector) = (0, 0, 2.0, 0)
        _PitchUv ("PitchUv (uvAtZero, uvPerDeg, pivotOffsetNormX, pivotOffsetNormY)", Vector) = (0.5, 0.00359717, 0, 0)
        _ClipParams ("ClipParams (halfW, halfH, arcRadius, edgeAA)", Vector) = (149.5, 166.5, 583.0, 1.25)
        _LadderParams ("LadderParams (ladderTexW, ladderTexH, ladderTopClipPx, unused)", Vector) = (512, 2048, 60.0, 0)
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
                float signedHorizonPx = h.y + pitchDeg * pxPerDeg;

                float skyMask = smoothstep(-0.75, 0.75, signedHorizonPx);
                fixed4 col = lerp(_GroundColor, _SkyColor, skyMask);

                float halfHoriz = max(_Params0.z, 0.5) * 0.5;
                float horizMask = 1.0 - smoothstep(halfHoriz - 0.5, halfHoriz + 0.5, abs(signedHorizonPx));
                col.rgb = lerp(col.rgb, _HorizonColor.rgb, horizMask);

                // Clip pitch ladder only inside the upper-center roll-index/slip zone so rotated ladders at extreme bank stay intact.
                float topClipLimitY = halfH - _LadderParams.z;
                float inCenterX = 1.0 - smoothstep(90.5, 92.5, abs(p.x));
                float aboveTopClip = smoothstep(topClipLimitY - 1.5, topClipLimitY + 0.5, p.y);
                float topFade = 1.0 - inCenterX * aboveTopClip;

                float ladderW = max(_LadderParams.x, 1.0);
                float ladderU = 0.5 + h.x / ladderW;
                float ladderV = _PitchUv.x + (pitchDeg + h.y / pxPerDeg) * uvPerDeg;

                if (topFade > 0.001 && ladderU > 0.001 && ladderU < 0.999 && ladderV > 0.001 && ladderV < 0.999)
                {
                    fixed4 lad = tex2D(_MainTex, float2(ladderU, ladderV));
                    float ladA = lad.a * topFade;
                    col.rgb = lerp(col.rgb, lad.rgb, ladA);
                }

                col.a *= clipAlpha;
                return col * i.color;
            }
            ENDCG
        }
    }
}
