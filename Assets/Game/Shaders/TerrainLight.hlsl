#ifndef MOUNTAIN_TERRAIN_LIGHT
#define MOUNTAIN_TERRAIN_LIGHT

// Light the mountains throw on each other, worked out when the map is built (TerrainShade):
// r, g, b say how much of the sunrise, day and sunset sun reaches each spot past the ridges;
// a says how much of the sky it sees. Real-time shadows reach only a little way; this goes
// as far as the eye does, so whole valleys lie in shade at dawn and dusk.
TEXTURE2D(_TerrainLight); SAMPLER(sampler_TerrainLight);
float4 _TerrainLightRect;       // corner (x, z), one over size; zero when there is none
float4 _TerrainSunMix;          // how much of sunrise, day, sunset and night it is now
float _TerrainShadowStrength;   // as the sun's own shadows: none under cloud
float _SunLocalScale;           // the sun is already dimmed by this where the rider is

// x: what to multiply the direct sun by here, y: share of the sky seen, 0..1.
half2 TerrainLightAt(float3 positionWS)
{
    if (_TerrainLightRect.z <= 0.0) return half2(1.0h, 1.0h);
    float2 uv = (positionWS.xz - _TerrainLightRect.xy) * _TerrainLightRect.zw;
    half4 t = SAMPLE_TEXTURE2D_LOD(_TerrainLight, sampler_TerrainLight, uv, 0);
    half total = (half)dot(_TerrainSunMix, float4(1, 1, 1, 1));
    half lit = ((half)dot(t.rgb, (half3)_TerrainSunMix.xyz) + (half)_TerrainSunMix.w) / max(total, 1e-3h);
    lit = lerp(1.0h, lit, (half)_TerrainShadowStrength);
    half already = _SunLocalScale > 0.0 ? max((half)_SunLocalScale, 0.05h) : 1.0h;
    return half2(lit / already, t.a);
}

// The sky seen, as a darkening of the light that comes from it.
half TerrainSkyShade(half sky)
{
    return lerp(0.62h, 1.0h, smoothstep(0.55h, 0.95h, sky));
}

#endif
