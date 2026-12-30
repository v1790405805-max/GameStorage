using System;
using System.Collections.Generic;
using UnityEngine;

public class BattleConditionManager : MonoBehaviour
{
    public enum Combination
    {
        [InspectorName("满足任意条件")] Any,
        [InspectorName("满足全部条件")] All,
        [InspectorName("按顺序完成")] Sequence
    }

    public enum ConditionType
    {
        [InspectorName("消灭全部怪物")] KillAllMonsters,
        [InspectorName("击杀指定怪物")] KillSpecificMonster,
        [InspectorName("到达指定地格")] ReachGridPosition,
        [InspectorName("存活指定回合")] SurviveTurns
    }

    [Serializable]
    public class Condition
    {
        public ConditionType type;
        public MonsterStats targetMonster;
        public CellManager targetCell;
        [Min(0)] public float settlementDelay = 0.2f;
        [Min(1)] public int turns = 1;

        // Keep the death event even if the monster is destroyed before card resolution.
        [NonSerialized] public bool targetKilled;
        [NonSerialized] public bool wasSatisfied;
    }

    public static BattleConditionManager Instance { get; private set; }
    public event Action<ConditionType, CellManager> ConditionCompleted;
    public event Action BattleWon;
    public bool HasWon { get; private set; }
    internal bool IsSettling => isBattleEnded || (landedCell != null && evaluationPending) ||
        lastDeathFrame == Time.frameCount;

    [Header("胜利条件")]
    [SerializeField, InspectorName("组合方式")] private Combination combination;
    // Scenes predating configurable conditions keep their original clear-all rule.
    [SerializeField, InspectorName("条件列表")] private List<Condition> conditions =
        new List<Condition> { new Condition() };

    [Header("战斗结算")]
    public BattleRewardUI rewardUI;
    public string mapSceneName = "1_Map_Scene";
    [SerializeField, InspectorName("输出判定日志")] private bool logProgress;

    private PlayerMoveController player;
    private TurnManager turns;
    private bool started;
    private bool isBattleEnded;
    private bool evaluationPending;
    private int sequenceIndex;
    private int lastDeathFrame = -1;
    private CellManager landedCell;
    private float landedAt;

    public bool HasCondition(ConditionType type, CellManager cell = null) =>
        conditions.Exists(c => c.type == type &&
            (type != ConditionType.ReachGridPosition || c.targetCell == cell));

    [Serializable]
    public class Progress
    {
        public int step;
        public bool hadDeath;
        public bool[] kills;
    }

    public Progress CaptureProgress() => new Progress
    {
        step = sequenceIndex,
        hadDeath = lastDeathFrame >= 0,
        kills = conditions.ConvertAll(c => c.targetKilled).ToArray()
    };

    public void RestoreProgress(Progress progress)
    {
        if (isBattleEnded) return;
        sequenceIndex = progress != null && progress.step < conditions.Count ? progress.step : 0;
        lastDeathFrame = progress != null && progress.hadDeath ? Time.frameCount : -1;
        for (int i = 0; i < conditions.Count; i++)
        {
            conditions[i].targetKilled = progress?.kills != null && i < progress.kills.Length && progress.kills[i];
            conditions[i].wasSatisfied = false;
        }
        landedCell = null;
        RequestEvaluation();
    }

    private void Awake()
    {
        Instance = this;
    }

    private void OnEnable()
    {
        MonsterStats.OnAnyMonsterDiedWithStats += OnMonsterDied;
        if (started) SubscribeToScene();
    }

    private void Start()
    {
        started = true;
        SubscribeToScene();
    }

    private void SubscribeToScene()
    {
        player = FindFirstObjectByType<PlayerMoveController>();
        turns = TurnManager.Instance;

        if (player != null) player.MovementCompleted += OnMovementCompleted;
        if (turns != null) turns.TurnStateChanged += OnTurnChanged;
        RequestEvaluation();
    }

    private void OnDisable()
    {
        MonsterStats.OnAnyMonsterDiedWithStats -= OnMonsterDied;
        if (player != null) player.MovementCompleted -= OnMovementCompleted;
        if (turns != null) turns.TurnStateChanged -= OnTurnChanged;
        landedCell = null;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void RequestEvaluation() => evaluationPending = true;

    private void OnTurnChanged(TurnState state)
    {
        if (state == TurnState.Player) RequestEvaluation();
    }

    private void OnMovementCompleted(CellManager cell)
    {
        landedCell = cell;
        landedAt = Time.time;
        RequestEvaluation();
    }

    private void OnMonsterDied(MonsterStats monster)
    {
        if (isBattleEnded) return;
        lastDeathFrame = Time.frameCount;
        for (int i = 0; i < conditions.Count; i++)
        {
            if (combination == Combination.Sequence && i != sequenceIndex) continue;
            Condition condition = conditions[i];
            if (condition.type == ConditionType.KillSpecificMonster &&
                condition.targetMonster == monster)
                condition.targetKilled = true;
        }
        RequestEvaluation();
    }

    private void LateUpdate()
    {
        if (SaveManager.Pending != null || !evaluationPending || isBattleEnded || conditions.Count == 0) return;

        // Other death listeners can start a new wave during the same frame.
        if (lastDeathFrame == Time.frameCount ||
            (turns != null && turns.IsDeployingEnemies) ||
            (CardManager.Instance != null && CardManager.Instance.IsCardActionInProgress))
            return;

        evaluationPending = false;
        if (combination == Combination.Sequence)
        {
            Condition current = conditions[sequenceIndex];
            if (!IsSatisfied(current)) return;
            sequenceIndex++;
            // A move made before unlocking an exit cannot also complete that exit.
            landedCell = null;
            if (logProgress) Debug.Log($"[战斗目标] 已完成 {sequenceIndex}/{conditions.Count}", this);
            NotifyConditionCompleted(current);
            if (sequenceIndex < conditions.Count)
            {
                RequestEvaluation();
                return;
            }
        }
        else
        {
            int satisfiedCount = 0;
            foreach (Condition condition in conditions)
            {
                bool satisfied = IsSatisfied(condition);
                bool newlySatisfied = satisfied && !condition.wasSatisfied;
                condition.wasSatisfied = satisfied;
                if (satisfied) satisfiedCount++;
                if (newlySatisfied) NotifyConditionCompleted(condition);
            }
            if (satisfiedCount == 0 || (combination == Combination.All && satisfiedCount < conditions.Count))
                return;
        }

        TriggerVictory();
    }

    private void NotifyConditionCompleted(Condition condition)
    {
        // A failed presentation callback must not prevent progression or settlement.
        try
        {
            ConditionCompleted?.Invoke(condition.type, condition.targetCell);
        }
        catch (Exception error)
        {
            Debug.LogException(error, this);
        }
    }

    private bool IsSatisfied(Condition condition)
    {
        switch (condition.type)
        {
            case ConditionType.KillAllMonsters:
                return lastDeathFrame >= 0 && AreAllRegisteredMonstersDead();

            case ConditionType.KillSpecificMonster:
                return condition.targetKilled;

            case ConditionType.ReachGridPosition:
                if (condition.targetCell == null || player == null || player.IsMoving ||
                    landedCell != condition.targetCell || player.PlayerOccupiedCell != landedCell)
                    return false;

                if (Time.time - landedAt >= condition.settlementDelay) return true;
                RequestEvaluation();
                return false;

            case ConditionType.SurviveTurns:
                // Round 1 starts before any enemy turn has been survived.
                return turns != null && turns.currentRoundCount > Mathf.Max(1, condition.turns);

            default:
                return false;
        }
    }

    private static bool AreAllRegisteredMonstersDead()
    {
        MonsterIdentitySystem system = MonsterIdentitySystem.Instance;
        if (system == null) return false;
        foreach (MonsterIdentityManager monster in system.GetAllMonsters())
        {
            if (monster == null) continue;
            MonsterStats stats = monster.GetComponent<MonsterStats>();
            if (stats == null || !stats.IsDead) return false;
        }
        return true;
    }

    public void TriggerVictory()
    {
        if (isBattleEnded) return;
        isBattleEnded = true;
        HasWon = true;
        var run = RunDataManager.Instance;
        var stats = CombatStatsManager.Instance;
        if (run != null && stats != null)
            run.ModifyPlayerHP(stats.currentHP - run.playerCurrentHP);
        Debug.Log("【战斗结束】玩家胜利！");

        try
        {
            BattleWon?.Invoke();
        }
        catch (Exception error)
        {
            Debug.LogException(error, this);
        }

        if (RunDataManager.Instance != null && RunDataManager.Instance.currentNodeType == MapNodeType.Boss)
        {
            string destination = RunDataManager.Instance.FinishBoss(mapSceneName);
            if (!string.IsNullOrEmpty(destination) && LoadingManager.CanLoad(destination))
            {
                if (run.pendingVictorySummary) SaveManager.End();
                else SaveManager.Travel(destination);
                LoadingManager.Load(destination);
            }
            return;
        }

        if (rewardUI != null)
            rewardUI.ShowVictoryReward();
        else
            Debug.LogWarning("[战斗结算] 未绑定 Reward UI，无法显示胜利奖励。", this);
    }

    internal void RestoreReward(List<CardData> cards)
    {
        isBattleEnded = HasWon = true;
        rewardUI.ShowRewardCards(cards);
    }

    public void TriggerDefeat()
    {
        if (isBattleEnded) return;
        isBattleEnded = true;
        SaveManager.End();
        Debug.Log("【战斗结束】玩家失败！");
        if (rewardUI != null) rewardUI.ShowDefeat();
    }
}
