using System.Collections.Generic;

public sealed class MonsterActionPlan
{
    public MonsterCombatActionBase Action { get; set; }
    public MonsterTarget Target { get; set; }
    public bool WillExecute { get; set; }
    public int Distance { get; set; }
    public int Score { get; set; }
}

public sealed class MonsterCombatPlan
{
    public List<MonsterActionPlan> ActionPlans { get; } =
        new List<MonsterActionPlan>();

    public CellManager MoveDestination { get; set; }

    public bool HasExecutableActions
    {
        get
        {
            for (int i = 0; i < ActionPlans.Count; i++)
            {
                MonsterActionPlan plan = ActionPlans[i];
                if (plan != null &&
                    plan.WillExecute &&
                    plan.Action != null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public MonsterActionPlan GetActionPlan(MonsterCombatActionBase action)
    {
        if (action == null)
        {
            return null;
        }

        for (int i = 0; i < ActionPlans.Count; i++)
        {
            MonsterActionPlan plan = ActionPlans[i];
            if (plan != null && plan.Action == action)
            {
                return plan;
            }
        }

        return null;
    }

    public MonsterTarget ResolveFacingTarget()
    {
        for (int i = 0; i < ActionPlans.Count; i++)
        {
            MonsterActionPlan plan = ActionPlans[i];
            if (plan != null &&
                plan.WillExecute &&
                plan.Target != null &&
                !plan.Target.IsSelf)
            {
                return plan.Target;
            }
        }

        return null;
    }
}

/// <summary>
/// Shared execution state for one monster action sequence.
/// </summary>
public sealed class MonsterActionContext
{
    public MonsterIdentityManager Self { get; }
    public GridManager GridManager { get; }
    public MonsterMoveAction MoveAction { get; }
    public IReadOnlyList<MonsterCombatActionBase> CombatActions { get; }
    public IReadOnlyList<MonsterCombatActionBase> ActiveActions { get; set; }
    public MonsterCombatPlan CombatPlan { get; set; }
    public MonsterCombatActionBase ActiveAction { get; set; }
    public MonsterWarnAction WarnAction { get; }
    public bool IsPatrolling { get; set; }
    public CellManager PatrolDestination { get; set; }

    public MonsterActionContext(
        MonsterIdentityManager self,
        GridManager gridManager,
        MonsterMoveAction moveAction,
        IReadOnlyList<MonsterCombatActionBase> combatActions,
        MonsterWarnAction warnAction)
    {
        Self = self;
        GridManager = gridManager;
        MoveAction = moveAction;
        CombatActions = combatActions;
        WarnAction = warnAction;
    }
}
