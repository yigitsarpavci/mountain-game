// A wood fire drawn on a handful of quads: tongues of flame that turn to the camera, a bed of embers,
// sparks and thin smoke. Where each quad stands, its size, seed and kind come with the mesh (FireFlicker).
Shader "Mountain/Flame"
{
    Properties
    {
        _Strength ("Strength", Range(0, 4)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Strength;
            CBUFFER_END
            float _MountainNight;

            struct Attributes { float3 at : POSITION; float2 corner : TEXCOORD0; float4 shape : TEXCOORD1; };      // width, height, seed, kind
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                nointerpolation float2 seedKind : TEXCOORD1;
                half life : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p)
            {
                float2 c = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float seed = v.shape.z, kind = v.shape.w, t = _Time.y;
                float2 size = v.shape.xy;
                float3 at = v.at;
                o.life = 1;
                float3 world;
                if (kind > 2.5)                                 // embers: flat on the ground
                    world = TransformObjectToWorld(at + float3(v.corner.x * size.x, 0, (v.corner.y * 2.0 - 1.0) * size.y));
                else
                {
                    if (kind > 1.5)                             // smoke: rolls up and spreads
                    {
                        float age = frac(t * 0.16 + seed);
                        at += float3(sin(seed * 40.0 + t * 0.4) * 0.25 * age + age * age * 0.5, age * 2.3, cos(seed * 70.0 + t * 0.33) * 0.2 * age);
                        size *= 0.5 + 1.7 * age;
                        o.life = (half)(smoothstep(0.0, 0.2, age) * (1.0 - age) * (1.0 - age));
                    }
                    else if (kind > 0.5)                        // a spark: thrown up, wandering, going out
                    {
                        float age = frac(t * (0.35 + 0.3 * frac(seed * 7.0)) + seed);
                        float spin = floor(t * (0.35 + 0.3 * frac(seed * 7.0)) + seed) * 2.4 + seed * 30.0;
                        at += float3(sin(spin) * 0.35 * age + 0.07 * sin(t * 5.0 + spin), age * (1.0 + 0.9 * frac(seed * 13.0)), cos(spin) * 0.35 * age);
                        o.life = (half)(saturate(age * 12.0) * (1.0 - age));
                    }
                    float3 eye = GetCameraPositionWS();
                    world = TransformObjectToWorld(at);
                    float3 to = eye - world;
                    float3 side = normalize(float3(to.z, 0, -to.x) + float3(1e-5, 0, 0));
                    float3 up = kind > 0.5 ? normalize(cross(normalize(to), side)) : float3(0, 1, 0);
                    if (up.y < 0) up = -up;
                    float rise = kind > 0.5 ? (v.corner.y - 0.5) : v.corner.y;
                    world += side * (v.corner.x * size.x) + up * (rise * size.y);
                    // The quads stand one before another toward the eye, so none cuts through the next.
                    world += normalize(to) * (frac(seed * 17.0) * 0.05);
                }
                o.positionCS = TransformWorldToHClip(world);
                o.corner = v.corner;
                o.seedKind = float2(seed, kind);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float seed = i.seedKind.x, kind = i.seedKind.y, t = _Time.y;
                float2 q = i.corner;
                half keep = saturate(i.fog);
                if (kind > 2.5)
                {
                    float2 p = float2(q.x, q.y * 2.0 - 1.0);
                    float r = length(p);
                    float coals = Noise(p * 7.0 + seed) * 0.6 + Noise(p * 17.0) * 0.4;
                    float breath = 0.65 + 0.35 * Noise(p * 2.5 + float2(t * 0.5, -t * 0.35));
                    float hot = smoothstep(0.38, 0.75, coals) * breath * smoothstep(1.0, 0.45, r);
                    half cover = (half)(smoothstep(1.0, 0.8, r) * 0.9);
                    half3 c = half3(0.035h, 0.03h, 0.03h) * cover + half3(2.6h, 0.55h, 0.06h) * (half)hot;
                    return half4(c * _Strength, cover);
                }
                if (kind > 1.5)
                {
                    float2 p = float2(q.x, q.y * 2.0 - 1.0);
                    float body = saturate(1.0 - dot(p, p)) * (0.4 + 0.9 * Noise(p * 1.8 + float2(seed * 9.0, -t * 0.5)));
                    half a = (half)(body * 0.20) * i.life;
                    half3 grey = lerp(half3(0.42h, 0.42h, 0.44h), half3(0.09h, 0.07h, 0.06h), saturate((half)_MountainNight));
                    return half4(grey * a, a);
                }
                if (kind > 0.5)
                {
                    float2 p = float2(q.x, q.y * 2.0 - 1.0);
                    half dot_ = (half)saturate(1.0 - dot(p, p));
                    return half4(half3(7.0h, 2.4h, 0.35h) * (dot_ * dot_ * i.life * _Strength), 0);
                }
                // A tongue of flame: leaning and torn by the rush of air, more the higher it is.
                float y = q.y, pace = 1.0 + 0.35 * frac(seed * 5.0);
                float lean = (Noise(float2(y * 1.6 - t * 1.7 * pace, seed * 31.0)) - 0.5) * 1.3 * y
                           + (Noise(float2(y * 4.5 - t * 3.6 * pace, seed * 53.0)) - 0.5) * 0.5 * y;
                float x = q.x + lean;
                float height = 0.66 + 0.34 * Noise(float2(t * 2.3 * pace, seed * 11.0));
                float h = y / height;
                float width = 0.66 * pow(saturate(1.0 - h), 0.72) * (0.35 + 0.65 * smoothstep(0.0, 0.22, h)) + 1e-3;
                float tear = Noise(float2(x * 3.2 + seed * 7.0, y * 2.8 - t * 3.1 * pace)) * 0.62 + Noise(float2(x * 7.5, y * 6.5 - t * 4.8 * pace + seed)) * 0.38;
                float v = (1.0 - abs(x) / width) * 1.05 + (tear - 0.5) * (0.7 + 1.5 * h) - h * 0.18;
                v = saturate(v) * step(h, 1.0);
                half heat = (half)smoothstep(0.0, 0.55, v);
                half core = (half)smoothstep(0.35, 1.0, v) * (half)(1.0 - 0.55 * h);
                half3 c = lerp(half3(1.35h, 0.16h, 0.015h), half3(2.6h, 0.95h, 0.12h), heat);
                c = lerp(c, half3(3.6h, 2.4h, 0.95h), core * 0.8h);
                // Close to the wood it burns thin and bluish.
                half low = (half)(smoothstep(0.14, 0.0, y) * 0.6);
                c = lerp(c, half3(0.25h, 0.35h, 1.0h), low);
                half a = heat * (1.0h - low * 0.6h);
                return half4(c * a * _Strength * 0.62h, a * 0.42h);
            }
            ENDHLSL
        }
    }
}
