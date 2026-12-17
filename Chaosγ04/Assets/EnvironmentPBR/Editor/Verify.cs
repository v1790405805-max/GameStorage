using System;
using UnityEditor;
using UnityEngine;

namespace Chaos.EnvironmentPBR
{
    public static class Verify
    {
        [MenuItem("Tools/环境 PBR/验证材质和着色器")]
        public static void Run()
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear)
                throw new Exception("请在 Map001 使用的 Linear 色彩空间验证金属度转换。");
            Debug.Log($"Environment PBR: {QualitySettings.activeColorSpace}, {SystemInfo.graphicsDeviceType}");
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/EnvironmentPBR/Materials" }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (!mat || !mat.shader || !mat.shader.isSupported)
                    throw new Exception("不支持的材质 " + guid);
                foreach (string slot in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap" })
                    Debug.Log($"{mat.name} {slot} = {mat.GetTexture(slot)}");
                var variant = new Material(mat);
                try
                {
                    foreach (bool detail in new[] { true, false })
                    {
                        if (detail) variant.EnableKeyword("_WORLD_DETAIL");
                        else variant.DisableKeyword("_WORLD_DETAIL");
                        for (int pass = 0; pass < variant.passCount; pass++)
                            ShaderUtil.CompilePass(variant, pass, true);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(variant); }
                foreach (var msg in ShaderUtil.GetShaderMessages(mat.shader))
                    Debug.Log($"{mat.shader.name} {msg.severity} {msg.file}:{msg.line} {msg.message}");
                if (ShaderUtil.ShaderHasError(mat.shader)) throw new Exception(mat.shader.name);
                count++;
            }
            if (count == 0) throw new Exception("未找到环境材质");
            Debug.Log($"Environment PBR verified: {count}");
        }
    }
}
