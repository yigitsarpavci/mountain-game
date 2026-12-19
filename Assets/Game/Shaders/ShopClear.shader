// Second step of a window with a modelled room behind it: where ShopPortal left its mark, the depth is cleared, so the
// room (ShopRoom) is drawn through the glass and nowhere else, though the house's wall is solid.
Shader "Mountain/ShopClear"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+25" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On ZTest Always
            Stencil { Ref 64 ReadMask 64 WriteMask 0 Comp Equal }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half4 Frag(float4 at : SV_POSITION, out float depth : SV_Depth) : SV_Target
            {
                // A hair before the far plane: the sky must not show where a line of sight slips past the room.
                #if UNITY_REVERSED_Z
                depth = 1e-6;
                #else
                depth = 0.999999;
                #endif
                return half4(0.02, 0.016, 0.012, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
