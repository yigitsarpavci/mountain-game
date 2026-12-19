// The fire behind a jet: a bright core with standing shock rings inside a thin blue sheath. Drawn on a cone
// whose uv.y runs from the nozzle (0) to the end of the plume (1).
Shader "Mountain/Jet"
{
    Properties { _Power ("Power", Range(0, 1)) = 1 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+21" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Power;
            CBUFFER_END
            struct Attributes { float3 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normal : TEXCOORD1; float3 view : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float shake = sin(_Time.y * 61.0 + v.uv.y * 23.0) * 0.5 + sin(_Time.y * 97.0 + v.uv.y * 11.0) * 0.5;
                float3 at = v.at;
                at.xy *= 1.0 + shake * 0.10 * v.uv.y;
                at.z *= _Power * (0.94 + 0.06 * sin(_Time.y * 43.0));
                float3 world = TransformObjectToWorld(at);
                o.positionCS = TransformWorldToHClip(world);
                o.uv = v.uv;
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.view = GetWorldSpaceNormalizeViewDir(world);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half face = (half)abs(dot(normalize(i.normal), normalize(i.view)));
                half y = (half)i.uv.y;
                half inner = (half)i.uv.x;                                  // 1: the core's own, narrower cone
                half rings = (half)pow(saturate(0.5 + 0.5 * cos(i.uv.y * 34.0 - 1.2)), 3.0) * (1.0h - y);
                half3 sheath = half3(0.16h, 0.34h, 1.1h) * (1.0h - y) * (1.0h - y) * face;
                half3 core = lerp(half3(3.2h, 2.5h, 1.7h), half3(2.4h, 0.75h, 0.14h), saturate(y * 1.6h)) * (half)pow(1.0 - i.uv.y, 1.4) * face * (0.55h + 0.9h * rings);
                return half4(lerp(sheath, core, inner) * _Power, 0);
            }
            ENDHLSL
        }
    }
}
