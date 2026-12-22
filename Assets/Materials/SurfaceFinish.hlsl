#ifndef DEEDPLANNER_SURFACE_FINISH_INCLUDED
#define DEEDPLANNER_SURFACE_FINISH_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Texture.hlsl"

void SurfaceFinish_float(float3 Albedo, float2 UV, float2 Ddx, float2 Ddy, UnityTexture2D Mask,
    float4 Weights, float3 Primary, float3 Secondary, float3 MaterialTint, out float3 Out)
{
    Out = Albedo;
    UNITY_BRANCH if (!any(Weights > 0.0)) return;

    float3 coverage = Weights.rgb;
    UNITY_BRANCH if (Weights.w > 0.0)
        coverage = SAMPLE_TEXTURE2D_GRAD(Mask.tex, Mask.samplerstate, UV, Ddx, Ddy).rgb;

    // The secondary layer covers the primary layer wherever the two overlap.
    float primaryWeight = coverage.r * (1.0 - coverage.b);
    float3 dye = 1.0 + primaryWeight * (Primary - 1.0) + coverage.b * (Secondary - 1.0);
    float3 factor = dye * lerp(1.0, MaterialTint, coverage.g);
#ifdef UNITY_COLORSPACE_GAMMA
    Out = LinearToSRGB(SRGBToLinear(Albedo) * factor);
#else
    Out = Albedo * factor;
#endif
}

#endif
