using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 本回合首次打出 Attack 类型卡牌时，强制清空行动力（ActionPoint）。
/// 规则自动注册，无需挂载到场景对象。
/// </summary>
public static class ZeroOutActionPoint_WhenUseAttackCard
{
    private static int trackedRound = int.MinValue;
    private static bool hasZeroedActionPointThisTurn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        CardManager.CardPlayed -= HandleCardPlayed;
        CardManager.CardPlayed += HandleCardPlayed;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleCardPlayed(
        CardData card,
        int cardsPlayedBeforeThisCard)
    {
        if (card == null)
        {
            return;
        }

        TurnManager turnManager = TurnManager.Instance;
        if (turnManager == null)
        {
            return;
        }

        int currentRound = turnManager.currentRoundCount;
        if (trackedRound != currentRound || cardsPlayedBeforeThisCard == 0)
        {
            trackedRound = currentRound;
            hasZeroedActionPointThisTurn = false;
        }

        if (hasZeroedActionPointThisTurn || card.type != CardType.Attack)
        {
            return;
        }

        CombatStatsManager combatStats = CombatStatsManager.Instance;
        if (combatStats == null)
        {
            return;
        }

        hasZeroedActionPointThisTurn = true;
        combatStats.ClearActionPoint();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single)
        {
            return;
        }

        CombatStatsManager combatStats = CombatStatsManager.Instance;
        if (combatStats == null || !combatStats.hasSavedGame)
        {
            ResetForNewTurn();
        }
    }

    private static void ResetForNewTurn()
    {
        trackedRound = int.MinValue;
        hasZeroedActionPointThisTurn = false;
    }
}
