using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PersetCardController))]
public class PersetCardControllerEditor : Editor
{
    private sealed class DeckCardOption
    {
        public string CardID;
        public string Label;
        public int CopyCount;
    }

    private SerializedProperty cardManagerProperty;
    private SerializedProperty fixedTurnDrawsProperty;

    private void OnEnable()
    {
        cardManagerProperty = serializedObject.FindProperty("cardManager");
        fixedTurnDrawsProperty = serializedObject.FindProperty("fixedTurnDraws");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.PropertyField(cardManagerProperty);

        CardManager cardManager = cardManagerProperty.objectReferenceValue as CardManager;
        CardDeckData deckData = cardManager != null ? cardManager.cardDeckData : null;
        int cardsDrawnEachTurn = cardManager != null
            ? Mathf.Max(0, cardManager.cardsDrawnEachTurn)
            : 0;
        List<DeckCardOption> deckOptions = BuildDeckOptions(deckData);

        if (deckData == null)
        {
            EditorGUILayout.HelpBox(
                "请先为 CardManager 指定 CardDeckData。固定回合发牌无法脱离初始牌组单独配置。",
                MessageType.Error);
        }
        else
        {
            EditorGUILayout.HelpBox(
                $"固定回合发牌来源：{deckData.name} / initialDeck。" +
                $"CardManager 每回合固定抽取 {cardsDrawnEachTurn} 张；" +
                "未配置的位置随机补足，并会避开后续固定配置已预留的副本；" +
                "每次抽牌堆耗尽并把弃牌堆洗回后，副本额度重新计算。",
                MessageType.Info);
        }

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("固定回合发牌", EditorStyles.boldLabel);

        for (int turnIndex = 0; turnIndex < fixedTurnDrawsProperty.arraySize; turnIndex++)
        {
            if (DrawFixedTurnPlan(turnIndex, deckOptions, cardsDrawnEachTurn))
            {
                return;
            }
        }

        DrawGlobalAllocationWarnings(deckOptions);

        using (new EditorGUI.DisabledScope(cardsDrawnEachTurn <= 0 || deckOptions.Count == 0))
        {
            if (GUILayout.Button("添加固定回合"))
            {
                int newTurnIndex = fixedTurnDrawsProperty.arraySize;
                fixedTurnDrawsProperty.InsertArrayElementAtIndex(newTurnIndex);

                SerializedProperty newPlan = fixedTurnDrawsProperty.GetArrayElementAtIndex(newTurnIndex);
                newPlan.isExpanded = true;
                newPlan.FindPropertyRelative("cardIDs").ClearArray();

                serializedObject.ApplyModifiedProperties();
                return;
            }
        }

        serializedObject.ApplyModifiedProperties();
    }

    private bool DrawFixedTurnPlan(
        int turnIndex,
        List<DeckCardOption> deckOptions,
        int cardsDrawnEachTurn)
    {
        SerializedProperty plan = fixedTurnDrawsProperty.GetArrayElementAtIndex(turnIndex);
        SerializedProperty cardIDs = plan.FindPropertyRelative("cardIDs");

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.BeginHorizontal();
        plan.isExpanded = EditorGUILayout.Foldout(
            plan.isExpanded,
            $"第 {turnIndex + 1} 回合（{cardIDs.arraySize} 张）",
            true);

        if (GUILayout.Button("删除回合", GUILayout.Width(64f)))
        {
            fixedTurnDrawsProperty.DeleteArrayElementAtIndex(turnIndex);
            serializedObject.ApplyModifiedProperties();
            return true;
        }
        EditorGUILayout.EndHorizontal();

        if (plan.isExpanded)
        {
            for (int cardIndex = 0; cardIndex < cardIDs.arraySize; cardIndex++)
            {
                if (DrawCardIDPopup(turnIndex, cardIndex, cardIDs, deckOptions))
                {
                    return true;
                }
            }

            DeckCardOption nextAvailableOption = FindFirstAvailableDeckOption(
                turnIndex,
                cardIDs.arraySize,
                deckOptions);
            bool canAddCard =
                cardIDs.arraySize < cardsDrawnEachTurn &&
                nextAvailableOption != null;

            using (new EditorGUI.DisabledScope(!canAddCard))
            {
                if (GUILayout.Button("添加发牌卡牌"))
                {
                    int newCardIndex = cardIDs.arraySize;
                    cardIDs.InsertArrayElementAtIndex(newCardIndex);
                    cardIDs.GetArrayElementAtIndex(newCardIndex).stringValue =
                        nextAvailableOption.CardID;
                }
            }

            if (cardIDs.arraySize > cardsDrawnEachTurn)
            {
                EditorGUILayout.HelpBox(
                    $"本回合配置了 {cardIDs.arraySize} 张，但 CardManager 每回合只抽 " +
                    $"{cardsDrawnEachTurn} 张。请移除多余条目。",
                    MessageType.Error);
            }
            else if (cardIDs.arraySize < cardsDrawnEachTurn)
            {
                EditorGUILayout.HelpBox(
                    $"当前固定指定 {cardIDs.arraySize} 张，剩余 " +
                    $"{cardsDrawnEachTurn - cardIDs.arraySize} 张将由 CardManager 从牌堆随机抽取。",
                    MessageType.Info);
            }

            if (nextAvailableOption == null && cardIDs.arraySize < cardsDrawnEachTurn)
            {
                EditorGUILayout.HelpBox(
                    "当前牌堆循环内的普通卡副本已经全部分配，无法继续添加。",
                    MessageType.Warning);
            }
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(4f);
        return false;
    }

    private bool DrawCardIDPopup(
        int turnIndex,
        int cardIndex,
        SerializedProperty cardIDs,
        List<DeckCardOption> deckOptions)
    {
        SerializedProperty cardIDProperty = cardIDs.GetArrayElementAtIndex(cardIndex);
        string currentCardID = cardIDProperty.stringValue;
        List<string> optionIDs = new List<string> { string.Empty };
        List<string> optionLabels = new List<string> { "<选择初始牌组卡牌>" };
        int cycleIndex =
            ((PersetCardController)target).GetDrawPileCycleIndex(turnIndex, cardIndex);

        foreach (DeckCardOption option in deckOptions)
        {
            int usedInCycle = CountAllocatedCopies(
                option.CardID,
                cycleIndex,
                turnIndex,
                cardIndex);
            int usedInTurn = CountAllocatedCopiesInTurn(
                option.CardID,
                turnIndex,
                cardIndex);
            int remainingInCycle = option.CopyCount - usedInCycle;
            int remainingInTurn = option.CopyCount - usedInTurn;
            int remainingAfterSelection =
                Mathf.Min(remainingInCycle, remainingInTurn) - 1;
            if (remainingAfterSelection < 0 && option.CardID != currentCardID)
            {
                continue;
            }

            optionIDs.Add(option.CardID);
            optionLabels.Add(
                $"{option.Label}（第 {cycleIndex + 1} 轮牌堆，选择后还可分配 " +
                $"{Mathf.Max(0, remainingAfterSelection)} 张）");
        }

        int selectedIndex = optionIDs.IndexOf(currentCardID);
        if (!string.IsNullOrEmpty(currentCardID) && selectedIndex < 0)
        {
            optionIDs.Add(currentCardID);
            optionLabels.Add($"无效卡牌 ID：{currentCardID}");
            selectedIndex = optionIDs.Count - 1;
        }
        else if (selectedIndex < 0)
        {
            selectedIndex = 0;
        }

        EditorGUILayout.BeginHorizontal();
        int newSelectedIndex = EditorGUILayout.Popup(
            $"卡牌 {cardIndex + 1}",
            selectedIndex,
            optionLabels.ToArray());

        if (newSelectedIndex != selectedIndex)
        {
            cardIDProperty.stringValue = optionIDs[newSelectedIndex];
        }

        if (GUILayout.Button("移除", GUILayout.Width(48f)))
        {
            cardIDs.DeleteArrayElementAtIndex(cardIndex);
            serializedObject.ApplyModifiedProperties();
            return true;
        }
        EditorGUILayout.EndHorizontal();

        return false;
    }

    private void DrawGlobalAllocationWarnings(
        List<DeckCardOption> deckOptions)
    {
        PersetCardController controller = (PersetCardController)target;
        Dictionary<int, Dictionary<string, int>> allocatedByCycle =
            new Dictionary<int, Dictionary<string, int>>();
        Dictionary<int, Dictionary<string, int>> allocatedByTurn =
            new Dictionary<int, Dictionary<string, int>>();

        for (int turnIndex = 0; turnIndex < fixedTurnDrawsProperty.arraySize; turnIndex++)
        {
            SerializedProperty plan =
                fixedTurnDrawsProperty.GetArrayElementAtIndex(turnIndex);
            SerializedProperty cardIDs = plan.FindPropertyRelative("cardIDs");

            for (int cardIndex = 0; cardIndex < cardIDs.arraySize; cardIndex++)
            {
                string cardID = cardIDs.GetArrayElementAtIndex(cardIndex).stringValue;
                if (string.IsNullOrWhiteSpace(cardID))
                {
                    continue;
                }

                int cycleIndex = controller.GetDrawPileCycleIndex(turnIndex, cardIndex);
                if (!allocatedByCycle.TryGetValue(
                        cycleIndex,
                        out Dictionary<string, int> cycleAllocations))
                {
                    cycleAllocations = new Dictionary<string, int>();
                    allocatedByCycle.Add(cycleIndex, cycleAllocations);
                }

                cycleAllocations.TryGetValue(cardID, out int allocatedCount);
                cycleAllocations[cardID] = allocatedCount + 1;

                if (!allocatedByTurn.TryGetValue(
                        turnIndex,
                        out Dictionary<string, int> turnAllocations))
                {
                    turnAllocations = new Dictionary<string, int>();
                    allocatedByTurn.Add(turnIndex, turnAllocations);
                }

                turnAllocations.TryGetValue(cardID, out int turnAllocatedCount);
                turnAllocations[cardID] = turnAllocatedCount + 1;
            }
        }

        foreach (KeyValuePair<int, Dictionary<string, int>> cycle in allocatedByCycle)
        {
            foreach (KeyValuePair<string, int> allocation in cycle.Value)
            {
                DeckCardOption option =
                    deckOptions.Find(candidate => candidate.CardID == allocation.Key);
                if (option == null || allocation.Value <= option.CopyCount)
                {
                    continue;
                }

                EditorGUILayout.HelpBox(
                    $"第 {cycle.Key + 1} 轮牌堆中，卡牌 [{option.Label}] 分配了 " +
                    $"{allocation.Value} 张，但初始牌组只有 {option.CopyCount} 张。",
                    MessageType.Error);
            }
        }

        foreach (KeyValuePair<int, Dictionary<string, int>> turn in allocatedByTurn)
        {
            foreach (KeyValuePair<string, int> allocation in turn.Value)
            {
                DeckCardOption option =
                    deckOptions.Find(candidate => candidate.CardID == allocation.Key);
                if (option == null || allocation.Value <= option.CopyCount)
                {
                    continue;
                }

                EditorGUILayout.HelpBox(
                    $"第 {turn.Key + 1} 回合配置了卡牌 [{option.Label}] " +
                    $"{allocation.Value} 张，但牌组只有 {option.CopyCount} 张实体副本。",
                    MessageType.Error);
            }
        }

        HashSet<string> validCardIDs = new HashSet<string>();
        foreach (DeckCardOption option in deckOptions)
        {
            validCardIDs.Add(option.CardID);
        }

        HashSet<string> reportedInvalidIDs = new HashSet<string>();
        for (int turnIndex = 0; turnIndex < fixedTurnDrawsProperty.arraySize; turnIndex++)
        {
            SerializedProperty plan =
                fixedTurnDrawsProperty.GetArrayElementAtIndex(turnIndex);
            SerializedProperty cardIDs = plan.FindPropertyRelative("cardIDs");

            for (int cardIndex = 0; cardIndex < cardIDs.arraySize; cardIndex++)
            {
                string cardID = cardIDs.GetArrayElementAtIndex(cardIndex).stringValue;
                if (string.IsNullOrWhiteSpace(cardID) ||
                    validCardIDs.Contains(cardID) ||
                    !reportedInvalidIDs.Add(cardID))
                {
                    continue;
                }

                EditorGUILayout.HelpBox(
                    $"卡牌 ID [{cardID}] 不在 CardDeckData.InitialDeck 中。",
                    MessageType.Error);
            }
        }
    }

    private DeckCardOption FindFirstAvailableDeckOption(
        int turnIndex,
        int cardIndex,
        List<DeckCardOption> deckOptions)
    {
        int cycleIndex =
            ((PersetCardController)target).GetDrawPileCycleIndex(turnIndex, cardIndex);
        foreach (DeckCardOption option in deckOptions)
        {
            int usedInCycle = CountAllocatedCopies(
                option.CardID,
                cycleIndex,
                -1,
                -1);
            int usedInTurn = CountAllocatedCopiesInTurn(
                option.CardID,
                turnIndex,
                -1);
            if (usedInCycle < option.CopyCount &&
                usedInTurn < option.CopyCount)
            {
                return option;
            }
        }

        return null;
    }

    private int CountAllocatedCopiesInTurn(
        string cardID,
        int turnIndex,
        int ignoredCardIndex)
    {
        if (turnIndex < 0 || turnIndex >= fixedTurnDrawsProperty.arraySize)
        {
            return 0;
        }

        SerializedProperty plan =
            fixedTurnDrawsProperty.GetArrayElementAtIndex(turnIndex);
        SerializedProperty cardIDs = plan.FindPropertyRelative("cardIDs");
        int count = 0;
        for (int cardIndex = 0; cardIndex < cardIDs.arraySize; cardIndex++)
        {
            if (cardIndex == ignoredCardIndex)
            {
                continue;
            }

            if (cardIDs.GetArrayElementAtIndex(cardIndex).stringValue == cardID)
            {
                count++;
            }
        }

        return count;
    }

    private int CountAllocatedCopies(
        string cardID,
        int cycleIndex,
        int ignoredTurnIndex,
        int ignoredCardIndex)
    {
        int count = 0;
        for (int turnIndex = 0; turnIndex < fixedTurnDrawsProperty.arraySize; turnIndex++)
        {
            SerializedProperty plan =
                fixedTurnDrawsProperty.GetArrayElementAtIndex(turnIndex);
            SerializedProperty cardIDs = plan.FindPropertyRelative("cardIDs");

            for (int cardIndex = 0; cardIndex < cardIDs.arraySize; cardIndex++)
            {
                if (turnIndex == ignoredTurnIndex && cardIndex == ignoredCardIndex)
                {
                    continue;
                }

                if (cardIDs.GetArrayElementAtIndex(cardIndex).stringValue == cardID &&
                    ((PersetCardController)target).GetDrawPileCycleIndex(
                        turnIndex,
                        cardIndex) == cycleIndex)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static List<DeckCardOption> BuildDeckOptions(CardDeckData deckData)
    {
        List<DeckCardOption> options = new List<DeckCardOption>();
        if (deckData == null || deckData.InitialDeck == null)
        {
            return options;
        }

        Dictionary<string, DeckCardOption> optionByID =
            new Dictionary<string, DeckCardOption>();

        foreach (CardData card in deckData.InitialDeck)
        {
            if (card == null || card.type == CardType.Special ||
                string.IsNullOrWhiteSpace(card.cardID))
            {
                continue;
            }

            if (!optionByID.TryGetValue(card.cardID, out DeckCardOption option))
            {
                option = new DeckCardOption
                {
                    CardID = card.cardID,
                    Label = $"[{card.cardID}] {card.cardName}"
                };
                optionByID.Add(card.cardID, option);
                options.Add(option);
            }

            option.CopyCount++;
            option.Label = $"[{option.CardID}] {card.cardName} x{option.CopyCount}";
        }

        return options;
    }
}
