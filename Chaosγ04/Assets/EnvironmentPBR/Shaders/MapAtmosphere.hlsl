#ifndef CHAOS_MAP_ATMOSPHERE_INCLUDED
#define CHAOS_MAP_ATMOSPHERE_INCLUDED

float4 _ChaosGrade; // exposure scale, shadow and highlight tint, aerial strength
float4 _ChaosDepth; // start, reciprocal fade length, editor Scene view, diffuse fill

// RGB holds integrated inscattering; alpha holds linear eye depth in metres.
TEXTURE2D(_MapAirBuffer);
float4 _MapAirSize, _MapAirRange, _MapAirLight;

float3 FilterAir(float2 uv, float depth)
{
    float2 p = uv * _MapAirSize.xy - .5;
    float2 f = frac(p);
    float4 sum = 0;
    [unroll] for (int y = 0; y < 2; ++y)
    [unroll] for (int x = 0; x < 2; ++x)
    {
        int2 at = int2(clamp(floor(p) + float2(x,y), 0, _MapAirSize.xy - 1));
        float4 tap = LOAD_TEXTURE2D(_MapAirBuffer, at);
        float weight = (x ? f.x : 1-f.x) * (y ? f.y : 1-f.y);
        weight *= exp2(-4 * abs(tap.a - depth));
        sum += float4(tap.rgb, 1) * weight;
    }
    return sum.rgb / max(.001, sum.a);
}

half3 LayeredAir(half3 rgb, float3 positionWS, float2 uv, float depth)
{
    float t = saturate((depth - _MapAirRange.x) * _MapAirRange.y);
    float distanceFog = smoothstep(0, 1, t) * _MapAirLight.z;
    distanceFog *= lerp(.63, 1, smoothstep(.28, .75, t));
    // Integrate an exponential density below the street, following the view ray.
    float below = max(0, _MapAirRange.w - positionWS.y);
    // Density rises from zero at street level, reaching half its limit 2 m below.
    float column = below - 2.88539 * (1 - exp2(-.5 * below));
    float lowFog = 1 - exp2(-max(column, 0) * _MapAirRange.z / max(.35, UNITY_MATRIX_V[2].y));
    float fog = 1 - (1 - distanceFog) * (1 - lowFog);
    float3 beam = FilterAir(uv, depth);
    float3 air = lerp(unity_FogColor.rgb, float3(.55,.72,.88), lowFog);
    float luma = dot(rgb, float3(.2126,.7152,.0722));
    float3 graded = lerp(rgb, luma.xxx, .25 * fog);
    return lerp(graded, air, fog) + beam * (1 - lowFog);
}

half3 MapAtmosphere(half3 radiance, half3 emission, float3 positionWS, float2 uv)
{
    // Leave perspective probe captures, other maps and unbound previews untouched.
    if (_ChaosGrade.x <= 0) return radiance;
    if (unity_OrthoParams.w < .5 && _ChaosDepth.z < .5) return radiance;

    // Keep luminous signs in HDR for the camera bloom pass.
    half3 light = max(0, radiance - emission) * _ChaosGrade.x;
    half y = dot(light, half3(.2126, .7152, .0722));
    half cool = (1 - smoothstep(.04, .42, y)) * _ChaosGrade.y;
    half warm = smoothstep(.28, 1.25, y) * _ChaosGrade.z;
    light *= 1 + (warm - cool) * half3(1, -.14, -1);

    // Compress only strong reflections before ACES, preserving RGB ratios.
    light /= 1 + .16 * max(0, y - 1.25);
    float depth = -TransformWorldToView(positionWS).z;
    if (_MapAirSize.x > 0) return LayeredAir(light + emission, positionWS, uv, depth);
    half haze = smoothstep(0, 1, (depth - _ChaosDepth.x) * _ChaosDepth.y);
    return lerp(light + emission, unity_FogColor.rgb, haze * _ChaosGrade.w);
}
#endif
