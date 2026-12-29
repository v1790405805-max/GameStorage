using UnityEditor;
using UnityEngine;
using ConditionType = BattleConditionManager.ConditionType;

[CustomEditor(typeof(BattleConditionManager))]
public sealed class BattleConditionManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedProperty mode = serializedObject.FindProperty("combination");
        SerializedProperty list = serializedObject.FindProperty("conditions");
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            EditorGUILayout.PropertyField(mode);
            if (mode.enumValueIndex == (int)BattleConditionManager.Combination.Sequence)
                EditorGUILayout.HelpBox("按列表顺序检查。到达地格需要在该步骤开启后完成一次移动。", MessageType.Info);
            EditorGUILayout.PropertyField(list, true);
            if (list.arraySize == 0)
                EditorGUILayout.HelpBox("未配置胜利条件。", MessageType.Warning);

            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty item = list.GetArrayElementAtIndex(i);
                var type = (ConditionType)item.FindPropertyRelative("type").enumValueIndex;
                if ((type == ConditionType.KillSpecificMonster &&
                     item.FindPropertyRelative("targetMonster").objectReferenceValue == null) ||
                    (type == ConditionType.ReachGridPosition &&
                     item.FindPropertyRelative("targetCell").objectReferenceValue == null))
                    EditorGUILayout.HelpBox($"第 {i + 1} 个条件缺少目标。", MessageType.Warning);
            }
        }

        SerializedProperty reward = serializedObject.FindProperty("rewardUI");
        EditorGUILayout.PropertyField(reward);
        if (reward.objectReferenceValue == null)
            EditorGUILayout.HelpBox("普通战斗需要绑定 Reward UI 才能显示结算。", MessageType.Warning);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("mapSceneName"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("logProgress"));
        serializedObject.ApplyModifiedProperties();
    }
}

[CustomPropertyDrawer(typeof(BattleConditionManager.Condition))]
public sealed class BattleConditionDrawer : PropertyDrawer
{
    private static ConditionType TypeOf(SerializedProperty item) =>
        (ConditionType)item.FindPropertyRelative("type").enumValueIndex;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        int lines = TypeOf(property) switch
        {
            ConditionType.ReachGridPosition => 3,
            ConditionType.KillSpecificMonster or ConditionType.SurviveTurns => 2,
            _ => 1
        };
        return lines * EditorGUIUtility.singleLineHeight +
               (lines - 1) * EditorGUIUtility.standardVerticalSpacing;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        position.height = EditorGUIUtility.singleLineHeight;
        void Draw(string field, string title)
        {
            EditorGUI.PropertyField(position, property.FindPropertyRelative(field), new GUIContent(title));
            position.y += position.height + EditorGUIUtility.standardVerticalSpacing;
        }

        Draw("type", "条件类型");
        switch (TypeOf(property))
        {
            case ConditionType.KillSpecificMonster:
                Draw("targetMonster", "目标怪物");
                break;
            case ConditionType.ReachGridPosition:
                Draw("targetCell", "目标地格");
                Draw("settlementDelay", "停留时间（秒）");
                break;
            case ConditionType.SurviveTurns:
                Draw("turns", "完整回合数");
                break;
        }
        EditorGUI.EndProperty();
    }
}
