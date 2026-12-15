using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

/// <summary>
/// CardData 自定义 Inspector。
/// 根据 effectFlags 开关动态显示/隐藏对应数值字段，并显示 gridStyle 样式引用槽。
/// </summary>
[CustomEditor(typeof(CardData))]
public class CardDataEditor : Editor
{
    // 基础信息
    private SerializedProperty cardID;
    private SerializedProperty cardName;
    private SerializedProperty cardArtwork; // 【新增】卡面插图属性引用
    private SerializedProperty type;
    private SerializedProperty isCounterCard;
    private SerializedProperty cost;
    private SerializedProperty effectFlags;
    private SerializedProperty extraEffects;
    private SerializedProperty animationEffects;
    private SerializedProperty vfxEffects;

    // 命中受击表现
    private SerializedProperty hitVFXPrefab;
    private SerializedProperty hitVFXOffset;

    // 效果数值
    private SerializedProperty moveDistance;
    private SerializedProperty damage;
    private SerializedProperty armor;
    private SerializedProperty healthChange;
    private SerializedProperty energyChange;
    private SerializedProperty actionPointChange;
    private SerializedProperty drawAmount;
    private SerializedProperty discardAmount;
    private SerializedProperty sturdy;
    private SerializedProperty attackBuffChange;
    private SerializedProperty combo;
    private SerializedProperty resolutionSteps;
    private SerializedProperty animationDuration;
    private SerializedProperty actionTailDelay;

    // 范围
    private SerializedProperty rangeType;
    private SerializedProperty rangeDistance;
    private SerializedProperty targetSelectMode;

    // Grid 样式
    private SerializedProperty gridStyle;
    private SerializedProperty counterGridStyle;

    // 描述
    private SerializedProperty description;

    private void OnEnable()
    {
        cardID = serializedObject.FindProperty("cardID");
        cardName = serializedObject.FindProperty("cardName");
        cardArtwork = serializedObject.FindProperty("cardArtwork"); // 【新增】绑定数据字段
        type = serializedObject.FindProperty("type");
        isCounterCard = serializedObject.FindProperty("isCounterCard");
        cost = serializedObject.FindProperty("cost");
        effectFlags = serializedObject.FindProperty("effectFlags");
        extraEffects = serializedObject.FindProperty("extraEffects");
        animationEffects = serializedObject.FindProperty("animationEffects");
        vfxEffects = serializedObject.FindProperty("vfxEffects");

        hitVFXPrefab = serializedObject.FindProperty("hitVFXPrefab");
        hitVFXOffset = serializedObject.FindProperty("hitVFXOffset");

        moveDistance = serializedObject.FindProperty("moveDistance");
        damage = serializedObject.FindProperty("damage");
        armor = serializedObject.FindProperty("armor");
        healthChange = serializedObject.FindProperty("healthChange");
        energyChange = serializedObject.FindProperty("energyChange");
        actionPointChange = serializedObject.FindProperty("actionPointChange");
        drawAmount = serializedObject.FindProperty("drawAmount");
        discardAmount = serializedObject.FindProperty("discardAmount");
        sturdy = serializedObject.FindProperty("sturdy");
        attackBuffChange = serializedObject.FindProperty("attackBuffChange");
        combo = serializedObject.FindProperty("combo");
        resolutionSteps = serializedObject.FindProperty("resolutionSteps");
        animationDuration =
            serializedObject.FindProperty("animationDuration");
        actionTailDelay = serializedObject.FindProperty("actionTailDelay");

        rangeType = serializedObject.FindProperty("rangeType");
        rangeDistance = serializedObject.FindProperty("rangeDistance");
        targetSelectMode = serializedObject.FindProperty("targetSelectMode");

        gridStyle = serializedObject.FindProperty("gridStyle");
        counterGridStyle = serializedObject.FindProperty("counterGridStyle");

        description = serializedObject.FindProperty("description");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // ── 1. 基础信息 ────────────────────────────────────────────
        EditorGUILayout.LabelField("基础信息", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(cardID, new GUIContent("Card ID"));
        EditorGUILayout.PropertyField(cardName, new GUIContent("Card Name"));

        // 【新增】：在面板上绘制卡面插图 Sprite 拖拽槽位
        EditorGUILayout.PropertyField(cardArtwork, new GUIContent("Card Artwork"));

        EditorGUILayout.PropertyField(type, new GUIContent("Type"));
        EditorGUILayout.PropertyField(
            isCounterCard,
            new GUIContent("Is Counter Card", "勾选后，该卡牌可在敌方攻击前的反击时间中使用"));
        DrawCostField();

        EditorGUILayout.Space(8f);

        // ── 2. 效果类型开关 ────────────────────────────────────────
        EditorGUILayout.LabelField("效果类型开关", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(effectFlags, new GUIContent("Effect Flags"));
        if (EditorGUI.EndChangeCheck())
        {
            serializedObject.ApplyModifiedProperties();
        }

        EditorGUILayout.Space(8f);

        // ── 3. 效果数值（按开关动态显示）─────────────────────────
        CardEffectType flags = (CardEffectType)effectFlags.intValue;

        if (flags != CardEffectType.None)
        {
            EditorGUILayout.LabelField("效果数值", EditorStyles.boldLabel);

            if ((flags & CardEffectType.Movement) != 0) EditorGUILayout.PropertyField(moveDistance, new GUIContent("Move Distance"));
            if ((flags & CardEffectType.Attack) != 0) EditorGUILayout.PropertyField(damage, new GUIContent("Damage"));
            if ((flags & CardEffectType.Defense) != 0) EditorGUILayout.PropertyField(armor, new GUIContent("Armor"));
            if ((flags & CardEffectType.Health) != 0) EditorGUILayout.PropertyField(healthChange, new GUIContent("Health Change"));
            if ((flags & CardEffectType.Energy) != 0) EditorGUILayout.PropertyField(energyChange, new GUIContent("Energy Change"));
            if ((flags & CardEffectType.ActionPoint) != 0) EditorGUILayout.PropertyField(actionPointChange, new GUIContent("Action Point Change"));
            if ((flags & CardEffectType.DrawCard) != 0) EditorGUILayout.PropertyField(drawAmount, new GUIContent("Draw Amount"));
            if ((flags & CardEffectType.DiscardCard) != 0) EditorGUILayout.PropertyField(discardAmount, new GUIContent("Discard Amount"));
            if ((flags & CardEffectType.Sturdy) != 0) EditorGUILayout.PropertyField(sturdy, new GUIContent("Sturdy"));
            if ((flags & CardEffectType.AttackBuff) != 0) EditorGUILayout.PropertyField(attackBuffChange, new GUIContent("Attack Buff Change"));
            if ((flags & CardEffectType.Combo) != 0) EditorGUILayout.PropertyField(combo, new GUIContent("Combo"));

            EditorGUILayout.Space(8f);
        }

        // ── 4. 效果范围 ────────────────────────────────────────────
        EditorGUILayout.LabelField("效果作用范围", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(rangeType, new GUIContent("Range Type"));

        RangeType currentRangeType = (RangeType)rangeType.enumValueIndex;
        if (currentRangeType != RangeType.Point)
            EditorGUILayout.PropertyField(rangeDistance, new GUIContent("Range Distance"));

        EditorGUILayout.PropertyField(targetSelectMode, new GUIContent("Target Select Mode",
            "AllCells = 整个范围生效，无需精确落点\n" +
            "AnyCell  = 范围内任选一格落点\n" +
            "EdgeOnly = 只能选边沿格作为落点\n" +
            "Aoe            = 范围内任意格释放，覆盖整片范围\n" +
            "AQuarterCircle = 按悬停格选择上下左右主方向；对角格可同时属于两个方向，但悬停对角格时默认按垂直方向判定\n" +
            "HalfRange      = 按悬停格选择方向半平面；包含玩家所在轴向基线及该方向一侧的全部范围"));

        EditorGUILayout.Space(8f);

        // Header("范围显示样式") 位于 gridStyle 字段上，会在这里自动显示。
        EditorGUILayout.PropertyField(gridStyle, new GUIContent("Grid Style",
            "拖拽此卡牌时使用的 Grid 高亮样式资产（GridStyleData）。\n留空则不显示范围高亮。"));

        if (gridStyle.objectReferenceValue == null)
        {
            EditorGUILayout.HelpBox("未指定 Grid Style，拖拽此卡牌时将不显示 Grid 范围高亮。", MessageType.Warning);
        }

        if (isCounterCard.boolValue)
        {
            EditorGUILayout.PropertyField(
                counterGridStyle,
                new GUIContent(
                    "Counter Grid Style",
                    "反击阶段拖拽此反击卡时使用的独立 Grid 高亮样式。\n留空则回退到普通 Grid Style。"));

            if (counterGridStyle.objectReferenceValue == null)
            {
                EditorGUILayout.HelpBox(
                    "未指定 Counter Grid Style，反击阶段将回退到普通 Grid Style。",
                    MessageType.Info);
            }
        }

        EditorGUILayout.Space(8f);

        // ── 4.5 卡牌效果与表现引用 ──────────────────────────────
        DrawEffectList(
            extraEffects,
            typeof(CardEffectCore),
            "额外效果（效果脚本）",
            "从 Project 窗口直接拖拽 CardEffectCore 子类脚本（.cs）到下方槽位，可挂多个，按顺序触发。",
            "+ 添加效果");

        DrawEffectList(
            animationEffects,
            typeof(CardAnimationCore),
            "卡牌动画效果（动画脚本）",
            "从 Project 窗口直接拖拽 CardAnimationCore 子类脚本（.cs）到下方槽位，可挂多个，按顺序播放。",
            "+ 添加动画效果");

        DrawEffectList(
            vfxEffects,
            typeof(CardVFXCore),
            "卡牌特效（特效脚本）",
            "从 Project 窗口直接拖拽 CardVFXCore 子类脚本（.cs）到下方槽位，可挂多个，按顺序播放。",
            "+ 添加特效");

        EditorGUILayout.Space(8f);

        // ── 4.6 命中受击表现 (定制化爆点) ──────────────────────────
        EditorGUILayout.Space(8f);
        EditorGUILayout.PropertyField(hitVFXPrefab, new GUIContent("Hit VFX Prefab", "卡牌命中目标时在目标身上生成的受击爆点预制体（如切痕、爆炸等）"));
        EditorGUILayout.PropertyField(hitVFXOffset, new GUIContent("Hit VFX Offset", "受击特效在目标身上的局部高度偏移，通常 Y 设为 0.5 左右（对齐胸口）"));

        EditorGUILayout.Space(8f);

        EditorGUILayout.LabelField("命中帧序列", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "每个步骤等待 Delay 后，按 Effect Type 结算一次卡牌已经配置的对应数值。列表为空时，等待 Animation Duration 后统一结算。",
            MessageType.Info);
        DrawResolutionSteps((CardData)target);
        EditorGUILayout.PropertyField(
            animationDuration,
            new GUIContent("Animation Duration"));
        EditorGUILayout.PropertyField(
            actionTailDelay,
            new GUIContent("Action Tail Delay"));

        EditorGUILayout.Space(8f);

        // ── 6. 卡牌描述 ────────────────────────────────────────────
        EditorGUILayout.LabelField("卡牌描述", EditorStyles.boldLabel);
        description.stringValue = EditorGUILayout.TextArea(description.stringValue, GUILayout.Height(60));

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawResolutionSteps(CardData card)
    {
        EditorGUILayout.BeginHorizontal();
        resolutionSteps.isExpanded = EditorGUILayout.Foldout(
            resolutionSteps.isExpanded,
            $"Resolution Steps ({resolutionSteps.arraySize})",
            true);
        if (GUILayout.Button("+", GUILayout.Width(24)))
        {
            resolutionSteps.InsertArrayElementAtIndex(resolutionSteps.arraySize);
            resolutionSteps.isExpanded = true;
        }
        EditorGUILayout.EndHorizontal();

        if (!resolutionSteps.isExpanded)
        {
            return;
        }

        List<CardEffectType> availableEffects = GetAvailableEffects(card);
        if (availableEffects.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "请先在 Effect Flags 中勾选至少一个可结算的数值效果。",
                MessageType.Warning);
            return;
        }

        for (int i = 0; i < resolutionSteps.arraySize; i++)
        {
            SerializedProperty step =
                resolutionSteps.GetArrayElementAtIndex(i);
            SerializedProperty delay = step.FindPropertyRelative("delay");
            SerializedProperty effectType =
                step.FindPropertyRelative("effectType");

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(
                $"命中帧 {i + 1}",
                EditorStyles.boldLabel);
            if (GUILayout.Button("移除", GUILayout.Width(48)))
            {
                resolutionSteps.DeleteArrayElementAtIndex(i);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                i--;
                continue;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.PropertyField(delay, new GUIContent("Delay"));

            int selectedIndex = 0;
            for (int optionIndex = 0; optionIndex < availableEffects.Count; optionIndex++)
            {
                if (effectType.intValue == (int)availableEffects[optionIndex])
                {
                    selectedIndex = optionIndex;
                    break;
                }
            }

            string[] optionLabels = availableEffects.ConvertAll(
                effect => effect.ToString()).ToArray();
            int nextIndex = EditorGUILayout.Popup(
                "Effect Type",
                selectedIndex,
                optionLabels);
            effectType.intValue = (int)availableEffects[nextIndex];

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.IntField(
                    "Effect Value",
                    card.GetEffectValue(availableEffects[nextIndex]));
            }

            EditorGUILayout.EndVertical();
        }
    }

    private static List<CardEffectType> GetAvailableEffects(CardData card)
    {
        CardEffectType enabled = card != null
            ? card.effectFlags
            : CardEffectType.None;
        CardEffectType[] orderedEffects =
        {
            CardEffectType.Attack,
            CardEffectType.Defense,
            CardEffectType.Health,
            CardEffectType.Energy,
            CardEffectType.ActionPoint,
            CardEffectType.DrawCard,
            CardEffectType.DiscardCard,
            CardEffectType.Sturdy,
            CardEffectType.AttackBuff
        };

        List<CardEffectType> result = new List<CardEffectType>();
        foreach (CardEffectType effect in orderedEffects)
        {
            if (enabled.HasFlag(effect))
            {
                result.Add(effect);
            }
        }

        return result;
    }

    private void DrawCostField()
    {
        string currentText = cost.intValue == CardData.VariableCostValue
            ? "X"
            : cost.intValue.ToString();

        string input = EditorGUILayout.TextField("Cost", currentText);
        if (string.Equals(input, "X", System.StringComparison.OrdinalIgnoreCase))
        {
            cost.intValue = CardData.VariableCostValue;
        }
        else if (int.TryParse(input, out int fixedCost))
        {
            cost.intValue = Mathf.Max(0, fixedCost);
        }
        else
        {
            EditorGUILayout.HelpBox("Cost 只能输入非负整数或 X。", MessageType.Warning);
        }
    }

    private void DrawEffectList(
        SerializedProperty effectList,
        System.Type requiredBaseType,
        string title,
        string helpText,
        string addButtonText)
    {
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(helpText, MessageType.Info);

        for (int i = 0; i < effectList.arraySize; i++)
        {
            SerializedProperty element = effectList.GetArrayElementAtIndex(i);
            SerializedProperty scriptProp = element.FindPropertyRelative("effectScript");
            SerializedProperty typeNameProp = element.FindPropertyRelative("effectTypeName");

            if (scriptProp == null || typeNameProp == null)
            {
                EditorGUILayout.HelpBox($"{title} 字段缺失（检查 CardData.cs 中的引用结构定义）。", MessageType.Error);
                break;
            }

            EditorGUILayout.BeginHorizontal();
            MonoScript current = scriptProp.objectReferenceValue as MonoScript;
            MonoScript next = (MonoScript)EditorGUILayout.ObjectField($"效果 {i + 1}", current, typeof(MonoScript), false);
            if (next != current)
            {
                if (next != null)
                {
                    System.Type cls = next.GetClass();
                    if (cls == null || cls.IsAbstract || !requiredBaseType.IsAssignableFrom(cls))
                    {
                        Debug.LogWarning($"[CardDataEditor] 脚本 [{next.name}] 不是 {requiredBaseType.Name} 的子类，无法挂载到 {title}。");
                        next = null;
                    }
                }

                scriptProp.objectReferenceValue = next;
                typeNameProp.stringValue = next != null ? next.GetClass().AssemblyQualifiedName : null;
            }

            if (GUILayout.Button("×", GUILayout.Width(24)))
            {
                effectList.DeleteArrayElementAtIndex(i);
            }

            EditorGUILayout.EndHorizontal();
        }

        if (GUILayout.Button(addButtonText))
        {
            effectList.InsertArrayElementAtIndex(effectList.arraySize);
        }

        EditorGUILayout.Space(8f);
    }
}
