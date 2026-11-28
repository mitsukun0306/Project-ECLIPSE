// Gerstner-wave ocean. Wave parameters are set from Ocean.cs so the CPU (ship bobbing,
// camera underwater test) and the GPU agree on the surface.
Shader "Eclipse/Ocean"
{
    Properties
    {
        _DeepColor ("Deep", Color) = (0.02,0.10,0.18,1)
        _ShallowColor ("Shallow", Color) = (0.06,0.30,0.36,1)
        _SkyColor ("Sky Reflection", Color) = (0.62,0.74,0.86,1)
        _HorizonColor ("Horizon Reflection", Color) = (0.80,0.86,0.92,1)
        _FoamColor ("Foam", Color) = (0.92,0.95,0.97,1)
        _UnderColor ("Underside", Color) = (0.05,0.22,0.28,1)
        _SunGloss ("Sun Gloss", Range(16,2048)) = 600
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-10" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _DeepColor, _ShallowColor, _SkyColor, _HorizonColor, _FoamColor, _UnderColor;
            half _SunGloss;
            fixed4 _LightColor0;
            // xy = direction, z = steepness, w = wavelength
            float4 _Wave0, _Wave1, _Wave2, _Wave3;
            float _WaveTime;
            float _WaveFade; // distance where waves flatten (anti-aliasing far away)

            struct appdata { float4 vertex : POSITION; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float crest : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            void Gerstner(float4 wave, float2 p, float fade, inout float3 offset, inout float3 tangent, inout float3 binormal)
            {
                float k = 6.2831853 / wave.w;
                float c = sqrt(9.81 / k);
                float2 d = normalize(wave.xy);
                float f = k * (dot(d, p) - c * _WaveTime);
                float a = wave.z / k * fade;
                float s = sin(f), co = cos(f);
                offset += float3(d.x * a * co, a * s, d.y * a * co);
                float st = wave.z * fade;
                tangent += float3(-d.x * d.x * st * s, d.x * st * co, -d.x * d.y * st * s);
                binormal += float3(-d.x * d.y * st * s, d.y * st * co, -d.y * d.y * st * s);
            }

            v2f vert (appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float dist = length(wp.xz - _WorldSpaceCameraPos.xz);
                float fade = saturate(1.0 - dist / _WaveFade);
                float3 off = 0, t = float3(1,0,0), b = float3(0,0,1);
                Gerstner(_Wave0, wp.xz, fade, off, t, b);
                Gerstner(_Wave1, wp.xz, fade, off, t, b);
                Gerstner(_Wave2, wp.xz, fade, off, t, b);
                Gerstner(_Wave3, wp.xz, fade, off, t, b);
                wp += off;
                o.worldPos = wp;
                o.normal = normalize(cross(b, t));
                o.crest = off.y;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 v = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                if (facing < 0)
                {
                    // Seen from below: bright Snell's window looking up, dim elsewhere.
                    float up = saturate(-v.y);
                    fixed4 u = lerp(_UnderColor, _SkyColor * 0.9, pow(up, 6));
                    UNITY_APPLY_FOG(i.fogCoord, u);
                    return u;
                }
                // Fine ripples break up the mirror look.
                float2 rp = i.worldPos.xz * 0.35 + _WaveTime * float2(0.8, 0.5);
                n = normalize(n + float3(sin(rp.x + sin(rp.y * 1.3)) * 0.04, 0, cos(rp.y * 1.1 + sin(rp.x * 0.7)) * 0.04));

                float fresnel = 0.02 + 0.98 * pow(1.0 - saturate(dot(n, v)), 5);
                float3 r = reflect(-v, n);
                float3 sky = lerp(_HorizonColor.rgb, _SkyColor.rgb, saturate(r.y * 2.5));
                float3 water = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(i.crest * 0.35 + 0.35) * saturate(dot(l, n)));
                float3 col = lerp(water, sky, fresnel);
                float3 h = normalize(l + v);
                col += _LightColor0.rgb * pow(saturate(dot(n, h)), _SunGloss) * 3.0;
                float foam = saturate((i.crest - 0.9) * 1.2) * (0.6 + 0.4 * sin(rp.x * 3.1) * sin(rp.y * 2.7));
                col = lerp(col, _FoamColor.rgb, saturate(foam));
                fixed4 c = fixed4(col, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
