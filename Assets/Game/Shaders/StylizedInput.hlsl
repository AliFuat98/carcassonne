#ifndef YOL_STYLIZED_INPUT_INCLUDED
#define YOL_STYLIZED_INPUT_INCLUDED

// The same CBUFFER in every pass, or neither the SRP Batcher nor the GPU Resident Drawer accepts the materials.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    half4 _Accent;
    half4 _Glow;
    half4 _ShadowTint;
    half4 _Rim;
    half4 _Dirt;
    float4 _Detail; // ground: x tiles in a metre, z tile for grass, w tile for bare earth
    float4 _Place;  // ground: xy where its map begins, z 1 / its size
    half _NormalScale;
    half _ToneScale;
    half _Specular;
    half _Cutoff;
CBUFFER_END

#endif
