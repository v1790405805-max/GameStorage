using UnityEngine;

namespace Chaos.EnvironmentPBR
{
    [CreateAssetMenu(menuName = "环境 PBR/光照预设")]
    public sealed class EnvironmentLightingProfile : ScriptableObject
    {
#if UNITY_EDITOR
        // Validation can run on the import thread. Only signal the main-thread editor update.
        [System.NonSerialized] int revision;
        public int Revision => System.Threading.Volatile.Read(ref revision);
        void OnValidate() => System.Threading.Interlocked.Increment(ref revision);
#endif

        [Header("太阳与天空")]
        public Material sky;
        [Range(0, 90)] public float elevation = 28;
        [Range(-180, 180)] public float azimuth = -55;
        public Color sunlight = Color.white;
        [Min(0)] public float intensity = 1.5f;
        [Range(0, 1)] public float shadowStrength = .9f;
        public Color skyFill, horizonFill, groundFill;
        public Color haze = Color.white;
        [Header("环境调色与远景（正交相机）")]
        [Range(-1, 1)] public float exposureEV;
        [Tooltip("环境漫反射补光，保留接触遮蔽与金属反射")]
        [Range(0, 1)] public float diffuseFill;
        [Range(0, .2f)] public float coolShadows;
        [Range(0, .2f)] public float warmLights;
        [Range(0, .5f)] public float aerialStrength;
        [Min(0)] public float aerialStart = 38;
        [Min(1)] public float aerialRange = 28;
        [Header("Map001 分层空气与体积光")]
        public bool useAtmosphere;
        [Range(0, 16)] public float focusLead = 7;
        [Range(5, 50)] public float focusRange = 24;
        [Range(0, .3f)] public float lowFog = .08f;
        [Range(0, .015f)] public float shaftStrength = .003f;
        [Header("静态 HDR 反射")]
        public Cubemap street;
        public Cubemap platform;
        public Cubemap landing;
        [Range(0, 2)] public float reflection = 1;
        [Header("六方向烘焙间接光")]
        public Texture3D indirect;
        [Range(0,1)] public float indirectWeight = .78f;
        [HideInInspector] public Vector3 probeOrigin;
        [HideInInspector] public float spacing;
    }
}


