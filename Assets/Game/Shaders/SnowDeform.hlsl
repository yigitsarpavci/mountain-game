// Deep-powder deformation shared by the terrain snow and its deformation patch (SnowDeformation.cs).
//
// The field is a 64 m window of 12.5 cm cells round the rider, stored as a toroidal half-float
// texture (world cell i lives in texel i mod N, so plain Repeat sampling finds it). Value: surface
// offset in metres, + up (rim of pushed-out snow), - down (pressed hollow), faded to 0 at the edge.
//
// No z-fighting with the terrain mesh: the patch rebuilds its undisturbed surface from the very same
// 4 m terrain triangles (_SnowDeformBase holds their corner heights, normals and groom), so where
// nothing is moved it lies on the terrain exactly. The terrain discards where the snow moved more than
// SNOW_DEFORM_CUT_TERRAIN; the patch draws only triangles with moved snow in or beside them. The terrain's
// shadow, depth and depth-normals passes discard the same way, so it casts no shadow into a trench.
// Only compiled into the _SNOW_DEFORM variant (global keyword, on while marks exist): without marks
// the terrain has no discard at all, which keeps hidden surface removal on tile GPUs.
#ifndef MOUNTAIN_SNOW_DEFORM_INCLUDED
#define MOUNTAIN_SNOW_DEFORM_INCLUDED

// As low as it goes: the step down from the cut edge to the patch is this high, and ambient occlusion draws a step as a black line.
#define SNOW_DEFORM_CUT_TERRAIN 0.003
#define SNOW_DEFORM_CUT_PATCH 0.002

TEXTURE2D(_SnowDeformTex); SAMPLER(sampler_SnowDeformTex);
TEXTURE2D(_SnowDeformBase);
float4 _SnowDeformWindow;   // xy: window low corner (m), z: 1 / size, w: 1 while marks exist
float4 _SnowDeformGrid;     // x: 1 / cell, y: cells per side, z: edge fade (m), w: size (m)
float4 _SnowDeformBaseGrid; // xy: terrain grid corner (m), zw: 1 / terrain cell (m)
float4 _SnowDeformRing;     // x: terrain node ring mask, y: side of the patch's own quads (m)

// Surface offset (m, + up) at a world x/z, faded out towards the window edge.
float SnowDeformOffset(float2 xz)
{
    float2 local = xz - _SnowDeformWindow.xy;
    float2 edge = min(local, _SnowDeformGrid.w - local);
    // One cell in from the edge is where the newest and oldest rows meet: keep it at 0.
    float fade = saturate((min(edge.x, edge.y) - 2.0 / _SnowDeformGrid.x) / _SnowDeformGrid.z);
    float2 uv = (xz * _SnowDeformGrid.x + 0.5) / _SnowDeformGrid.y;
    return SAMPLE_TEXTURE2D_LOD(_SnowDeformTex, sampler_SnowDeformTex, uv, 0).r * fade * _SnowDeformWindow.w;
}

float3 SnowDeformNodeNormal(float4 node)
{
    return float3(node.y, sqrt(saturate(1.0 - node.y * node.y - node.z * node.z)), node.z);
}

// The undisturbed surface exactly as the terrain mesh draws it: its 4 m triangles (diagonal from
// (x0, z1) to (x1, z0), as WorldBuilder lays them), linearly interpolated like the mesh does.
void SnowDeformBaseAt(float2 xz, out float height, out float3 normal, out float groom)
{
    float2 g = (xz - _SnowDeformBaseGrid.xy) * _SnowDeformBaseGrid.zw;
    float2 f = floor(g);
    float2 t = g - f;
    int m = (int)_SnowDeformRing.x;
    int i = (int)f.x, j = (int)f.y;
    float4 a = LOAD_TEXTURE2D(_SnowDeformBase, int2(i & m, j & m));
    float4 b = LOAD_TEXTURE2D(_SnowDeformBase, int2((i + 1) & m, j & m));
    float4 c = LOAD_TEXTURE2D(_SnowDeformBase, int2(i & m, (j + 1) & m));
    float4 d = LOAD_TEXTURE2D(_SnowDeformBase, int2((i + 1) & m, (j + 1) & m));
    float3 na = SnowDeformNodeNormal(a), nb = SnowDeformNodeNormal(b), nc = SnowDeformNodeNormal(c), nd = SnowDeformNodeNormal(d);
    float4 v;
    float3 n;
    if (t.x + t.y <= 1.0)
    {
        v = a + t.x * (b - a) + t.y * (c - a);
        n = na + t.x * (nb - na) + t.y * (nc - na);
    }
    else
    {
        v = d + (1.0 - t.x) * (c - d) + (1.0 - t.y) * (b - d);
        n = nd + (1.0 - t.x) * (nc - nd) + (1.0 - t.y) * (nb - nd);
    }
    height = v.x;
    normal = normalize(n);
    groom = v.w;
}

// Normal of the moved snow: the terrain's smooth normal tilted by the field's slope.
float3 SnowDeformNormal(float2 xz, float3 baseN)
{
    float e = 1.0 / _SnowDeformGrid.x;
    float gx = (SnowDeformOffset(xz + float2(e, 0.0)) - SnowDeformOffset(xz - float2(e, 0.0))) / (2.0 * e);
    float gz = (SnowDeformOffset(xz + float2(0.0, e)) - SnowDeformOffset(xz - float2(0.0, e))) / (2.0 * e);
    float ny = max(baseN.y, 0.2);
    return normalize(float3(-(-baseN.x / ny + gx), 1.0, -(-baseN.z / ny + gz)));
}

// Places a patch vertex (object x/z already in world) on the terrain and moves it by the field.
void SnowDeformPatchVertex(inout float3 positionWS, out float3 normalWS, out float groom)
{
    float h;
    float3 baseN;
    SnowDeformBaseAt(positionWS.xz, h, baseN, groom);
    float e = max(_SnowDeformRing.y, 0.01), moved = 0.0;
    for (int dz = -1; dz <= 1; dz++)
    for (int dx = -1; dx <= 1; dx++)
        moved = max(moved, abs(SnowDeformOffset(positionWS.xz + float2(dx, dz) * e)));
    float own = SnowDeformOffset(positionWS.xz);
    // Untouched snow at the rim lies a hair under the terrain, which draws it.
    positionWS.y = h + own - 0.001 * saturate(1.0 - abs(own) / SNOW_DEFORM_CUT_PATCH);
    // Nothing moved here or next to here: no triangle (a vertex that is not a number takes its triangles away).
    if (moved < 0.0005) positionWS.y = asfloat(0x7fc00000u);
    // Normal per vertex (central differences at the texel points), interpolated smoothly across
    // the quads: per-pixel slopes of a bilinear field would show every cell as a facet.
    normalWS = SnowDeformNormal(positionWS.xz, baseN);
}

// How far the patch really moved here: straight across its own triangles, as it is drawn. The smooth field bulges
// centimetres off them in a steep-walled hollow, and cutting the terrain by that left dark cracks along the rim.
float SnowDeformDrawn(float2 xz)
{
    float side = max(_SnowDeformRing.y, 0.01);
    float2 g = (xz - _SnowDeformWindow.xy) / side;
    float2 f = floor(g);
    float2 t = g - f;
    float2 at = _SnowDeformWindow.xy + f * side;
    float b = SnowDeformOffset(at + float2(side, 0.0)), c = SnowDeformOffset(at + float2(0.0, side));
    if (t.x + t.y <= 1.0)
    {
        float a = SnowDeformOffset(at);
        return a + t.x * (b - a) + t.y * (c - a);
    }
    float d = SnowDeformOffset(at + side);
    return d + (1.0 - t.x) * (c - d) + (1.0 - t.y) * (b - d);
}

// The terrain stops where the snow has moved. The patch needs no such cut: its idle triangles are never drawn
// (SnowDeformPatchVertex), and at the rim it carries on just under the terrain, so nothing shows between the two.
// It must not discard pixels either: on Apple GPUs that left depth without colour, seen as black lines and old memory.
void SnowDeformClip(float3 positionWS, bool patch)
{
    if (!patch) clip(SNOW_DEFORM_CUT_TERRAIN - abs(SnowDeformDrawn(positionWS.xz)));
}

// Shadow casters split at one cut, no overlap band: a patch sliver just under the terrain would
// otherwise shadow it in thin dark lines round every hollow.
void SnowDeformClipShadow(float3 positionWS, bool patch)
{
    float o = abs(SnowDeformDrawn(positionWS.xz)) - SNOW_DEFORM_CUT_TERRAIN;
    clip(patch ? o : -o);
}

#endif
