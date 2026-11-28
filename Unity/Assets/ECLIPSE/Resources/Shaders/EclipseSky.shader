// Procedural sky: horizon/zenith gradient, sun disc and glow, haze below the horizon.
Shader "Eclipse/Sky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.20,0.42,0.72,1)
        _HorizonColor ("Horizon", Color) = (0.80,0.86,0.92,1)
        _GroundColor ("Below Horizon", Color) = (0.30,0.42,0.50,1)
        _SunColor ("Sun", Color) = (1.0,0.95,0.85,1)
        _SunSize ("Sun Size", Range(0.0005,0.02)) = 0.0025
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _ZenithColor, _HorizonColor, _GroundColor, _SunColor;
            half _SunSize;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sunDir = normalize(_WorldSpaceLightPos0.xyz);
                float up = d.y;
                float3 col = up > 0
                    ? lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(saturate(up), 0.45))
                    : lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-up * 6));
                float sd = dot(d, sunDir);
                float disc = smoothstep(1 - _SunSize, 1 - _SunSize * 0.6, sd);
                float glow = pow(saturate(sd), 64) * 0.6 + pow(saturate(sd), 8) * 0.15;
                col += _SunColor.rgb * (disc * 4 + glow);
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
