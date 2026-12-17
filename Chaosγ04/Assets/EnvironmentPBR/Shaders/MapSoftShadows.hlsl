#ifndef CHAOS_SOFT_SHADOWS_INCLUDED
#define CHAOS_SOFT_SHADOWS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Map001's PC renderer uses a 2x2 atlas. Other cameras retain URP sampling.
#if defined(SHADER_STAGE_FRAGMENT) && defined(_MAIN_LIGHT_SHADOWS_CASCADE) && defined(MAIN_LIGHT_CALCULATE_SHADOWS) && defined(SHADER_API_D3D11)
float4 _ChaosPenumbra; // angular slope, maximum radius in metres

float2 ChaosDisk(float index, float count)
{
    float angle = index * 2.39996323;
    return float2(cos(angle), sin(angle)) * sqrt((index + .5) / count);
}

half ChaosMainShadow(float4 coord, float3 positionWS, half4 mask, half4 channels)
{
    float3 dx = ddx(positionWS), dy = ddy(positionWS);
    if (_ChaosPenumbra.x <= 0 || _MainLightShadowParams.y <= 0)
        return MainLightShadow(coord, positionWS, mask, channels);

    uint cascade = (uint)ComputeCascadeIndex(positionWS);
    if (cascade >= 4 || BEYOND_SHADOW_FAR(coord)) return MainLightShadow(coord, positionWS, mask, channels);

    float3x3 projection = (float3x3)_MainLightWorldToShadow[cascade];
    float uvPerMetre = length(projection[0]);
    float depthPerMetre = length(projection[2]);
    float texel = _MainLightShadowmapSize.x;
    float2 lo = float2(cascade & 1u, cascade >> 1u) * .5 + texel;
    float2 hi = lo + .5 - 2 * texel;

    // The receiver plane moves in depth across a wide filter, even on flat roads.
    float3 plane = cross(mul(projection, dx), mul(projection, dy));
    float2 slope = abs(plane.z) > 1e-12 ? -plane.xy / plane.z : 0;
    // Highly grazing surfaces have an ill-conditioned receiver plane.
    if (length(slope) * uvPerMetre > 8 * depthPerMetre)
        return MainLightShadow(coord, positionWS, mask, channels);
    float search = _ChaosPenumbra.y * uvPerMetre;
    float distanceSum = 0, blockers = 0;
    #if UNITY_REVERSED_Z
        const float towardLight = 1;
    #else
        const float towardLight = -1;
    #endif
    [unroll] for (int i = 0; i < 16; ++i)
    {
        // Concentrate some taps near the receiver to retain thin contact shadows.
        float2 offset = ChaosDisk(i, 16) * (search * sqrt(i / 15.0));
        int2 pixel = int2(clamp(coord.xy + offset, lo, hi) * _MainLightShadowmapSize.zw);
        float z = LOAD_TEXTURE2D(_MainLightShadowmapTexture, pixel).r;
        float2 delta = (pixel + .5) * texel - coord.xy;
        float gap = (z - coord.z - dot(slope, delta)) * towardLight;
        if (gap > .012 * depthPerMetre)
        {
            distanceSum += gap;
            blockers += 1;
        }
    }

    half visibility = 1;
    [branch] if (blockers > 0)
    {
        float separation = distanceSum / (blockers * depthPerMetre);
        float radius = max(1.5 * texel, min(search, separation * _ChaosPenumbra.x * uvPerMetre));
        float sum = 0;
        [unroll] for (int j = 0; j < 48; ++j)
        {
            float2 uv = clamp(coord.xy + ChaosDisk(j, 48) * radius, lo, hi);
            float z = coord.z + dot(slope, uv - coord.xy);
            sum += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(uv, z));
        }
        visibility = sum / 48;
    }
    half4 params = GetMainLightShadowParams();
    half baked = 1;
    #ifdef CALCULATE_BAKED_SHADOWS
        baked = BakedShadow(mask, channels, params);
    #endif
    return MixRealtimeAndBakedShadows(LerpWhiteTo(visibility, params.x), baked, GetMainLightShadowFade(positionWS));
}

// Intercept only the main light in this environment forward pass.
#define MainLightShadow ChaosMainShadow
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
#undef MainLightShadow
#endif
#endif
