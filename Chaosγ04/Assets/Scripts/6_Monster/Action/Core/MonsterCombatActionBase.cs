using System.Collections.Generic;

/// <summary>
/// Supplies the combat behaviors that should be presented as the monster intent.
/// </summary>
public interface IMonsterIntentProvider
{
    IReadOnlyList<MonsterCombatActionBase> IntentActions { get; }
}

/// <summary>
/// Exposes every combat behavior owned by a cycle or selector.
/// </summary>
public interface IMonsterCombatActionCollectionProvider
{
    IReadOnlyList<MonsterCombatActionBase> CombatActions { get; }
}

public enum MonsterIntentType
{
    MeleeAttack,
    AOEAttack,
    RemoteAttack,
    Defend,
    BuffSelf,
    DebuffPlayer
}

public enum MonsterTargetSide
{
    Self,
    Hostile,
    Player,
    Ally
}

public enum MonsterCombatExecutionResult
{
    NotAttempted,
    NoTarget,
    Executed,
    Cancelled
}

/// <summary>
/// Shared contract for every monster combat behavior. The planner and executor use
/// target semantics instead of assuming that a combat action is an attack.
/// </summary>
public abstract class MonsterCombatActionBase : MonsterActionBase
{
    public override MonsterActionCategory Category =>
        MonsterActionCategory.Combat;
    public override MonsterActionExclusionGroup ExclusionGroup =>
        MonsterActionExclusionGroup.Combat;

    public abstract string ActionID { get; }
    public abstract MonsterIntentType ActionType { get; }
    public bool IsAttackAction =>
        ActionType == MonsterIntentType.MeleeAttack ||
        ActionType == MonsterIntentType.AOEAttack ||
        ActionType == MonsterIntentType.RemoteAttack;
    public virtual MonsterTargetSide TargetSide => ActionType switch
    {
        MonsterIntentType.Defend => MonsterTargetSide.Self,
        MonsterIntentType.BuffSelf => MonsterTargetSide.Self,
        MonsterIntentType.DebuffPlayer => MonsterTargetSide.Player,
        _ => MonsterTargetSide.Hostile
    };

    public bool HasActionID => !string.IsNullOrWhiteSpace(ActionID);

    public abstract int PreferredMaxRange { get; }
    public virtual bool AllowsMovementBeforeExecution => true;
    public virtual bool AllowsExecutionWithoutTarget => false;
    public MonsterCombatExecutionResult ExecutionResult { get; private set; } =
        MonsterCombatExecutionResult.NotAttempted;

    public void ResetExecutionResult()
    {
        ExecutionResult = MonsterCombatExecutionResult.NotAttempted;
    }

    protected void MarkExecuted()
    {
        ExecutionResult = MonsterCombatExecutionResult.Executed;
    }

    protected void MarkNoTarget()
    {
        ExecutionResult = MonsterCombatExecutionResult.NoTarget;
    }

    protected void MarkCancelled()
    {
        ExecutionResult = MonsterCombatExecutionResult.Cancelled;
    }

    public abstract bool TryEvaluateCombatActionFrom(
        CellManager originCell,
        MonsterTarget target,
        bool playerVisible,
        out int distance);
}
