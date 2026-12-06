// Lettering on signs: paint, lit like everything else, so it dims at dusk and never glows.
// (Unity's built-in text shader also draws through walls; this one doesn't.)
Shader "Mountain/SignText"
{
    Properties
    {
        _MainTex ("Font", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1       // sits in the paint of the board instead of floating over it

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _MountainNight;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; half fog : TEXCOORD1; float3 normalWS : TEXCOORD2; float3 positionWS : TEXCOORD3; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.uv = i.uv;
                o.colour = i.colour;
                // A TextMesh faces its local -z.
                o.normalWS = TransformObjectToWorldNormal(float3(0, 0, -1));
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            float Value(float2 p)
            {
                float2 f = frac(p), c = floor(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.colour.a;
                // Paint, not print: the edge is a touch soft and uneven.
                alpha = smoothstep(0.08, 0.92, alpha);
                // Weathered: flecks of paint gone, and a patchy dirt over the rest, fixed to the board.
                float2 board = float2(i.positionWS.x + i.positionWS.z, i.positionWS.y);
                float fleck = Value(board * 38.0) * 0.6 + Value(board * 95.0) * 0.4;
                alpha *= 1.0 - 0.55 * smoothstep(0.62, 0.8, fleck);
                float dirt = Value(board * 5.0 + 3.1) * 0.6 + Value(board * 17.0) * 0.4;
                float3 normal = normalize(i.normalWS);
                // Lit and shadowed exactly as the board under it is.
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 light = SampleSH(normal) + sun.color * saturate(dot(normal, sun.direction)) * sun.shadowAttenuation * 0.85;
                // At night a little spill from the floodlights keeps signs readable.
                light += half3(0.16, 0.14, 0.11) * _MountainNight;
                half3 colour = i.colour.rgb * lerp(1.0, 0.72, dirt * dirt) * min(light, 0.95);
                return half4(MixFog(colour, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
