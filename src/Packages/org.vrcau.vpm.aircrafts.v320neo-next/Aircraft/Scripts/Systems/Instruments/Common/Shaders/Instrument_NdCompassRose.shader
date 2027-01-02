Shader "V320neo/Instruments/NdCompassRose"
{
    Properties
    {
        [PerRendererData] _MainTex ("Compass Rose", 2D) = "black" {}
        _Params0 ("Params0 (cosAngle, sinAngle, visible, unused)", Vector) = (1.0, 0.0, 1.0, 0.0)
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
            float4 _Params0;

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
            ENDCG
        }
    }
}
