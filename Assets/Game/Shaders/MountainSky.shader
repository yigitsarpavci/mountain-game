// Alpine sky that follows time of day and weather: multi-band Rayleigh/Mie horizon haze,
// subtle high-altitude wispy cirrus clouds, crisp sun or moon with alpine corona, and stars.
// The horizon matches fog colour seamlessly so distant mountains melt into the atmosphere.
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Horizon;
                half4 _Zenith;
                half4 _SunColor;
                float4 _SunDirection;
                float _SunStrength;
                float _Stars;
            CBUFFER_END

            float _MountainNight;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction  : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.direction = positionOS.xyz;
                return o;
            }

            // Sin-free hashes: clean across Metal and WebGL 2 / GLES3.
            float Hash2(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Hash3(float3 p3)
            {
                p3 = frac(p3 * 0.1031);
                p3 += dot(p3, p3.zyx + 31.32);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash2(i), Hash2(i + float2(1.0, 0.0)), u.x),
                            lerp(Hash2(i + float2(0.0, 1.0)), Hash2(i + float2(1.0, 1.0)), u.x), u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float3 sunDir = normalize(_SunDirection.xyz);
                half night = saturate((half)_MountainNight);
                half dayMask = 1.0h - night;
                half clearness = saturate((half)_SunStrength);

                // Multi-band Rayleigh gradient: exact _Horizon at d.y <= 0 for seamless fog blend,
                // pale alpine air belt just above the ridges, deepening to crisp cobalt zenith.
                float up = saturate(d.y);
                float zenithCurve = pow(max(saturate(up * 1.35), 1e-4), 0.58);
                half3 midSky = lerp(_Horizon.rgb, _Zenith.rgb, 0.42h);
                half3 colour = lerp(_Horizon.rgb, midSky, smoothstep(0.0, 0.24, up));
                colour = lerp(colour, _Zenith.rgb, smoothstep(0.14, 0.92, zenithCurve));

                // Below the horizon, keep a gentle ground-fog gradient (no harsh colour step).
                half below = (half)smoothstep(0.0, -0.35, d.y);
                colour = lerp(colour, _Horizon.rgb * 0.84h, below);

                float toSun = saturate(dot(d, sunDir));
                float sunSafe = max(toSun, 1e-4);

                // Atmospheric horizon haze belt: warm Mie forward scattering on the sun's side
                // and subtle Belt-of-Venus rose-blue alpenglow opposite a low sun.
                float horizonBand = exp(-abs(d.y) * 7.5);
                float sunLow = saturate(1.0 - sunDir.y * 2.4) * (float)dayMask;
                float mieForward = pow(sunSafe, 4.0) * horizonBand * (float)clearness;
                colour = lerp(colour, colour * 0.80h + _SunColor.rgb * 0.30h, (half)(mieForward * 0.65));

                float antiSun = saturate(-dot(d, sunDir));
                half3 venusTint = half3(0.88h, 0.62h, 0.72h);
                colour = lerp(colour, colour * 0.84h + venusTint * 0.18h,
                              (half)(antiSun * antiSun * horizonBand * sunLow * 0.45 * (float)clearness));

                // High-altitude alpine cirrus wisps on clear skies, plus subtle drifting overcast cloud deck
                // in cloudy/snowing/blizzard weather (both fade cleanly to zero before the horizon fog line).
                if (d.y > 0.025)
                {
                    float2 cloudUV = d.xz / (d.y + 0.19);
                    if (clearness > 0.12h)
                    {
                        float2 windDrift = float2(0.0032, 0.0014) * _Time.y;
                        float2 p = float2(cloudUV.x * 0.72 + cloudUV.y * 0.22,
                                          -cloudUV.x * 0.22 + cloudUV.y * 1.45) * 0.75 + windDrift;
                        #if defined(SHADER_API_GLES3) || defined(SHADER_API_MOBILE)
                            float n = Noise2(p) * 0.65 + Noise2(p * 2.3 + 4.7) * 0.35;
                        #else
                            float n = Noise2(p) * 0.56 + Noise2(p * 2.25 + 4.7) * 0.29 + Noise2(p * 5.1 + 11.3) * 0.15;
                        #endif
                        half wisp = (half)smoothstep(0.56, 0.86, n);
                        half cloudFade = (half)(smoothstep(0.025, 0.20, d.y) * (1.0 - smoothstep(0.65, 0.98, d.y) * 0.35));
                        half cloudVis = wisp * cloudFade * lerp(0.20h, 0.06h, night) * clearness;
                        half3 baseCloud = lerp(_Horizon.rgb * 1.15h, half3(0.98h, 0.99h, 1.0h), 0.55h);
                        half sunRim = (half)(0.25 + 0.60 * pow(sunSafe, 2.0) * (0.4 + 0.6 * sunLow));
                        half3 cloudLight = lerp(baseCloud, _SunColor.rgb * (1.15h + (half)(0.12 * sunLow)), sunRim);
                        cloudLight = lerp(cloudLight, _Horizon.rgb * 1.35h, night);
                        colour = lerp(colour, cloudLight, cloudVis);
                    }

                    half overcast = saturate((0.88h - clearness) * 1.35h) * (half)smoothstep(0.03, 0.26, d.y);
                    if (overcast > 0.01h)
                    {
                        float2 deckUV = cloudUV * 0.42 + float2(0.0055, 0.0022) * _Time.y;
                        float deck = Noise2(deckUV) * 0.64 + Noise2(deckUV * 2.1 + 7.3) * 0.36;
                        half deckTone = lerp(0.93h, 1.06h, (half)smoothstep(0.28, 0.78, deck));
                        half sunBreak = (half)(pow(sunSafe, 5.0) * (0.06 + 0.08 * deck)) * dayMask;
                        colour = colour * lerp(1.0h, deckTone, overcast) + _SunColor.rgb * (sunBreak * overcast);
                    }
                }

                // Sun disc + Mie aureole + subtle 22-degree high-altitude ice-crystal halo on clear days.
                float disc = smoothstep(0.99952, 0.99974, toSun) * 5.5;
                float corona = pow(sunSafe, 240.0) * 0.52 + pow(sunSafe, 14.0) * 0.13;
                float haloDelta = (toSun - 0.927) * 46.0;
                float iceRing = exp(-(haloDelta * haloDelta)) * 0.045 * (float)(dayMask * clearness);
                colour += _SunColor.rgb * (half)((disc + corona + iceRing) * _SunStrength);

                // Clear alpine night: crisp sin-free stars and a faint diagonal Milky Way band.
                if (_Stars > 0.001 && d.y > 0.02)
                {
                    float skyFade = smoothstep(0.02, 0.28, d.y);
                    float bandDist = dot(d, normalize(float3(0.42, 0.38, -0.82))) * 3.8;
                    float galactic = exp(-(bandDist * bandDist));
                    float bandNoise = Noise2(d.xz / (d.y + 0.5) * 3.4);
                    colour += half3(0.032h, 0.042h, 0.065h) * (half)(galactic * (0.55 + 0.45 * bandNoise) * _Stars * skyFade);

                    float3 cell = floor(d * 270.0);
                    float starRoll = Hash3(cell);
                    float star = step(0.9972, starRoll);
                    float roundDot = saturate(1.0 - length(frac(d * 270.0) - 0.5) * 2.1);
                    float tintPick = Hash3(cell + 7.1);
                    float twinkle = 0.86 + 0.14 * sin(_Time.y * (1.6 + 2.8 * tintPick) + starRoll * 62.83);
                    half3 starTint = lerp(half3(0.82h, 0.90h, 1.0h), half3(1.0h, 0.93h, 0.82h), (half)tintPick);
                    colour += starTint * (half)(star * roundDot * twinkle * (0.55 + 1.55 * Hash3(cell + 3.0)) * _Stars * skyFade);
                }

                // The desktop draws into an 11/11/10-bit HDR buffer (5-bit mantissa in blue) and the
                // web into 8 bits: a smooth sky gradient there falls into visible bands. A fixed
                // per-pixel dither of about one step breaks them up without any visible grain.
                half dither = (half)Hash2(floor(i.positionCS.xy)) - 0.5h;
                colour = max(colour * (1.0h + dither * 0.022h) + dither * (1.0h / 255.0h), 0.0h);

                return half4(colour, 1.0h);
            }
            ENDHLSL
        }
    }
}
