// Screen-space sun shafts for SunShaftsFeature: 0 picks out bright open sky near the sun,
// 1 smears it radially toward the sun, 2 adds it over the picture.
Shader "Hidden/Mountain/SunShafts"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        TEXTURE2D(_ShaftDepth);
        float4 _SunScreen;      // xy viewport position of the sun, z aspect
        float4 _ShaftParams;    // x strength, y decay, z threshold
        float4 _ShaftColour;
        float _ShaftStep;

        // Distance to the sun with the screen's shape taken out, so the glow is round.
        float SunDistance(float2 uv)
        {
            float2 d = uv - _SunScreen.xy;
            d.x *= _SunScreen.z;
            return length(d);
        }
        ENDHLSL

        Pass
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                // Each quarter-size texel covers about four full-size pixels: test all four, so
                // a ridge or a branch against the sky gives a soft share instead of a hard 0/1
                // that crawls and flickers as the camera moves.
                float2 quarter = float2(abs(ddx(uv.x)), abs(ddy(uv.y))) * 0.25;
                half sky = 0.0h;
                [unroll] for (int t = 0; t < 4; t++)
                {
                    float2 o = float2((t & 1) ? quarter.x : -quarter.x, (t & 2) ? quarter.y : -quarter.y);
                    float raw = SAMPLE_TEXTURE2D_X(_ShaftDepth, sampler_PointClamp, uv + o).r;
                #if UNITY_REVERSED_Z
                    sky += raw <= 1e-5 ? 0.25h : 0.0h;
                #else
                    sky += raw >= 0.99999 ? 0.25h : 0.0h;
                #endif
                }
                // Capped, so the sun disc itself (several times white in HDR) cannot blow the
                // beams out or make them pulse as it slides across pixels.
                half3 c = min(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb, 3.0h);
                half bright = min(max(0.0h, Luminance(c) - (half)_ShaftParams.z), 2.0h);
                // Only sky near the sun feeds the beams; a wide soft halo around it.
                half near = exp(-SunDistance(uv) * 2.6);
                return half4(c * bright * sky * near, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Smear"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #define SAMPLES 12
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float2 delta = (uv - _SunScreen.xy) * (_ShaftStep / SAMPLES);
                half3 sum = 0;
                half weight = 1.0h, total = 0.0h;
                [unroll] for (int s = 0; s < SAMPLES; s++)
                {
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb * weight;
                    total += weight;
                    weight *= (half)_ShaftParams.y;
                    uv -= delta;
                }
                return half4(sum / total, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Add"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                half3 shafts = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, i.texcoord).rgb;
                return half4(shafts * _ShaftColour.rgb * (half)_ShaftParams.x * 2.0h, 0.0h);
            }
            ENDHLSL
        }
    }
}
