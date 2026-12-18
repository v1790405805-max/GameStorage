using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Chaos.EnvironmentPBR
{
    public sealed class EnvironmentPBRGUI : ShaderGUI
    {
        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            base.AssignNewShaderToMaterial(material, oldShader, newShader);
            ValidateMaterial(material);
        }

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            var surface = FindProperty("_Surface", properties);
            var clipping = FindProperty("_AlphaClip", properties);
            EditorGUI.BeginChangeCheck();
            editor.ShaderProperty(surface, surface.displayName);
            editor.ShaderProperty(clipping, clipping.displayName);
            if (EditorGUI.EndChangeCheck())
                foreach (Material material in editor.targets)
                    ValidateMaterial(material);

            if (clipping.hasMixedValue || clipping.floatValue > .5f)
            {
                var cutoff = FindProperty("_Cutoff", properties);
                editor.ShaderProperty(cutoff, cutoff.displayName);
            }
            if (surface.floatValue > .5f || clipping.floatValue > .5f)
                EditorGUILayout.HelpBox("透明度 = 基础颜色贴图 A × 基础颜色 A。透明模式不写入深度，也不投射阴影。", MessageType.Info);

            foreach (var property in properties)
            {
                if (property.name == "_Surface" || property.name == "_AlphaClip" || property.name == "_Cutoff" ||
                    (property.propertyFlags & ShaderPropertyFlags.HideInInspector) != 0) continue;
                editor.ShaderProperty(property, property.displayName);
            }
            editor.EnableInstancingField();
            editor.DoubleSidedGIField();
        }

        public override void ValidateMaterial(Material material)
        {
            bool transparent = material.GetFloat("_Surface") > .5f;
            bool clip = material.GetFloat("_AlphaClip") > .5f;
            CoreUtils.SetKeyword(material, "_SURFACE_TYPE_TRANSPARENT", transparent);
            CoreUtils.SetKeyword(material, "_ALPHATEST_ON", clip);
            material.SetFloat("_SrcBlend", (float)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
            material.SetFloat("_DstBlend", (float)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_ZWrite", transparent ? 0 : 1);
            material.SetOverrideTag("RenderType", transparent ? "Transparent" : clip ? "TransparentCutout" : "Opaque");
            material.renderQueue = transparent ? (int)RenderQueue.Transparent : clip ? (int)RenderQueue.AlphaTest : -1;
            material.SetShaderPassEnabled("ShadowCaster", !transparent);
            material.SetShaderPassEnabled("DepthOnly", !transparent);
            material.SetShaderPassEnabled("DepthNormalsOnly", !transparent);
            material.SetShaderPassEnabled("Meta", !transparent);
        }
    }
}
