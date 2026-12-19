// Clear glass over a room one can really see into: a little sky in it, more at a glancing angle, and the sun's spark.
Shader "Mountain/ShopGlass"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-80" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, Zero One
            ZWrite Off Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float _MountainNight;
            struct Attributes { float4 p : POSITION; float3 n : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half fog : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.p.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.n);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 normal = normalize(i.normalWS);
                half3 view = (half3)normalize(GetCameraPositionWS() - i.positionWS);
                half fresnel = 0.045h + 0.5h * pow(max(1.0h - saturate(dot(normal, view)), 1e-4h), 4.5h);
                half night = saturate((half)_MountainNight);
                half3 mirrored = reflect(-view, normal);
                Light sun = GetMainLight();
                // Streaks of sky and snow, not one flat sheen.
                half streak = 0.7h + 0.3h * (half)sin((mirrored.x * 2.0 + mirrored.y * 5.0 + i.positionWS.y * 0.35) * 2.4);
                half3 mirror = SampleSH(mirrored) * 0.9h * streak + sun.color * (pow(max(saturate(dot(mirrored, sun.direction)), 1e-4h), 600.0h) * 3.0h * (1.0h - night));
                half a = saturate(fresnel * lerp(1.0h, 0.35h, night));
                return half4(MixFog(mirror, i.fog) * a, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
