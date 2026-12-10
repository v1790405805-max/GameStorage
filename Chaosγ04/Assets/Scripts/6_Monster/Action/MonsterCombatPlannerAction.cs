using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one combat plan for the current turn. It only makes a decision and
/// completes immediately; movement and attacks remain separate action steps.
/// </summary>
[DisallowMultipleComponent]
public class MonsterCombatPlannerAction : MonsterActionBase, IMonsterIntentProvider
{
    [Header("基础攻击")]
    [Tooltip("Planner 用于判断攻击范围、目标可达性和移动落点的基础攻击；留空时使用当前动作序列中的第一个攻击。")]
    [SerializeField] private MonsterAttackActionBase basicAttack;

    private MonsterHateSystem hateSystem;

    public override MonsterActionCategory Category => MonsterActionCategory.Planning;
    public override float PostActionDelay => 0f;
    public MonsterAttackActionBase IntentAttack => basicAttack;

    public override bool CanExecute(MonsterActionContext context)
    {
        if (context == null ||
            context.Self == null ||
            context.GridManager == null ||
            context.AttackActions == null ||
            context.AttackActions.Count == 0)
        {
            return false;
        }

        if (context.IsPatrolling ||
            (context.WarnAction != null &&
             context.WarnAction.IsRestricting))
        {
            return false;
        }

        if (context.MoveAction != null &&
            context.MoveAction.HasForcedDestination)
        {
            return false;
        }

        return true;
    }

    protected override void OnStart()
    {
        MonsterActionContext context = Context;
        if (context == null ||
            context.Self == null ||
            context.GridManager == null)
        {
            CompleteAction();
            return;
        }

        if (context.IsPatrolling ||
            (context.WarnAction != null &&
             context.WarnAction.IsRestricting))
        {
            CompleteAction();
            return;
        }

        context.GridManager.EnsureGridSystemInitialized();
        hateSystem = MonsterHateSystem.EnsureOn(context.Self);
        if (hateSystem == null)
        {
            CompleteAction();
            return;
        }

        CellManager startCell = MonsterGridNavigation.FindMonsterCell(
            context.GridManager,
            context.Self);
        if (startCell == null)
        {
            CompleteAction();
            return;
        }

        MonsterAttackActionBase activeAttack =
            ResolveActiveAttack(context);
        if (activeAttack == null)
        {
            CompleteAction();
            return;
        }

        List<MonsterTarget> targets =
            hateSystem.GetHostileTargets(context.GridManager);
        if (targets == null || targets.Count == 0)
        {
            CompleteAction();
            return;
        }

        int mobility = context.MoveAction != null &&
                       activeAttack.AllowsMovementBeforeAttack
            ? context.MoveAction.Mobility
            : 0;
        HashSet<CellManager> reachableCells =
            MonsterGridNavigation.CalculateReachableCells(
                context.GridManager,
                context.Self,
                startCell,
                mobility,
                blockByMonsters: true,
                includePlayerCell: false);
        reachableCells.Add(startCell);

        CombatCandidate bestAttack = null;
        CombatCandidate bestApproach = null;

        foreach (MonsterTarget target in targets)
        {
            if (target == null || target.Cell == null)
            {
                continue;
            }

            int targetPathDistance = MonsterGridNavigation.GetPathDistance(
                context.GridManager,
                context.Self,
                startCell,
                target.Cell,
                ignoreUnitBlockers: true);
            int targetHate = hateSystem.GetTotalHate(
                target,
                targetPathDistance);

            foreach (CellManager destination in reachableCells)
            {
                if (destination == null)
                {
                    continue;
                }

                bool playerVisible = !target.IsPlayer ||
                    ConcealmentCell.CanMonsterSeePlayer(destination);
                if (target.IsPlayer && !playerVisible)
                {
                    continue;
                }

                int movementSteps = GetMovementSteps(
                    context,
                    startCell,
                    destination);

                if (activeAttack.TryEvaluateAttackFrom(
                        destination,
                        target,
                        playerVisible,
                        out int attackDistance))
                {
                    CombatCandidate candidate = new CombatCandidate
                    {
                        Attack = activeAttack,
                        Target = target,
                        Destination = destination,
                        TargetHate = targetHate,
                        AttackDistance = attackDistance,
                        MovementSteps = movementSteps
                    };

                    if (IsBetterAttackCandidate(candidate, bestAttack))
                    {
                        bestAttack = candidate;
                    }

                    continue;
                }

                int targetDistance = MonsterGridNavigation.GetPathDistance(
                    context.GridManager,
                    context.Self,
                    destination,
                    target.Cell,
                    ignoreUnitBlockers: true);
                int approachGap = targetDistance == int.MaxValue
                    ? int.MaxValue
                    : Mathf.Max(
                        0,
                        targetDistance - activeAttack.PreferredMaxRange);
                CombatCandidate approachCandidate = new CombatCandidate
                {
                    Attack = activeAttack,
                    Target = target,
                    Destination = destination,
                    TargetHate = targetHate,
                    MovementSteps = movementSteps,
                    ApproachGap = approachGap
                };

                if (IsBetterApproachCandidate(
                        approachCandidate,
                        bestApproach))
                {
                    bestApproach = approachCandidate;
                }
            }
        }

        CombatCandidate selected = bestAttack ?? bestApproach;
        if (selected == null)
        {
            CompleteAction();
            return;
        }

        context.CombatPlan = new MonsterCombatPlan
        {
            PlannedAttack = activeAttack,
            SelectedAttack = bestAttack != null
                ? activeAttack
                : null,
            Target = selected.Target,
            MoveDestination = selected.Destination,
            PlannedAttackDistance = selected.AttackDistance,
            CanAttackAfterMove = bestAttack != null
        };

        CompleteAction();
    }

    private MonsterAttackActionBase ResolveActiveAttack(
        MonsterActionContext context)
    {
        MonsterAttackActionBase contextAttack = context.ActiveAttack;
        if (contextAttack != null)
        {
            if (ContainsAttack(context.AttackActions, contextAttack))
            {
                return contextAttack;
            }

            Debug.LogWarning(
                $"[{name}] 规划阶段指定的攻击不在本回合攻击集合中，回退到 BasicAttack。");
        }

        return ResolveBasicAttack(context);
    }

    private MonsterAttackActionBase ResolveBasicAttack(
        MonsterActionContext context)
    {
        if (context == null ||
            context.AttackActions == null ||
            context.AttackActions.Count == 0)
        {
            return null;
        }

        if (basicAttack != null &&
            ContainsAttack(context.AttackActions, basicAttack))
        {
            return basicAttack;
        }

        if (basicAttack != null)
        {
            Debug.LogWarning(
                $"[{name}] 配置的 BasicAttack 不在本回合攻击集合中，已重新解析。");
        }

        MonsterAttackActionBase resolvedAttack = null;
        bool foundMultipleAttacks = false;
        foreach (MonsterAttackActionBase attack in context.AttackActions)
        {
            if (attack == null)
            {
                continue;
            }

            if (resolvedAttack == null)
            {
                resolvedAttack = attack;
                continue;
            }

            if (resolvedAttack != attack)
            {
                foundMultipleAttacks = true;
                break;
            }
        }

        if (resolvedAttack == null)
        {
            return null;
        }

        basicAttack = resolvedAttack;
        if (foundMultipleAttacks)
        {
            Debug.LogWarning(
                $"[{name}] 当前攻击集合存在多个攻击但未配置 BasicAttack，" +
                $"已使用 {basicAttack.name}。");
        }

        return basicAttack;
    }

    private static bool ContainsAttack(
        IReadOnlyList<MonsterAttackActionBase> attacks,
        MonsterAttackActionBase target)
    {
        if (attacks == null || target == null)
        {
            return false;
        }

        for (int i = 0; i < attacks.Count; i++)
        {
            if (attacks[i] == target)
            {
                return true;
            }
        }

        return false;
    }

    private int GetMovementSteps(
        MonsterActionContext context,
        CellManager startCell,
        CellManager destination)
    {
        if (startCell == destination)
        {
            return 0;
        }

        int distance = MonsterGridNavigation.GetPathDistance(
            context.GridManager,
            context.Self,
            startCell,
            destination,
            ignoreUnitBlockers: true);
        return distance == int.MaxValue ? 0 : distance;
    }

    private bool IsBetterAttackCandidate(
        CombatCandidate candidate,
        CombatCandidate currentBest)
    {
        if (currentBest == null)
        {
            return true;
        }

        if (candidate.TargetHate != currentBest.TargetHate)
        {
            return candidate.TargetHate > currentBest.TargetHate;
        }

        bool candidateStays =
            candidate.MovementSteps == 0;
        bool currentStays =
            currentBest.MovementSteps == 0;
        if (candidateStays != currentStays)
        {
            return candidateStays;
        }

        int candidateRangeGap = Mathf.Abs(
            candidate.Attack.PreferredMaxRange -
            candidate.AttackDistance);
        int currentRangeGap = Mathf.Abs(
            currentBest.Attack.PreferredMaxRange -
            currentBest.AttackDistance);
        if (candidateRangeGap != currentRangeGap)
        {
            return candidateRangeGap < currentRangeGap;
        }

        if (candidate.AttackDistance != currentBest.AttackDistance)
        {
            return candidate.AttackDistance > currentBest.AttackDistance;
        }

        if (candidate.MovementSteps != currentBest.MovementSteps)
        {
            return candidate.MovementSteps < currentBest.MovementSteps;
        }

        return IsEarlierCell(candidate.Destination, currentBest.Destination);
    }

    private bool IsBetterApproachCandidate(
        CombatCandidate candidate,
        CombatCandidate currentBest)
    {
        if (currentBest == null)
        {
            return true;
        }

        if (candidate.ApproachGap != currentBest.ApproachGap)
        {
            return candidate.ApproachGap < currentBest.ApproachGap;
        }

        if (candidate.TargetHate != currentBest.TargetHate)
        {
            return candidate.TargetHate > currentBest.TargetHate;
        }

        if (candidate.MovementSteps != currentBest.MovementSteps)
        {
            return candidate.MovementSteps < currentBest.MovementSteps;
        }

        return IsEarlierCell(candidate.Destination, currentBest.Destination);
    }

    private bool IsEarlierCell(CellManager candidate, CellManager currentBest)
    {
        MonsterActionContext context = Context;
        if (context == null ||
            context.GridManager == null ||
            candidate == null ||
            currentBest == null)
        {
            return false;
        }

        var (candidateX, candidateZ) =
            context.GridManager.GetCellGridPosition(candidate);
        var (bestX, bestZ) =
            context.GridManager.GetCellGridPosition(currentBest);
        return candidateX < bestX ||
               (candidateX == bestX && candidateZ < bestZ);
    }

    private sealed class CombatCandidate
    {
        public MonsterAttackActionBase Attack;
        public MonsterTarget Target;
        public CellManager Destination;
        public int TargetHate;
        public int AttackDistance;
        public int MovementSteps;
        public int ApproachGap;
    }
}
