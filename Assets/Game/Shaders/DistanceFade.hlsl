#ifndef MOUNTAIN_DISTANCE_FADE
#define MOUNTAIN_DISTANCE_FADE

// DistanceCuller's crossfade between near and far pictures. While a zone switches, each of its
// renderers carries a code in its shader user value (MeshRenderer.SetShaderUserValue, kept per
// draw, so the SRP Batcher still batches): bits 0-7 the share of pixels drawn, 0..255, and
// bit 8 set for the picture coming from the other side, which takes exactly the pixels the
// first one leaves. 0 means "not fading": drawn whole, no cost but one branch.
// The pattern is fixed on the screen (interleaved gradient noise), float-only maths, so it is
// the same on Metal, D3D and WebGL 2.
//
// The discard is only compiled in the _MOUNTAIN_DISTANCE_FADE variant, which DistanceCuller turns
// on globally for the half second a zone is switching: a shader that may discard loses early
// depth rejection (and Apple's hidden-surface removal), which the whole scene should not pay for.
void DistanceFade(float4 positionCS)
{
#if defined(_MOUNTAIN_DISTANCE_FADE)
    uint code = unity_RendererUserValue;
    if (code == 0u) return;
    float share = (float)(code & 255u) * (1.0 / 255.0);
    float d = frac(52.9829189 * frac(dot(floor(positionCS.xy), float2(0.06711056, 0.00583715))));
    // Near picture: kept where d < share. Far picture: kept where d >= 1 - share.
    float keep = (code & 256u) != 0u ? d - (1.0 - share) : share - d - 1e-5;
    clip(keep);
#endif
}

#endif
