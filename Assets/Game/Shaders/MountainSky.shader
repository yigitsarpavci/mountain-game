// A sky that follows the time of day: horizon to zenith gradient, sun or moon, and stars.
// The horizon colour equals the fog colour, so distant snow melts into the sky.
Shader "Mountain/Sky"
{
    Properties
    {
        _Horizon ("Horizon", Color) = (0.62, 0.75, 0.9, 1)
        _Zenith ("Zenith", Color) = (0.2, 0.42, 0.82, 1)
        _SunColor ("Sun colour", Color) = (1, 0.95, 0.85, 1)
        _SunDirection ("Sun direction", Vector) = (0, 0.6, 0.8, 0)
        _SunStrength ("Sun strength", Float) = 1
        _Stars ("Stars", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            half4 _Horizon, _Zenith, _SunColor;
            float4 _SunDirection;
            float _SunStrength, _Stars;

            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.direction = positionOS.xyz;
                return o;
            }

            float Hash(float3 p) { return frac(sin(dot(p, float3(12.9898, 78.233, 37.719))) * 43758.5453); }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                half3 colour = lerp(_Horizon.rgb, _Zenith.rgb, pow(max(saturate(d.y * 1.6), 1e-4), 0.65));

                float toSun = saturate(dot(d, normalize(_SunDirection.xyz)));
                // Haze: the sky pales near the horizon, and warms on the sun's side of it.
                float lowBase = saturate(1.0 - abs(d.y) * 4.5);
                float low = lowBase * lowBase;
                float sun3 = toSun * toSun * toSun;
                float sunSafe = max(toSun, 1e-4);
                colour = lerp(colour, colour * 0.82 + _SunColor.rgb * 0.24, low * sun3 * _SunStrength);
                colour += _SunColor.rgb * (smoothstep(0.99955, 0.99975, toSun) * 5.0
                                           + pow(sunSafe, 220.0) * 0.5 + pow(sunSafe, 12.0) * 0.12) * _SunStrength;

                if (_Stars > 0.001 && d.y > 0.03)
                {
                    float3 cell = floor(d * 260.0);
                    float star = step(0.9975, Hash(cell));
                    float round = saturate(1.0 - length(frac(d * 260.0) - 0.5) * 2.0);
                    colour += star * round * (0.6 + 1.6 * Hash(cell + 3.0)) * _Stars * smoothstep(0.03, 0.25, d.y);
                }
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
