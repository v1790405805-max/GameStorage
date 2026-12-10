using System.Collections.Generic;

/// <summary>
/// Supplies the attack that should be presented as the monster's intent.
/// Planning actions can use this to expose their currently selected attack.
/// </summary>
public interface IMonsterIntentProvider
{
    MonsterAttackActionBase IntentAttack { get; }
}

/// <summary>
/// Exposes the complete attack set owned by an attack selector.
/// These attacks do not need to be present in the action sequence.
/// </summary>
public interface IMonsterAttackCollectionProvider
{
    IReadOnlyList<MonsterAttackActionBase> AttackActions { get; }
}

public enum MonsterAttackExecutionResult
{
    NotAttempted,
    NoTarget,
    Executed,
    Cancelled
}

/// <summary>
/// Shared contract for monster attacks. Movement planning evaluates attacks through
/// this contract without depending on a concrete attack implementation.
/// </summary>
public abstract class MonsterAttackActionBase : MonsterActionBase
{
    public override MonsterActionCategory Category => MonsterActionCategory.Attack;
    public override MonsterActionExclusionGroup ExclusionGroup =>
        MonsterActionExclusionGroup.Attack;

    /// <summary>
    /// Stable identifier used to distinguish different kinds of monster attacks.
    /// </summary>
    public abstract string AttackID { get; }

    public bool HasAttackID => !string.IsNullOrWhiteSpace(AttackID);

    public abstract int PreferredMaxRange { get; }
    public virtual bool AllowsMovementBeforeAttack => true;
    public virtual bool AllowsExecutionWithoutTarget => false;
    public MonsterAttackExecutionResult ExecutionResult { get; private set; } =
        MonsterAttackExecutionResult.NotAttempted;

    public void ResetExecutionResult()
    {
        ExecutionResult = MonsterAttackExecutionResult.NotAttempted;
    }

    protected void MarkExecuted()
    {
        ExecutionResult = MonsterAttackExecutionResult.Executed;
    }

    protected void MarkNoTarget()
    {
        ExecutionResult = MonsterAttackExecutionResult.NoTarget;
    }

    protected void MarkCancelled()
    {
        ExecutionResult = MonsterAttackExecutionResult.Cancelled;
    }

    public abstract bool TryEvaluateAttackFrom(
        CellManager originCell,
        MonsterTarget target,
        bool playerVisible,
        out int attackDistance);
}
