Shader "V320neo/Instruments/NdCompassRose"
{
    Properties
    {
        [PerRendererData] _MainTex ("Compass Rose", 2D) = "black" {}
        [NoScaleOffset] _ArcTex ("ARC Compass Rose", 2D) = "black" {}
        _Params0 ("Params0 (cosAngle, sinAngle, visible, isArc)", Vector) = (1.0, 0.0, 1.0, 0.0)
        _Params1 ("Params1 (arcCx, arcCy, invLogicalSize, clipHalfDeg)", Vector) = (255.5, 412.83, 0.0012195122, 50.21)
        _Params2 ("Params2 (digitClipXMin, digitClipXMax, digitClipR, unused)", Vector) = (4.0, 507.0, 344.5, 0.0)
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
            sampler2D _ArcTex;
            float4 _Params0;
            float4 _Params1;
            float4 _Params2;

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
                if (_Params0.z < 0.5)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                if (_Params0.w < 0.5)
                {
                    float2 d = i.uv - 0.5;
                    float2 r = float2(
                        d.x * _Params0.x - d.y * _Params0.y,
                        d.x * _Params0.y + d.y * _Params0.x
                    );
                    float2 uv = r + 0.5;

                    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    {
                        return fixed4(0.0, 0.0, 0.0, 0.0);
                    }

                    fixed4 tex = tex2D(_MainTex, uv);
                    return tex * i.color;
                }

                // ARC mode (top-left pixel coordinates)
                float2 p = float2(i.uv.x * 512.0, (1.0 - i.uv.y) * 512.0);
                float2 dp = p - _Params1.xy;
                float rad = length(dp);
                float ang = degrees(atan2(dp.x, -dp.y));

                float alphaClip;
                if (rad <= _Params2.z)
                {
                    float dAngPx = (abs(ang) - _Params1.w) * 0.0174532925 * rad;
                    alphaClip = saturate(0.5 - dAngPx);
                }
                else
                {
                    if (dp.y >= 0.0)
                    {
                        return fixed4(0.0, 0.0, 0.0, 0.0);
                    }
                    float aLeft = saturate(p.x - _Params2.x + 0.5);
                    float aRight = saturate(_Params2.y - p.x + 0.5);
                    alphaClip = min(aLeft, aRight);
                }

                if (alphaClip <= 0.001)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                float c = _Params0.x;
                float s = _Params0.y;
                float rx = dp.x * c + dp.y * s;
                float ry = -dp.x * s + dp.y * c;
                float2 arcUv = float2(0.5 + rx * _Params1.z, 0.5 - ry * _Params1.z);

                if (arcUv.x < 0.0 || arcUv.x > 1.0 || arcUv.y < 0.0 || arcUv.y > 1.0)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                fixed4 arcTex = tex2D(_ArcTex, arcUv);
                arcTex.a *= alphaClip;
                return arcTex * i.color;
            }
            ENDCG
        }
    }
}
