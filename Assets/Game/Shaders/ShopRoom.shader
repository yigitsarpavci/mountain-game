// A room seen through a window. Its light was worked out when the map was built (RoomMesh): lamps in TEXCOORD1.rgb and
// daylight from the windows in .a. Here they are only turned up and down with the hour.
Shader "Mountain/ShopRoom"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+30" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On ZTest LEqual Cull Back
            Stencil { Ref 64 ReadMask 64 WriteMask 0 Comp Equal }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float _MountainNight;
            float4 _TerrainSunMix;

            struct Attributes { float4 p : POSITION; float3 n : NORMAL; half4 colour : COLOR; float4 surface : TEXCOORD0; half4 light : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; half4 colour : COLOR; float4 surface : TEXCOORD0; half4 light : TEXCOORD1;
                float3 positionWS : TEXCOORD2; half3 normalWS : TEXCOORD3; half fog : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.p.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.n);
                o.colour = v.colour; o.surface = v.surface; o.light = v.light;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            // A thin line at the edges of cells, fading before it would shimmer.
            half Line(float x, float width) { float w = fwidth(x) + 1e-5; float d = min(frac(x), 1 - frac(x)); return (half)(saturate((width - d) / w + 0.5) * saturate(0.5 / w - 0.6)); }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 albedo = i.colour.rgb;
                float2 at = i.surface.xy + i.surface.w * 1.7;
                int look = (int)(i.surface.z + 0.5);
                half shine = 0.03h;
                if (look == 1)
                {
                    float plank = floor(at.y / 0.14);
                    float2 grain = float2(at.x * 1.6 + Hash(plank) * 9.0, at.y * 22.0);
                    albedo *= 0.72h + 0.22h * (half)Hash(float2(plank, 3.0)) + 0.26h * (half)Noise(grain);
                    albedo *= 1.0h - 0.55h * Line(at.y / 0.14, 0.03);
                    shine = 0.08h;
                }
                else if (look == 2)
                {
                    float2 c = at / 0.3;
                    albedo *= 0.9h + 0.14h * (half)Hash(floor(c));
                    albedo = lerp(albedo, albedo * 0.55h, max(Line(c.x, 0.02), Line(c.y, 0.02)));
                    shine = 0.22h;
                }
                else if (look == 3)
                {
                    float row = floor(at.y / 0.16);
                    float2 c = float2(at.x / 0.34 + 0.5 * fmod(abs(row), 2.0), at.y / 0.16);
                    albedo *= 0.66h + 0.4h * (half)Hash(floor(c)) + 0.16h * (half)Noise(at * 24.0);
                    albedo = lerp(albedo, albedo * 0.45h + 0.04h, max(Line(c.x, 0.05), Line(c.y, 0.09)));
                }
                else if (look == 4) { albedo *= 0.84h + 0.2h * (half)Noise(at * 46.0) + 0.1h * (half)Noise(at * 7.0); shine = 0.0h; }
                else if (look == 5) albedo *= lerp(0.78h, 1.08h, (half)smoothstep(0.46, 0.54, abs(frac(at.x / 0.24) - 0.5) * 2.0));
                else if (look == 6)
                {
                    // Lines of print, for boards, labels and screens too small to read.
                    float2 c = float2(i.surface.x, i.surface.y) / float2(1.0, 0.085);
                    float ragged = Hash(floor(float2(0.0, c.y)) + i.surface.w);
                    half word = (half)(step(0.28, frac(c.y)) * step(frac(c.y), 0.72) * step(0.2, Noise(float2(i.surface.x * 26.0, floor(c.y) * 7.0))) * step(i.surface.x, 0.35 + ragged * 0.6));
                    albedo = lerp(albedo, dot(albedo, 0.333h) > 0.35h ? half3(0.06h, 0.06h, 0.07h) : half3(0.82h, 0.8h, 0.74h), word * 0.85h);
                }
                else if (look == 7) shine = 0.5h;
                else if (look == 8)
                {
                    float2 c = floor(at / 0.12);
                    albedo = lerp(albedo, half3(0.82h, 0.8h, 0.75h), (half)(fmod(abs(c.x + c.y), 2.0)));
                }

                half night = saturate((half)_MountainNight);
                half evening = max(night, saturate((half)_TerrainSunMix.z * 0.75h + (half)_TerrainSunMix.x * 0.4h));
                // Shops keep their lamps on by day as well; the eye, used to the snow outside, sees them fainter.
                half lamps = lerp(1.05h, 1.2h, evening);
                half3 sky = SampleSH(half3(0, 1, 0)) + GetMainLight().color * 0.22h;
                half3 light = i.light.rgb * lamps + sky * (i.light.a * 1.5h);
                half3 view = (half3)normalize(GetCameraPositionWS() - i.positionWS);
                half3 normal = normalize(i.normalWS);
                half rim = pow(1.0h - saturate(dot(view, normal)), 4.0h);
                half3 colour = albedo * light + light * (shine * (0.12h + rim * 0.6h));
                colour = lerp(colour, albedo * i.colour.a * lerp(0.85h, 1.25h, evening), step(0.001h, i.colour.a));
                return half4(MixFog(colour, i.fog), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
