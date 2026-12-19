// A floodlight's lens: dull by day, bright enough to bloom at night.
// With Glass on, it is a window instead: by day the pane mirrors the sky and the sun, more
// so at a grazing angle, over a dim room; in the evening the lamp in that room comes on. The glass
// itself never glows: what is bright is the lamp and what it lights.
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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 place : TEXCOORD0; float2 room : TEXCOORD1; float2 seed : TEXCOORD2; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fog : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 room : TEXCOORD3;        // where on the room's outer wall, and its width and height (WindowRooms)
                nointerpolation float seed : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.room = float4(input.place, input.room);
                o.seed = input.seed.x;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Sin-free hash, steady at large world coordinates.
            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // What is behind the glass: a room seen through the pane, worked out from the eye's line into it
            // (interior mapping), so it moves like a room as you walk past. No geometry stands there.
            half3 Room(float4 room, float seed, float3 normal, float3 into, half lit)
            {
                float3 size = float3(max(room.zw, float2(1.5, 1.8)), 3.1);
                float3 across = normalize(cross(float3(0, 1, 0), normal) + float3(1e-4, 0, 0));
                float3 d = float3(dot(into, across), into.y, max(-dot(into, normal), 0.04));
                float2 wall = room.xy;
                float2 cell = floor(wall / size.xy);
                float2 key = cell * 3.0 + floor(seed + 0.5);
                float3 p = float3(wall - cell * size.xy, 0);
                float a = Hash(key + 17.0), b = Hash(key + 41.0), c = Hash(key + 7.0);

                // Where the line of sight meets a wall, the floor, the ceiling or the back.
                float3 reach = float3(((d.x > 0 ? size.x : 0) - p.x) / (abs(d.x) < 1e-4 ? 1e-4 : d.x),
                                      ((d.y > 0 ? size.y : 0) - p.y) / (abs(d.y) < 1e-4 ? 1e-4 : d.y), size.z / d.z);
                float t = min(reach.x, min(reach.y, reach.z));
                float3 hit = p + d * t;
                half3 plaster = lerp(half3(0.62h, 0.5h, 0.36h), half3(0.5h, 0.52h, 0.5h), (half)c);
                half3 wood = half3(0.3h, 0.17h, 0.085h);
                half3 albedo;
                if (t == reach.z)
                {
                    // The back wall: boards to the waist, and over them a shelf of things, a picture or a door.
                    albedo = hit.y < 0.95 ? wood * (0.8h + 0.3h * (half)step(0.06, frac(hit.x * 5.0))) : plaster;
                    float2 q = hit.xy - float2(size.x * 0.5, min(1.65, size.y - 0.75));
                    if (a < 0.4)
                    {
                        half board = (half)(step(abs(q.x), 0.85) * step(abs(frac(hit.y * 2.2) - 0.06), 0.06) * step(abs(q.y), 0.6));
                        half things = (half)(step(abs(q.x), 0.8) * step(abs(q.y), 0.6) * step(frac(hit.y * 2.2), 0.3 + 0.5 * Hash(floor(float2(hit.x * 9.0, hit.y * 2.2)) + key)));
                        half3 spine = half3(0.2h, 0.1h, 0.08h) + 0.4h * half3(Hash(floor(hit.x * 9.0) + key), Hash(floor(hit.x * 9.0) + key + 3.0), Hash(floor(hit.x * 9.0) + key + 5.0));
                        albedo = lerp(lerp(albedo, spine, things), wood * 0.7h, board);
                    }
                    else if (a < 0.75)
                    {
                        half frame = (half)(step(abs(q.x), 0.5) * step(abs(q.y), 0.36)), picture = (half)(step(abs(q.x), 0.43) * step(abs(q.y), 0.29));
                        half3 view = q.y > 0.1 * sin(q.x * 9.0 + c * 6.0) ? half3(0.35h, 0.48h, 0.6h) : half3(0.7h, 0.74h, 0.78h);
                        albedo = lerp(lerp(albedo, wood * 0.6h, frame), view, picture);
                    }
                    else if (abs(q.x) < 0.48 && hit.y < 2.05) albedo = wood * 1.25h * (half)(abs(abs(q.x) - 0.24) < 0.16 && frac(hit.y * 1.05) > 0.12 ? 0.82 : 1.0);
                }
                else if (t == reach.y) albedo = d.y > 0 ? plaster * 1.1h * (half)(frac(hit.x * 1.6) < 0.16 ? 0.45 : 1.0) : wood * (0.7h + 0.4h * (half)Hash(floor(float2(hit.x * 6.0, 2.0)) + key));
                else albedo = hit.y < 0.95 ? wood : plaster * 0.9h;

                // Light falls off from a lamp hung in the middle, and corners keep some shade.
                float hung = size.y - 0.6;
                float3 lampAt = float3(size.x * 0.5, hung, 1.5);
                float3 off = hit - lampAt;
                half fall = (half)(1.0 / (0.55 + dot(off, off) * 0.5));
                half corner = (half)(smoothstep(0.0, 0.35, min(hit.x, size.x - hit.x)) * 0.4 + 0.6);
                half3 warm = lerp(half3(1.0h, 0.62h, 0.3h), half3(1.0h, 0.78h, 0.5h), (half)b);
                half on = a * 0.97 + c * 0.03 < 0.16 ? 0.08h : lerp(0.55h, 0.9h, (half)b);     // some rooms stand dark
                half3 lamp = warm * (on * lit);
                half3 light = lamp * fall + half3(0.1h, 0.12h, 0.15h) * (1.0h - lit * 0.8h) * (half)(1.2 - hit.z * 0.25);
                half3 seen = albedo * light * corner * 1.5h;

                // Nearer things stand against it: a table and chairs, a plant, someone sitting or standing, and the lamp itself.
                float near = 1.5 / d.z;
                if (near < t)
                {
                    float2 q = p.xy + d.xy * near;
                    q.x -= size.x * 0.5;
                    half body = 0.0h;
                    if (b < 0.45) body = (half)max(step(abs(q.y - 0.74), 0.035) * step(abs(q.x), 0.62), max(step(abs(abs(q.x) - 0.5), 0.03) * step(q.y, 0.74), step(abs(abs(q.x) - 0.82), 0.16) * step(abs(q.y - 0.46), 0.04) + step(abs(abs(q.x) - 0.96), 0.03) * step(q.y, 0.98)));
                    else if (b < 0.7) body = (half)max(step(length((q - float2(0.5, 1.0)) * float2(1.0, 0.75)) + 0.06 * sin(atan2(q.y - 1.0, q.x - 0.5) * 9.0), 0.33), step(abs(q.x - 0.5), 0.14) * step(q.y, 0.5));
                    float sway = 0.03 * sin(_Time.y * (0.4 + c * 0.5) + c * 20.0);
                    if (c > 0.62)
                    {
                        float2 m = q - float2((b - 0.5) * 1.1 + sway, 0.0);
                        float shoulders = length(max(abs(m - float2(0, 1.12)) - float2(0.13, 0.26), 0)) - 0.09;
                        body = max(body, (half)max(step(length((m - float2(0, 1.62)) * float2(1.15, 1.0)), 0.125), step(shoulders, 0)));
                    }
                    half3 cloth = half3(0.16h, 0.12h, 0.1h) + 0.22h * half3(c, b, a);
                    seen = lerp(seen, cloth * (lamp * 0.42h + 0.04h), saturate(body));
                    float2 bulb = q - float2(0, hung);
                    half shade = (half)(step(abs(bulb.y), 0.1) * step(abs(bulb.x), 0.17 - bulb.y * 0.7));
                    half cord = (half)(step(abs(bulb.x), 0.008) * step(0.0, bulb.y));
                    seen = lerp(seen, half3(0.03h, 0.03h, 0.03h), cord);
                    seen = lerp(seen, warm * (0.12h + 1.15h * on * lit), shade);
                    seen += lamp * (half)(0.1 * exp(-dot(bulb, bulb) * 9.0));
                }

                // Curtains just behind the glass, drawn to the sides by as much as each room likes.
                float2 q = p.xy + d.xy * (0.1 / d.z);
                float open = lerp(0.12, 0.5, Hash(key + 23.0));
                float edge = min(q.x, size.x - q.x);
                if (edge < open * (0.8 + 0.2 * cos(q.y * 1.3)))
                {
                    half fold = 0.7h + 0.3h * (half)sin(q.x * 46.0 + sin(q.y * 2.0));
                    half3 cloth = c < 0.4 ? half3(0.62h, 0.58h, 0.5h) : c < 0.7 ? half3(0.5h, 0.13h, 0.1h) : half3(0.2h, 0.3h, 0.24h);
                    seen = cloth * fold * (lamp * 0.5h + half3(0.12h, 0.13h, 0.15h) * (1.0h - lit * 0.85h));
                }
                return seen;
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
                    half facing = (half)saturate(dot(normal, viewDir));
                    half3 room = Room(i.room, i.seed, normal, -viewDir, lit);

                    // Glass reflects about 4% straight on and nearly all at a grazing angle;
                    // at dusk and night keep less cold sky reflection so warm interiors shine out.
                    // Capped: real windows have frames, dirt and a room behind them; letting grazing glass
                    // turn into a full sky mirror made every window flare white by day and night.
                    half fresnel = 0.04h + 0.41h * pow(max(1.0h - facing, 1e-4h), 5.0h);
                    float3 mirrored = reflect(-viewDir, normal);
                    half3 skyColour = SampleSH(mirrored) * 0.85h;
                    Light sun = GetMainLight();
                    half glint = pow(max((half)saturate(dot(mirrored, sun.direction)), 1e-4h), 600.0h) * (1.0h - night);
                    half3 mirror = skyColour + sun.color * glint * 3.5h;
                    colour = lerp(room, mirror, fresnel * lerp(1.0h, 0.28h, lit));
                }
                return half4(MixFog(colour, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
