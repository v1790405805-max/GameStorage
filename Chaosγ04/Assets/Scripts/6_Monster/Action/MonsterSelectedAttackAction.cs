using System;
using UnityEngine;

/// <summary>
/// Executes the single attack selected in MonsterActionContext for this turn.
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterSelectedAttackAction : MonsterActionBase
{
    [Tooltip("可选。用于回报本轮攻击的实际执行结果。留空时自动从父级查找。")]
    [SerializeField] private MonsterAttackCycleAction attackCycle;

    private MonsterAttackActionBase selectedAttack;
    private Action completionHandler;
    private MonsterActionManager subscribedManager;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Attack;
    public override MonsterActionExclusionGroup ExclusionGroup =>
        MonsterActionExclusionGroup.Attack;
    public override float PostActionDelay =>
        selectedAttack != null
            ? selectedAttack.PostActionDelay
            : 0f;
    public MonsterAttackActionBase SelectedAttack => selectedAttack;

    public override bool CanExecute(MonsterActionContext context)
    {
        return context != null && context.ActiveAttack != null;
    }

    protected override void OnStart()
    {
        selectedAttack = Context != null ? Context.ActiveAttack : null;
        if (selectedAttack == null)
        {
            CompleteAction();
            return;
        }

        ResolveReferences();
        selectedAttack.ResetExecutionResult();
        selectedAttack.BindContext(Context);

        if (!selectedAttack.CanExecute(Context))
        {
            attackCycle?.NotifySelectedAttackFinished(
                selectedAttack,
                selectedAttack.ExecutionResult);
            selectedAttack.OnSkipped();
            CompleteAction();
            return;
        }

        completionHandler = HandleSelectedAttackCompleted;
        selectedAttack.OnActionCompleted += completionHandler;
        selectedAttack.StartAction();
    }

    public override void OnSkipped()
    {
        if (Context != null)
        {
            Context.ActiveAttack = null;
        }
    }

    public override void CancelAction()
    {
        UnsubscribeSelectedAttack();
        selectedAttack?.CancelAction();
        base.CancelAction();
    }

    public void SetAttackCycle(MonsterAttackCycleAction cycle)
    {
        attackCycle = cycle;
    }

    private void OnDisable()
    {
        UnsubscribeSelectedAttack();
        if (subscribedManager != null)
        {
            subscribedManager.OnSequenceStarted -= HandleSequenceStarted;
            subscribedManager = null;
        }
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (subscribedManager != null)
        {
            return;
        }

        subscribedManager = GetComponent<MonsterActionManager>();
        if (subscribedManager != null)
        {
            subscribedManager.OnSequenceStarted += HandleSequenceStarted;
        }
    }

    private void HandleSequenceStarted()
    {
        UnsubscribeSelectedAttack();
        selectedAttack = null;
    }

    private void HandleSelectedAttackCompleted()
    {
        UnsubscribeSelectedAttack();
        attackCycle?.NotifySelectedAttackFinished(
            selectedAttack,
            selectedAttack != null
                ? selectedAttack.ExecutionResult
                : MonsterAttackExecutionResult.NotAttempted);
        CompleteAction();
    }

    private void UnsubscribeSelectedAttack()
    {
        if (selectedAttack != null && completionHandler != null)
        {
            selectedAttack.OnActionCompleted -= completionHandler;
        }

        completionHandler = null;
    }

    private void ResolveReferences()
    {
        if (attackCycle == null)
        {
            attackCycle = GetComponentInParent<MonsterAttackCycleAction>();
        }
    }
}
