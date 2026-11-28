// Faceted vertex-coloured lit shader for procedural placeholder models (built-in pipeline).
Shader "Eclipse/Lit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Emission ("Emission (rgb) strength (a)", Color) = (0,0,0,0)
        _Gloss ("Gloss", Range(1,128)) = 24
        _Spec ("Specular", Range(0,1)) = 0.25
        _SkyAmbient ("Sky Ambient", Color) = (0.55,0.62,0.72,1)
        _GroundAmbient ("Ground Ambient", Color) = (0.18,0.22,0.26,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            fixed4 _Color, _Emission, _SkyAmbient, _GroundAmbient;
            half _Gloss, _Spec;
            fixed4 _LightColor0;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_FOG_COORDS(2)
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color * _Color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 v = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndl = saturate(dot(n, l) * 0.85 + 0.15);
                float3 ambient = lerp(_GroundAmbient.rgb, _SkyAmbient.rgb, n.y * 0.5 + 0.5);
                float3 h = normalize(l + v);
                float spec = pow(saturate(dot(n, h)), _Gloss) * _Spec;
                // Below the waterline everything gets the sea's blue-green cast.
                float under = saturate(-i.worldPos.y * 0.08);
                float3 col = i.color.rgb * (ambient + _LightColor0.rgb * ndl) + spec * _LightColor0.rgb;
                col = lerp(col, col * float3(0.25, 0.45, 0.5), under);
                col += _Emission.rgb * _Emission.a;
                fixed4 c = fixed4(col, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
