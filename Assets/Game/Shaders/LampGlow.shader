// A floodlight's lens: dull by day, bright enough to bloom at night.
// With Glass on, it is a window instead: by day the pane mirrors the sky and the sun, more
// so at a grazing angle, over a dim room; at night the room behind it is lit, each window a
// little differently, brighter toward the lamp in the middle of the room.
Shader "Mountain/LampGlow"
{
    Properties
    {
        _DayColor ("By day", Color) = (0.75, 0.76, 0.72, 1)
        [HDR] _NightColor ("At night", Color) = (6, 4.8, 3, 1)
        [Toggle] _Glass ("Window glass", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _MOUNTAIN_DISTANCE_FADE   // on only while DistanceCuller crossfades
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "DistanceFade.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DayColor, _NightColor;
                half _Glass;
            CBUFFER_END
            float _MountainNight;
            float4 _TerrainSunMix;      // x: sunrise, y: day, z: sunset, w: night

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fog : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Sin-free hash, steady at large world coordinates on WebGL too.
            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                DistanceFade(i.positionCS);     // lit windows fade with the village (DistanceCuller)
                half night = saturate((half)_MountainNight);
                half3 colour = lerp(_DayColor.rgb, _NightColor.rgb, night);
                if (_Glass > 0.5h)
                {
                    // Chalet windows warm up at dusk (and softly at dawn) before blazing at night.
                    half dusk = saturate((half)_TerrainSunMix.z * 0.58h + (half)_TerrainSunMix.x * 0.24h);
                    half lit = max(night, dusk);
                    float3 normal = normalize(i.normalWS);
                    float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                    // Each room its own: a cell about one window wide picks how bright and how
                    // warm its lamp is, and a few rooms stand dark.
                    float2 cell = floor(float2(i.positionWS.x + i.positionWS.z, i.positionWS.y) / float2(2.6, 2.4));
                    half pick = (half)Hash(cell + 17.0);
                    half lamp = pick < 0.14h ? 0.10h : lerp(0.72h, 1.25h, (half)Hash(cell + 41.0));
                    // Warm alpine hearth-amber to cosy tungsten glow; never sterile cold white.
                    half3 warmth = lerp(half3(1.24h, 0.76h, 0.36h), half3(1.18h, 0.95h, 0.62h), (half)Hash(cell + 7.0));
                    // Subtle vertical lamp gradient and gentle hearth breathing inside lit rooms.
                    half paneY = (half)frac(i.positionWS.y / 2.4);
                    half interior = 0.78h + 0.36h * saturate(1.0h - abs(paneY - 0.42h) * 1.4h);
                    half pulse = 1.0h + 0.045h * (half)sin(_Time.y * (1.7 + Hash(cell + 53.0) * 2.1) + Hash(cell + 3.0) * 6.28318);
                    // The lamp hangs in the room: its glow is strongest straight in, dimmer at an angle.
                    half facing = (half)saturate(dot(normal, viewDir));
                    half3 glow = _NightColor.rgb * warmth * (lamp * interior * pulse * (0.62h + 0.46h * facing) * 1.18h);
                    half3 room = lerp(_DayColor.rgb * 0.45h, glow, lit);

                    // Glass reflects about 4% straight on and nearly all at a grazing angle;
                    // at dusk and night keep less cold sky reflection so warm interiors shine out.
                    half fresnel = 0.04h + 0.96h * pow(max(1.0h - facing, 1e-4h), 5.0h);
                    float3 mirrored = reflect(-viewDir, normal);
                    half3 skyColour = SampleSH(mirrored) * 1.25h;
                    Light sun = GetMainLight();
                    half glint = pow(max((half)saturate(dot(mirrored, sun.direction)), 1e-4h), 600.0h) * (1.0h - night);
                    half3 mirror = skyColour + sun.color * glint * 12.0h;
                    colour = lerp(room, mirror, fresnel * lerp(1.0h, 0.28h, lit));
                }
                return half4(MixFog(colour, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
