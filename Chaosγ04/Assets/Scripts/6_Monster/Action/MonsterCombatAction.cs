using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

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

public enum MonsterAttackAimMode
{
    TrackTarget,
    LockDirection
}

/// <summary>
/// 怪物万能行为脚本：支持攻击、叠甲、加攻和上 Debuff。
/// 已接入动画 Hit 关键帧事件同步结算与后摇控制。
/// </summary>
public class MonsterCombatAction : MonsterCombatActionBase
{
    [Header("行为标识")]
    [Tooltip("用于区分不同行为的稳定 ID，例如 Dog_Bite、Dog_Enrage。")]
    [SerializeField, FormerlySerializedAs("attackID")]
    private string actionID = string.Empty;

    [Header("行为类型配置")]
    [Tooltip("选择该动作的具体战斗行为。")]
    [SerializeField] private MonsterIntentType actionType =
        MonsterIntentType.MeleeAttack;
    [Tooltip("叠甲值 / 加攻层数 / Debuff层数。")]
    [SerializeField, Min(0)] private int effectValue = 5;

    [Header("攻击数值")]
    [Tooltip("本次攻击的基础伤害，最终伤害会叠加 MonsterStats 中的 AttackBuff。")]
    [SerializeField, Min(0)] private int attackDamage = 1;

    [Header("战斗范围")]
    [Tooltip("战斗行为范围使用的数学形状。Point 仅作用于自身所在格。")]
    [SerializeField]
    private RangeType rangeType = RangeType.Diamond;
    [Tooltip("战斗行为范围的最大格子距离。")]
    [SerializeField, FormerlySerializedAs("attackRange"), Min(0)]
    private int combatRange = 1;
    [Tooltip("战斗范围内可选区域的模式。具体目标仍由仇恨系统选出；Aoe / AQuarterCircle / HalfRange 会作用于模式选中的整片区域。")]
    [SerializeField]
    private MonsterTargetSelectMode targetSelectMode =
        MonsterTargetSelectMode.AnyCell;

    [Header("AOE 攻击预警")]
    [Tooltip("扇形和半区可追踪目标，或在玩家行动时锁定区域。锁定时禁止攻击前移动。")]
    [SerializeField] private MonsterAttackAimMode aimMode = MonsterAttackAimMode.TrackTarget;
    [Tooltip("玩家是此次 AOE 的主目标时，允许像近战一样触发反击。")]
    [SerializeField] private bool allowAOECounter;

    [Header("攻击移动约束")]
    [Tooltip("勾选后 Planner 禁止怪物在本次行为前移动，本回合只会在原地行动。")]
    [SerializeField, FormerlySerializedAs("blocksMovementBeforeAttack")]
    private bool blocksMovementBeforeExecution;

    [Header("攻击目标约束")]
    [Tooltip("仅特殊攻击使用。勾选后，攻击范围内没有有效目标时仍会执行攻击动作；普通攻击请保持关闭。")]
    [SerializeField] private bool executeWithoutValidTarget;

    [Header("网格引用")]
    [Tooltip("怪物攻击使用的网格管理器。")]
    public GridManager gridManager;

    [Tooltip("负责显示攻击范围与目标格的网格视觉管理器。")]
    [SerializeField] private GridVisualManager visualManager;

    [Tooltip("攻击范围与目标格使用的网格样式。")]
    [SerializeField, FormerlySerializedAs("attackGridStyle")]
    private GridStyleData combatGridStyle;

    [Header("战斗动画")]
    [Tooltip("怪物战斗行为使用的 Animator，留空时自动从子对象查找。")]
    [SerializeField] private Animator monsterAnimator;
    [Tooltip("Animator 中用于播放战斗动画的 Trigger 参数名。")]
    [SerializeField, FormerlySerializedAs("attackTriggerName")]
    private string combatTriggerName = "Attack";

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

    // 玩家回合锁定的格子必须保留到敌方出手，不能在序列开始的 ResetTurnState 中清除。
    private int lockedRound = -1;
    private CellManager lockedOrigin;
    private CellManager lockedAim;
    private HashSet<CellManager> lockedArea;

    // 运行时状态
    private MonsterTarget currentCombatTarget;
    private Coroutine combatRoutine;
    private readonly HashSet<CellManager> combatAffectedCells =
        new HashSet<CellManager>();
    private readonly HashSet<CellManager> highlightedCombatRangeCells =
        new HashSet<CellManager>();
    private static readonly Vector2Int[] WarningFallbackDirections =
    {
        Vector2Int.up,
        Vector2Int.right,
        Vector2Int.down,
        Vector2Int.left
    };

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

    public override string ActionID => actionID;
    public override MonsterIntentType ActionType => actionType;
    public MonsterIntentType IntentType => actionType;
    public bool IsOffensiveAction =>
        IsAttackAction ||
        actionType == MonsterIntentType.DebuffPlayer;
    public int IntentValue => IsAttackAction ? AttackDamage : effectValue;
    public int CombatRange => combatRange;
    public MonsterTargetSelectMode TargetSelectMode => targetSelectMode;
    public bool ShowsAreaPreview => ActionType == MonsterIntentType.AOEAttack;
    private bool IsDirectional => targetSelectMode == MonsterTargetSelectMode.AQuarterCircle ||
                                  targetSelectMode == MonsterTargetSelectMode.HalfRange;
    private bool LocksDirection => ShowsAreaPreview && IsDirectional &&
                                   aimMode == MonsterAttackAimMode.LockDirection;
    private bool HasLockedArea => LocksDirection && lockedArea != null &&
        TurnManager.Instance != null && lockedRound == TurnManager.Instance.currentRoundCount;
    internal bool CanPreviewArea => ShowsAreaPreview && isActiveAndEnabled && !suppressedForTurn;
    internal IReadOnlyCollection<CellManager> CommittedArea =>
        IsRunning && highlightedCombatRangeCells.Count == 0 && (currentCombatTarget != null || HasLockedArea)
            ? combatAffectedCells : null;
    public override int PreferredMaxRange =>
        TargetSide == MonsterTargetSide.Self ? 0 : combatRange;
    public override bool AllowsMovementBeforeExecution =>
        !blocksMovementBeforeExecution && !LocksDirection;
    public override bool AllowsExecutionWithoutTarget =>
        executeWithoutValidTarget || HasLockedArea;

    private int BaseAttackDamage => attackDamage;

    public int AttackDamage =>
        monsterStats != null
            ? monsterStats.ResolveAttackDamage(BaseAttackDamage)
            : BaseAttackDamage;

    private RangeType RangeShape => rangeType;

    internal GridStyleData CombatGridStyle => combatGridStyle;

    private float TargetWarningDuration => targetWarningDuration;

    private float TargetConfirmedDuration => targetConfirmedDuration;

    private float DamageApplyDelay => damageApplyDelay;

    private float PostDamageDelay => postDamageDelay;

    private void Awake()
    {
        NormalizeActionID();
        selfIdentity = GetComponent<MonsterIdentityManager>();
        monsterStats = GetComponent<MonsterStats>();
        hateSystem = MonsterHateSystem.EnsureOn(selfIdentity);
        EnsureGridManager();
        EnsureVisualManager();
        if (ShowsAreaPreview && !TryGetComponent<MonsterAOEAttackRangeVisualizer>(out _))
            gameObject.AddComponent<MonsterAOEAttackRangeVisualizer>();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        NormalizeActionID();
    }
#endif

    private void OnDisable()
    {
        lockedArea = null;
        combatAffectedCells.Clear();
        StopCombatRoutine();
        RestoreCombatRangeVisuals();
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

        MonsterActionPlan plan =
            context.CombatPlan?.GetActionPlan(this);
        if (plan != null)
        {
            return plan.WillExecute;
        }

        if (gridManager == null ||
            selfIdentity == null ||
            monsterStats == null)
        {
            return false;
        }

        if (TargetSide == MonsterTargetSide.Self)
        {
            return true;
        }

        if (TargetSide == MonsterTargetSide.Player)
        {
            return TrySelectPlayerTarget(out _, out _);
        }

        if (hateSystem == null || CombatRange <= 0)
        {
            return false;
        }

        return TrySelectAttackTarget(out _, out _) ||
               (IsAttackAction && AllowsExecutionWithoutTarget);
    }

    public override void OnSkipped()
    {
        lockedArea = null;
        MarkCancelled();
        StopCombatRoutine();
        RestoreCombatRangeVisuals();
        combatAffectedCells.Clear();
        ResetCombatAnimation();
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

        if (gridManager == null ||
            selfIdentity == null ||
            monsterStats == null)
        {
            Debug.LogError($"[{name}] MonsterCombatAction 缺少 GridManager / MonsterIdentityManager / MonsterStats！");
            MarkCancelled();
            CompleteAction();
            return;
        }

        gridManager.EnsureGridSystemInitialized();
        RestoreCombatRangeVisuals();

        CellManager selfCell = MonsterGridNavigation.FindMonsterCell(
            gridManager,
            selfIdentity);
        if (selfCell == null || (HasLockedArea && selfCell != lockedOrigin))
        {
            MarkCancelled();
            CompleteAction();
            return;
        }

        if (TargetSide == MonsterTargetSide.Self)
        {
            currentCombatTarget =
                MonsterTarget.ForSelf(selfCell, selfIdentity);
            StopCombatRoutine();
            combatRoutine = StartCoroutine(CombatSequenceRoutine());
            return;
        }

        MonsterActionPlan planned =
            Context?.CombatPlan?.GetActionPlan(this);
        MonsterTarget target =
            planned != null && planned.WillExecute
                ? planned.Target
                : null;

        bool playerVisible =
            ConcealmentCell.CanMonsterSeePlayer(selfCell);
        if (target != null &&
            !TryEvaluateCombatActionFrom(
                selfCell,
                target,
                playerVisible,
                out _))
        {
            target = null;
        }

        if (target == null)
        {
            bool foundTarget = TargetSide == MonsterTargetSide.Player
                ? TrySelectPlayerTarget(out target, out _)
                : TrySelectAttackTarget(out target, out _);
            if (!foundTarget)
            {
                MarkNoTarget();
                if (!AllowsExecutionWithoutTarget)
                {
                    CompleteAction();
                    return;
                }

                Debug.Log($"[{name}] 行为范围内没有有效目标，执行空动作表现。");
            }
        }

        currentCombatTarget = target;

        StopCombatRoutine();
        combatRoutine = StartCoroutine(CombatSequenceRoutine());
    }

    private IEnumerator CombatSequenceRoutine()
    {
        if (TargetSide != MonsterTargetSide.Self)
        {
            ShowCombatRangeWarning();
            yield return new WaitForSeconds(TargetWarningDuration);
            ShowCombatTargetConfirmed();
            yield return new WaitForSeconds(TargetConfirmedDuration);

            CounterTimeManager counterTimeManager =
                CounterTimeManager.Instance;
            if ((ActionType == MonsterIntentType.MeleeAttack ||
                 (ShowsAreaPreview && allowAOECounter)) &&
                currentCombatTarget != null &&
                currentCombatTarget.IsPlayer &&
                (!ShowsAreaPreview || combatAffectedCells.Contains(currentCombatTarget.Cell)) &&
                counterTimeManager != null &&
                counterTimeManager.TryOpen(this))
            {
                RestoreCombatRangeVisuals();
                counterTimeManager.FocusOnPlayerCell();
                yield return counterTimeManager.WaitForResolution(
                    counterCardPresentationDelay);
            }
        }

        PlayCombatAnimation();
        RestoreCombatRangeVisuals();

        // 等待动画播放到结算时间点
        yield return new WaitForSeconds(DamageApplyDelay);
        ResolveActionEffect();
        combatAffectedCells.Clear();
        lockedArea = null;

        // 等待结算后的收招表现完成，再让行动结束
        yield return new WaitForSeconds(PostDamageDelay);

        CompleteAction();
        combatRoutine = null;
    }

    private void StopCombatRoutine()
    {
        if (combatRoutine != null)
        {
            StopCoroutine(combatRoutine);
            combatRoutine = null;
        }
    }

    private void ShowCombatRangeWarning()
    {
        CellManager attackerCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);
        combatAffectedCells.Clear();
        if (attackerCell == null)
        {
            Debug.LogWarning($"[{name}] 无法解析攻击者所在格，跳过攻击范围提示。");
            return;
        }

        CellManager targetCell = HasLockedArea ? lockedAim : ResolveCombatWarningTargetCell(attackerCell);
        if (ShowsAreaPreview && IsDirectional && targetCell)
            FaceAttackArea(attackerCell, targetCell);

        if (HasLockedArea)
        {
            combatAffectedCells.UnionWith(lockedArea);
        }
        else
        {
            var range = CalculateCombatBaseRange(attackerCell);
            combatAffectedCells.UnionWith(targetCell == null
                ? range
                : BuildAffectedCombatCells(attackerCell, targetCell, range));
        }

        EnsureVisualManager();
        GridStyleData gridStyle = CombatGridStyle;
        if (visualManager == null)
        {
            Debug.LogWarning($"[{name}] 找不到 GridVisualManager，跳过攻击范围提示。");
            return;
        }
        if (gridStyle == null)
        {
            Debug.LogWarning($"[{name}] MonsterCombatAction 未配置攻击 GridStyle，跳过攻击目标格提示。");
            return;
        }

        highlightedCombatRangeCells.Clear();
        visualManager.SetReachablePatternColors(
            combatAffectedCells,
            (IReadOnlyCollection<CellManager>)null,
            gridStyle,
            Application.isPlaying);
        highlightedCombatRangeCells.UnionWith(combatAffectedCells);
    }

    // 移动动作默认朝向当前目标，锁定攻击与对角线上的扇形必须以实际选区方向为准。
    private void FaceAttackArea(CellManager origin, CellManager aim)
    {
        var move = Context?.MoveAction;
        if (!move) return;
        var (x, z) = gridManager.GetCellGridPosition(origin);
        var (tx, tz) = gridManager.GetCellGridPosition(aim);
        var direction = RangeSystem.GetQuarterCircleDirection(new Vector2Int(x, z), new Vector2Int(tx, tz));
        if (direction == Vector2Int.zero) return;
        if (move.visualRoot3D)
            move.visualRoot3D.localRotation = Quaternion.Euler(0f,
                OrientationCore.ToWorldYaw(direction, move.modelForwardOffsetYaw), 0f);

        if (move.monsterAnimator &&
            OrientationCore.HasFloatParameter(move.monsterAnimator, move.horizontalFloatName) &&
            OrientationCore.HasFloatParameter(move.monsterAnimator, move.verticalFloatName))
        {
            OrientationCore.ToAnimator(direction, out float horizontal, out float vertical);
            move.monsterAnimator.SetFloat(move.horizontalFloatName, horizontal);
            move.monsterAnimator.SetFloat(move.verticalFloatName, vertical);
        }
    }

    private CellManager ResolveCombatWarningTargetCell(
        CellManager attackerCell)
    {
        if (currentCombatTarget != null &&
            currentCombatTarget.Cell != null)
        {
            return currentCombatTarget.Cell;
        }

        if (!AllowsExecutionWithoutTarget)
        {
            return null;
        }

        MonsterActionPlan planned =
            Context?.CombatPlan?.GetActionPlan(this);
        CellManager plannedTargetCell =
            planned?.Target?.Cell;
        if (plannedTargetCell != null)
        {
            return plannedTargetCell;
        }

        if (targetSelectMode == MonsterTargetSelectMode.Aoe)
        {
            return attackerCell;
        }

        if (IsDirectional)
        {
            return ResolveDirectionalWarningFallbackCell(attackerCell);
        }

        return null;
    }

    private CellManager ResolveDirectionalWarningFallbackCell(
        CellManager attackerCell, CellManager playerPosition = null)
    {
        if (attackerCell == null)
        {
            return null;
        }

        bool playerVisible = playerPosition
            ? ConcealmentCell.CanMonsterSeePlayerAt(attackerCell, playerPosition)
            : ConcealmentCell.CanMonsterSeePlayer(attackerCell);
        if (playerVisible && selfIdentity.IsHostileToPlayer())
        {
            CellManager playerCell = playerPosition ? playerPosition : MonsterGridNavigation.FindPlayerCell(gridManager);
            if (playerCell != null && playerCell != attackerCell)
            {
                return playerCell;
            }
        }

        if (hateSystem != null)
        {
            List<MonsterTarget> targets =
                hateSystem.GetHostileTargets(gridManager);
            MonsterTarget nearestTarget = null;
            int nearestDistance = int.MaxValue;
            foreach (MonsterTarget target in targets)
            {
                if (target == null ||
                    target.Cell == null ||
                    (target.IsPlayer && !playerVisible))
                {
                    continue;
                }

                int distance = MonsterGridNavigation.GetPathDistance(
                    gridManager,
                    selfIdentity,
                    attackerCell,
                    target.Cell,
                    ignoreUnitBlockers: true);
                if (distance == int.MaxValue ||
                    distance >= nearestDistance)
                {
                    continue;
                }

                nearestTarget = target;
                nearestDistance = distance;
            }

            if (nearestTarget != null)
            {
                return nearestTarget.Cell;
            }
        }

        var (originX, originZ) =
            gridManager.GetCellGridPosition(attackerCell);
        foreach (Vector2Int direction in WarningFallbackDirections)
        {
            Vector2Int column = new Vector2Int(
                originX + direction.x,
                originZ + direction.y);
            if (!gridManager.IsValidGridPosition(column.x, column.y))
            {
                continue;
            }

            foreach (CellManager candidate in
                     gridManager.GetCellManagersInColumn(
                         column.x,
                         column.y))
            {
                if (candidate != null &&
                    candidate != attackerCell &&
                    RangeSystem.CanConnectAcrossLayers(
                        gridManager,
                        attackerCell,
                        candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private void ShowCombatTargetConfirmed()
    {
        GridStyleData gridStyle = CombatGridStyle;
        if (gridStyle == null || combatAffectedCells.Count == 0)
        {
            return;
        }

        foreach (CellManager cell in combatAffectedCells)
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

    private void RestoreCombatRangeVisuals()
    {
        if (gridManager != null)
        {
            foreach (CellManager cell in highlightedCombatRangeCells)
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

        highlightedCombatRangeCells.Clear();
    }

    // 预览与出手共用同一套选敌和区域裁剪，不写入真实占格或正在结算的格子。
    internal HashSet<CellManager> GetAreaPreview(
        CellManager origin, CellManager occupiedCell, CellManager previewCell)
    {
        if (!CanPreviewArea || !origin || !gridManager) return null;

        if (HasLockedArea)
            return lockedOrigin == origin ? lockedArea : null;

        var range = CalculateCombatBaseRange(origin);
        if (targetSelectMode == MonsterTargetSelectMode.Aoe)
            return range;

        // 锁定时只认玩家真实位置，不能被第一次悬停的虚影带偏。
        var playerPosition = !LocksDirection && previewCell ? previewCell : occupiedCell;
        TrySelectAttackTarget(out var target, out _, origin, playerPosition);
        CellManager aim = target?.Cell;
        // 横扫可以朝范围外的目标空挥，提示仍按该方向裁剪，不扩大到整圈。
        if (!aim && IsDirectional && executeWithoutValidTarget)
            aim = ResolveDirectionalWarningFallbackCell(origin, playerPosition);
        if (!aim) return null;

        var affected = BuildAffectedCombatCells(origin, aim, range);
        if (LocksDirection)
        {
            lockedOrigin = origin;
            lockedAim = aim;
            lockedRound = TurnManager.Instance.currentRoundCount;
            lockedArea = affected;
        }
        return affected;
    }

    private HashSet<CellManager> CalculateCombatBaseRange(
        CellManager attackerCell)
    {
        if (RangeShape == RangeType.Point)
        {
            return new HashSet<CellManager> { attackerCell };
        }

        if (RangeShape == RangeType.Square)
        {
            return RangeSystem.CalculateReachableCells(
                attackerCell,
                CombatRange,
                gridManager,
                RangeType.Square,
                blockByMonster: false,
                traversingMonster: selfIdentity,
                blockByWater: true);
        }

        HashSet<CellManager> combatRangeSet =
            MonsterGridNavigation.CalculateReachableCells(
                gridManager,
                selfIdentity,
                attackerCell,
                CombatRange,
                blockByMonsters: false,
                includePlayerCell: true);

        combatRangeSet.RemoveWhere(
            cell => !IsCellWithinCombatShape(attackerCell, cell));
        return combatRangeSet;
    }

    private HashSet<CellManager> BuildAffectedCombatCells(
        CellManager attackerCell,
        CellManager targetCell,
        HashSet<CellManager> baseCombatRange)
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
                if (baseCombatRange.Contains(targetCell))
                {
                    affectedCells.Add(targetCell);
                }
                break;

            case MonsterTargetSelectMode.Aoe:
                affectedCells.UnionWith(baseCombatRange);
                break;

            case MonsterTargetSelectMode.AQuarterCircle:
                {
                    var (originX, originZ) =
                        gridManager.GetCellGridPosition(attackerCell);
                    var (targetX, targetZ) =
                        gridManager.GetCellGridPosition(targetCell);
                    affectedCells.UnionWith(
                        RangeSystem.GetQuarterCircleTargetCells(
                            baseCombatRange,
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
                            baseCombatRange,
                            new Vector2Int(originX, originZ),
                            new Vector2Int(targetX, targetZ),
                            gridManager));
                    break;
                }
        }

        // 目标格只有位于实际攻击范围内时才加入结算区域。
        // 特殊攻击可以用范围外目标确定方向，但不能因此命中范围外目标。
        if (baseCombatRange.Contains(targetCell))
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
        StopCombatRoutine();
        RestoreCombatRangeVisuals();
        combatAffectedCells.Clear();
        ResetCombatAnimation();
    }

    private bool TrySelectAttackTarget(out MonsterTarget target, out int distance,
        CellManager selfCell = null, CellManager playerPosition = null)
    {
        target = null;
        distance = int.MaxValue;
        if (gridManager == null || selfIdentity == null || hateSystem == null || monsterStats == null)
        {
            return false;
        }

        if (!selfCell) selfCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);
        if (selfCell == null)
        {
            return false;
        }

        bool includePlayer = playerPosition
            ? ConcealmentCell.CanMonsterSeePlayerAt(selfCell, playerPosition)
            : ConcealmentCell.CanMonsterSeePlayer(selfCell);
        List<MonsterTarget> candidates = hateSystem.GetHostileTargets(gridManager);
        // 触发器切换时可能两格均未占用。控制器已有明确落点时不要丢掉玩家。
        if (playerPosition && includePlayer && selfIdentity.IsHostileToPlayer() &&
            !candidates.Exists(candidate => candidate.IsPlayer))
            candidates.Add(MonsterTarget.ForPlayer(playerPosition));

        int bestHate = int.MinValue;
        int bestDistance = int.MaxValue;

        foreach (MonsterTarget actual in candidates)
        {
            bool previewPlayer = playerPosition && actual.IsPlayer && actual.Cell != playerPosition;
            var candidate = previewPlayer ? MonsterTarget.ForPlayer(playerPosition) : actual;
            if (!EvaluateTarget(selfCell, candidate, includePlayer, out int candidateDistance,
                    previewPlayer ? actual.Cell : null))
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

    private bool TrySelectPlayerTarget(
        out MonsterTarget target,
        out int distance)
    {
        target = null;
        distance = int.MaxValue;
        if (gridManager == null || selfIdentity == null)
        {
            return false;
        }

        CellManager selfCell = MonsterGridNavigation.FindMonsterCell(
            gridManager,
            selfIdentity);
        CellManager playerCell = MonsterGridNavigation.FindPlayerCell(
            gridManager);
        if (selfCell == null || playerCell == null)
        {
            return false;
        }

        MonsterTarget player = MonsterTarget.ForPlayer(playerCell);
        if (!TryEvaluateCombatActionFrom(
                selfCell,
                player,
                ConcealmentCell.CanMonsterSeePlayer(selfCell),
                out distance))
        {
            return false;
        }

        target = player;
        return true;
    }

    public override bool TryEvaluateCombatActionFrom(
        CellManager selfCell,
        MonsterTarget candidate,
        bool playerVisible,
        out int distance) =>
        EvaluateTarget(selfCell, candidate, playerVisible, out distance, null);

    private bool EvaluateTarget(
        CellManager selfCell, MonsterTarget candidate, bool playerVisible,
        out int distance, CellManager vacatedCell)
    {
        distance = int.MaxValue;
        if (selfCell == null || candidate == null)
        {
            return false;
        }

        if (TargetSide == MonsterTargetSide.Self)
        {
            distance = 0;
            return true;
        }

        if (candidate.Cell == null ||
            candidate.IsSelf)
        {
            return false;
        }

        if ((candidate.IsPlayer && !playerVisible) ||
            (HasLockedArea && !lockedArea.Contains(candidate.Cell)))
        {
            return false;
        }

        distance = MonsterGridNavigation.GetPathDistance(
            gridManager,
            selfIdentity,
            selfCell,
            candidate.Cell);

        // 寻路允许起点和终点被占用。经过原站位的路径分两段算，免得玩家挡住自己的虚影。
        if (vacatedCell && vacatedCell != candidate.Cell)
        {
            int first = MonsterGridNavigation.GetPathDistance(gridManager, selfIdentity, selfCell, vacatedCell);
            if (first < CombatRange && first < distance)
            {
                int last = MonsterGridNavigation.GetPathDistance(gridManager, selfIdentity, vacatedCell, candidate.Cell);
                if (last <= CombatRange - first) distance = Mathf.Min(distance, first + last);
            }
        }

        if (distance == int.MaxValue || distance > CombatRange)
        {
            return false;
        }

        if (!IsCellWithinCombatShape(selfCell, candidate.Cell))
        {
            return false;
        }

        return targetSelectMode != MonsterTargetSelectMode.EdgeOnly ||
               IsCellOnCombatShapeEdge(selfCell, candidate.Cell);
    }

    private bool IsCellWithinCombatShape(
        CellManager originCell,
        CellManager targetCell)
    {
        if (gridManager == null || originCell == null || targetCell == null)
        {
            return false;
        }

        if (RangeShape == RangeType.Point)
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
        int range = CombatRange;

        switch (RangeShape)
        {
            case RangeType.Straight:
                return (deltaX == 0 || deltaZ == 0) &&
                       deltaX + deltaZ <= range;

            case RangeType.Diamond:
                return deltaX + deltaZ <= range;

            case RangeType.Square:
                return Mathf.Max(deltaX, deltaZ) <= range;

            default:
                return false;
        }
    }

    private bool IsCellOnCombatShapeEdge(
        CellManager originCell,
        CellManager targetCell)
    {
        if (gridManager == null || originCell == null || targetCell == null)
        {
            return false;
        }

        if (RangeShape == RangeType.Point)
        {
            return originCell == targetCell;
        }

        var (originX, originZ) = gridManager.GetCellGridPosition(originCell);
        var (targetX, targetZ) = gridManager.GetCellGridPosition(targetCell);
        int deltaX = Mathf.Abs(targetX - originX);
        int deltaZ = Mathf.Abs(targetZ - originZ);

        switch (RangeShape)
        {
            case RangeType.Straight:
                return (deltaX == 0 || deltaZ == 0) &&
                       deltaX + deltaZ == CombatRange;

            case RangeType.Diamond:
                return deltaX + deltaZ == CombatRange;

            case RangeType.Square:
                return Mathf.Max(deltaX, deltaZ) == CombatRange;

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

    private void ResetCombatAnimation()
    {
        Animator animator = MonsterAnimator;
        if (animator == null || string.IsNullOrEmpty(combatTriggerName))
        {
            return;
        }

        animator.ResetTrigger(
            Animator.StringToHash(combatTriggerName));
    }

    private void PlayCombatAnimation()
    {
        Animator animator = MonsterAnimator;
        if (animator == null)
        {
            Debug.LogWarning($"[{name}] 未配置战斗 Animator，跳过战斗动画。");
            return;
        }

        if (string.IsNullOrEmpty(combatTriggerName))
        {
            Debug.LogWarning($"[{name}] 未配置战斗动画 Trigger。");
            return;
        }

        int triggerHash = Animator.StringToHash(combatTriggerName);
        animator.ResetTrigger(triggerHash);
        animator.SetTrigger(triggerHash);
    }

    private void NormalizeActionID()
    {
        actionID = string.IsNullOrWhiteSpace(actionID)
            ? string.Empty
            : actionID.Trim();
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

        if (TargetSide != MonsterTargetSide.Self &&
            currentCombatTarget == null && !HasLockedArea)
        {
            if (AllowsExecutionWithoutTarget)
            {
                MarkExecuted();
                return;
            }

            MarkNoTarget();
            return;
        }

        if (TargetSide == MonsterTargetSide.Player &&
            (currentCombatTarget == null ||
             !currentCombatTarget.IsPlayer))
        {
            MarkNoTarget();
            return;
        }

        MarkExecuted();
        switch (actionType)
        {
            case MonsterIntentType.MeleeAttack:
            case MonsterIntentType.AOEAttack:
            case MonsterIntentType.RemoteAttack:
                ResolveAttackDamage();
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
        if (combatAffectedCells.Count == 0)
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

        foreach (CellManager cell in combatAffectedCells)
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
            if (CombatStatsManager.Instance != null)
                CombatStatsManager.Instance.TakeDamage(AttackDamage, selfIdentity, attackerGrid);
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
                $"[{name}] 攻击命中（ActionID: " +
                $"{(HasActionID ? ActionID : "未配置")}）：" +
                $"玩家 {(shouldHitPlayer ? 1 : 0)} 次，" +
                $"敌对怪物 {hitMonsterCount} 只，模式 {TargetSelectMode}。");
        }
    }

    public override void CancelAction()
    {
        lockedArea = null;
        MarkCancelled();
        base.CancelAction();
        StopCombatRoutine();
        RestoreCombatRangeVisuals();
        combatAffectedCells.Clear();
        CounterTimeManager.Instance?.CancelPending(this);

        ResetCombatAnimation();
    }
}
