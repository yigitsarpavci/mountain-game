// Clothes as they are sewn: panels of different cloth, the seams between them with their stitching, the
// weave and the creases. Everything is worked out from where a point lies on the garment, so it is sharp at any distance.
#ifndef MOUNTAIN_CLOTH_PANELS
#define MOUNTAIN_CLOTH_PANELS

TEXTURE2D(_ClothCreases); SAMPLER(sampler_ClothCreases);

struct ClothFrame { float3 r1, r2; float inverseDet, pixel; };

// How a value drawn on the cloth rises along the cloth, per metre.
float3 ClothSlope(float f, ClothFrame c) { return (c.r1 * ddx(f) + c.r2 * ddy(f)) * c.inverseDet; }

// The edge where f crosses zero: which side (0..1, one pixel soft) and how far it is in metres; the slope for relief.
void ClothEdge(float f, ClothFrame c, out half side, out float d, out float3 way)
{
    way = ClothSlope(f, c);
    float steep = max(length(way), 1e-3);
    way /= steep;
    d = f / steep;
    side = (half)saturate(d / max(c.pixel, 5e-4) + 0.5);
}

// A seam along that edge: the valley between two swells of cloth, the thread line in it and a row of stitches beside it.
void ClothSeam(float d, float3 way, float along, half on, float pixel, inout float3 push, inout half dark)
{
    float a = abs(d);
    half near = (half)saturate(1.0 - pixel / 0.006);
    push += way * (sign(d) * exp(-a / 0.005) * 0.55 * on * near);
    half line_ = (half)(saturate((0.0011 - a) / max(pixel, 4e-4) + 0.5) * saturate(0.0022 / max(pixel, 1e-4)));
    half stitch = (half)(saturate((0.0007 - abs(a - 0.0065)) / max(pixel, 3e-4) + 0.5) * step(0.35, frac(along / 0.0045)) * saturate(1.6 - pixel / 0.0007));
    dark *= 1.0h - on * (line_ * 0.55h + stitch * 0.35h);
}

void SewnCloth(float3 positionWS, float3 baseN, float2 pattern, float4 place, float eye, inout half3 albedo, inout float3 normal, inout half gloss, inout half dark)
{
    ClothFrame c;
    float3 px = ddx(positionWS), py = ddy(positionWS);
    c.r1 = cross(py, baseN);
    c.r2 = cross(baseN, px);
    float det = dot(px, c.r1);
    c.inverseDet = abs(det) > 1e-12 ? 1.0 / det : 0.0;
    c.pixel = sqrt(max(dot(px, px), dot(py, py)) * 0.5 + min(dot(px, px), dot(py, py)) * 0.5);

    float x = place.x, y = place.y, z = place.z, sleeve = place.w, side = abs(x);
    bool trousers = sleeve < -0.5;
    int cut = (int)(_ClothCut.x + 0.5), kind = (int)(_ClothCut.y + 0.5);
    half3 first = albedo, shade = first / max(_BaseColor.rgb, 0.02h);
    half3 second = _ClothCut.w > 0.5 ? _ClothB.rgb : _ClothB.rgb * shade, third = _ClothC.rgb;
    half toSecond = 0.0h, toThird = 0.0h, s1, s2, s3, s4;
    float d1, d2, d3, d4;
    float3 w1, w2, w3, w4, push = 0.0;
    float along = pattern.x + pattern.y;
    half seams = 1.0h;

    if (sleeve > 1.5)
    {
        // A wing of the wingsuit: x counts ribs along the span, y runs from the front edge to the hem, z along the span.
        float rib = frac(x + 0.5) - 0.5;
        ClothEdge(rib, c, s1, d1, w1);
        half whole = (half)step(0.02, z) * (half)step(z, 0.98);
        ClothSeam(d1, w1, pattern.y, whole, c.pixel, push, dark);
        half tape = whole * (half)saturate((0.006 - abs(d1)) / max(c.pixel, 5e-4) + 0.5);       // each rib is taped
        ClothEdge(y - 0.17, c, s2, d2, w2);                        // the front edge, a panel of its own
        ClothEdge(y - 0.93, c, s3, d3, w3);                        // the hem
        ClothSeam(d2, w2, pattern.x, 1.0h, c.pixel, push, dark);
        ClothSeam(d3, w3, pattern.x, 1.0h, c.pixel, push, dark);
        half sa; float da; float3 wa;
        if (sleeve < 2.5) { ClothEdge(z * 1.15 + y * 0.42 - 0.95, c, sa, da, wa); }        // a slanted panel at the tip
        else { ClothEdge(y + abs(z - 0.5) * 0.7 - 0.70, c, sa, da, wa); }                  // a chevron on the tail
        ClothSeam(da, wa, pattern.y, 1.0h, c.pixel, push, dark);
        toSecond = max(max(1.0h - s2, s3), sa);
        toThird = (1.0h - sa) * s2 * (half)saturate((0.013 - abs(da + 0.030)) / max(c.pixel, 5e-4) + 0.5);
        // Each cell stands up round between its ribs: it darkens down into the furrow.
        albedo *= (1.0h - 0.16h * tape) * lerp(0.62h, 1.0h, (half)smoothstep(0.0, 0.34, abs(rib)));
    }
    else if (trousers)
    {
        // Side seams, a knee dart across the front and a hem tape; y is 0 at the sole and 1 at the waist.
        float leg = z + 0.015;
        ClothEdge(leg, c, s1, d1, w1);
        ClothSeam(d1, w1, pattern.y, smoothstep(0.06, 0.10, side), c.pixel, push, dark);
        ClothEdge(y - 0.60, c, s2, d2, w2);
        ClothEdge(y - 0.42, c, s3, d3, w3);
        half front = s1;
        ClothSeam(d2, w2, pattern.x, front, c.pixel, push, dark);
        ClothSeam(d3, w3, pattern.x, front, c.pixel, push, dark);
        half knee = s3 * (1.0h - s2) * front;
        if (cut == 1) { float stripe = 0.014 - abs(leg); half on = (half)saturate(stripe / max(c.pixel, 5e-4) + 0.5) * smoothstep(0.10, 0.12, side); toThird = on; }
        else if (cut == 2) toSecond = 1.0h - s3;
        else if (cut == 3) toSecond = max(knee, 1.0h - s3);
        else albedo *= 1.0h - 0.10h * knee;
    }
    else
    {
        half arm = smoothstep(0.35h, 0.65h, (half)sleeve);
        ClothEdge(sleeve - 0.5, c, s1, d1, w1);                              // the armhole
        ClothSeam(d1, w1, pattern.y, 1.0h, c.pixel, push, dark);
        float yokeAt = z > 0.0 ? 0.755 : 0.79;
        ClothEdge(y - yokeAt, c, s2, d2, w2);                                 // the yoke over the shoulders
        ClothEdge(side - 0.47, c, s3, d3, w3);                                // half way down the sleeve
        ClothEdge(y - 0.27, c, s4, d4, w4);                                   // above the hem
        half body = 1.0h - s1;
        if (kind == 0)
        {
            ClothSeam(d2, w2, pattern.x, body, c.pixel, push, dark);
            ClothSeam(d3, w3, pattern.y, s1, c.pixel, push, dark);
            ClothSeam(d4, w4, pattern.x, body, c.pixel, push, dark);
        }
        half upper = max(s2 * body, s1 * (1.0h - s3));
        if (cut == 1) { toSecond = s2 * body + s1 * (half)saturate((0.33 - side) / max(c.pixel, 5e-4) + 0.5); toThird = body * (half)saturate((0.0035 - abs(d2 + 0.004)) / max(c.pixel, 5e-4) + 0.5); }
        else if (cut == 2)
        {
            half sa; float da; float3 wa;
            ClothEdge(y + x * 1.5 - 0.50, c, sa, da, wa);                      // cut across from one shoulder to the other hip
            toSecond = lerp(sa, x > 0.0 ? 1.0h : 0.0h, s1);
            toThird = body * (half)saturate((0.014 - abs(da + 0.014)) / max(c.pixel, 5e-4) + 0.5);
            ClothSeam(da, wa, pattern.x, body, c.pixel, push, dark);
        }
        else if (cut == 3) toSecond = s1;
        else if (cut == 4)
        {
            half b1, b2; float da, db; float3 wa, wb;
            ClothEdge(lerp(y - 0.52, 0.42 - side, (float)s1), c, b1, da, wa);
            ClothEdge(lerp(y - 0.68, 0.34 - side, (float)s1), c, b2, db, wb);
            toSecond = b1 * (1.0h - b2);
            toThird = (half)saturate((0.006 - abs(da + 0.014)) / max(c.pixel, 5e-4) + 0.5);
            ClothSeam(da, wa, pattern.x, 1.0h, c.pixel, push, dark);
            ClothSeam(db, wb, pattern.x, 1.0h, c.pixel, push, dark);
        }
        else if (cut == 5) toSecond = max(body * (1.0h - s4), s1 * s3);
        else if (cut == 6)
        {
            // A ridge line round the body, a nearer one before it.
            float a = atan2(x, z) * 0.32;
            float far_ = abs(frac(a * 5.1 + 0.2) - 0.5) * 0.26 + abs(frac(a * 13.3) - 0.5) * 0.09;
            float near_ = abs(frac(a * 4.3 + 0.6) - 0.5) * 0.24 + abs(frac(a * 11.9 + 0.3) - 0.5) * 0.08;
            float perY = 0.5;
            half f = (half)saturate((0.40 + far_ - y) * perY / max(c.pixel, 5e-4) + 0.5), n = (half)saturate((0.27 + near_ - y) * perY / max(c.pixel, 5e-4) + 0.5);
            toThird = f * (1.0h - n) * body;
            toSecond = max(n * body, s1 * s3);
        }
        else if (cut == 7) toSecond = (half)smoothstep(0.75, 0.10, lerp(y, 1.15 - side * 1.6, (float)s1));
        else albedo *= 1.0h - 0.07h * upper;                                  // one colour: the panels differ only in how the cloth lies
    }
    albedo = lerp(albedo, second, toSecond);
    albedo = lerp(albedo, third, toThird);

    // The weave: ripstop squares on a shell, ribs on cotton, a slanted twill on trousers. Gone before it could shimmer.
    half nearWeave = (half)saturate(1.5 - c.pixel / 0.0011);
    if (nearWeave > 0.001h)
    {
        float2 g = pattern;
        half t;
        if (kind == 0) { float2 q = abs(frac(g / 0.0055) - 0.5); t = (half)(smoothstep(0.40, 0.48, max(q.x, q.y))); albedo *= 1.0h + (t * 0.13h - 0.02h) * nearWeave; gloss += t * 0.05h * nearWeave; }
        else if (kind == 1) { t = (half)abs(frac(g.x / 0.0032) - 0.5) * 2.0h; albedo *= 1.0h - (1.0h - t) * 0.13h * nearWeave; }
        else { t = (half)abs(frac((g.x + g.y) / 0.0028) - 0.5) * 2.0h; albedo *= 1.0h - (1.0h - t) * 0.12h * nearWeave; }
    }

    // Creases: soft ones a hand wide, finer ones over them.
    float2 at = pattern * 1.5;
    half3 crease = SAMPLE_TEXTURE2D(_ClothCreases, sampler_ClothCreases, at).rgb - 0.5h;
    half3 fine = SAMPLE_TEXTURE2D(_ClothCreases, sampler_ClothCreases, at.yx * 2.7 + 0.31).rgb - 0.5h;
    float2 slope = (crease.rg + fine.rg * 0.25h) * 2.0h * (half)_ClothCut.z;
    float3 alongU = ClothSlope(pattern.x, c), alongV = ClothSlope(pattern.y, c);
    alongU /= max(length(alongU), 1e-3); alongV /= max(length(alongV), 1e-3);
    float3 tilt = push - (alongU * slope.x - alongV * slope.y) * 0.24;
    normal = normalize(normal + tilt);
    albedo *= 1.0h + crease.b * 0.14h * (half)_ClothCut.z;
    gloss += crease.b * 0.10h * (half)_ClothCut.z;
    albedo *= dark;
}
#endif
