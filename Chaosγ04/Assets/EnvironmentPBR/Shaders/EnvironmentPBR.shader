Shader "Chaos/Environment/PBR"
{
    Properties
    {
        [Enum(Opaque,0,Transparent,1)] _Surface("Surface Type（表面类型）", Float) = 0
        [ToggleUI] _AlphaClip("Alpha Clipping（透明裁剪）", Float) = 0
        _Cutoff("Threshold（裁剪阈值）", Range(0,1)) = 0.5
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite("Depth Write", Float) = 1

        [ToggleUI] _HoloTape("Holographic tape", Float) = 0
        _ScrollSpeed("Scroll Speed (cycles/sec)", Float) = 0
        [MainTexture] _BaseMap("基础颜色贴图", 2D) = "white" {}
        [MainColor] _BaseColor("基础颜色", Color) = (1,1,1,1)
        [Normal][NoScaleOffset] _BumpMap("法线贴图", 2D) = "bump" {}
        _BumpScale("法线强度", Range(0,2)) = 1
        [NoScaleOffset] _MetallicGlossMap("金属度 (R)", 2D) = "white" {}
        _MetalBase("基础金属度", Range(0,1)) = 0
        _MetalGlossOffset("金属贴图区域光滑度偏移", Range(-.5,.5)) = 0
        _Metallic("金属度倍率", Range(0,1)) = 0
        [ToggleUI] _MetalSRGB("还原 sRGB 金属度数据", Float) = 0
        _Smoothness("基础光滑度", Range(0,1)) = .4
        [NoScaleOffset] _OcclusionMap("环境遮蔽 (G)", 2D) = "white" {}
        _OcclusionStrength("遮蔽强度", Range(0,1)) = 1
        _SideFill("侧面与背光补光", Range(0,1)) = 0
        [NoScaleOffset] _EmissionMap("自发光贴图", 2D) = "white" {}
        [HDR] _EmissionColor("自发光颜色", Color) = (0,0,0,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("剔除面", Float) = 2

        [Space(12)][Toggle(_WORLD_DETAIL)] _WorldDetail("精密表面分区", Float) = 0
        _NeutralMetal("中性色区域金属度", Range(0,1)) = 0
        _MetalRoughness("金属粗糙度", Range(.05,1)) = .32
        _PaintRoughness("彩色涂层粗糙度", Range(.05,1)) = .28
        [NoScaleOffset] _RoughnessMap("粗糙度图 (R，线性)", 2D) = "gray" {}
        _RoughnessWeight("粗糙度图权重", Range(0,1)) = 0
        [Toggle(_POLISHED)] _Polished("独立抛光层", Float) = 0
        _ClearCoatMask("透明保护漆", Range(0,1)) = 0
        _ClearCoatSmoothness("保护漆光滑度", Range(0,1)) = .82
        _PanelStrength("地面嵌条与倒角", Range(0,1)) = 0
        _PanelSize("板块尺寸 (米)", Range(.5,5)) = 2

        [Space(12)][Enum(Chaos.EnvironmentPBR.DebugChannel)] _DebugView("调试预览", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]
        ZWrite On
        HLSLINCLUDE

        #include "EnvironmentInput.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_SrcBlend] [_DstBlend], One [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma shader_feature_local _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment EnvironmentColor
            #pragma shader_feature_local_fragment _WORLD_DETAIL
            #pragma shader_feature_local_fragment _POLISHED
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "EnvironmentForward.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment EnvironmentNormals
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _WORLD_DETAIL
            #pragma shader_feature_local_fragment _POLISHED
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "EnvironmentForward.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "Meta"
            Tags { "LightMode"="Meta" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex UniversalVertexMeta
            #pragma fragment UniversalFragmentMetaLit
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitMetaPass.hlsl"
            ENDHLSL
        }
    }
    CustomEditor "Chaos.EnvironmentPBR.EnvironmentPBRGUI"
}
