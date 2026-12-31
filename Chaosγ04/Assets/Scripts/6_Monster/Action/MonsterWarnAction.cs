using System.Collections.Generic;
using UnityEngine;

public enum MonsterWarnRangeType
{
    Straight,
    Diamond,
    Square
}

/// <summary>
/// Controls whether a monster is still in its warning/patrol phase.
/// Once any hostile target enters warning range, the restriction is permanently
/// removed for this component instance.
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterWarnAction : MonsterActionBase
{
    [Header("网格管理器引用")]
    [SerializeField] private GridManager gridManager;

    [Header("是否启用警戒")]
    [Tooltip("关闭后，本动作不会限制 Planner、Move 或 Attack。")]
    [SerializeField] private bool warningEnabled = true;

    [Header("警戒范围")]
    [SerializeField] private MonsterWarnRangeType rangeType =
        MonsterWarnRangeType.Diamond;
    [Tooltip("0 无警戒格。正半径包含中心格，只覆盖形状内相连的地面，不限制移动步数。")]
    [SerializeField, Min(0)] private int rangeDistance = 4;
    [Tooltip("在 WarningIcon 预制体中分别设置底色、括号和感叹号的颜色。")]
    [SerializeField] private GameObject warningIconPrefab;

    [Header("独立警戒淡出")]
    [Tooltip("未播放特写时，独立怪物被惊动后保持标记的秒数。特写期间一直保留至玩家落脚。")]
    [SerializeField, Min(0f)] private float alertFadeDelay = MonsterWarnGroup.DefaultFadeDelay;
    [Tooltip("等待结束后，独立怪物的警戒标记淡出所需的秒数。设为 0 时在等待结束后直接消失。")]
    [SerializeField, Min(0f)] private float alertFadeDuration = .70f;

    [Header("巡逻点")]
    [SerializeField] private CellManager patrolPointA;
    [SerializeField] private CellManager patrolPointB;

    private MonsterIdentityManager selfIdentity;
    private MonsterStats stats;
    private MonsterHateSystem hateSystem;
    private CellManager activePatrolDestination;
    private bool hasDetectedHostile;
    // 群组同时解除战斗限制，每名成员的意图等到自己的特写才公开。
    private bool waitingForCloseUp;
    internal bool HidesIntent => IsRestricting || waitingForCloseUp;
    internal event System.Action IntentVisibilityChanged;
    internal MonsterWarnGroup Group { get; set; }
    internal GridManager Grid => gridManager;
    internal GameObject Icon => warningIconPrefab;
    private WarningArea solo;
    internal WarningArea Area => Group ? Group.Area : solo ??= new WarningArea();
    internal float FadeDuration => Group ? Group.FadeDuration : alertFadeDuration;
    internal bool IsAlive => isActiveAndEnabled && (stats == null || !stats.IsDead);
    internal static event System.Action<MonsterWarnAction, CellManager> PlayerDiscovered;
    private static readonly AnimationCurve soloFade = MonsterWarnGroup.DefaultFade();
    private HashSet<CellManager> displayedCells = new HashSet<CellManager>();
    private CellManager displayedOrigin;
    private MonsterWarnRangeType displayedType;
    private int displayedDistance;

    public bool IsWarningEnabled => warningEnabled;
    public bool HasDetectedHostile => hasDetectedHostile;
    public bool IsRestricting =>
        warningEnabled && !hasDetectedHostile;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Planning;

    public override float PostActionDelay => 0f;

    internal static bool IsMarked(CellManager cell) => WarningArea.IsMarked(cell);

    private void OnEnable()
    {
        selfIdentity = GetComponent<MonsterIdentityManager>();
        stats = GetComponent<MonsterStats>();
        if (gridManager == null)
            gridManager = FindFirstObjectByType<GridManager>();
        CellManager.PlayerEntered += PlayerEntered;
        CellManager.MonsterEntered += MonsterEntered;
    }

    private void OnDisable()
    {
        CellManager.PlayerEntered -= PlayerEntered;
        CellManager.MonsterEntered -= MonsterEntered;
        RevealIntent();
        ClearWarningRange();
        solo?.Clear();
    }

    internal void RevealIntent()
    {
        if (!waitingForCloseUp) return;
        waitingForCloseUp = false;
        IntentVisibilityChanged?.Invoke();
    }

    private void ClearWarningRange()
    {
        if (displayedOrigin != null || displayedCells.Count > 0)
            Area.Remove(this);
        displayedCells.Clear();
        displayedOrigin = null;
    }

    internal void SetAlerted(bool value)
    {
        // 未接管镜头或读档恢复时没有待播放的特写，立即按当前状态刷新。
        waitingForCloseUp = value && IsRestricting && IsAlive && Area.IsHeld;
        hasDetectedHostile = value;
        activePatrolDestination = null;
        ClearWarningRange();
        if (Context != null)
        {
            Context.IsPatrolling = false;
            Context.PatrolDestination = null;
        }
        IntentVisibilityChanged?.Invoke();
    }

    internal void RestoreWarning(bool alerted)
    {
        if (Group) Group.SetAlerted(alerted);
        else
        {
            solo?.Clear();
            SetAlerted(alerted);
        }
    }

    private void Alert()
    {
        if (Group) Group.SetAlerted(true, animate: true);
        else
        {
            solo?.BeginFadeOut(alertFadeDelay, alertFadeDuration);
            SetAlerted(true);
        }
    }

    private bool CanWatch => IsRestricting && selfIdentity && gridManager &&
        (stats == null || !stats.IsDead);

    internal bool DetectsPlayer(CellManager cell) =>
        CanWatch && selfIdentity.IsHostileToPlayer() && displayedCells.Contains(cell) &&
        ConcealmentCell.CanMonsterSeePlayerAt(displayedOrigin, cell);

    private void PlayerEntered(CellManager cell)
    {
        if (CanWatch) Area.SetPlayerCell(cell);
        if (!DetectsPlayer(cell)) return;
        // 此时各成员还保留个人警戒格，演出可据此确定最先发现玩家的成员。
        try { PlayerDiscovered?.Invoke(this, cell); }
        finally { Alert(); }
    }

    private void MonsterEntered(CellManager cell, MonsterIdentityManager monster)
    {
        if (!CanWatch || !monster) return;
        if (monster == selfIdentity) RefreshRange(cell);
        else if (selfIdentity.IsHostileTo(monster) && displayedCells.Contains(cell)) Alert();
    }

    private void LateUpdate()
    {
        if (CanWatch) RefreshRange(gridManager.GetClosestCellAt(selfIdentity.transform.position));
        else if (displayedOrigin != null) ClearWarningRange();
        solo?.Refresh(MonsterWarnGroup.DefaultFadeDistance, soloFade);
    }

    private void RefreshRange(CellManager origin)
    {
        if (origin == null || !origin.isActiveAndEnabled)
        {
            ClearWarningRange();
            return;
        }
        if (origin == displayedOrigin && displayedType == rangeType &&
            displayedDistance == rangeDistance) return;

        displayedOrigin = origin;
        displayedType = rangeType;
        displayedDistance = rangeDistance;

        displayedCells = GetWarningCells(origin);
        Area.Set(this, displayedCells);
        if (displayedCells.Count == 0) return;
        ResolveReferences(Context);
        if (hateSystem != null && HasHostileTargetInWarningRange(origin, displayedCells))
            Alert();
    }

    public override bool CanExecute(MonsterActionContext context)
    {
        return warningEnabled &&
               !hasDetectedHostile &&
               context != null &&
               context.Self != null;
    }

    public override void ResetTurnState()
    {
        if (!warningEnabled)
        {
            activePatrolDestination = null;
        }
    }

    protected override void OnStart()
    {
        MonsterActionContext context = Context;
        ResolveReferences(context);

        if (!warningEnabled || hasDetectedHostile)
        {
            CompleteAction();
            return;
        }

        if (context == null ||
            selfIdentity == null ||
            gridManager == null ||
            hateSystem == null)
        {
            CompleteAction();
            return;
        }

        gridManager.EnsureGridSystemInitialized();

        CellManager monsterCell = MonsterGridNavigation.FindMonsterCell(
            gridManager,
            selfIdentity);
        if (monsterCell == null)
        {
            CompleteAction();
            return;
        }

        if (HasHostileTargetInWarningRange(monsterCell, GetWarningCells(monsterCell)))
        {
            Alert();
            CompleteAction();
            return;
        }

        context.IsPatrolling = true;
        context.PatrolDestination =
            SelectNextPatrolDestination(monsterCell);
        CompleteAction();
    }

    private bool HasHostileTargetInWarningRange(CellManager monsterCell, HashSet<CellManager> cells)
    {
        List<MonsterTarget> targets =
            hateSystem.GetHostileTargets(gridManager);
        if (targets == null)
        {
            return false;
        }

        foreach (MonsterTarget target in targets)
        {
            if (target == null || target.Cell == null)
            {
                continue;
            }

            if (target.IsPlayer &&
                !ConcealmentCell.CanMonsterSeePlayer(monsterCell))
            {
                continue;
            }

            if (cells.Contains(target.Cell))
            {
                return true;
            }
        }

        return false;
    }



    // 只检查形状内地面的连续性，不累计路径步数，也不考虑单位阻挡和移动力。
    private HashSet<CellManager> GetWarningCells(CellManager origin)
    {
        var cells = new HashSet<CellManager>();
        if (rangeDistance <= 0 || origin == null) return cells;

        var (cx, cz) = gridManager.GetCellGridPosition(origin);
        var queue = new Queue<CellManager>();
        cells.Add(origin);
        queue.Enqueue(origin);
        while (queue.Count > 0)
        {
            CellManager current = queue.Dequeue();
            foreach (var next in WarningArea.Neighbors(gridManager, current))
            {
                var (nx, nz) = gridManager.GetCellGridPosition(next);
                if (IsInWarningShape(nx - cx, nz - cz) && cells.Add(next))
                    queue.Enqueue(next);
            }
        }
        return cells;
    }

    private bool IsInWarningShape(int deltaX, int deltaZ)
    {
        deltaX = Mathf.Abs(deltaX);
        deltaZ = Mathf.Abs(deltaZ);

        switch (rangeType)
        {
            case MonsterWarnRangeType.Straight:
                return (deltaX == 0 || deltaZ == 0) &&
                       deltaX + deltaZ <= rangeDistance;
            case MonsterWarnRangeType.Square:
                return Mathf.Max(deltaX, deltaZ) <= rangeDistance;
            default:
                return deltaX + deltaZ <= rangeDistance;
        }
    }

    private CellManager SelectNextPatrolDestination(
        CellManager monsterCell)
    {
        if (activePatrolDestination == monsterCell)
        {
            activePatrolDestination =
                GetOtherPatrolPoint(activePatrolDestination);
        }

        if (!IsPatrolDestinationAvailable(
                activePatrolDestination,
                monsterCell))
        {
            activePatrolDestination = null;
        }

        if (activePatrolDestination == null)
        {
            if (monsterCell == patrolPointA)
            {
                activePatrolDestination = patrolPointB;
            }
            else if (monsterCell == patrolPointB)
            {
                activePatrolDestination = patrolPointA;
            }
            else if (IsPatrolDestinationAvailable(
                         patrolPointB,
                         monsterCell))
            {
                activePatrolDestination = patrolPointB;
            }
            else if (IsPatrolDestinationAvailable(
                         patrolPointA,
                         monsterCell))
            {
                activePatrolDestination = patrolPointA;
            }
        }

        if (!IsPatrolDestinationAvailable(
                activePatrolDestination,
                monsterCell))
        {
            activePatrolDestination = null;
        }

        return activePatrolDestination;
    }

    private CellManager GetOtherPatrolPoint(CellManager point)
    {
        if (point == patrolPointA)
        {
            return patrolPointB != patrolPointA
                ? patrolPointB
                : null;
        }

        if (point == patrolPointB)
        {
            return patrolPointA != patrolPointB
                ? patrolPointA
                : null;
        }

        return null;
    }

    private bool IsPatrolDestinationAvailable(
        CellManager destination,
        CellManager monsterCell)
    {
        if (destination == null ||
            destination == monsterCell ||
            !destination.gameObject.activeInHierarchy ||
            destination.IsPlayerInside ||
            !destination.CanMonsterTraverse(selfIdentity))
        {
            return false;
        }

        foreach (MonsterIdentityManager monster in
                 destination.GetMonstersInside())
        {
            if (monster != null &&
                monster != selfIdentity &&
                monster.gameObject.activeInHierarchy)
            {
                return false;
            }
        }

        int pathDistance = MonsterGridNavigation.GetPathDistance(
            gridManager,
            selfIdentity,
            monsterCell,
            destination,
            ignoreUnitBlockers: true);
        return pathDistance != int.MaxValue;
    }

    private void ResolveReferences(MonsterActionContext context)
    {
        if (selfIdentity == null && context != null)
        {
            selfIdentity = context.Self;
        }

        if (selfIdentity == null)
        {
            selfIdentity = GetComponent<MonsterIdentityManager>();
        }

        if (gridManager == null && context != null)
        {
            gridManager = context.GridManager;
        }

        if (gridManager == null)
        {
            gridManager = FindFirstObjectByType<GridManager>();
        }

        if (hateSystem == null)
        {
            hateSystem = MonsterHateSystem.EnsureOn(selfIdentity);
        }
    }
}
