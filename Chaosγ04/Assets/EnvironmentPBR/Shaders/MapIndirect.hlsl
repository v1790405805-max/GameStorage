#ifndef CHAOS_MAP_GI_INCLUDED
#define CHAOS_MAP_GI_INCLUDED
TEXTURE3D(_ChaosIndirect);
SAMPLER(sampler_ChaosIndirect);
float4 _ChaosOriginStep; // first cell centre, inverse spacing
float4 _ChaosGrid;       // logical dimensions, blend weight

half3 MapIndirect(float3 positionWS, half3 normalWS, half3 fallback)
{
    if (_ChaosGrid.w <= 0) return fallback;
    float3 n = normalize(normalWS);
    float3 q = (GetAbsolutePositionWS(positionWS) - _ChaosOriginStep.xyz) * _ChaosOriginStep.w + n * .42;
    float3 border = min(q, _ChaosGrid.xyz - 1 - q);
    float weight = saturate(min(border.x,min(border.y,border.z)) * .5) * _ChaosGrid.w;
    if (weight <= 0) return fallback;

    // Six adjacent slabs (+X,-X,+Y,-Y,+Z,-Z). Only three contribute per normal.
    float3 uv = (q + .5) / _ChaosGrid.xyz;
    float3 face = float3(0,2,4) + step(n,0);
    float3 x = (face + uv.x) / 6;
    float3 w = n*n;
    float4 sum = SAMPLE_TEXTURE3D_LOD(_ChaosIndirect,sampler_ChaosIndirect,float3(x.x,uv.yz),0)*w.x
               + SAMPLE_TEXTURE3D_LOD(_ChaosIndirect,sampler_ChaosIndirect,float3(x.y,uv.yz),0)*w.y
               + SAMPLE_TEXTURE3D_LOD(_ChaosIndirect,sampler_ChaosIndirect,float3(x.z,uv.yz),0)*w.z;
    // Invalid cells inside solids store zero. Renormalize the remaining interpolation weights.
    return lerp(fallback,sum.rgb / max(.001,sum.a),weight * smoothstep(.01,.28,sum.a));
}
#endif
