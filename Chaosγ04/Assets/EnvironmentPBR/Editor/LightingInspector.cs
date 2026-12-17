using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Chaos.EnvironmentPBR
{
    [CustomEditor(typeof(EnvironmentLightingProfile))]
    public sealed class LightingProfileInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var profile = (EnvironmentLightingProfile)target;
            var controller = RenderSettings.sun ? RenderSettings.sun.GetComponent<EnvironmentLightingController>() : null;
            if (!controller || !controller.isActiveAndEnabled || controller.gameObject.scene != SceneManager.GetActiveScene())
                EditorGUILayout.HelpBox("当前场景没有启用环境光照控制器。", MessageType.Info);
            else if (!profile.sky)
                EditorGUILayout.HelpBox("请指定天空材质后再预览。", MessageType.Warning);
            else if (controller.Selected == profile)
                EditorGUILayout.HelpBox("当前场景正在使用此预设，修改会自动同步。", MessageType.Info);
            else if (controller.clearDay == profile || controller.afternoon == profile || controller.sunset == profile)
            {
                EditorGUILayout.HelpBox($"当前使用 {controller.Selected?.name}。此预设的修改暂不显示。", MessageType.Info);
                if (GUILayout.Button("切换场景到此预设"))
                {
                    if (!Application.isPlaying) Undo.RecordObject(controller, "切换光照预设");
                    controller.Select(controller.clearDay == profile ? EnvironmentLightingController.TimeOfDay.晴朗都市 :
                        controller.afternoon == profile ? EnvironmentLightingController.TimeOfDay.下午斜阳 :
                        EnvironmentLightingController.TimeOfDay.黄昏都市);
                    if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
                }
            }
            else EditorGUILayout.HelpBox("此预设未绑定到当前场景。", MessageType.Info);

            DrawDefaultInspector();
            if (profile.useAtmosphere)
                EditorGUILayout.HelpBox("Game 视图的分层雾使用 Focus Lead 和 Focus Range。Aerial Start 和 Aerial Range 用于回退雾。", MessageType.Info);
            EditorGUILayout.HelpBox("反射贴图和烘焙间接光不会随太阳移动自动重烘。", MessageType.Info);
        }
    }

    [CustomEditor(typeof(EnvironmentLightingController))]
    public sealed class LightingInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var controller = (EnvironmentLightingController)target;
            var scene = controller.gameObject.scene;
            if (scene != SceneManager.GetActiveScene() || !scene.IsValid())
            {
                EditorGUILayout.HelpBox("请先激活此组件所在的场景。", MessageType.Info);
                return;
            }

            bool changed = DrawDefaultInspector();
            if (!controller.Selected || !controller.Selected.sky || !controller.street || !controller.platform || !controller.landing || !controller.Selected.landing)
            {
                EditorGUILayout.HelpBox("请检查预设、天空和三个反射探针及局部贴图引用。", MessageType.Warning);
                return;
            }

            if (GUILayout.Button("应用当前光照预设") || changed)
            {
                if (!Application.isPlaying)
                    Undo.RecordObjects(new Object[] { controller.transform, controller.GetComponent<Light>(),
                        controller.street, controller.platform, controller.landing }, "切换环境光照");
                controller.Apply();
                if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(scene);
            }
            EditorGUILayout.HelpBox("切换预设会同步太阳、天空、环境补光和街道、平台和楼梯区反射。当前预设的修改会自动同步。反射贴图为静态捕获。", MessageType.Info);
        }
    }
}
