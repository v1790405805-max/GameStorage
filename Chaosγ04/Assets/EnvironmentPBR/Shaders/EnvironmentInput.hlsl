#ifndef CHAOS_ENVIRONMENT_INPUT
#define CHAOS_ENVIRONMENT_INPUT
#if defined(_WORLD_DETAIL) || defined(_POLISHED)
#define _CLEARCOAT 1
#endif
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

CBUFFER_START(UnityPerMaterial)
float _ScrollSpeed, _HoloTape;
float4 _BaseMap_ST, _BaseMap_TexelSize;
half4 _BaseColor, _EmissionColor;
#ifndef CHAOS_FADE
half _Surface, _Cutoff;
#endif
half _BumpScale, _Metallic, _Smoothness, _OcclusionStrength;
half _MetalBase, _MetalGlossOffset, _SideFill;
half _OcclusionAlpha, _NeutralMetal, _MetalRoughness, _PaintRoughness;
half _RoughnessWeight, _ClearCoatMask, _ClearCoatSmoothness, _PanelStrength;
float _PanelSize, _DebugView, _DitherMode, _MetalSRGB;
CBUFFER_END

TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_RoughnessMap); SAMPLER(sampler_RoughnessMap);

// Material maps inherit the FBX's primary UV transform. Metalness is a scalar, not gloss.
void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData s)
{
    s = (SurfaceData)0;
    uv.x += frac(_Time.y * _ScrollSpeed);
    half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
    s.albedo = baseSample.rgb * _BaseColor.rgb;
#if defined(_ALPHATEST_ON)
    Alpha(baseSample.a, _BaseColor, _Cutoff);
#endif
    s.normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,uv),_BumpScale);
    half metal = SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,uv).r;
#ifndef UNITY_COLORSPACE_GAMMA
    // Recover the data value when the shared source was imported as a colour texture.
    if (_MetalSRGB > 0.5) metal = LinearToSRGB(metal);
#endif
    s.metallic = lerp(_MetalBase, _Metallic, saturate(metal));
    s.smoothness = saturate(_Smoothness + metal * _MetalGlossOffset);
    s.occlusion = lerp(1, SAMPLE_TEXTURE2D(_OcclusionMap,sampler_OcclusionMap,uv).g, _OcclusionStrength);
    s.emission = SAMPLE_TEXTURE2D(_EmissionMap,sampler_EmissionMap,uv).rgb * _EmissionColor.rgb;
#if defined(_SURFACE_TYPE_TRANSPARENT)
    s.alpha = saturate(baseSample.a * _BaseColor.a) * lerp(1.0h, 0.13h + 0.87h * baseSample.r, _HoloTape);
#else
    s.alpha = 1;
#endif
}

void ClipOccluder(float2 pixel)
{
#ifdef CHAOS_FADE
    uint2 p = (uint2)pixel;
    uint2 b = p & 1u;
    uint2 a = (p >> 1u) & 1u;
    uint i = 4u * (2u * (b.x ^ b.y) + b.y) + 2u * (a.x ^ a.y) + a.y;
    float ordered = (i + 0.5) / 16.0;
    float noise = frac(52.982 * frac(dot(floor(pixel), float2(.06711056,.00583715))));
    clip(_OcclusionAlpha - (_DitherMode > .5 ? max(noise, .0001) : ordered));
#endif
}
#endif
