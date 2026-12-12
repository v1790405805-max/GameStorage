using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one combat plan for the current turn. Attack actions decide the single
/// movement destination; support actions execute in place at the final cell.
/// </summary>
[DisallowMultipleComponent]
public class MonsterCombatPlannerAction : MonsterActionBase,
    IMonsterIntentProvider
{
    private MonsterHateSystem hateSystem;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Planning;
    public override float PostActionDelay => 0f;
    public IReadOnlyList<MonsterCombatActionBase> IntentActions =>
        ResolvePlanningActions(Context);

    public override bool CanExecute(MonsterActionContext context)
    {
        if (context == null ||
            context.Self == null ||
            context.GridManager == null)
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

        return ResolvePlanningActions(context).Count > 0;
    }

    protected override void OnStart()
    {
        MonsterActionContext context = Context;
        if (!CanExecute(context))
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

        List<MonsterCombatActionBase> actions =
            CopyActions(ResolvePlanningActions(context));
        if (actions.Count == 0)
        {
            CompleteAction();
            return;
        }

        List<MonsterCombatActionBase> attackActions =
            new List<MonsterCombatActionBase>();
        for (int i = 0; i < actions.Count; i++)
        {
            MonsterCombatActionBase action = actions[i];
            if (action != null &&
                action.IsAttackAction)
            {
                attackActions.Add(action);
            }
        }

        List<MonsterTarget> hostileTargets =
            hateSystem.GetHostileTargets(context.GridManager);
        if (hostileTargets == null)
        {
            hostileTargets = new List<MonsterTarget>();
        }

        bool allowsMovement = attackActions.Count > 0;
        for (int i = 0; i < attackActions.Count; i++)
        {
            MonsterCombatActionBase action = attackActions[i];
            if (action == null ||
                !action.AllowsMovementBeforeExecution)
            {
                allowsMovement = false;
                break;
            }
        }

        int mobility = context.MoveAction != null && allowsMovement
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

        DestinationCandidate bestOffensive = null;
        DestinationCandidate bestApproach = null;

        foreach (CellManager destination in reachableCells)
        {
            if (destination == null)
            {
                continue;
            }

            DestinationCandidate candidate = EvaluateAttackDestination(
                context,
                attackActions,
                hostileTargets,
                startCell,
                destination);
            if (candidate == null)
            {
                continue;
            }

            if (candidate.HasExecutableOffensiveAction &&
                IsBetterOffensiveCandidate(
                    candidate,
                    bestOffensive))
            {
                bestOffensive = candidate;
            }

            if (candidate.HasOffensiveAction &&
                IsBetterApproachCandidate(
                    candidate,
                    bestApproach))
            {
                bestApproach = candidate;
            }

        }

        DestinationCandidate selected =
            bestOffensive ?? bestApproach;
        CellManager finalDestination = selected != null
            ? selected.Destination
            : startCell;

        MonsterCombatPlan plan = new MonsterCombatPlan
        {
            MoveDestination = finalDestination
        };

        if (selected != null)
        {
            for (int i = 0; i < selected.ActionPlans.Count; i++)
            {
                MonsterActionPlan actionPlan = selected.ActionPlans[i];
                if (actionPlan != null)
                {
                    plan.ActionPlans.Add(actionPlan);
                }
            }
        }

        AddSupportActionPlans(
            context,
            actions,
            hostileTargets,
            finalDestination,
            plan);

        context.CombatPlan = plan;
        CompleteAction();
    }

    private DestinationCandidate EvaluateAttackDestination(
        MonsterActionContext context,
        List<MonsterCombatActionBase> actions,
        List<MonsterTarget> hostileTargets,
        CellManager startCell,
        CellManager destination)
    {
        DestinationCandidate candidate = new DestinationCandidate
        {
            Destination = destination,
            MovementSteps = GetMovementSteps(
                context,
                startCell,
                destination)
        };

        bool destinationSeesPlayer =
            ConcealmentCell.CanMonsterSeePlayer(destination);

        for (int i = 0; i < actions.Count; i++)
        {
            MonsterCombatActionBase action = actions[i];
            if (action == null)
            {
                continue;
            }

            MonsterActionPlan actionPlan = new MonsterActionPlan
            {
                Action = action,
                Distance = int.MaxValue,
                WillExecute = false
            };
            candidate.ActionPlans.Add(actionPlan);

            candidate.HasOffensiveAction = true;
            EvaluateHostileAction(
                context,
                action,
                actionPlan,
                hostileTargets,
                destination,
                destinationSeesPlayer,
                candidate);
        }

        return candidate;
    }

    private void AddSupportActionPlans(
        MonsterActionContext context,
        List<MonsterCombatActionBase> actions,
        List<MonsterTarget> hostileTargets,
        CellManager finalDestination,
        MonsterCombatPlan plan)
    {
        bool playerVisible =
            ConcealmentCell.CanMonsterSeePlayer(finalDestination);

        for (int i = 0; i < actions.Count; i++)
        {
            MonsterCombatActionBase action = actions[i];
            if (action == null ||
                action.IsAttackAction)
            {
                continue;
            }

            MonsterActionPlan actionPlan = new MonsterActionPlan
            {
                Action = action,
                Distance = 0,
                WillExecute = false
            };

            if (action.TargetSide == MonsterTargetSide.Self)
            {
                actionPlan.Target = MonsterTarget.ForSelf(
                    finalDestination,
                    context.Self);
                actionPlan.WillExecute = true;
            }
            else if (action.TargetSide == MonsterTargetSide.Player)
            {
                MonsterTarget player = FindPlayerTarget(hostileTargets);
                if (player != null &&
                    playerVisible &&
                    action.TryEvaluateCombatActionFrom(
                        finalDestination,
                        player,
                        playerVisible,
                        out int distance))
                {
                    actionPlan.Target = player;
                    actionPlan.Distance = distance;
                    actionPlan.WillExecute = true;
                }
            }

            plan.ActionPlans.Add(actionPlan);
        }
    }

    private void EvaluateHostileAction(
        MonsterActionContext context,
        MonsterCombatActionBase action,
        MonsterActionPlan actionPlan,
        List<MonsterTarget> hostileTargets,
        CellManager destination,
        bool playerVisible,
        DestinationCandidate candidate)
    {
        bool foundTarget = false;
        int bestHate = int.MinValue;
        int bestDistance = int.MaxValue;
        MonsterTarget bestTarget = null;

        for (int i = 0; i < hostileTargets.Count; i++)
        {
            MonsterTarget target = hostileTargets[i];
            if (target == null || target.Cell == null)
            {
                continue;
            }

            bool targetVisible =
                !target.IsPlayer || playerVisible;
            if (!targetVisible)
            {
                continue;
            }

            if (!action.TryEvaluateCombatActionFrom(
                    destination,
                    target,
                    playerVisible,
                    out int distance))
            {
                continue;
            }

            int targetHate = hateSystem.GetTotalHate(
                target,
                distance);
            bool better =
                !foundTarget ||
                targetHate > bestHate ||
                (targetHate == bestHate &&
                 distance < bestDistance);
            if (!better)
            {
                continue;
            }

            foundTarget = true;
            bestTarget = target;
            bestDistance = distance;
            bestHate = targetHate;
        }

        if (foundTarget)
        {
            actionPlan.Target = bestTarget;
            actionPlan.Distance = bestDistance;
            actionPlan.WillExecute = true;
            candidate.HasExecutableOffensiveAction = true;
            candidate.BestTargetHate = Mathf.Max(
                candidate.BestTargetHate,
                bestHate);
            candidate.BestRangeGap = Mathf.Min(
                candidate.BestRangeGap,
                Mathf.Abs(action.PreferredMaxRange - bestDistance));
            candidate.BestDistance = Mathf.Min(
                candidate.BestDistance,
                bestDistance);
            return;
        }

        MonsterTarget bestFacingTarget = null;
        int bestFacingHate = int.MinValue;
        int bestFacingDistance = int.MaxValue;
        for (int i = 0; i < hostileTargets.Count; i++)
        {
            MonsterTarget target = hostileTargets[i];
            if (target == null ||
                target.Cell == null ||
                (target.IsPlayer && !playerVisible))
            {
                continue;
            }

            int targetDistance = TrackApproachGap(
                context,
                action,
                target,
                destination,
                candidate);
            int facingDistance = targetDistance;
            if (facingDistance == int.MaxValue)
            {
                var (destinationX, destinationZ) =
                    context.GridManager.GetCellGridPosition(destination);
                var (targetX, targetZ) =
                    context.GridManager.GetCellGridPosition(target.Cell);
                facingDistance =
                    Mathf.Abs(destinationX - targetX) +
                    Mathf.Abs(destinationZ - targetZ);
            }

            if (facingDistance <= 0)
            {
                continue;
            }

            int targetHate = hateSystem.GetTotalHate(
                target,
                facingDistance);
            bool betterFacingTarget =
                bestFacingTarget == null ||
                targetHate > bestFacingHate ||
                (targetHate == bestFacingHate &&
                 facingDistance < bestFacingDistance);
            if (!betterFacingTarget)
            {
                continue;
            }

            bestFacingTarget = target;
            bestFacingHate = targetHate;
            bestFacingDistance = facingDistance;
        }

        if (action.AllowsExecutionWithoutTarget)
        {
            // Keep a hostile direction reference even though the target is
            // outside the attack area. Movement and warning visuals use it
            // to face and display the area of the empty swing.
            actionPlan.Target = bestFacingTarget;
            actionPlan.WillExecute = true;
            actionPlan.Distance = 0;
            candidate.HasExecutableOffensiveAction = true;
        }
    }

    private int TrackApproachGap(
        MonsterActionContext context,
        MonsterCombatActionBase action,
        MonsterTarget target,
        CellManager destination,
        DestinationCandidate candidate)
    {
        if (target == null || target.Cell == null)
        {
            return int.MaxValue;
        }

        int targetDistance = MonsterGridNavigation.GetPathDistance(
            context.GridManager,
            context.Self,
            destination,
            target.Cell,
            ignoreUnitBlockers: true);
        if (targetDistance == int.MaxValue)
        {
            return int.MaxValue;
        }

        int gap = Mathf.Max(
            0,
            targetDistance - action.PreferredMaxRange);
        candidate.ApproachGap = Mathf.Min(
            candidate.ApproachGap,
            gap);

        candidate.BestTargetHate = Mathf.Max(
            candidate.BestTargetHate,
            hateSystem.GetTotalHate(target, targetDistance));
        return targetDistance;
    }

    private static MonsterTarget FindPlayerTarget(
        List<MonsterTarget> targets)
    {
        if (targets == null)
        {
            return null;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            MonsterTarget target = targets[i];
            if (target != null && target.IsPlayer)
            {
                return target;
            }
        }

        return null;
    }

    private bool IsBetterOffensiveCandidate(
        DestinationCandidate candidate,
        DestinationCandidate currentBest)
    {
        if (currentBest == null)
        {
            return true;
        }

        if (candidate.BestTargetHate != currentBest.BestTargetHate)
        {
            return candidate.BestTargetHate > currentBest.BestTargetHate;
        }

        bool candidateStays = candidate.MovementSteps == 0;
        bool currentStays = currentBest.MovementSteps == 0;
        if (candidateStays != currentStays)
        {
            return candidateStays;
        }

        if (candidate.BestRangeGap != currentBest.BestRangeGap)
        {
            return candidate.BestRangeGap < currentBest.BestRangeGap;
        }

        if (candidate.BestDistance != currentBest.BestDistance)
        {
            return candidate.BestDistance > currentBest.BestDistance;
        }

        return IsBetterMovementFallback(candidate, currentBest);
    }

    private bool IsBetterApproachCandidate(
        DestinationCandidate candidate,
        DestinationCandidate currentBest)
    {
        if (currentBest == null)
        {
            return true;
        }

        if (candidate.ApproachGap != currentBest.ApproachGap)
        {
            return candidate.ApproachGap < currentBest.ApproachGap;
        }

        if (candidate.BestTargetHate != currentBest.BestTargetHate)
        {
            return candidate.BestTargetHate > currentBest.BestTargetHate;
        }

        return IsBetterMovementFallback(candidate, currentBest);
    }

    private bool IsBetterMovementFallback(
        DestinationCandidate candidate,
        DestinationCandidate currentBest)
    {
        if (candidate.MovementSteps != currentBest.MovementSteps)
        {
            return candidate.MovementSteps < currentBest.MovementSteps;
        }

        return IsEarlierCell(
            candidate.Destination,
            currentBest.Destination);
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

    private bool IsEarlierCell(
        CellManager candidate,
        CellManager currentBest)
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

    private static IReadOnlyList<MonsterCombatActionBase>
        ResolvePlanningActions(MonsterActionContext context)
    {
        if (context == null)
        {
            return System.Array.Empty<MonsterCombatActionBase>();
        }

        if (context.ActiveActions != null &&
            context.ActiveActions.Count > 0)
        {
            return context.ActiveActions;
        }

        return context.CombatActions ??
               System.Array.Empty<MonsterCombatActionBase>();
    }

    private static List<MonsterCombatActionBase> CopyActions(
        IReadOnlyList<MonsterCombatActionBase> actions)
    {
        List<MonsterCombatActionBase> result =
            new List<MonsterCombatActionBase>();
        if (actions == null)
        {
            return result;
        }

        for (int i = 0; i < actions.Count; i++)
        {
            MonsterCombatActionBase action = actions[i];
            if (action != null && !result.Contains(action))
            {
                result.Add(action);
            }
        }

        return result;
    }

    private sealed class DestinationCandidate
    {
        public CellManager Destination;
        public int MovementSteps;
        public bool HasOffensiveAction;
        public bool HasExecutableOffensiveAction;
        public int BestTargetHate = int.MinValue;
        public int BestRangeGap = int.MaxValue;
        public int BestDistance = int.MaxValue;
        public int ApproachGap = int.MaxValue;
        public readonly List<MonsterActionPlan> ActionPlans =
            new List<MonsterActionPlan>();
    }
}
