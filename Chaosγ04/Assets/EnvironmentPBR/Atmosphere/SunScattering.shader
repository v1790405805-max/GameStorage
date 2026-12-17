Shader "Hidden/Chaos/Map001/SunScattering"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float4 _MapAirRange, _MapAirLight, _MapAirSize;

            float4 Vert(uint id : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(id);
            }

            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                float2 uv = pixel.xy * _MapAirSize.zw;
                float raw = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 surface = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float depth = -TransformWorldToView(surface).z;
                float3 ray = -UNITY_MATRIX_V[2].xyz;
                // Orthographic pixels have different origins but parallel directions.
                float start = max(0, _MapAirRange.x - 4);
                float span = clamp(depth - start, 0, 32);
                int count = (int)_MapAirLight.y;
                float stepLength = span / count;
                float sunlight = 0;
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                if (span > 0 && depth < _ProjectionParams.z - .1)
                {
                    float jitter = InterleavedGradientNoise(pixel.xy, 0);
                    float3 pos = surface - ray * (depth - start - jitter * stepLength);
                    [loop] for (int i = 0; i < count; ++i)
                    {
                        float3 sc = TransformWorldToShadowCoord(pos).xyz;
                        if (sc.z > 0 && sc.z < 1)
                            sunlight += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, sc);
                        pos += ray * stepLength;
                    }
                }
                #endif
                float phase = .7 + 1.8 * pow(saturate(dot(ray, _MainLightPosition.xyz)), 4);
                float3 beam = sunlight * stepLength * phase * _MapAirLight.x
                    * _MainLightColor.rgb * float3(1, .87, .69);
                return float4(beam, depth);
            }
            ENDHLSL
        }
    }
}
