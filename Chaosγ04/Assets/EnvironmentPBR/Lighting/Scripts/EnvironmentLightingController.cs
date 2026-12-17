using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Chaos.EnvironmentPBR
{
    [ExecuteAlways, RequireComponent(typeof(Light)), DisallowMultipleComponent]
    public sealed class EnvironmentLightingController : MonoBehaviour
    {
        public enum TimeOfDay { 晴朗都市, 下午斜阳, 黄昏都市 }
        public TimeOfDay preset = TimeOfDay.下午斜阳;
        public EnvironmentLightingProfile clearDay, afternoon, sunset;
        public ReflectionProbe street, platform, landing;

        public EnvironmentLightingProfile Selected => preset == TimeOfDay.晴朗都市 ? clearDay :
            preset == TimeOfDay.黄昏都市 ? sunset : afternoon;

        void OnEnable()
        {
            SceneManager.activeSceneChanged += SceneChanged;
#if UNITY_EDITOR
            RememberProfile();
            UnityEditor.EditorApplication.update += SyncEditorProfile;
            RenderPipelineManager.beginCameraRendering += RefreshEditorGrade;
#endif
            SceneChanged(default, SceneManager.GetActiveScene());
        }

        static EnvironmentLightingController owner;

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= SyncEditorProfile;
            RenderPipelineManager.beginCameraRendering -= RefreshEditorGrade;
#endif
            ReleaseVolume();
        }

        void ReleaseVolume()
        {
            if (owner != this) return;
            Shader.SetGlobalVector("_ChaosGrid", Vector4.zero);
            Shader.SetGlobalTexture("_ChaosIndirect", null);
            Shader.SetGlobalVector("_ChaosGrade", Vector4.zero);
            owner = null;
        }

        void SceneChanged(Scene before, Scene after)
        {
            if (after != gameObject.scene) ReleaseVolume();
            else if (Application.IsPlaying(gameObject)) Apply();
            else BindVolume(Selected);
        }

#if UNITY_EDITOR
        EnvironmentLightingProfile observed;
        int revision;

        void RememberProfile()
        {
            observed = Selected;
            revision = observed ? observed.Revision : 0;
        }

        void SyncEditorProfile()
        {
            if (UnityEditor.EditorApplication.isUpdating || UnityEditor.EditorApplication.isCompiling ||
                gameObject.scene != SceneManager.GetActiveScene()) return;
            var p = Selected;
            if (!p || !p.sky || (observed == p && revision == p.Revision)) return;

            Apply();
            if (!Application.IsPlaying(gameObject))
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }

        // Camera-specific uniforms only. Never change scene lights during rendering.
        void RefreshEditorGrade(ScriptableRenderContext context, Camera camera)
        {
            if (gameObject.scene != SceneManager.GetActiveScene()) return;
            var profile = Selected;
            if (!profile) return;
            if (owner != this) BindVolume(profile);
            if (owner == this) BindGrade(profile, camera.cameraType == CameraType.SceneView);
        }
#endif

        static void BindGrade(EnvironmentLightingProfile profile, bool sceneView)
        {
            Shader.SetGlobalVector("_ChaosGrade", new Vector4(Mathf.Pow(2, profile.exposureEV),
                profile.coolShadows, profile.warmLights, profile.aerialStrength));
            Shader.SetGlobalVector("_ChaosDepth", new Vector4(profile.aerialStart,
                1f / Mathf.Max(1f, profile.aerialRange), sceneView ? 1f : 0f, profile.diffuseFill));
        }

        void BindVolume(EnvironmentLightingProfile profile)
        {
            if (!isActiveAndEnabled || !profile)
            {
                ReleaseVolume();
                return;
            }
            owner = this;
            BindGrade(profile, false);
            if (!profile.indirect || profile.spacing <= 0)
            {
                Shader.SetGlobalVector("_ChaosGrid", Vector4.zero);
                Shader.SetGlobalTexture("_ChaosIndirect", null);
                return;
            }
            Texture3D field = profile.indirect;
            Vector3 o = profile.probeOrigin;
            Shader.SetGlobalTexture("_ChaosIndirect", field);
            Shader.SetGlobalVector("_ChaosOriginStep", new Vector4(o.x, o.y, o.z, 1 / profile.spacing));
            Shader.SetGlobalVector("_ChaosGrid", new Vector4(field.width / 6, field.height, field.depth, profile.indirectWeight));
        }

        public void Select(TimeOfDay value)
        {
            preset = value;
            Apply();
        }

        [ContextMenu("应用当前光照预设")]
        public void Apply()
        {
            var p = Selected;
            if (!p || !p.sky || gameObject.scene != SceneManager.GetActiveScene()) return;
#if UNITY_EDITOR
            RememberProfile();
#endif
            Light sun = GetComponent<Light>();
            transform.rotation = Quaternion.Euler(p.elevation, p.azimuth, 0);
            sun.color = p.sunlight;
            sun.intensity = p.intensity;
            sun.shadowStrength = p.shadowStrength;
            RenderSettings.sun = sun;
            RenderSettings.skybox = p.sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.skyFill;
            RenderSettings.ambientEquatorColor = p.horizonFill;
            RenderSettings.ambientGroundColor = p.groundFill;
            RenderSettings.fogColor = p.haze;
            RenderSettings.reflectionIntensity = p.reflection;
            SetProbe(street, p.street);
            SetProbe(platform, p.platform);
            SetProbe(landing, p.landing);
            BindVolume(p);
            DynamicGI.UpdateEnvironment();
        }

        static void SetProbe(ReflectionProbe probe, Cubemap map)
        {
            if (!probe || !map) return;
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = map;
        }
    }
}

