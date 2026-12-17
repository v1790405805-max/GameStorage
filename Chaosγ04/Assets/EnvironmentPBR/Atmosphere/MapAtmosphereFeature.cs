using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;

namespace Chaos.EnvironmentPBR
{
    public sealed class MapAtmosphereFeature : ScriptableRendererFeature
    {
        [SerializeField] Shader scatteringShader;
        [SerializeField, Range(8, 48)] int steps = 32;
        [SerializeField] float streetHeight = .81f;
        Material material;
        AtmospherePass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            material = null;
            if (!scatteringShader || !scatteringShader.isSupported) return;
            material = CoreUtils.CreateEngineMaterial(scatteringShader);
            pass = new AtmospherePass();
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var cam = renderingData.cameraData.camera;
            if (!material || cam.stereoEnabled || !cam.orthographic || cam.cameraType != CameraType.Game ||
                renderingData.cameraData.renderType != CameraRenderType.Base ||
                !cam.TryGetComponent<MapShadowQuality>(out var quality) || !quality.isActiveAndEnabled ||
                !quality.mainLight || !quality.mainLight.TryGetComponent<EnvironmentLightingController>(out var controller) ||
                !controller.isActiveAndEnabled || !controller.Selected || !controller.Selected.useAtmosphere)
                return;

            var p = controller.Selected;
            // The centre ray intersects the lower street at the combat focus.
            float focus = (cam.transform.position.y - streetHeight) / Mathf.Max(.1f, -cam.transform.forward.y);
            pass.material = material;
            pass.range = new Vector4(focus - p.focusLead, 1f / Mathf.Max(1, p.focusRange), p.lowFog, streetHeight);
            pass.light = new Vector4(p.shaftStrength, Mathf.Clamp(steps, 8, 48), p.aerialStrength, 0);
            renderer.EnqueuePass(pass);
        }

        sealed class AtmospherePass : ScriptableRenderPass
        {
            static readonly int Buffer = Shader.PropertyToID("_MapAirBuffer");
            static readonly int Range = Shader.PropertyToID("_MapAirRange");
            static readonly int Light = Shader.PropertyToID("_MapAirLight");
            static readonly int Size = Shader.PropertyToID("_MapAirSize");
            public Material material;
            public Vector4 range, light;

            public AtmospherePass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            sealed class Data
            {
                public Material material;
                public Vector4 range, light, size;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var depth = resources.cameraDepthTexture;
                var shadows = resources.mainShadowsTexture;
                if (!depth.IsValid() || !shadows.IsValid()) return;

                if (light.x <= 0 && light.z <= 0 && range.z <= 0) return;
                var desc = graph.GetTextureDesc(depth);
                int w = (desc.width + 1) / 2, h = (desc.height + 1) / 2;
                var target = graph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "Map001 Scattering and Depth",
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    clearBuffer = false
                });
                using var builder = graph.AddRasterRenderPass<Data>("Map001 Sun Scattering", out var data);
                data.material = material;
                data.range = range;
                data.light = light;
                data.size = new Vector4(w, h, 1f / w, 1f / h);
                builder.UseTexture(depth);
                builder.UseTexture(shadows);
                builder.SetRenderAttachment(target, 0, AccessFlags.Write);
                builder.SetGlobalTextureAfterPass(target, Buffer);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalVector(Range, d.range);
                    ctx.cmd.SetGlobalVector(Light, d.light);
                    ctx.cmd.SetGlobalVector(Size, d.size);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3);
                });
            }

            public override void OnCameraCleanup(CommandBuffer cmd)
            {
                cmd.SetGlobalVector(Size, Vector4.zero);
            }
        }
    }
}
