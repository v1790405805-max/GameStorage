using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public interface ITurnStateListener
{
    void OnTurnActivated();
    void OnTurnDeactivated();
}

public enum TurnState
{
    Player,
    Enemy
}

public enum TurnPhase
{
    None,
    Draw,
    PlayerAction,
    EnemyAction,
    Counter,
    Discard
}

public class TurnManager : MonoBehaviour
{
    public static TurnManager Instance { get; private set; }
    public event Action<TurnState> TurnStateChanged;

    [Header("回合状态配置")]
    [SerializeField] private TurnState currentTurn = TurnState.Player;
    public TurnState CurrentTurn => currentTurn;

    [SerializeField] private TurnPhase currentPhase = TurnPhase.None;
    public TurnPhase CurrentPhase => currentPhase;
    public bool IsPlayerTurn => currentTurn == TurnState.Player;
    public bool IsEnemyTurn => currentTurn == TurnState.Enemy;
    public bool IsPlayerActionPhase =>
        currentTurn == TurnState.Player &&
        currentPhase == TurnPhase.PlayerAction;
    public bool IsCounterPhase =>
        currentTurn == TurnState.Enemy &&
        currentPhase == TurnPhase.Counter;

    [Header("回合计数器")]
    [Tooltip("当前是第几个回合")]
    public int currentRoundCount = 0;

    [Tooltip("用来显示回合数的 UI 文本")]
    public TextMeshProUGUI turnCounterText;

    [Header("我方行为逻辑脚本（玩家回合开启，敌方回合关闭）")]
    [SerializeField] private List<MonoBehaviour> playerBehaviours = new List<MonoBehaviour>();

    [Header("敌方行为管理器列表（按顺序执行行动）")]
    [SerializeField] private List<MonsterActionManager> enemyBehaviours = new List<MonsterActionManager>();

    private Coroutine enemyTurnCoroutine;
    private Coroutine drawPhaseWatcherCoroutine;
    private int enemyBehaviourDeploymentHolds;
    public bool IsDeployingEnemies => enemyBehaviourDeploymentHolds > 0;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CounterTimeManager.EnsureInstance(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance != this)
        {
            return;
        }

        Instance = null;
    }

    private void Start()
    {
        currentRoundCount = 0;

        if (CombatStatsManager.Instance != null && CombatStatsManager.Instance.hasSavedGame)
        {
            Debug.Log("========== 检测到战斗存档，正在准备恢复游戏 ==========");
            StartCoroutine(RestoreGameFromSaveRoutine());
        }
        else
        {
            currentTurn = TurnState.Player;

            if (CombatStatsManager.Instance != null)
            {
                CombatStatsManager.Instance.InitializeCombatStats();
            }

            SaveManager.Ready();
            StartNewPlayerTurn();
        }
    }

    private IEnumerator RestoreGameFromSaveRoutine()
    {
        yield return null;

        try
        {
            var save = SaveManager.Pending;
            if (save.stage == SaveStage.Reward)
            {
                BattleConditionManager.Instance.RestoreReward(save.rewards.ConvertAll(SaveManager.Catalog.Get));
            }
            else
            {
                currentTurn = TurnState.Player;
                SLManager.Instance.ResumeBattle(save);
                SetPhase(TurnPhase.PlayerAction);
                // Do not replay turn-start callbacks (draw, buffs, tutorial presets).
                foreach (var behaviour in playerBehaviours)
                    if (behaviour) behaviour.enabled = true;
                TurnStateChanged?.Invoke(currentTurn);
                SaveManager.Ready();
                if (GuideManager.Instance) GuideManager.Instance.ResumeGuide(save);
            }
            CombatStatsManager.Instance.hasSavedGame = false;
        }
        catch (Exception e) { SaveManager.AbortRestore(e); }
    }

    public void OnEndRoundButtonPressed()
    {
        if (CardManager.Instance != null &&
            CardManager.Instance.IsCardActionInProgress)
        {
            Debug.LogWarning("卡牌行动尚未完成，不能结束回合。");
            return;
        }

        if (!IsPlayerActionPhase)
        {
            Debug.LogWarning("只有玩家行动阶段可以结束回合。");
            return;
        }

        SetTurn(TurnState.Enemy);
    }

    public void SetTurn(TurnState newTurn)
    {
        if (CardManager.Instance != null &&
            CardManager.Instance.IsCardActionInProgress)
        {
            Debug.LogWarning("[TurnManager] 卡牌行动期间禁止切换回合。");
            return;
        }

        if (CombatStatsManager.Instance != null && CombatStatsManager.Instance.currentHP <= 0)
        {
            return;
        }

        if (currentTurn == newTurn) return;

        if (drawPhaseWatcherCoroutine != null)
        {
            StopCoroutine(drawPhaseWatcherCoroutine);
            drawPhaseWatcherCoroutine = null;
        }

        if (enemyTurnCoroutine != null)
        {
            StopCoroutine(enemyTurnCoroutine);
            enemyTurnCoroutine = null;
        }

        currentTurn = newTurn;
        ApplyTurnState();
    }

    private void ApplyTurnState()
    {
        bool isPlayerTurn = (currentTurn == TurnState.Player);

        if (isPlayerTurn)
        {
            StartNewPlayerTurn();
        }
        else
        {
            StartEnemyTurn();
        }
    }

    private void StartNewPlayerTurn()
    {
        currentRoundCount++;
        UpdateTurnCounterUI();

        Debug.Log($"========== 第 {currentRoundCount} 回合 / 抽牌阶段开始 ==========");
        SetPhase(TurnPhase.Draw);

        SetGroupState(playerBehaviours, true);
        BattleCameraController.Instance?.SetOverviewMode(false);
        BattleCameraController.Instance?.FocusOnPlayerCell();

        TurnStateChanged?.Invoke(currentTurn);

        if (CombatStatsManager.Instance != null)
        {
            CombatStatsManager.Instance.ResetForNewTurn(decayArmor: currentRoundCount > 1);
        }

        AbilityCore.NotifyPlayerTurnStarted();

        if (CardManager.Instance != null)
        {
            CardManager.Instance.StartDrawPhase();
            drawPhaseWatcherCoroutine = StartCoroutine(WaitForDrawPhaseCompletion());
        }
        else
        {
            SetPhase(TurnPhase.PlayerAction);
        }
    }

    private IEnumerator WaitForDrawPhaseCompletion()
    {
        yield return null;

        while (IsPlayerTurn &&
               currentPhase == TurnPhase.Draw &&
               CardManager.Instance != null &&
               CardManager.Instance.IsDealingCards)
        {
            yield return null;
        }

        if (IsPlayerTurn && currentPhase == TurnPhase.Draw)
        {
            SetPhase(TurnPhase.PlayerAction);
        }

        drawPhaseWatcherCoroutine = null;
    }

    private void StartEnemyTurn()
    {
        Debug.Log($"========== 第 {currentRoundCount} 回合 / 敌方行动阶段开始 ==========");

        SetPhase(TurnPhase.EnemyAction);
        SetGroupState(playerBehaviours, false);
        BattleCameraController.Instance?.SetOverviewMode(true);
        AbilityCore.NotifyEnemyTurnStarted();

        TurnStateChanged?.Invoke(currentTurn);

        enemyTurnCoroutine = StartCoroutine(ExecuteEnemyTurnSequence());
    }

    private IEnumerator ExecuteEnemyTurnSequence()
    {
        int enemyBehaviourIndex = 0;

        while (true)
        {
            while (enemyBehaviourIndex < enemyBehaviours.Count)
            {
                if (CombatStatsManager.Instance != null &&
                    CombatStatsManager.Instance.currentHP <= 0)
                {
                    yield break;
                }

                while (CardManager.Instance != null &&
                       CardManager.Instance.IsCardActionInProgress)
                {
                    yield return null;
                }

                var monsterMgr = enemyBehaviours[enemyBehaviourIndex];
                enemyBehaviourIndex++;
                if (monsterMgr == null)
                {
                    continue;
                }

                bool isFinished = false;
                Action finishHandler = null;

                finishHandler = () =>
                {
                    isFinished = true;
                    monsterMgr.OnSequenceFinished -= finishHandler;
                };

                monsterMgr.OnSequenceFinished += finishHandler;
                monsterMgr.OnTurnActivated();

                yield return new WaitUntil(
                    () => isFinished ||
                          monsterMgr == null ||
                          !monsterMgr.gameObject.activeInHierarchy);

                if (!isFinished && monsterMgr != null)
                {
                    monsterMgr.OnSequenceFinished -= finishHandler;
                }
            }

            // 反击击杀最后一名行动者时，怪物序列会先于反击牌结算结束。
            // 等待结算和增援都完成，再检查是否还有敌人需要行动。
            while (enemyBehaviourDeploymentHolds > 0 ||
                   (CardManager.Instance != null && CardManager.Instance.IsCardActionInProgress))
            {
                yield return null;
            }

            // A deployment can add managers after the existing roster has been
            // exhausted. Re-check before leaving the current enemy turn.
            if (enemyBehaviourIndex >= enemyBehaviours.Count)
            {
                break;
            }
        }

        enemyBehaviours.RemoveAll(monsterManager => monsterManager == null);

        if (CombatStatsManager.Instance != null &&
            CombatStatsManager.Instance.currentHP <= 0)
        {
            enemyTurnCoroutine = null;
            yield break;
        }

        SetPhase(TurnPhase.Discard);
        BattleCameraController.Instance?.SetOverviewMode(false);
        BattleCameraController.Instance?.FocusOnPlayerCell();
        yield return PlayDiscardPhase();

        // 弃牌触发的卡牌效果也必须结算完，否则 SetTurn 会拒绝切换。
        while (CardManager.Instance != null && CardManager.Instance.IsCardActionInProgress)
        {
            yield return null;
        }

        enemyTurnCoroutine = null;
        SetTurn(TurnState.Player);
    }

    private IEnumerator PlayDiscardPhase()
    {
        CardManager cardManager = CardManager.Instance;
        if (cardManager == null || !cardManager.StartDiscardPhase())
        {
            yield return null;
            yield break;
        }

        while (cardManager != null && cardManager.IsDealingCards)
        {
            yield return null;
        }
    }

    public bool EnterCounterPhase()
    {
        if (!IsEnemyTurn || currentPhase != TurnPhase.EnemyAction)
        {
            return false;
        }

        SetPhase(TurnPhase.Counter);
        return currentPhase == TurnPhase.Counter;
    }

    public void ExitCounterPhase()
    {
        if (IsEnemyTurn && currentPhase == TurnPhase.Counter)
        {
            SetPhase(TurnPhase.EnemyAction);
        }
    }

    private void SetPhase(TurnPhase newPhase)
    {
        if (currentPhase == newPhase)
        {
            return;
        }

        if (!IsPhaseValidForTurn(currentTurn, newPhase))
        {
            Debug.LogWarning(
                $"[TurnManager] 阶段 {newPhase} 不属于当前回合 {currentTurn}，切换被忽略。");
            return;
        }

        currentPhase = newPhase;
        Debug.Log($"[TurnManager] {currentTurn} 回合进入 {currentPhase} 阶段。");
    }

    private static bool IsPhaseValidForTurn(TurnState turn, TurnPhase phase)
    {
        return turn == TurnState.Player
            ? phase == TurnPhase.Draw || phase == TurnPhase.PlayerAction
            : phase == TurnPhase.EnemyAction ||
              phase == TurnPhase.Counter ||
              phase == TurnPhase.Discard;
    }

    private void SetGroupState(List<MonoBehaviour> group, bool active)
    {
        foreach (var behaviour in group)
        {
            if (behaviour == null) continue;

            if (!active && behaviour.enabled && behaviour is ITurnStateListener listenerBeforeOff)
            {
                listenerBeforeOff.OnTurnDeactivated();
            }

            behaviour.enabled = active;

            if (active && behaviour is ITurnStateListener listenerAfterOn)
            {
                listenerAfterOn.OnTurnActivated();
            }
        }
    }

    public void RegisterPlayerBehaviour(MonoBehaviour behaviour)
    {
        if (behaviour == null || playerBehaviours.Contains(behaviour)) return;
        playerBehaviours.Add(behaviour);
        behaviour.enabled = (currentTurn == TurnState.Player);
    }

    internal int ActionOrder(MonsterIdentityManager monster)
    {
        var manager = monster.GetComponentInChildren<MonsterActionManager>(true);
        return manager ? enemyBehaviours.IndexOf(manager) : -1;
    }

    internal void RestoreActionOrder(List<MonsterStateSnapshot> snapshots)
    {
        var positions = new Dictionary<string, int>();
        foreach (var snapshot in snapshots)
            if (snapshot.actionOrder >= 0) positions[snapshot.key] = snapshot.actionOrder;

        int Position(MonsterActionManager action)
        {
            var identity = action.GetComponentInParent<MonsterIdentityManager>();
            return identity && positions.TryGetValue(identity.SaveKey, out int index)
                ? index : int.MaxValue;
        }
        enemyBehaviours.RemoveAll(action => !action);
        enemyBehaviours.Sort((a, b) => Position(a).CompareTo(Position(b)));
    }

    public void RegisterEnemyBehaviour(MonsterActionManager behaviour)
    {
        if (behaviour == null || enemyBehaviours.Contains(behaviour)) return;
        enemyBehaviours.Add(behaviour);
    }

    public void BeginEnemyBehaviourDeployment()
    {
        enemyBehaviourDeploymentHolds++;
    }

    public void EndEnemyBehaviourDeployment()
    {
        enemyBehaviourDeploymentHolds =
            Mathf.Max(0, enemyBehaviourDeploymentHolds - 1);
    }

    public void UnregisterPlayerBehaviour(MonoBehaviour behaviour) => playerBehaviours.Remove(behaviour);

    public void UnregisterEnemyBehaviour(MonsterActionManager behaviour)
    {
        if (behaviour == null) return;

        int index = enemyBehaviours.IndexOf(behaviour);
        if (index >= 0)
        {
            // 保留空位，避免敌方回合协程迭代期间删除元素导致后续怪物被跳过。
            enemyBehaviours[index] = null;
        }
    }

    public void RestoreRoundCount(int savedRound)
    {
        currentRoundCount = savedRound;
        UpdateTurnCounterUI();
        Debug.Log($"[TurnManager] 已从存档恢复回合数：第 {currentRoundCount} 回合");
    }

    private void UpdateTurnCounterUI()
    {
        if (turnCounterText != null)
        {
            turnCounterText.text = $"{currentRoundCount}";
        }
    }
}
