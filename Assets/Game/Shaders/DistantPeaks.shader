// Distant alpine peaks ring: zero texture reads, procedural snowpack vs exposed granite
// rock by slope and elevation, crag micro-relief, cool alpine shadow faces, low-sun
// alpenglow, and height-aware valley haze blending cleanly into sky/fog.
Shader "Mountain/DistantPeaks"
{
    Properties
    {
        _SnowColor ("Snow", Color) = (0.93, 0.96, 1, 1)
        _RockColor ("Rock", Color) = (0.29, 0.29, 0.31, 1)
        _ShadowTint ("Shadow tint", Color) = (0.64, 0.77, 0.98, 1)
        _HazeHeight ("Valley haze ceiling (m)", Float) = -420
        _HazeSpan ("Valley haze span (m)", Float) = 440
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _SnowColor;
                half4 _RockColor;
                half4 _ShadowTint;
                float _HazeHeight;
                float _HazeSpan;
            CBUFFER_END

            float _MountainNight;
            float _AlpenglowStrength;
            half4 _AlpenglowColor;
            float _ValleyInversion;
            float _ValleyFogCeiling;
            half4 _ValleyFogColor;
            float _FlatLight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   fog        : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1.0, 0.0)), u.x),
                            lerp(Hash(i + float2(0.0, 1.0)), Hash(i + float2(1.0, 1.0)), u.x), u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                half nightMask = 1.0h - saturate((half)_MountainNight);

                // Cheap craggy alpine strata & couloir breakup (no texture reads).
                // Projected from all three sides, so steep faces are not streaked top to bottom.
                // Rock shows in streaks running down the fall line (gullies, ribs), not in round
                // blots: the side views are stretched along the height.
                float3 wp = i.positionWS * 0.004;
                float3 side = pow(abs(n), 4.0);
                side /= side.x + side.y + side.z;
                float2 sx = float2(wp.z * 3.2, wp.y * 0.55), sz = float2(wp.x * 3.2, wp.y * 0.55);
                float n1 = Noise2(sx) * side.x + Noise2(wp.xz * 1.5) * side.y + Noise2(sz) * side.z;
                float n2 = Noise2(sx * 2.9 + float2(13.1, 7.4)) * side.x + Noise2(wp.xz * 4.1 + float2(13.1, 7.4)) * side.y
                         + Noise2(sz * 2.9 + float2(13.1, 7.4)) * side.z;
                float strata = Noise2(float2(i.positionWS.y * 0.03 + n1 * 1.2, (i.positionWS.x + i.positionWS.z) * 0.002));
                float crag = (n1 - 0.5) * 0.22 + (n2 - 0.5) * 0.16;
                float3 microN = normalize(n + float3(crag, (strata - 0.5) * 0.1, (n2 - 0.5) * 0.22));

                // Snow lies wherever the slope lets it; only the steep faces and ribs stay bare,
                // and more of them low down where the snow is thinner.
                half elev = (half)saturate((i.positionWS.y + 300.0) / 1900.0);
                half hold = (half)n.y + (half)(n1 - 0.5) * 0.3h + (half)(n2 - 0.5) * 0.12h + elev * 0.12h;
                half snowLine = smoothstep(0.5h, 0.64h, hold);
                half3 rock = _RockColor.rgb * (0.8h + 0.32h * (half)strata);
                half3 albedo = lerp(rock, _SnowColor.rgb, snowLine);

                Light sun = GetMainLight();
                half ndl = (half)saturate(dot(microN, sun.direction));
                half flatMask = saturate((half)_FlatLight);
                half3 amb = SampleSH(microN) * lerp(half3(1.0h, 1.0h, 1.0h), _ShadowTint.rgb * 1.15h, nightMask * (1.0h - flatMask * 0.45h) * 0.85h);
                half3 direct = sun.color * ndl * (0.95h + 0.12h * snowLine) * lerp(1.0h, 0.55h, flatMask);

                // Alpenglow ("Enrosadira") warmth on high snowfields and sun-facing ridges at sunset & dawn.
                half lowSun = (half)saturate(1.0 - sun.direction.y * 2.4) * nightMask;
                half peakBand = smoothstep(0.28h, 0.82h, elev);
                direct += sun.color * (ndl * elev * lowSun * 0.28h);
                half alpenglowMask = saturate((half)_AlpenglowStrength) * peakBand * (0.28h + 0.72h * saturate(ndl * 1.35h + 0.15h));
                direct += _AlpenglowColor.rgb * (alpenglowMask * (0.55h + 0.45h * snowLine));

                half3 colour = albedo * (amb * 0.92h + direct);

                // Height-aware valley mist + morning cloud-inversion blanket + aerial perspective before global fog.
                half valleyMist = (half)(1.0 - smoothstep(_HazeHeight - _HazeSpan, _HazeHeight + _HazeSpan * 0.4, i.positionWS.y));
                half invStrength = saturate((half)_ValleyInversion);
                if (invStrength > 0.005h)
                {
                    half invLayer = (half)(1.0 - smoothstep(_ValleyFogCeiling - 160.0, _ValleyFogCeiling + 55.0, i.positionWS.y));
                    half3 invTint = lerp(unity_FogColor.rgb, _ValleyFogColor.rgb, 0.75h);
                    colour = lerp(colour, invTint, saturate(invLayer * invStrength * 0.86h));
                }
                half baseAerial = lerp(0.62h, 0.42h, elev);
                // Air between: kilometres of it soften and blue the far ranges, as on a clear day.
                half far = (half)saturate(distance(i.positionWS, GetCameraPositionWS()) / 3600.0 + 0.25);
                half haze = saturate(baseAerial + valleyMist * 0.18h) * (0.45h + 0.55h * nightMask) * far;
                // The scene's fog is set for the mountain being skied and would swallow these
                // whole. In clear air their own haze is enough; when the weather closes in
                // (fog ending near), they go into it with everything else.
                #if defined(FOG_LINEAR)
                    float fogEnd = unity_FogParams.w / max(-unity_FogParams.z, 1e-6);
                    half clearAir = (half)smoothstep(1100.0, 2400.0, fogEnd);
                    half3 closedIn = MixFog(colour, i.fog);
                    colour = lerp(closedIn, lerp(colour, unity_FogColor.rgb, haze), clearAir);
                #else
                    colour = MixFog(lerp(colour, unity_FogColor.rgb, haze), i.fog);
                #endif
                return half4(colour, 1.0h);
            }
            ENDHLSL
        }
    }
}
