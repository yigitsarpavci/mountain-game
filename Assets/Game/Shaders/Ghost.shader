// A translucent skier for time trials: you see through it, most at its middle, least at its rim.
// The first pass only marks how near it is, so its far arm and back do not shine through its chest.
Shader "Mountain/Ghost"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.3, 0.8, 1, 1)
        _Body ("Seen of the middle", Range(0, 1)) = 0.26
        _Rim ("Seen of the rim", Range(0, 1)) = 0.85
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Body, _Rim;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformWorldToHClip(TransformObjectToWorld(v.positionOS.xyz)); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float fog : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 toEye = _WorldSpaceCameraPos - i.positionWS;
                float away = length(toEye);
                half rim = pow(1.0 - saturate(abs(dot(n, toEye / max(away, 1e-3)))), 2.2);
                Light sun = GetMainLight();
                // Light and folds still read on it, so it keeps a body's shape.
                half3 lit = SampleSH(n) + sun.color * saturate(dot(n, sun.direction) * 0.6 + 0.4);
                half3 colour = _BaseColor.rgb * (0.35 + 0.65 * min(lit, 1.4)) + rim * 0.25;
                half seen = lerp(_Body, _Rim, rim) * _BaseColor.a * smoothstep(1.2, 5.0, away);      // gone before it fills the view
                return half4(MixFog(colour, i.fog), seen);
            }
            ENDHLSL
        }
    }
}
