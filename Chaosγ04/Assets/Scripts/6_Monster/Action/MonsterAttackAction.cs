using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static TMPro.Examples.ObjectSpin;

/// <summary>
/// 怪物攻击/行为范围的数学形状。
/// </summary>
public enum MonsterAttackRangeType
{
    Point = 0, // 仅自身/单点（用于叠甲、加攻、切换模式）
    Straight = 1,
    Diamond = 2,
    Square = 3
}

/// <summary>
/// 攻击范围内部的可选区域模式。
/// 具体攻击目标始终由仇恨系统选出。
/// </summary>
public enum MonsterTargetSelectMode
{
    AnyCell,
    EdgeOnly,
    Aoe,
    AQuarterCircle,
    HalfRange
}

/// <summary>
/// 怪物万能行为脚本：支持攻击、叠甲、加攻、上 Debuff、切换模式等行为。
/// 已接入动画 Hit 关键帧事件同步结算与后摇控制。
/// </summary>
public class MonsterAttackAction : MonsterAttackActionBase
{
    [Header("攻击标识")]
    [Tooltip("用于区分不同攻击类型的稳定 ID，例如 Dog_Bite、Crocodile_TailSwipe。")]
    [SerializeField] private string attackID = string.Empty;

    [Header("行为类型配置")]
    [Tooltip("选择该动作的具体行为：攻击 / 叠甲 / 加攻 / 上Debuff / 切换模式")]
    [SerializeField] private MonsterIntentType actionType = MonsterIntentType.MeleeAttack;
    [Tooltip("叠甲值 / 加攻层数 / Debuff层数（非攻击行为使用）")]
    [SerializeField, Min(0)] private int effectValue = 5;

    [Header("攻击数值")]
    [Tooltip("本次攻击的基础伤害，最终伤害会叠加 MonsterStats 中的 AttackBuff。")]
    [SerializeField, Min(0)] private int attackDamage = 1;

    [Header("攻击范围")]
    [Tooltip("攻击范围使用的数学形状。Point 仅作用于自身所在格。")]
    [SerializeField]
    private MonsterAttackRangeType rangeType =
        MonsterAttackRangeType.Diamond;
    [Tooltip("攻击范围的最大格子距离。")]
    [SerializeField, Min(0)] private int attackRange = 1;
    [Tooltip("攻击范围内可选区域的模式。具体目标仍由仇恨系统选出；Aoe / AQuarterCircle / HalfRange 会作用于模式选中的整片区域。")]
    [SerializeField]
    private MonsterTargetSelectMode targetSelectMode =
        MonsterTargetSelectMode.AnyCell;

    [Header("攻击移动约束")]
    [Tooltip("勾选后 Planner 禁止怪物在本次攻击前移动，本回合只会在原地行动。")]
    [SerializeField] private bool blocksMovementBeforeAttack;

    [Header("攻击目标约束")]
    [Tooltip("仅特殊攻击使用。勾选后，攻击范围内没有有效目标时仍会执行攻击动作；普通攻击请保持关闭。")]
    [SerializeField] private bool executeWithoutValidTarget;

    [Header("网格引用")]
    [Tooltip("怪物攻击使用的网格管理器。")]
    public GridManager gridManager;

    [Tooltip("负责显示攻击范围与目标格的网格视觉管理器。")]
    [SerializeField] private GridVisualManager visualManager;

    [Tooltip("攻击范围与目标格使用的网格样式。")]
    [SerializeField] private GridStyleData attackGridStyle;

    [Header("攻击动画")]
    [Tooltip("怪物攻击使用的 Animator，留空时自动从子对象查找。")]
    [SerializeField] private Animator monsterAnimator;
    [Tooltip("Animator 中用于播放攻击动画的 Trigger 参数名。")]
    [SerializeField] private string attackTriggerName = "Attack";

    [Header("攻击范围预警显示时序")]
    [Tooltip("显示攻击范围后到显示目标确认格的等待时长。")]
    [SerializeField, Min(0f)] private float targetWarningDuration = 0.05f;
    [Tooltip("目标确认格的显示时长。")]
    [SerializeField, Min(0f)] private float targetConfirmedDuration = 0.3f;

    [Header("攻击伤害结算时序")]
    [Tooltip("攻击动画播放后等待多久结算伤害/效果。")]
    [SerializeField, Min(0f)] private float damageApplyDelay = 0.35f;
    [Tooltip("伤害/效果结算后等待收招表现完成的时间。")]
    [SerializeField, Min(0f)] private float postDamageDelay = 0.25f;

    [Header("若进入反击阶段等待再进行攻击的时间间隔")]
    [Tooltip("反击卡打出后，等待其效果和动画表现再继续攻击的时长（秒）")]
    [SerializeField, Min(0f)] private float counterCardPresentationDelay = 0.4f;

    private MonsterIdentityManager selfIdentity;
    private MonsterHateSystem hateSystem;
    private MonsterStats monsterStats;
    private Animator resolvedMonsterAnimator;
    private bool suppressedForTurn;

    // 运行时状态
    private MonsterTarget currentAttackTarget;
    private Coroutine attackRoutine;
    private readonly HashSet<CellManager> attackAffectedCells =
        new HashSet<CellManager>();
    private readonly HashSet<CellManager> highlightedAttackRangeCells =
        new HashSet<CellManager>();

    public Animator MonsterAnimator
    {
        get
        {
            if (monsterAnimator != null)
            {
                return monsterAnimator;
            }

            if (resolvedMonsterAnimator == null)
            {
                resolvedMonsterAnimator =
                    GetComponentInChildren<Animator>(true);
            }

            return resolvedMonsterAnimator;
        }
    }

    public override string AttackID => attackID;
    public MonsterIntentType IntentType => actionType;
    private bool IsAttackAction =>
        actionType == MonsterIntentType.MeleeAttack ||
        actionType == MonsterIntentType.AOEAttack ||
        actionType == MonsterIntentType.RemoteAttack;
    public int IntentValue => IsAttackAction ? AttackDamage : effectValue;
    public int AttackRange => attackRange;
    public MonsterTargetSelectMode TargetSelectMode => targetSelectMode;
    public override int PreferredMaxRange => attackRange;
    public override bool AllowsMovementBeforeAttack =>
        !blocksMovementBeforeAttack;
    public override bool AllowsExecutionWithoutTarget =>
        executeWithoutValidTarget;

    private int BaseAttackDamage => attackDamage;

    public int AttackDamage =>
        monsterStats != null
            ? monsterStats.ResolveAttackDamage(BaseAttackDamage)
            : BaseAttackDamage;

    private MonsterAttackRangeType AttackRangeType => rangeType;

    private GridStyleData AttackGridStyle => attackGridStyle;

    private float TargetWarningDuration => targetWarningDuration;

    private float TargetConfirmedDuration => targetConfirmedDuration;

    private float DamageApplyDelay => damageApplyDelay;

    private float PostDamageDelay => postDamageDelay;

    private void Awake()
    {
        NormalizeAttackID();
        selfIdentity = GetComponent<MonsterIdentityManager>();
        monsterStats = GetComponent<MonsterStats>();
        hateSystem = MonsterHateSystem.EnsureOn(selfIdentity);
        EnsureGridManager();
        EnsureVisualManager();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        NormalizeAttackID();
    }
#endif

    private void OnDisable()
    {
        StopAttackRoutine();
        RestoreAttackRangeVisuals();
        CounterTimeManager.Instance?.CancelPending(this);
    }

    public override bool CanExecute(MonsterActionContext context)
    {
        if (suppressedForTurn || context == null)
        {
            return false;
        }

        if (context.IsPatrolling ||
            (context.WarnAction != null &&
             context.WarnAction.IsRestricting))
        {
            return false;
        }

        EnsureGridManager();
        EnsureHateSystem();
        EnsureMonsterStats();

        if (!IsAttackAction &&
            AttackRangeType == MonsterAttackRangeType.Point)
        {
            return monsterStats != null;
        }

        if (gridManager == null ||
            selfIdentity == null ||
            hateSystem == null ||
            monsterStats == null ||
            AttackRange <= 0)
        {
            return false;
        }

        return TrySelectAttackTarget(out _, out _) ||
               (IsAttackAction && AllowsExecutionWithoutTarget);
    }

    public override void OnSkipped()
    {
        MarkCancelled();
        StopAttackRoutine();
        RestoreAttackRangeVisuals();
        attackAffectedCells.Clear();
        ResetAttackAnimation();
    }

    protected override void OnStart()
    {
        ResetExecutionResult();
        EnsureGridManager();
        EnsureHateSystem();
        EnsureMonsterStats();

        if (suppressedForTurn)
        {
            MarkCancelled();
            CompleteAction();
            return;
        }

        if (Context != null &&
            (Context.IsPatrolling ||
             (Context.WarnAction != null &&
              Context.WarnAction.IsRestricting)))
        {
            MarkCancelled();
            CompleteAction();
            return;
        }

        if (gridManager == null || selfIdentity == null || hateSystem == null || monsterStats == null)
        {
            Debug.LogError($"[{name}] MonsterAttackAction 缺少 GridManager / MonsterIdentityManager / MonsterHateSystem / MonsterStats！");
            MarkCancelled();
            CompleteAction();
            return;
        }

        gridManager.EnsureGridSystemInitialized();
        RestoreAttackRangeVisuals();

        // 非攻击且为 Point 范围的自 Buff / 叠甲 / 切换模式，无需搜寻敌对目标
        if (actionType != MonsterIntentType.MeleeAttack &&
            AttackRangeType == MonsterAttackRangeType.Point)
        {
            currentAttackTarget = null;
            StopAttackRoutine();
            attackRoutine = StartCoroutine(AttackSequenceRoutine());
            return;
        }

        MonsterTarget target = null;
        MonsterCombatPlan plan = Context != null ? Context.CombatPlan : null;
        CellManager selfCell = MonsterGridNavigation.FindMonsterCell(
            gridManager,
            selfIdentity);
        bool plannedPlayerVisible =
            plan != null &&
            plan.Target != null &&
            selfCell != null &&
            (!plan.Target.IsPlayer ||
             ConcealmentCell.CanMonsterSeePlayer(selfCell));
        bool usingPlannedTarget =
            plan != null &&
            plan.HasSelectedAttack &&
            plan.SelectedAttack == this &&
            TryEvaluateAttackFrom(
                selfCell,
                plan.Target,
                plannedPlayerVisible,
                out _);

        if (usingPlannedTarget)
        {
            target = plan.Target;
        }
        else if (!TrySelectAttackTarget(out target, out _))
        {
            MarkNoTarget();
            if (!AllowsExecutionWithoutTarget)
            {
                CompleteAction();
                return;
            }

            Debug.Log($"[{name}] 攻击范围内没有有效目标，执行特殊攻击空挥。");
        }

        // 特殊攻击允许在没有有效目标时继续执行动作表现。
        currentAttackTarget = target;

        StopAttackRoutine();
        attackRoutine = StartCoroutine(AttackSequenceRoutine());
    }

    private IEnumerator AttackSequenceRoutine()
    {
        if (actionType == MonsterIntentType.MeleeAttack || AttackRangeType != MonsterAttackRangeType.Point)
        {
            ShowAttackRangeWarning();
            yield return new WaitForSeconds(TargetWarningDuration);
            ShowAttackTargetConfirmed();
            yield return new WaitForSeconds(TargetConfirmedDuration);

            CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
            if (actionType == MonsterIntentType.MeleeAttack &&
                currentAttackTarget != null &&
                currentAttackTarget.IsPlayer &&
                counterTimeManager != null &&
                counterTimeManager.TryOpen(this))
            {
                RestoreAttackRangeVisuals();
                counterTimeManager.FocusOnPlayerCell();
                yield return counterTimeManager.WaitForResolution(counterCardPresentationDelay);
            }
        }

        PlayAttackAnimation();
        RestoreAttackRangeVisuals();

        // 等待动画播放到结算时间点
        yield return new WaitForSeconds(DamageApplyDelay);
        ResolveActionEffect();

        // 等待结算后的收招表现完成，再让行动结束
        yield return new WaitForSeconds(PostDamageDelay);

        CompleteAction();
        attackRoutine = null;
    }

    private void StopAttackRoutine()
    {
        if (attackRoutine != null)
        {
            StopCoroutine(attackRoutine);
            attackRoutine = null;
        }
    }

    private void ShowAttackRangeWarning()
    {
        CellManager attackerCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);
        attackAffectedCells.Clear();
        if (attackerCell == null)
        {
            Debug.LogWarning($"[{name}] 无法解析攻击者所在格，跳过攻击范围提示。");
            return;
        }

        CellManager warningTargetCell =
            ResolveAttackWarningTargetCell(attackerCell);
        if (warningTargetCell == null)
        {
            return;
        }

        HashSet<CellManager> baseAttackRange =
            CalculateAttackBaseRange(attackerCell);
        attackAffectedCells.UnionWith(
            BuildAffectedAttackCells(
                attackerCell,
                warningTargetCell,
                baseAttackRange));

        EnsureVisualManager();
        GridStyleData gridStyle = AttackGridStyle;
        if (visualManager == null)
        {
            Debug.LogWarning($"[{name}] 找不到 GridVisualManager，跳过攻击范围提示。");
            return;
        }
        if (gridStyle == null)
        {
            Debug.LogWarning($"[{name}] MonsterAttackAction 未配置攻击 GridStyle，跳过攻击目标格提示。");
            return;
        }

        highlightedAttackRangeCells.Clear();
        visualManager.SetReachablePatternColors(
            attackAffectedCells,
            (IReadOnlyCollection<CellManager>)null,
            gridStyle,
            Application.isPlaying);
        highlightedAttackRangeCells.UnionWith(attackAffectedCells);
    }

    private CellManager ResolveAttackWarningTargetCell(
        CellManager attackerCell)
    {
        if (currentAttackTarget != null &&
            currentAttackTarget.Cell != null)
        {
            return currentAttackTarget.Cell;
        }

        if (!AllowsExecutionWithoutTarget)
        {
            return null;
        }

        CellManager plannedTargetCell = Context != null &&
                                        Context.CombatPlan != null &&
                                        Context.CombatPlan.Target != null
            ? Context.CombatPlan.Target.Cell
            : null;
        if (plannedTargetCell != null)
        {
            return plannedTargetCell;
        }

        return targetSelectMode == MonsterTargetSelectMode.Aoe
            ? attackerCell
            : null;
    }

    private void ShowAttackTargetConfirmed()
    {
        GridStyleData gridStyle = AttackGridStyle;
        if (gridStyle == null || attackAffectedCells.Count == 0)
        {
            return;
        }

        foreach (CellManager cell in attackAffectedCells)
        {
            if (cell == null) continue;

            cell.SetCellColor(
                gridStyle.targetCellColor,
                Application.isPlaying,
                ignoreAccessState: true);
            cell.SetLineColor(
                gridStyle.targetLineColor,
                ignoreAccessState: true);
        }
    }

    private void RestoreAttackRangeVisuals()
    {
        if (gridManager != null)
        {
            foreach (CellManager cell in highlightedAttackRangeCells)
            {
                if (cell == null)
                {
                    continue;
                }

                cell.SetCellColor(
                    gridManager.cellNormalColor,
                    Application.isPlaying);
                cell.SetLineColor(gridManager.lineNormalColor);
            }
        }

        highlightedAttackRangeCells.Clear();
    }

    private HashSet<CellManager> CalculateAttackBaseRange(
        CellManager attackerCell)
    {
        if (AttackRangeType == MonsterAttackRangeType.Point)
        {
            return new HashSet<CellManager> { attackerCell };
        }

        if (AttackRangeType == MonsterAttackRangeType.Square)
        {
            return RangeSystem.CalculateReachableCells(
                attackerCell,
                AttackRange,
                gridManager,
                RangeType.Square,
                blockByMonster: false,
                traversingMonster: selfIdentity,
                blockByWater: true);
        }

        HashSet<CellManager> attackRangeSet =
            MonsterGridNavigation.CalculateReachableCells(
                gridManager,
                selfIdentity,
                attackerCell,
                AttackRange,
                blockByMonsters: false,
                includePlayerCell: true);

        attackRangeSet.RemoveWhere(
            cell => !IsCellWithinAttackShape(attackerCell, cell));
        return attackRangeSet;
    }

    private HashSet<CellManager> BuildAffectedAttackCells(
        CellManager attackerCell,
        CellManager targetCell,
        HashSet<CellManager> baseAttackRange)
    {
        HashSet<CellManager> affectedCells = new HashSet<CellManager>();
        if (attackerCell == null || targetCell == null)
        {
            return affectedCells;
        }

        switch (targetSelectMode)
        {
            case MonsterTargetSelectMode.AnyCell:
            case MonsterTargetSelectMode.EdgeOnly:
                if (baseAttackRange.Contains(targetCell))
                {
                    affectedCells.Add(targetCell);
                }
                break;

            case MonsterTargetSelectMode.Aoe:
                affectedCells.UnionWith(baseAttackRange);
                break;

            case MonsterTargetSelectMode.AQuarterCircle:
                {
                    var (originX, originZ) =
                        gridManager.GetCellGridPosition(attackerCell);
                    var (targetX, targetZ) =
                        gridManager.GetCellGridPosition(targetCell);
                    affectedCells.UnionWith(
                        RangeSystem.GetQuarterCircleTargetCells(
                            baseAttackRange,
                            new Vector2Int(originX, originZ),
                            new Vector2Int(targetX, targetZ),
                            gridManager));
                    break;
                }

            case MonsterTargetSelectMode.HalfRange:
                {
                    var (originX, originZ) =
                        gridManager.GetCellGridPosition(attackerCell);
                    var (targetX, targetZ) =
                        gridManager.GetCellGridPosition(targetCell);
                    affectedCells.UnionWith(
                        RangeSystem.GetHalfRangeTargetCells(
                            baseAttackRange,
                            new Vector2Int(originX, originZ),
                            new Vector2Int(targetX, targetZ),
                            gridManager));
                    break;
                }
        }

        // 目标格只有位于实际攻击范围内时才加入结算区域。
        // 特殊攻击可以用范围外目标确定方向，但不能因此命中范围外目标。
        if (baseAttackRange.Contains(targetCell))
        {
            affectedCells.Add(targetCell);
        }

        return affectedCells;
    }

    public void SetSuppressedForTurn(bool suppressed)
    {
        suppressedForTurn = suppressed;
    }

    public override void ResetTurnState()
    {
        ResetExecutionResult();
        suppressedForTurn = false;
        StopAttackRoutine();
        RestoreAttackRangeVisuals();
        attackAffectedCells.Clear();
        ResetAttackAnimation();
    }

    private bool TrySelectAttackTarget(out MonsterTarget target, out int distance)
    {
        target = null;
        distance = int.MaxValue;
        if (gridManager == null || selfIdentity == null || hateSystem == null || monsterStats == null)
        {
            return false;
        }

        CellManager selfCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);
        if (selfCell == null)
        {
            return false;
        }

        bool includePlayer = ConcealmentCell.CanMonsterSeePlayer(selfCell);
        List<MonsterTarget> candidates = hateSystem.GetHostileTargets(gridManager);
        if (candidates == null || candidates.Count == 0)
        {
            return false;
        }

        int bestHate = int.MinValue;
        int bestDistance = int.MaxValue;

        foreach (MonsterTarget candidate in candidates)
        {
            if (!TryEvaluateAttackFrom(
                    selfCell,
                    candidate,
                    includePlayer,
                    out int candidateDistance))
            {
                continue;
            }

            int candidateHate = hateSystem.GetTotalHate(candidate, candidateDistance);
            bool better =
                candidateHate > bestHate ||
                (candidateHate == bestHate &&
                 candidateDistance < bestDistance);

            if (!better)
            {
                continue;
            }

            target = candidate;
            distance = candidateDistance;
            bestHate = candidateHate;
            bestDistance = candidateDistance;
        }

        return target != null;
    }

    public override bool TryEvaluateAttackFrom(
        CellManager selfCell,
        MonsterTarget candidate,
        bool playerVisible,
        out int pathDistance)
    {
        pathDistance = int.MaxValue;
        if (candidate == null || candidate.Cell == null)
        {
            return false;
        }

        if (candidate.IsPlayer && !playerVisible)
        {
            return false;
        }

        pathDistance = MonsterGridNavigation.GetPathDistance(
            gridManager,
            selfIdentity,
            selfCell,
            candidate.Cell);

        if (pathDistance == int.MaxValue || pathDistance > AttackRange)
        {
            return false;
        }

        if (!IsCellWithinAttackShape(selfCell, candidate.Cell))
        {
            return false;
        }

        return targetSelectMode != MonsterTargetSelectMode.EdgeOnly ||
               IsCellOnAttackShapeEdge(selfCell, candidate.Cell);
    }

    private bool IsCellWithinAttackShape(
        CellManager originCell,
        CellManager targetCell)
    {
        if (gridManager == null || originCell == null || targetCell == null)
        {
            return false;
        }

        if (AttackRangeType == MonsterAttackRangeType.Point)
        {
            return originCell == targetCell;
        }

        if (originCell == targetCell)
        {
            return true;
        }

        var (originX, originZ) = gridManager.GetCellGridPosition(originCell);
        var (targetX, targetZ) = gridManager.GetCellGridPosition(targetCell);
        int deltaX = Mathf.Abs(targetX - originX);
        int deltaZ = Mathf.Abs(targetZ - originZ);
        int range = AttackRange;

        switch (AttackRangeType)
        {
            case MonsterAttackRangeType.Straight:
                return (deltaX == 0 || deltaZ == 0) &&
                       deltaX + deltaZ <= range;

            case MonsterAttackRangeType.Diamond:
                return deltaX + deltaZ <= range;

            case MonsterAttackRangeType.Square:
                return Mathf.Max(deltaX, deltaZ) <= range;

            default:
                return false;
        }
    }

    private bool IsCellOnAttackShapeEdge(
        CellManager originCell,
        CellManager targetCell)
    {
        if (gridManager == null || originCell == null || targetCell == null)
        {
            return false;
        }

        if (AttackRangeType == MonsterAttackRangeType.Point)
        {
            return originCell == targetCell;
        }

        var (originX, originZ) = gridManager.GetCellGridPosition(originCell);
        var (targetX, targetZ) = gridManager.GetCellGridPosition(targetCell);
        int deltaX = Mathf.Abs(targetX - originX);
        int deltaZ = Mathf.Abs(targetZ - originZ);

        switch (AttackRangeType)
        {
            case MonsterAttackRangeType.Straight:
                return (deltaX == 0 || deltaZ == 0) &&
                       deltaX + deltaZ == AttackRange;

            case MonsterAttackRangeType.Diamond:
                return deltaX + deltaZ == AttackRange;

            case MonsterAttackRangeType.Square:
                return Mathf.Max(deltaX, deltaZ) == AttackRange;

            default:
                return false;
        }
    }

    private void EnsureGridManager()
    {
        if (gridManager == null)
        {
            gridManager = FindFirstObjectByType<GridManager>();
        }
    }

    private void EnsureVisualManager()
    {
        if (visualManager == null)
        {
            visualManager = FindFirstObjectByType<GridVisualManager>();
        }
    }

    private void EnsureHateSystem()
    {
        if (hateSystem == null)
        {
            hateSystem = MonsterHateSystem.EnsureOn(selfIdentity);
        }
    }

    private void EnsureMonsterStats()
    {
        if (monsterStats == null)
        {
            monsterStats = GetComponent<MonsterStats>();
        }
    }

    private void ResetAttackAnimation()
    {
        Animator animator = MonsterAnimator;
        if (animator == null || string.IsNullOrEmpty(attackTriggerName))
        {
            return;
        }

        animator.ResetTrigger(
            Animator.StringToHash(attackTriggerName));
    }

    private void PlayAttackAnimation()
    {
        Animator animator = MonsterAnimator;
        if (animator == null)
        {
            Debug.LogWarning($"[{name}] 未配置攻击 Animator，跳过攻击动画。");
            return;
        }

        if (string.IsNullOrEmpty(attackTriggerName))
        {
            Debug.LogWarning($"[{name}] 未配置攻击动画 Trigger。");
            return;
        }

        int triggerHash = Animator.StringToHash(attackTriggerName);
        animator.ResetTrigger(triggerHash);
        animator.SetTrigger(triggerHash);
    }

    private void NormalizeAttackID()
    {
        attackID = string.IsNullOrWhiteSpace(attackID)
            ? string.Empty
            : attackID.Trim();
    }

    private void ResolveActionEffect()
    {
        if (!gameObject.activeInHierarchy ||
            monsterStats == null ||
            monsterStats.currentHp <= 0)
        {
            MarkCancelled();
            Debug.Log($"[{name}] 动作取消：执行者已死亡或失效。");
            return;
        }

        if (IsAttackAction && currentAttackTarget == null)
        {
            if (AllowsExecutionWithoutTarget)
            {
                MarkExecuted();
                return;
            }

            MarkNoTarget();
            return;
        }

        MarkExecuted();
        switch (actionType)
        {
            case MonsterIntentType.MeleeAttack:
            case MonsterIntentType.AOEAttack:
            case MonsterIntentType.RemoteAttack:
                if (currentAttackTarget != null)
                {
                    ResolveAttackDamage();
                }
                break;

            case MonsterIntentType.Defend:
                monsterStats.currentArmor += effectValue;
                Debug.Log($"[{name}] 叠甲 +{effectValue}，当前护甲: {monsterStats.currentArmor}");
                break;

            case MonsterIntentType.BuffSelf:
                monsterStats.AddAttackBuff(effectValue);
                Debug.Log($"[{name}] 攻击力提升 +{effectValue}，当前Buff: {monsterStats.AttackBuff}");
                break;

            case MonsterIntentType.DebuffPlayer:
                PlayerBuffManager.Instance?.RemoveSturdy(effectValue);
                Debug.Log($"[{name}] 对玩家施加减益，移除坚固 {effectValue}");
                break;
        }
    }

    private void ResolveAttackDamage()
    {
        if (attackAffectedCells.Count == 0)
        {
            Debug.LogWarning($"[{name}] 攻击落空：受影响格集合为空。");
            return;
        }

        CellManager attackerCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);
        Vector2Int? attackerGrid = null;
        if (attackerCell != null)
        {
            (int monsterX, int monsterZ) = gridManager.GetCellGridPosition(attackerCell);
            attackerGrid = new Vector2Int(monsterX, monsterZ);
        }
        else
        {
            Debug.LogWarning($"[{name}] 无法通过 GridManager / CellManager 获取攻击者所在格，玩家朝向减伤将跳过。");
        }

        bool shouldHitPlayer = false;
        HashSet<MonsterIdentityManager> hostileMonsters =
            new HashSet<MonsterIdentityManager>();

        foreach (CellManager cell in attackAffectedCells)
        {
            if (cell == null) continue;

            if (cell.IsPlayerInside && selfIdentity.IsHostileToPlayer())
            {
                shouldHitPlayer = true;
            }

            foreach (MonsterIdentityManager monster in cell.GetMonstersInside())
            {
                if (monster == null ||
                    monster == selfIdentity ||
                    !monster.gameObject.activeInHierarchy ||
                    !selfIdentity.IsHostileTo(monster))
                {
                    continue;
                }

                hostileMonsters.Add(monster);
            }
        }

        int hitMonsterCount = 0;

        if (shouldHitPlayer)
        {
            if (PlayerOrientationDamageController.Instance != null)
            {
                PlayerOrientationDamageController.Instance.ResolveMonsterAttack(
                  AttackDamage,
                  attackerGrid,
                  selfIdentity);
            }
            else if (CombatStatsManager.Instance != null)
            {
                CombatStatsManager.Instance.TakeDamage(AttackDamage);
            }
        }

        foreach (MonsterIdentityManager monster in hostileMonsters)
        {
            MonsterStats targetStats = monster.GetComponent<MonsterStats>();
            if (targetStats == null)
            {
                targetStats = monster.GetComponentInChildren<MonsterStats>();
            }

            if (targetStats == null)
            {
                Debug.LogWarning($"[{name}] 攻击目标 [{monster.monsterId}] 缺少 MonsterStats 组件。");
                continue;
            }

            targetStats.TakeDamage(AttackDamage, selfIdentity);
            hitMonsterCount++;
        }

        if (!shouldHitPlayer && hitMonsterCount == 0)
        {
            Debug.Log($"[{name}] 攻击落空：锁定区域内当前没有敌对角色。");
        }
        else
        {
            Debug.Log(
                $"[{name}] 攻击命中（AttackID: " +
                $"{(HasAttackID ? AttackID : "未配置")}）：" +
                $"玩家 {(shouldHitPlayer ? 1 : 0)} 次，" +
                $"敌对怪物 {hitMonsterCount} 只，模式 {TargetSelectMode}。");
        }
    }

    public override void CancelAction()
    {
        MarkCancelled();
        base.CancelAction();
        StopAttackRoutine();
        RestoreAttackRangeVisuals();
        attackAffectedCells.Clear();
        CounterTimeManager.Instance?.CancelPending(this);

        ResetAttackAnimation();
    }
}
