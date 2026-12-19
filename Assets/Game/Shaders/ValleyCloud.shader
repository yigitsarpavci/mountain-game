// Soft multi-octave procedural cloud layer for morning valley fog inversion and
// peak-wrapping alpine cloud decks. Fades gently near edges and close to the camera
// so skiing down into the cloud sea feels smooth and never clips a hard plane.
Shader "Mountain/ValleyCloud"
{
    Properties
    {
        _CloudColor ("Cloud colour", Color) = (0.94, 0.96, 1.0, 1)
        _ShadowColor ("Shadow colour", Color) = (0.64, 0.72, 0.86, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.65
        _NoiseScale ("Noise scale", Float) = 0.0022
        _Drift ("Wind drift XZ", Vector) = (0.015, 0.008, 0, 0)
        _Coverage ("Coverage", Range(0, 1)) = 0.65
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CloudColor;
                half4 _ShadowColor;
                float _Opacity;
                float _NoiseScale;
                float4 _Drift;
                float _Coverage;
            CBUFFER_END

            float _MountainNight;
            float _AlpenglowStrength;
            half4 _AlpenglowColor;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                half   fog        : TEXCOORD2;
                float4 screenPos  : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.uv = input.uv;
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.screenPos = ComputeScreenPos(p.positionCS);
                return o;
            }

            float Hash2(float2 p)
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
                return lerp(lerp(Hash2(i), Hash2(i + float2(1.0, 0.0)), u.x),
                            lerp(Hash2(i + float2(0.0, 1.0)), Hash2(i + float2(1.0, 1.0)), u.x), u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_Opacity <= 0.002) discard;

                // Radial fade on the cloud disc mesh (uv in 0..1 centered at 0.5, 0.5).
                float2 centred = i.uv * 2.0 - 1.0;
                float radial = 1.0 - smoothstep(0.42, 0.98, length(centred));
                if (radial <= 0.002) discard;

                float2 wp = i.positionWS.xz * _NoiseScale + _Drift.xy * _Time.y;
                float n1 = Noise2(wp);
                float n2 = Noise2(wp * 2.35 + float2(11.4, 5.7));
                float n3 = Noise2(wp * 5.1 + float2(23.2, 17.9));
                float billow = n1 * 0.56 + n2 * 0.29 + n3 * 0.15;

                float thresh = lerp(0.68, 0.18, saturate(_Coverage));
                float cloud = smoothstep(thresh, thresh + 0.34, billow);

                // Smoothly fade away right around the camera so skiing through the deck feels seamless.
                float camDist = distance(i.positionWS, GetCameraPositionWS());
                float nearFade = smoothstep(28.0, 140.0, camDist);

                // A flat deck cuts straight through the slopes; where it meets the snow it drew a hard grey
                // band across the hillside. Thin it out within ~60 m of whatever lies behind it, so it only
                // fills the open air over the valley (soft-particle depth fade).
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float groundFade = smoothstep(0.0, 60.0, sceneEye - i.screenPos.w);

                half alpha = (half)(cloud * radial * nearFade * groundFade * _Opacity);
                if (alpha <= 0.004h) discard;

                // Soft silver-lining sun illumination + sunset/dawn alpenglow kiss on the cloud tops.
                Light sun = GetMainLight();
                half nightMask = 1.0h - saturate((half)_MountainNight);
                half crest = (half)smoothstep(0.35, 0.85, billow);
                half3 baseCol = lerp(_ShadowColor.rgb, _CloudColor.rgb, crest);
                half3 alpenglowTint = _AlpenglowColor.rgb * (saturate((half)_AlpenglowStrength) * crest * 0.55h);
                half3 lit = baseCol * (0.72h + 0.28h * nightMask) + sun.color * (crest * 0.18h * nightMask) + alpenglowTint;

                lit = MixFog(lit, i.fog);
                return half4(lit, alpha);
            }
            ENDHLSL
        }
    }
}
