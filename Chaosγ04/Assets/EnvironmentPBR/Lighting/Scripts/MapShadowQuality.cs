using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Chaos.EnvironmentPBR
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(UniversalAdditionalCameraData))]
    public sealed class MapShadowQuality : MonoBehaviour
    {
        public UniversalRenderPipelineAsset pcPipeline;
        [Min(1)] public int rendererIndex = 1;
        public Light mainLight;

        [Header("环境软阴影")]
        [Tooltip("每米遮挡距离增加的半影半径。设为 0 恢复 URP 过滤。")]
        [Range(0, .35f)] public float penumbraSlope = .12f;
        [Range(.1f, 1.2f)] public float maxPenumbra = .48f;

        static readonly int Penumbra = Shader.PropertyToID("_ChaosPenumbra");
        Vector4 previousPenumbra;
        Camera target;
        UniversalAdditionalCameraData data;
        UniversalAdditionalLightData lightData;
        UniversalRenderPipelineAsset active;
        bool selected;
        int resolution;
        Vector3 splits;
        float bias, normalBias;
        bool usePipeline;

        void OnEnable()
        {
            target = GetComponent<Camera>();
            data = GetComponent<UniversalAdditionalCameraData>();
            RenderPipelineManager.beginContextRendering += SelectRenderer;
            RenderPipelineManager.endContextRendering += ResetRenderer;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginContextRendering -= SelectRenderer;
            RenderPipelineManager.endContextRendering -= ResetRenderer;
            ResetRenderer(default, null);
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            Restore();
        }

        // URP chooses the stack's frame data before beginCameraRendering.
        void SelectRenderer(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!selected && pcPipeline && GraphicsSettings.currentRenderPipeline == pcPipeline &&
                cameras.Contains(target) && data.scriptableRenderer == pcPipeline.GetRenderer(-1))
            {
                data.SetRenderer(rendererIndex);
                selected = true;
            }
        }

        void ResetRenderer(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (selected && data)
                data.SetRenderer(-1);
            selected = false;
        }

        void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (camera != target || !pcPipeline || GraphicsSettings.currentRenderPipeline != pcPipeline ||
                !mainLight || !mainLight.TryGetComponent(out UniversalAdditionalLightData additional))
                return;

            if (active || !selected)
                return;

            active = pcPipeline;
            previousPenumbra = Shader.GetGlobalVector(Penumbra);
            if (active.shadowCascadeCount == 4)
                Shader.SetGlobalVector(Penumbra, new Vector4(penumbraSlope, maxPenumbra, 0, 0));
            resolution = active.mainLightShadowmapResolution;
            splits = active.cascade4Split;
            lightData = additional;
            usePipeline = lightData.usePipelineSettings;
            bias = mainLight.shadowBias;
            normalBias = mainLight.shadowNormalBias;

            active.mainLightShadowmapResolution = 4096;
            // Map001's orthographic play area sits near the far end of the 50 m shadow range.
            if (active.shadowCascadeCount == 4)
                active.cascade4Split = new Vector3(.42f, .60f, .78f);
            lightData.usePipelineSettings = false;
            mainLight.shadowBias = .26f;
            mainLight.shadowNormalBias = .32f;
        }

        void End(ScriptableRenderContext context, Camera camera)
        {
            if (camera == target)
                Restore();
        }

        void Restore()
        {
            if (!active)
                return;

            Shader.SetGlobalVector(Penumbra, previousPenumbra);
            active.mainLightShadowmapResolution = resolution;
            active.cascade4Split = splits;
            if (lightData)
                lightData.usePipelineSettings = usePipeline;
            if (mainLight)
            {
                mainLight.shadowBias = bias;
                mainLight.shadowNormalBias = normalBias;
            }
            active = null;
        }
    }
}
