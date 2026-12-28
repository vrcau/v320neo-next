Shader "V320neo/Instruments/PfdVsiNeedle"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _NeedleColor ("Needle Color", Color) = (0.0, 1.0, 0.0, 1.0)
        _ShadowColor ("Shadow Color", Color) = (0.0, 0.0, 0.0, 0.5)
        _RectParams ("RectParams (x0, y0, width, height)", Vector) = (460.0, 96.67, 52.0, 328.0)
        _NeedleParams ("NeedleParams (pivotX, pivotY, tipX, tipY)", Vector) = (528.72, 260.33, 476.0, 260.33)
        _StyleParams ("StyleParams (thicknessPx, clipRightX, edgeAA, visible)", Vector) = (3.8, 510.0, 1.0, 1.0)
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

            fixed4 _NeedleColor;
            fixed4 _ShadowColor;
            float4 _RectParams;
            float4 _NeedleParams;
            float4 _StyleParams;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.color = v.color;
                return o;
            }

            float SegmentDist(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a;
                float2 ba = b - a;
                float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-5));
                return length(pa - ba * h);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_StyleParams.w < 0.5)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                float2 p = float2(
                    _RectParams.x + i.uv.x * _RectParams.z,
                    _RectParams.y + (1.0 - i.uv.y) * _RectParams.w);

                float edgeAA = max(_StyleParams.z, 0.5);
                float slopeCap = 488.0 + min(p.y - 96.67, 424.67 - p.y) * (14.0 / 46.67);
                float trapRight = min(502.0, slopeCap);
                float clipX = _StyleParams.y > 505.0 ? _StyleParams.y : min(_StyleParams.y, trapRight);
                float clipRight = 1.0 - smoothstep(clipX - edgeAA * 0.5, clipX + edgeAA * 0.5, p.x);
                if (clipRight <= 0.001)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                float2 pivot = _NeedleParams.xy;
                float2 tip = _NeedleParams.zw;
                float halfW = max(_StyleParams.x, 1.0) * 0.5;

                float dMain = SegmentDist(p, tip, pivot) - halfW;
                float dShadow = SegmentDist(p - float2(0.0, 0.6), tip, pivot) - (halfW + 0.9);

                float mainA = (1.0 - smoothstep(-edgeAA * 0.5, edgeAA * 0.5, dMain)) * clipRight * _NeedleColor.a;
                float shdA = (1.0 - smoothstep(-edgeAA * 0.8, edgeAA * 0.8, dShadow)) * clipRight * _ShadowColor.a;

                float outA = mainA + shdA * (1.0 - mainA);
                if (outA <= 0.001)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                float3 outRgb = (_NeedleColor.rgb * mainA + _ShadowColor.rgb * shdA * (1.0 - mainA)) / outA;
                return fixed4(outRgb, outA) * i.color;
            }
            ENDCG
        }
    }
}
