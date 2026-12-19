// Alpine sky that follows time of day and weather: multi-band Rayleigh/Mie horizon haze,
// Poly Haven CC0 HDRI sky/cloud panorama blending, high-altitude wispy cirrus, 22-degree
// ice-crystal sun halo and sun dogs (parhelia), Belt-of-Venus alpenglow, resolved lunar
// disc with accurate moon phases and maria, and two-tier stars with Milky Way.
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
        [NoScaleOffset] _HdriA ("HDRI A", 2D) = "black" {}
        [NoScaleOffset] _HdriB ("HDRI B", 2D) = "black" {}
        _HdriParams ("HDRI blend, weight, exposure, rotation", Vector) = (0, 0, 0.7, 0)
        _HaloParams ("Sun halo, sun dogs, alpenglow, whiteout", Vector) = (0, 0, 0, 0)
        _AlpenglowColor ("Alpenglow colour", Color) = (1, 0.44, 0.48, 1)
        _MoonParams ("Moon phase, isMoon, illumination, unused", Vector) = (0.5, 0, 1, 0)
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

            TEXTURE2D(_HdriA); SAMPLER(sampler_HdriA);
            TEXTURE2D(_HdriB); SAMPLER(sampler_HdriB);

            CBUFFER_START(UnityPerMaterial)
                half4 _Horizon;
                half4 _Zenith;
                half4 _SunColor;
                float4 _SunDirection;
                float _SunStrength;
                float _Stars;
                float4 _HdriParams;
                float4 _HaloParams;
                half4 _AlpenglowColor;
                float4 _MoonParams;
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

            // Sin-free hashes: clean on every graphics API.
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

            half3 SampleHdriPano(float3 d, float rotRad, float blend, float exposure)
            {
                float c = cos(rotRad);
                float s = sin(rotRad);
                float3 rd = float3(d.x * c - d.z * s, d.y, d.x * s + d.z * c);
                float2 uv;
                uv.x = frac(atan2(rd.x, rd.z) * (0.5 / PI) + 0.5);
                uv.y = clamp(asin(clamp(rd.y, -1.0, 1.0)) * (1.0 / PI) + 0.5, 0.002, 0.998);
                half3 a = SAMPLE_TEXTURE2D(_HdriA, sampler_HdriA, uv).rgb;
                half3 b = SAMPLE_TEXTURE2D(_HdriB, sampler_HdriB, uv).rgb;
                half3 raw = lerp(a, b, (half)saturate(blend)) * (half)exposure;
                // Soft shoulder avoids a competing baked sun hot-spot or runaway reflection glare.
                half peak = max(raw.r, max(raw.g, raw.b));
                return raw / (1.0h + peak * 0.42h);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float3 sunDir = normalize(_SunDirection.xyz);
                half night = saturate((half)_MountainNight);
                half dayMask = 1.0h - night;
                half clearness = saturate((half)_SunStrength);
                half whiteout = saturate((half)_HaloParams.w);
                half alpenglow = saturate((half)_HaloParams.z);

                // Multi-band Rayleigh gradient: exact _Horizon at d.y <= 0 for seamless fog blend,
                // pale alpine air belt just above the ridges, deepening to crisp cobalt zenith.
                float up = saturate(d.y);
                float zenithCurve = pow(max(saturate(up * 1.35), 1e-4), 0.58);
                half3 zenithCol = lerp(_Zenith.rgb, _Horizon.rgb, whiteout * 0.85h);
                half3 midSky = lerp(_Horizon.rgb, zenithCol, 0.42h);
                half3 colour = lerp(_Horizon.rgb, midSky, smoothstep(0.0, 0.24, up));
                colour = lerp(colour, zenithCol, smoothstep(0.14, 0.92, zenithCurve));

                // Below the horizon, keep a gentle ground-fog gradient (no harsh colour step).
                half below = (half)smoothstep(0.0, -0.35, d.y);
                colour = lerp(colour, _Horizon.rgb * 0.84h, below);

                // Blend real Poly Haven CC0 HDRI clouds and sky radiance above the horizon line,
                // fading cleanly to zero before d.y = 0.05 so our 3D horizon/fog never shows a seam.
                if (_HdriParams.y > 0.001 && d.y > 0.04)
                {
                    half hdriMask = (half)smoothstep(0.14, 0.36, d.y) * (half)_HdriParams.y;
                    half3 hdri = SampleHdriPano(d, _HdriParams.w, _HdriParams.x, _HdriParams.z);
                    // Harmonize HDRI luminance with our continuous sky colour mood.
                    half hdriLum = dot(hdri, half3(0.2126h, 0.7152h, 0.0722h));
                    half skyLum = max(dot(colour, half3(0.2126h, 0.7152h, 0.0722h)), 0.02h);
                    half3 harmonized = lerp(hdri, colour * (hdriLum / skyLum + 0.35h), 0.28h);
                    colour = lerp(colour, max(harmonized, 0.0h), hdriMask);
                }

                float toSun = saturate(dot(d, sunDir));
                float sunSafe = max(toSun, 1e-4);

                // Atmospheric horizon haze belt: warm Mie forward scattering on the sun's side
                // and Belt-of-Venus rose-coral alpenglow opposite a low sun.
                float horizonBand = exp(-abs(d.y) * 7.2);
                float sunLow = saturate(1.0 - sunDir.y * 2.4) * (float)dayMask;
                float mieForward = pow(sunSafe, 4.0) * horizonBand * (float)clearness;
                colour = lerp(colour, colour * 0.80h + _SunColor.rgb * 0.30h, (half)(mieForward * 0.65));

                float antiSun = saturate(-dot(d, sunDir));
                float venusMask = antiSun * antiSun * horizonBand * (float)clearness;
                half3 venusTint = lerp(half3(0.88h, 0.62h, 0.72h), _AlpenglowColor.rgb, alpenglow);
                half venusStrength = (half)(venusMask * (0.42 * sunLow + 0.45 * (float)alpenglow));
                colour = lerp(colour, colour * 0.80h + venusTint * 0.28h, saturate(venusStrength));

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
                        half cloudVis = wisp * cloudFade * lerp(0.22h, 0.06h, night) * clearness;
                        half3 baseCloud = lerp(_Horizon.rgb * 1.15h, half3(0.98h, 0.99h, 1.0h), 0.55h);
                        half sunRim = (half)(0.25 + 0.60 * pow(sunSafe, 2.0) * (0.4 + 0.6 * sunLow));
                        half3 warmLit = lerp(_SunColor.rgb, _AlpenglowColor.rgb * 1.25h, alpenglow * 0.65h);
                        half3 cloudLight = lerp(baseCloud, warmLit * (1.15h + (half)(0.12 * sunLow)), sunRim);
                        cloudLight = lerp(cloudLight, _Horizon.rgb * 1.35h, night);
                        colour = lerp(colour, cloudLight, cloudVis);
                    }

                    half overcast = saturate((0.88h - clearness) * 1.35h) * (half)smoothstep(0.03, 0.26, d.y);
                    if (overcast > 0.01h)
                    {
                        float2 deckUV = cloudUV * 0.42 + float2(0.0055, 0.0022) * _Time.y;
                        float deck = Noise2(deckUV) * 0.64 + Noise2(deckUV * 2.1 + 7.3) * 0.36;
                        half deckTone = lerp(0.93h, 1.06h, (half)smoothstep(0.28, 0.78, deck));
                        half sunBreak = (half)(pow(sunSafe, 5.0) * (0.06 + 0.08 * deck)) * dayMask * (1.0h - whiteout * 0.8h);
                        colour = colour * lerp(1.0h, deckTone, overcast) + _SunColor.rgb * (sunBreak * overcast);
                    }
                }

                // Celestial body: Sun + 22-deg ice halo + parhelia (sun dogs) by day,
                // or resolved Moon disc with accurate phase terminator + maria by night.
                bool isMoon = _MoonParams.y > 0.5;
                if (!isMoon)
                {
                    float disc = smoothstep(0.99952, 0.99974, toSun) * 5.5;
                    float corona = pow(sunSafe, 240.0) * 0.52 + pow(sunSafe, 14.0) * 0.13;
                    colour += _SunColor.rgb * (half)((disc + corona) * _SunStrength);

                    // 22-degree high-altitude ice-crystal halo + prismatic sun dogs (parhelia) on cold days.
                    half haloStrength = saturate((half)_HaloParams.x) * clearness * (1.0h - whiteout * 0.85h);
                    if (haloStrength > 0.005h && _SunStrength > 0.01)
                    {
                        // Chromatic 22-degree ice ring (inner red at ~21.6 deg, gold 22.0 deg, outer cyan-white 22.8 deg).
                        float dR = (toSun - 0.9298) * 58.0;
                        float dG = (toSun - 0.9272) * 52.0;
                        float dB = (toSun - 0.9235) * 40.0;
                        half3 prismRing = half3(exp(-dR * dR), exp(-dG * dG), exp(-dB * dB));
                        colour += prismRing * _SunColor.rgb * (haloStrength * 0.18h);

                        // Parhelia (sun dogs): twin bright prismatic spots horizontally flanking the sun at +-22 deg.
                        half dogStrength = saturate((half)_HaloParams.y) * clearness * (1.0h - whiteout * 0.9h);
                        if (dogStrength > 0.005h && abs(sunDir.y) < 0.92)
                        {
                            float3 sunRight = normalize(cross(float3(0.0, 1.0, 0.0), sunDir));
                            float3 sunUp = normalize(cross(sunDir, sunRight));
                            // 22 deg ~ cos 0.9272, sin 0.3746
                            float3 dogL = normalize(sunDir * 0.9272 + sunRight * 0.3746);
                            float3 dogR = normalize(sunDir * 0.9272 - sunRight * 0.3746);
                            float elevDiff = abs(d.y - sunDir.y);
                            float elevEnv = exp(-elevDiff * elevDiff * 420.0);

                            float nearL = saturate(dot(d, dogL));
                            float nearR = saturate(dot(d, dogR));
                            float dogCore = pow(max(nearL, nearR), 520.0) * 1.15 + pow(max(nearL, nearR), 95.0) * 0.28;

                            // Slight chromatic split: inner sun-facing edge warmer red-orange, outer tail icy white-blue.
                            float towardOut = saturate((0.928 - toSun) * 35.0);
                            half3 dogTint = lerp(half3(1.18h, 0.78h, 0.45h), half3(0.86h, 0.95h, 1.12h), (half)towardOut);
                            colour += dogTint * _SunColor.rgb * (half)(dogCore * elevEnv) * (dogStrength * 0.72h);

                            // Subtle vertical sun pillar on freezing low-sun days.
                            float horizOff = abs(dot(d, sunRight));
                            float vertOff = abs(dot(d, sunUp));
                            float pillar = exp(-horizOff * horizOff * 2200.0) * exp(-vertOff * vertOff * 22.0) * sunLow;
                            colour += _SunColor.rgb * (half)(pillar * 0.16) * haloStrength;
                        }
                    }
                }
                else if (_SunStrength > 0.001)
                {
                    // Resolved Moon disc (~1.5 deg visual radius) with phase terminator, lunar maria & earthshine.
                    float3 refUp = abs(sunDir.y) > 0.95 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                    float3 moonRight = normalize(cross(refUp, sunDir));
                    float3 moonUp = normalize(cross(sunDir, moonRight));
                    const float moonRadius = 0.0245; // ~1.4 deg visual radius for legible phases
                    float lx = dot(d, moonRight) / moonRadius;
                    float ly = dot(d, moonUp) / moonRadius;
                    float r2 = lx * lx + ly * ly;

                    // Soft silver-blue lunar aura scaled by illuminated lunar fraction.
                    half moonIllum = saturate((half)_MoonParams.z);
                    float moonAura = (pow(sunSafe, 160.0) * 0.34 + pow(sunSafe, 16.0) * 0.09) * (0.25 + 0.75 * (float)moonIllum);
                    colour += _SunColor.rgb * (half)(moonAura * _SunStrength);

                    if (toSun > 0.98 && r2 < 1.05)
                    {
                        float discMask = 1.0 - smoothstep(0.88, 1.0, r2);
                        float lz = sqrt(max(1.0 - r2, 0.0));
                        float3 sphereN = float3(lx, ly, lz);

                        // Phase: 0 = New Moon (backlit), 0.25 = First Quarter (right lit), 0.5 = Full Moon (front lit).
                        float phaseAng = _MoonParams.x * TWO_PI;
                        float3 lunarSun = normalize(float3(sin(phaseAng), 0.14, -cos(phaseAng)));
                        float lit = smoothstep(-0.08, 0.14, dot(sphereN, lunarSun));

                        // Subtle basaltic maria texture across the lunar face.
                        float2 mUV = float2(lx, ly) * 2.6 + float2(3.7, 1.9);
                        float maria = Noise2(mUV) * 0.62 + Noise2(mUV * 2.4 + 5.1) * 0.38;
                        half albedo = lerp(0.68h, 1.05h, (half)smoothstep(0.32, 0.72, maria));
                        half limb = (half)pow(max(lz, 0.08), 0.25);

                        half3 litFace = half3(0.95h, 0.97h, 1.02h) * albedo * limb * 2.15h;
                        half3 earthshine = half3(0.08h, 0.11h, 0.17h) * albedo;
                        half3 moonCol = lerp(earthshine, litFace, (half)lit);
                        colour = lerp(colour, max(colour, moonCol), (half)(discMask * saturate(_SunStrength * 2.6)));
                    }
                }

                // Clear alpine night: two-tier crisp sin-free stars (bright navigational + faint field)
                // and a faint diagonal Milky Way band.
                if (_Stars > 0.001 && d.y > 0.02)
                {
                    float skyFade = smoothstep(0.02, 0.26, d.y);
                    // Suppress stars right behind the moon disc.
                    float moonOcclude = isMoon ? smoothstep(0.9985, 0.9996, toSun) : 0.0;
                    float starEnv = _Stars * skyFade * (1.0 - moonOcclude) * (1.0 - (float)whiteout * 0.9);

                    float bandDist = dot(d, normalize(float3(0.42, 0.38, -0.82))) * 3.8;
                    float galactic = exp(-(bandDist * bandDist));
                    float bandNoise = Noise2(d.xz / (d.y + 0.5) * 3.4);
                    colour += half3(0.036h, 0.046h, 0.072h) * (half)(galactic * (0.55 + 0.45 * bandNoise) * starEnv);

                    // Primary bright stars.
                    float3 cellA = floor(d * 240.0);
                    float rollA = Hash3(cellA);
                    float starA = step(0.9968, rollA);
                    float dotA = saturate(1.0 - length(frac(d * 240.0) - 0.5) * 2.05);
                    float tintA = Hash3(cellA + 7.1);
                    float twinkleA = 0.84 + 0.16 * sin(_Time.y * (1.5 + 3.0 * tintA) + rollA * 62.83);
                    half3 colA = lerp(half3(0.76h, 0.88h, 1.0h), half3(1.0h, 0.90h, 0.76h), (half)tintA);
                    colour += colA * (half)(starA * dotA * twinkleA * (0.75 + 1.65 * Hash3(cellA + 3.0)) * starEnv);

                    // Secondary fine background stars (denser along Milky Way).
                    float3 cellB = floor(d * 460.0 + 17.3);
                    float rollB = Hash3(cellB);
                    float threshB = lerp(0.9978, 0.9942, galactic);
                    float starB = step(threshB, rollB);
                    float dotB = saturate(1.0 - length(frac(d * 460.0 + 17.3) - 0.5) * 2.2);
                    colour += half3(0.86h, 0.91h, 1.0h) * (half)(starB * dotB * 0.55 * starEnv);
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
