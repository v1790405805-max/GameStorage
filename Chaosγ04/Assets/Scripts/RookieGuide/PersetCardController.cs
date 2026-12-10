using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class FixedTurnDrawPlan
{
    [Tooltip("本回合固定抽取的普通牌，按列表顺序进入抽牌堆。")]
    public List<CardData> cards = new List<CardData>();
}

/// <summary>
/// Applies per-round fixed draw plans, then rebuilds the random draw pile
/// from the fixed cards after the configured rounds finish.
/// </summary>
[DefaultExecutionOrder(10000)]
public class PersetCardController : MonoBehaviour, ITurnStateListener
{
    [Header("引用配置")]
    [SerializeField] private CardManager cardManager;

    [Header("固定回合配置")]
    [Tooltip("列表长度就是固定抽牌回合数。每个元素配置对应回合固定抽取的普通牌。")]
    [SerializeField] private List<FixedTurnDrawPlan> fixedTurnDraws = new List<FixedTurnDrawPlan>();

    private int originalCardsDrawnEachTurn;
    private bool randomMode;
    private bool fixedDeckApplied;

    public bool IsRandomMode => randomMode;
    public bool IsFixedDeckApplied => fixedDeckApplied;
    public int FixedTurnCount => fixedTurnDraws == null ? 0 : fixedTurnDraws.Count;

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

        originalCardsDrawnEachTurn = Mathf.Max(0, cardManager.cardsDrawnEachTurn);
        ValidateFixedTurnConfiguration();

        if (FixedTurnCount == 0)
        {
            randomMode = true;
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
        List<CardData> turnCards = BuildTurnCards(plan);
        if (turnCards.Count == 0)
        {
            Debug.LogError(
                $"[PersetCardController] Fixed turn {turnIndex + 1} has no valid normal cards.");
            return;
        }

        if (fixedDeckApplied && cardManager.drawPile.Count > 0)
        {
            cardManager.discardPile.AddRange(cardManager.drawPile);
        }

        cardManager.drawPile.Clear();
        cardManager.drawPile.AddRange(turnCards);
        cardManager.cardsDrawnEachTurn = turnCards.Count;
        fixedDeckApplied = true;
        cardManager.NotifyPileStateChanged();

        Debug.Log(
            $"[PersetCardController] Prepared fixed turn {turnIndex + 1} with {turnCards.Count} normal cards.");
    }

    private void EnterRandomMode()
    {
        if (randomMode)
        {
            return;
        }

        int expectedCardCount = CountConfiguredNormalCards();
        List<CardData> randomDeck = CollectFixedCardsFromPiles();

        cardManager.drawPile.Clear();
        cardManager.drawPile.AddRange(randomDeck);
        Shuffle(cardManager.drawPile);
        cardManager.cardsDrawnEachTurn = originalCardsDrawnEachTurn;
        randomMode = true;
        cardManager.NotifyPileStateChanged();

        if (randomDeck.Count != expectedCardCount)
        {
            Debug.LogError(
                $"[PersetCardController] Expected {expectedCardCount} fixed cards for the random deck, " +
                $"but only {randomDeck.Count} were recovered from the draw and discard piles.");
        }

        int round = TurnManager.Instance != null
            ? TurnManager.Instance.currentRoundCount
            : 0;
        Debug.Log(
            $"[PersetCardController] Random draw mode enabled at round {round} with {randomDeck.Count} cards.");
    }

    private List<CardData> BuildTurnCards(FixedTurnDrawPlan plan)
    {
        List<CardData> result = new List<CardData>();
        if (plan == null || plan.cards == null)
        {
            return result;
        }

        foreach (CardData card in plan.cards)
        {
            if (card == null || card.type == CardType.Special)
            {
                continue;
            }

            result.Add(card.Clone());
        }

        return result;
    }

    private List<CardData> CollectFixedCardsFromPiles()
    {
        List<CardData> result = new List<CardData>();
        if (fixedTurnDraws == null)
        {
            return result;
        }

        foreach (FixedTurnDrawPlan plan in fixedTurnDraws)
        {
            if (plan == null || plan.cards == null)
            {
                continue;
            }

            foreach (CardData plannedCard in plan.cards)
            {
                if (plannedCard == null || plannedCard.type == CardType.Special)
                {
                    continue;
                }

                if (TryTakeMatchingCard(cardManager.discardPile, plannedCard, out CardData recoveredCard) ||
                    TryTakeMatchingCard(cardManager.drawPile, plannedCard, out recoveredCard))
                {
                    result.Add(recoveredCard);
                }
                else
                {
                    Debug.LogError(
                        $"[PersetCardController] Fixed card [{plannedCard.cardName}] was not found in the draw or discard pile.");
                }
            }
        }

        return result;
    }

    private int CountConfiguredNormalCards()
    {
        int count = 0;
        if (fixedTurnDraws == null)
        {
            return count;
        }

        foreach (FixedTurnDrawPlan plan in fixedTurnDraws)
        {
            if (plan == null || plan.cards == null)
            {
                continue;
            }

            foreach (CardData card in plan.cards)
            {
                if (card != null && card.type != CardType.Special)
                {
                    count++;
                }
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

        for (int turnIndex = 0; turnIndex < fixedTurnDraws.Count; turnIndex++)
        {
            FixedTurnDrawPlan plan = fixedTurnDraws[turnIndex];
            if (plan == null || plan.cards == null || plan.cards.Count == 0)
            {
                Debug.LogWarning(
                    $"[PersetCardController] Fixed turn {turnIndex + 1} has no card configuration.");
                continue;
            }

            foreach (CardData card in plan.cards)
            {
                if (card == null)
                {
                    Debug.LogWarning(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} contains a null card entry.");
                    continue;
                }

                if (card.type == CardType.Special)
                {
                    Debug.LogWarning(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} contains Special card [{card.cardName}]. " +
                        "Special cards are handled by the existing special-card flow and will be skipped.");
                    continue;
                }

                if (card.type == CardType.Ability || AbilityCore.HasAbilityEffect(card))
                {
                    Debug.LogWarning(
                        $"[PersetCardController] Fixed turn {turnIndex + 1} contains exhausted card [{card.cardName}]. " +
                        "It cannot be recovered from the discard pile if it has been played.");
                }
            }
        }
    }

    private static bool TryTakeMatchingCard(
        List<CardData> pile,
        CardData plannedCard,
        out CardData matchingCard)
    {
        for (int i = 0; i < pile.Count; i++)
        {
            if (!CardMatches(pile[i], plannedCard))
            {
                continue;
            }

            matchingCard = pile[i];
            pile.RemoveAt(i);
            return true;
        }

        matchingCard = null;
        return false;
    }

    private static bool CardMatches(CardData runtimeCard, CardData plannedCard)
    {
        if (runtimeCard == null)
        {
            return false;
        }

        if (runtimeCard == plannedCard)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(runtimeCard.cardID) || !string.IsNullOrEmpty(plannedCard.cardID))
        {
            return runtimeCard.cardID == plannedCard.cardID;
        }

        return !string.IsNullOrEmpty(runtimeCard.cardName) &&
               runtimeCard.cardName == plannedCard.cardName;
    }

    private static void Shuffle(List<CardData> cards)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            CardData temp = cards[i];
            int randomIndex = UnityEngine.Random.Range(i, cards.Count);
            cards[i] = cards[randomIndex];
            cards[randomIndex] = temp;
        }
    }

#if UNITY_EDITOR
    private void Reset()
    {
        cardManager = GetComponent<CardManager>();
    }
#endif
}
