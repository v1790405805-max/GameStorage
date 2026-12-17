using UnityEngine;
using UnityEditor;

namespace Chaos.EnvironmentPBR
{
    public enum DebugChannel { 最终, 基础色, 世界法线, 金属度, 光滑度, 遮蔽, 自发光 }

    // Only scene instances are changed. Reuse the same variant for repeated slots.
    internal static class MaterialMigration
    {
        const string Folder = "Assets/EnvironmentPBR/Materials/";
        const string Normal = "Chaos/Environment/PBR";
        const string Fade = Normal + " Fade";

        [MenuItem("Tools/环境 PBR/选择对象及子级/转换为普通 PBR")]
        static void ConvertNormal() => Convert(false);

        [MenuItem("Tools/环境 PBR/选择对象及子级/转换为遮挡虚化 PBR")]
        static void ConvertFade() => Convert(true);

        static void Convert(bool fade)
        {
            var shader = Shader.Find(fade ? Fade : Normal);
            if (!shader || Application.isPlaying) return;
            int changed = 0;
            foreach (var root in Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.Editable))
            {
                if (!root.gameObject.scene.IsValid() || EditorUtility.IsPersistent(root)) continue;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var slots = renderer.sharedMaterials;
                    bool dirty = false;
                    for (int i = 0; i < slots.Length; ++i)
                    {
                        var src = slots[i];
                        if (!src || src.shader == shader) continue;
                        bool lit = src.shader.name == "Universal Render Pipeline/Lit";
                        if (!lit && src.shader.name != Normal && src.shader.name != Fade) continue;
                        if (lit && (src.GetFloat("_Surface") != 0 || src.GetFloat("_AlphaClip") != 0 ||
                            src.GetFloat("_WorkflowMode") != 1 || src.renderQueue >= 3000)) continue;
                        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(src, out string guid, out long id)) continue;

                        string path = Folder + src.name + "_" + guid.Substring(0, 8) + "_" + id +
                            (fade ? "_Fade.mat" : "_PBR.mat");
                        var dst = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!dst)
                        {
                            dst = new Material(shader);
                            dst.CopyMatchingPropertiesFromMaterial(src);
                            if (lit)
                            {
                                dst.SetFloat("_WorldDetail", 1);
                                var metal = src.GetTexture("_MetallicGlossMap");
                                if (metal)
                                {
                                    dst.SetFloat("_Metallic", 1);
                                    dst.SetFloat("_MetalSRGB", metal.isDataSRGB ? 1 : 0);
                                }
                            }
                            if (dst.GetFloat("_WorldDetail") > .5f) dst.EnableKeyword("_WORLD_DETAIL");
                            if (dst.GetFloat("_Polished") > .5f) dst.EnableKeyword("_POLISHED");
                            AssetDatabase.CreateAsset(dst, path);
                        }
                        slots[i] = dst;
                        dirty = true;
                    }
                    if (!dirty) continue;
                    Undo.RecordObject(renderer, "环境 PBR 材质转换");
                    renderer.sharedMaterials = slots;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    ++changed;
                }
            }
            Debug.Log($"已更新 {changed} 个渲染器。透明和裁剪材质保持原样。");
        }
    }
}
