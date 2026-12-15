using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class FixedTurnDrawPlan
{
    [Tooltip("CardDeckData 初始牌组中的卡牌 ID。重复填写同一 ID 表示本回合需要多张对应副本。")]
    public List<string> cardIDs = new List<string>();
}

/// <summary>
/// Schedules specific cards for configured rounds without replacing the deck
/// initialized by CardManager from CardDeckData.
/// </summary>
[DefaultExecutionOrder(10000)]
public class PersetCardController : MonoBehaviour, ITurnStateListener
{
    [Header("引用配置")]
    [SerializeField] private CardManager cardManager;

    [Header("固定回合配置")]
    [Tooltip("列表长度就是固定抽牌回合数。每回合最多配置 CardManager 当回合抽牌数；" +
             "未配置的位置会从牌堆随机抽取；" +
             "同一轮牌堆循环内，同一卡牌 ID 的总数不能超过初始牌组副本数；洗回弃牌堆后重新计算。")]
    [SerializeField] private List<FixedTurnDrawPlan> fixedTurnDraws = new List<FixedTurnDrawPlan>();

    private bool randomMode;

    public bool IsRandomMode => randomMode;
    public int FixedTurnCount => fixedTurnDraws == null ? 0 : fixedTurnDraws.Count;
    public CardDeckData DeckData => cardManager != null ? cardManager.cardDeckData : null;

    public int GetDrawPileCycleIndex(int turnIndex, int cardIndex)
    {
        if (cardManager == null || cardManager.cardsDrawnEachTurn <= 0)
        {
            return 0;
        }

        int deckSize = CountNormalDeckCards(DeckData);
        if (deckSize <= 0)
        {
            return 0;
        }

        int drawIndex =
            Mathf.Max(0, turnIndex) * cardManager.cardsDrawnEachTurn +
            Mathf.Max(0, cardIndex);
        return drawIndex / deckSize;
    }

    private void Awake()
    {
        if (cardManager == null)
        {
            cardManager = CardManager.Instance;
        }

        if (cardManager == null)
        {
            Debug.LogError("[PersetCardController] CardManager was not found.");
            return;
        }

        ValidateFixedTurnConfiguration();
        randomMode = FixedTurnCount == 0;

        if (randomMode)
        {
            Debug.LogWarning("[PersetCardController] No fixed turns configured. The normal random draw flow will be used.");
        }

        if (TurnManager.Instance != null)
        {
            TurnManager.Instance.RegisterPlayerBehaviour(this);
        }
        else
        {
            Debug.LogError("[PersetCardController] TurnManager was not found.");
        }
    }

    private void OnDestroy()
    {
        if (TurnManager.Instance != null)
        {
            TurnManager.Instance.UnregisterPlayerBehaviour(this);
        }
    }

    public void OnTurnActivated()
    {
        if (randomMode || cardManager == null)
        {
            return;
        }

        if (TurnManager.Instance == null)
        {
            Debug.LogError("[PersetCardController] Cannot determine the current round without TurnManager.");
            return;
        }

        int round = TurnManager.Instance.currentRoundCount;
        if (round <= 0)
        {
            return;
        }

        if (round <= FixedTurnCount)
        {
            PrepareFixedTurn(round - 1);
            return;
        }

        EnterRandomMode();
    }

    public void OnTurnDeactivated()
    {
    }

    private void PrepareFixedTurn(int turnIndex)
    {
        if (turnIndex < 0 || turnIndex >= FixedTurnCount)
        {
            return;
        }

        FixedTurnDrawPlan plan = fixedTurnDraws[turnIndex];
        int drawCount = Mathf.Max(0, cardManager.cardsDrawnEachTurn);
        int requestedDrawCount = CountConfiguredCards(plan);
        if (drawCount == 0)
        {
            Debug.LogError(
                "[PersetCardController] CardManager.cardsDrawnEachTurn is zero, so no fixed draw can be prepared.");
            return;
        }

        if (requestedDrawCount == 0)
        {
            Debug.LogError(
                $"[PersetCardController] Fixed turn {turnIndex + 1} has no configured card IDs.");
            return;
        }

        if (requestedDrawCount > drawCount)
        {
            Debug.LogError(
                $"[PersetCardController] Fixed turn {turnIndex + 1} configures {requestedDrawCount} cards, " +
                $"but CardManager only draws {drawCount} cards each turn. Extra entries will be ignored.");
        }

        List<CardData> turnCards = BuildTurnCards(turnIndex, plan, drawCount);
        int scheduledCount = cardManager.PrepareScheduledDraw(turnCards);

        if (scheduledCount != drawCount)
        {
            Debug.LogWarning(
                $"[PersetCardController] Fixed turn {turnIndex + 1} scheduled " +
                $"{scheduledCount}/{drawCount} cards in total.");
        }

        Debug.Log(
            $"[PersetCardController] Prepared fixed turn {turnIndex + 1}: " +
            $"{requestedDrawCount} configured cards plus " +
            $"{Mathf.Max(0, drawCount - requestedDrawCount)} random cards; " +
            $"{scheduledCount}/{drawCount} cards were scheduled.");
    }

    private void EnterRandomMode()
    {
        if (randomMode)
        {
            return;
        }

        randomMode = true;

        int round = TurnManager.Instance != null
            ? TurnManager.Instance.currentRoundCount
            : 0;
        Debug.Log(
            $"[PersetCardController] Random draw mode enabled at round {round}. " +
            $"The existing draw pile remains intact with {cardManager.drawPile.Count} cards.");
    }

    private List<CardData> BuildTurnCards(
        int turnIndex,
        FixedTurnDrawPlan plan,
        int maxCards)
    {
        List<CardData> result = new List<CardData>();
        if (plan == null || plan.cardIDs == null)
        {
            return result;
        }

        CardDeckData deckData = DeckData;
        if (deckData == null || deckData.InitialDeck == null)
        {
            Debug.LogError(
                "[PersetCardController] CardDeckData is not assigned, so fixed draws cannot be resolved.");
            return result;
        }

        List<CardData> deckCards = GetNormalDeckCards(deckData);
        for (int cardIndex = 0; cardIndex < plan.cardIDs.Count; cardIndex++)
        {
            if (result.Count >= maxCards)
            {
                break;
            }

            string cardID = plan.cardIDs[cardIndex];
            if (string.IsNullOrWhiteSpace(cardID))
            {
                continue;
            }

            int deckCopyCount = CountDeckCopies(deckCards, cardID);
            int cycleIndex = GetDrawPileCycleIndex(turnIndex, cardIndex);
            int allocatedInCycle = CountAllocatedCopiesInCycle(
                cardID,
                cycleIndex,
                turnIndex,
                cardIndex);
            int allocatedInTurn = CountAllocatedCopiesInTurn(
                cardID,
                turnIndex,
                cardIndex);
            if (allocatedInCycle >= deckCopyCount)
            {
                Debug.LogError(
                    $"[PersetCardController] Card ID [{cardID}] has no unallocated copy left in " +
                    $"draw-pile cycle {cycleIndex + 1} for fixed turn {turnIndex + 1}.");
                continue;
            }

            if (allocatedInTurn >= deckCopyCount)
            {
                Debug.LogError(
                    $"[PersetCardController] Fixed turn {turnIndex + 1} requests card ID [{cardID}] " +
                    $"more times than the {deckCopyCount} physical copies in the deck.");
                continue;
            }

            CardData deckCard = FindDeckCard(deckCards, cardID);
            if (deckCard == null)
            {
                Debug.LogError(
                    $"[PersetCardController] Card ID [{cardID}] does not exist in " +
                    "CardDeckData.InitialDeck or the configured copy count exceeds the deck count.");
                continue;
            }

            result.Add(deckCard);
        }

        AppendRandomFillCards(turnIndex, deckCards, maxCards, result);
        return result;
    }

    private void AppendRandomFillCards(
        int turnIndex,
        List<CardData> deckCards,
        int maxCards,
        List<CardData> result)
    {
        Dictionary<int, Dictionary<string, int>> chosenByCycle =
            new Dictionary<int, Dictionary<string, int>>();
        Dictionary<string, int> chosenInTurn = new Dictionary<string, int>();

        for (int cardIndex = result.Count; cardIndex < maxCards; cardIndex++)
        {
            int cycleIndex = GetDrawPileCycleIndex(turnIndex, cardIndex);
            if (!chosenByCycle.TryGetValue(
                    cycleIndex,
                    out Dictionary<string, int> cycleChoices))
            {
                cycleChoices = new Dictionary<string, int>();
                chosenByCycle.Add(cycleIndex, cycleChoices);
            }

            List<string> eligibleCardIDs = new List<string>();
            HashSet<string> evaluatedCardIDs = new HashSet<string>();
            foreach (CardData deckCard in deckCards)
            {
                if (deckCard == null ||
                    string.IsNullOrWhiteSpace(deckCard.cardID) ||
                    !evaluatedCardIDs.Add(deckCard.cardID))
                {
                    continue;
                }

                int deckCopyCount = CountDeckCopies(deckCards, deckCard.cardID);
                int explicitCycleCount = CountAllocatedCopiesInCycle(
                    deckCard.cardID,
                    cycleIndex,
                    -1,
                    -1);
                cycleChoices.TryGetValue(deckCard.cardID, out int randomCycleCount);
                int explicitTurnCount = CountAllocatedCopiesInTurn(
                    deckCard.cardID,
                    turnIndex,
                    -1);
                chosenInTurn.TryGetValue(deckCard.cardID, out int randomTurnCount);

                if (explicitCycleCount + randomCycleCount >= deckCopyCount ||
                    explicitTurnCount + randomTurnCount >= deckCopyCount)
                {
                    continue;
                }

                eligibleCardIDs.Add(deckCard.cardID);
            }

            if (eligibleCardIDs.Count == 0)
            {
                Debug.LogWarning(
                    $"[PersetCardController] No eligible random card remains for fixed turn " +
                    $"{turnIndex + 1}, position {cardIndex + 1}.");
                break;
            }

            string selectedCardID =
                eligibleCardIDs[UnityEngine.Random.Range(0, eligibleCardIDs.Count)];
            CardData selectedCard = FindDeckCard(deckCards, selectedCardID);
            if (selectedCard == null)
            {
                break;
            }

            result.Add(selectedCard);
            cycleChoices.TryGetValue(selectedCardID, out int selectedCycleCount);
            cycleChoices[selectedCardID] = selectedCycleCount + 1;
            chosenInTurn.TryGetValue(selectedCardID, out int selectedTurnCount);
            chosenInTurn[selectedCardID] = selectedTurnCount + 1;
        }
    }

    private int CountAllocatedCopiesInCycle(
        string cardID,
        int cycleIndex,
        int ignoredTurnIndex,
        int ignoredCardIndex)
    {
        int count = 0;
        if (fixedTurnDraws == null)
        {
            return count;
        }

        for (int turnIndex = 0; turnIndex < fixedTurnDraws.Count; turnIndex++)
        {
            FixedTurnDrawPlan plan = fixedTurnDraws[turnIndex];
            if (plan == null || plan.cardIDs == null)
            {
                continue;
            }

            for (int cardIndex = 0; cardIndex < plan.cardIDs.Count; cardIndex++)
            {
                if (turnIndex == ignoredTurnIndex && cardIndex == ignoredCardIndex)
                {
                    continue;
                }

                if (plan.cardIDs[cardIndex] != cardID ||
                    GetDrawPileCycleIndex(turnIndex, cardIndex) != cycleIndex)
                {
                    continue;
                }

                count++;
            }
        }

        return count;
    }

    private int CountAllocatedCopiesInTurn(
        string cardID,
        int turnIndex,
        int ignoredCardIndex)
    {
        int count = 0;
        if (fixedTurnDraws == null ||
            turnIndex < 0 ||
            turnIndex >= fixedTurnDraws.Count)
        {
            return count;
        }

        FixedTurnDrawPlan plan = fixedTurnDraws[turnIndex];
        if (plan == null || plan.cardIDs == null)
        {
            return count;
        }

        for (int cardIndex = 0; cardIndex < plan.cardIDs.Count; cardIndex++)
        {
            if (cardIndex == ignoredCardIndex)
            {
                continue;
            }

            if (plan.cardIDs[cardIndex] == cardID)
            {
                count++;
            }
        }

        return count;
    }

    private int CountConfiguredCards(FixedTurnDrawPlan plan)
    {
        if (plan == null || plan.cardIDs == null)
        {
            return 0;
        }

        int count = 0;
        foreach (string cardID in plan.cardIDs)
        {
            if (!string.IsNullOrWhiteSpace(cardID))
            {
                count++;
            }
        }

        return count;
    }

    private void ValidateFixedTurnConfiguration()
    {
        if (fixedTurnDraws == null)
        {
            return;
        }

        CardDeckData deckData = DeckData;
        if (deckData == null || deckData.InitialDeck == null)
        {
            Debug.LogError(
                "[PersetCardController] CardDeckData is not assigned. Fixed turn draws require its InitialDeck.");
            return;
        }

        List<CardData> deckCards = GetNormalDeckCards(deckData);

        int drawCount = Mathf.Max(0, cardManager.cardsDrawnEachTurn);
        if (drawCount == 0)
        {
            Debug.LogError(
                "[PersetCardController] CardManager.cardsDrawnEachTurn must be greater than zero for fixed draws.");
        }

        Dictionary<int, Dictionary<string, int>> allocatedCardsByCycle =
            new Dictionary<int, Dictionary<string, int>>();
        for (int turnIndex = 0; turnIndex < fixedTurnDraws.Count; turnIndex++)
        {
            FixedTurnDrawPlan plan = fixedTurnDraws[turnIndex];
            if (plan == null || plan.cardIDs == null || plan.cardIDs.Count == 0)
            {
                Debug.LogWarning(
                    $"[PersetCardController] Fixed turn {turnIndex + 1} has no card configuration.");
                continue;
            }

            int configuredCount = CountConfiguredCards(plan);
            if (configuredCount > drawCount)
            {
                Debug.LogError(
                    $"[PersetCardController] Fixed turn {turnIndex + 1} configures {configuredCount} cards, " +
                    $"but CardManager.cardsDrawnEachTurn is only {drawCount}.");
            }

            Dictionary<string, int> allocatedCardsInTurn =
                new Dictionary<string, int>();
            for (int cardIndex = 0; cardIndex < plan.cardIDs.Count; cardIndex++)
            {
                string cardID = plan.cardIDs[cardIndex];
                if (string.IsNullOrWhiteSpace(cardID))
                {
                    Debug.LogWarning(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} contains an empty card ID.");
                    continue;
                }

                int deckCopyCount = CountDeckCopies(deckCards, cardID);
                if (deckCopyCount == 0)
                {
                    Debug.LogError(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} references card ID [{cardID}], " +
                        "but that ID is missing from CardDeckData.InitialDeck.");
                    continue;
                }

                int cycleIndex = GetDrawPileCycleIndex(turnIndex, cardIndex);
                if (!allocatedCardsByCycle.TryGetValue(
                        cycleIndex,
                        out Dictionary<string, int> cycleAllocations))
                {
                    cycleAllocations = new Dictionary<string, int>();
                    allocatedCardsByCycle.Add(cycleIndex, cycleAllocations);
                }

                cycleAllocations.TryGetValue(cardID, out int allocatedCount);
                cycleAllocations[cardID] = allocatedCount + 1;

                allocatedCardsInTurn.TryGetValue(cardID, out int turnAllocatedCount);
                allocatedCardsInTurn[cardID] = turnAllocatedCount + 1;

                bool exceedsCycleCount = cycleAllocations[cardID] > deckCopyCount;
                bool exceedsTurnCount = allocatedCardsInTurn[cardID] > deckCopyCount;
                if (exceedsCycleCount)
                {
                    Debug.LogError(
                        $"[PersetCardController] Draw-pile cycle {cycleIndex + 1} allocates card ID " +
                        $"[{cardID}] {cycleAllocations[cardID]} times for fixed turn {turnIndex + 1}, " +
                        $"but CardDeckData.InitialDeck only contains {deckCopyCount} copies.");
                }

                if (exceedsTurnCount)
                {
                    Debug.LogError(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} allocates card ID [{cardID}] " +
                        $"{allocatedCardsInTurn[cardID]} times, but the deck only contains " +
                        $"{deckCopyCount} physical copies.");
                }

                if (exceedsCycleCount || exceedsTurnCount)
                {
                    continue;
                }

                CardData card = FindDeckCard(deckCards, cardID);
                if (card.type == CardType.Ability || AbilityCore.HasAbilityEffect(card))
                {
                    Debug.LogWarning(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} contains exhausted card [{card.cardName}]. " +
                        "It cannot be recovered from the exhaust pile if it has already been played.");
                }
            }
        }
    }

    private static int CountDeckCopies(List<CardData> deckCards, string cardID)
    {
        int count = 0;
        foreach (CardData card in deckCards)
        {
            if (card != null && card.cardID == cardID)
            {
                count++;
            }
        }

        return count;
    }

    private static List<CardData> GetNormalDeckCards(CardDeckData deckData)
    {
        List<CardData> deckCards = new List<CardData>();
        if (deckData == null || deckData.InitialDeck == null)
        {
            return deckCards;
        }

        foreach (CardData card in deckData.InitialDeck)
        {
            if (card != null && card.type != CardType.Special)
            {
                deckCards.Add(card);
            }
        }

        return deckCards;
    }

    private static int CountNormalDeckCards(CardDeckData deckData)
    {
        int count = 0;
        if (deckData == null || deckData.InitialDeck == null)
        {
            return count;
        }

        foreach (CardData card in deckData.InitialDeck)
        {
            if (card != null && card.type != CardType.Special)
            {
                count++;
            }
        }

        return count;
    }

    private static CardData FindDeckCard(List<CardData> deckCards, string cardID)
    {
        foreach (CardData card in deckCards)
        {
            if (card != null && card.cardID == cardID)
            {
                return card;
            }
        }

        return null;
    }

#if UNITY_EDITOR
    private void Reset()
    {
        cardManager = GetComponent<CardManager>();
    }
#endif
}
