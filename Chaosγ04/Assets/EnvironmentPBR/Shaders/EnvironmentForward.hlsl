#define _NORMALMAP 1
#ifdef CHAOS_FADE
#define _Surface 0.0
#endif
#include "MapSoftShadows.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

#include "MapIndirect.hlsl"
#include "MapAtmosphere.hlsl"

void ReadSurface(Varyings v, out SurfaceData s, out InputData data)
{
    ClipOccluder(v.positionCS.xy);
    InitializeStandardLitSurfaceData(v.uv, s);
    InitializeInputData(v, s.normalTS, data);
#ifdef _WORLD_DETAIL
    // Retain the mapped metal. Infer exposed trim only on neutral, non-emissive areas.
    half peak = max(s.albedo.r, max(s.albedo.g, s.albedo.b));
    half low = min(s.albedo.r, min(s.albedo.g, s.albedo.b));
    half paint = smoothstep(.18, .56, (peak - low) / max(.015, peak));
    half neutral = (1 - paint) * (1 - saturate(dot(s.emission, half3(.3,.6,.1))));
    s.metallic = max(s.metallic, _NeutralMetal * neutral);
    half rough = lerp(1 - s.smoothness, _PaintRoughness, paint);
    rough = lerp(rough, _MetalRoughness, s.metallic);
    s.clearCoatMask = _ClearCoatMask * (1 - s.metallic);
    s.clearCoatSmoothness = _ClearCoatSmoothness;

    // Narrow machined inserts on horizontal panels. Preserve the original painted markings.
    if (_PanelStrength > 0)
    {
        float2 p = GetAbsolutePositionWS(v.positionWS).xz;
        float2 period = max(.5, _PanelSize) * float2(1.5, 1);
        float2 offset = (frac(p / period + .5) - .5) * period;
        float2 width = max(fwidth(p), .0001);
        float2 edge = 1 - smoothstep(.018 - width * .5, .018 + width * .5, abs(offset));
        float mask = _PanelStrength * neutral * saturate((v.normalWS.y - .85) * 7);
        float insert = max(edge.x,edge.y) * mask;
        s.metallic = lerp(s.metallic, .92, insert);
        rough = lerp(rough, .21, insert);
        s.clearCoatMask *= 1 - insert;
        float2 bevel = sign(offset) * edge * (1 - edge) * mask;
        data.normalWS = normalize(data.normalWS + float3(bevel.x,0,bevel.y));
    }
    half mapped = SAMPLE_TEXTURE2D(_RoughnessMap,sampler_RoughnessMap,v.uv).r;
    s.smoothness = 1 - saturate(lerp(rough,mapped,_RoughnessWeight));
#elif defined(_POLISHED)
    s.clearCoatMask = _ClearCoatMask * (1 - s.metallic);
    s.clearCoatSmoothness = _ClearCoatSmoothness;
#endif
}

half4 EnvironmentColor(Varyings v) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    SurfaceData s;
    InputData data;
    ReadSurface(v,s,data);
    if (_DebugView > .5)
    {
        if (_DebugView < 1.5) return half4(s.albedo,s.alpha);
        if (_DebugView < 2.5) return half4(data.normalWS * .5 + .5,s.alpha);
        if (_DebugView < 3.5) return half4(s.metallic.xxx,s.alpha);
        if (_DebugView < 4.5) return half4(s.smoothness.xxx,s.alpha);
        if (_DebugView < 5.5) return half4(s.occlusion.xxx,s.alpha);
        return half4(s.emission,s.alpha);
    }
    InitializeBakedGIData(v,data);
    data.bakedGI = MapIndirect(data.positionWS,data.normalWS,data.bakedGI);
    // Add diffuse bounce before URP applies material response and ambient occlusion.
    // Exclude perspective reflection captures to avoid baking this fill into the probes.
    if (_ChaosGrade.x > 0 && (unity_OrthoParams.w > .5 || _ChaosDepth.z > .5))
    {
        half sky = saturate(data.normalWS.y * .5h + .5h);
        half reflectance = dot(s.albedo, half3(.2126h, .7152h, .0722h));
        half headroom = 1 - .9h * smoothstep(.32h, .72h, reflectance);
        data.bakedGI += _ChaosDepth.w * headroom * lerp(.42h, 1.0h, sky) * half3(1.0h, .985h, .95h);
        // Scale local bounce without flattening its colour or the contrast between locations.
        if (_SideFill > 0.0h)
        {
            half indirect = dot(data.bakedGI, half3(.2126h, .7152h, .0722h));
            half side = 1.0h - saturate(data.normalWS.y);
            half gain = (.5h / max(.5h, indirect)) * (1.0h - smoothstep(.5h, 1.6h, indirect));
            // Only near-black areas need a small neutral fill. Limit added light on bright panels.
            half3 bounce = data.bakedGI + max(.1h - indirect, 0.0h);
            data.bakedGI += bounce * (_SideFill * side * gain);
        }
    }
    half3 rgb = UniversalFragmentPBR(data,s).rgb;
    rgb = MapAtmosphere(rgb, s.emission, data.positionWS, data.normalizedScreenSpaceUV);
    if (_MapAirSize.x > 0) return half4(rgb, s.alpha);
    return half4(MixFog(rgb,data.fogCoord),s.alpha);
}

half4 EnvironmentNormals(Varyings v) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
    SurfaceData s;
    InputData data;
    ReadSurface(v,s,data);
#ifdef _GBUFFER_NORMALS_OCT
    float2 oct = PackNormalOctQuadEncode(data.normalWS);
    return half4(PackFloat2To888(saturate(oct * .5 + .5)),0);
#else
    return half4(data.normalWS,0);
#endif
}
