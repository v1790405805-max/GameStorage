using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Executes every combat behavior selected by the current combat cycle.
/// The concrete component name is retained for scene bindings.
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterSelectedCombatAction : MonsterActionBase
{
    [Tooltip("当前行为循环；留空时自动从父级查找。")]
    [SerializeField, FormerlySerializedAs("attackCycle")]
    private MonsterCombatCycleAction combatCycle;

    private Coroutine executionRoutine;
    private MonsterCombatActionBase activeAction;
    private Action completionHandler;
    private MonsterActionManager subscribedManager;
    private bool actionCompleted;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Combat;
    public override MonsterActionExclusionGroup ExclusionGroup =>
        MonsterActionExclusionGroup.Combat;
    public override float PostActionDelay => 0f;
    public bool ExecutedCombatActionThisSequence { get; private set; }

    public override bool CanExecute(MonsterActionContext context)
    {
        if (context == null ||
            context.ActiveActions == null ||
            context.ActiveActions.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < context.ActiveActions.Count; i++)
        {
            if (context.ActiveActions[i] != null)
            {
                return true;
            }
        }

        return false;
    }

    protected override void OnStart()
    {
        ExecutedCombatActionThisSequence = false;
        ResolveReferences();
        StopExecutionRoutine();
        executionRoutine = StartCoroutine(ExecuteSelectedActions());
    }

    public override void OnSkipped()
    {
        ExecutedCombatActionThisSequence = false;
        if (Context != null)
        {
            Context.ActiveAction = null;
        }
    }

    public override void CancelAction()
    {
        ExecutedCombatActionThisSequence = false;
        StopExecutionRoutine();
        UnsubscribeActiveAction();

        if (activeAction != null && activeAction.IsRunning)
        {
            activeAction.CancelAction();
        }

        activeAction = null;
        if (Context != null)
        {
            Context.ActiveAction = null;
        }

        base.CancelAction();
    }

    public void SetCombatCycle(MonsterCombatCycleAction cycle)
    {
        combatCycle = cycle;
    }

    private IEnumerator ExecuteSelectedActions()
    {
        MonsterActionContext context = Context;
        if (context == null || context.ActiveActions == null)
        {
            CompleteAction();
            yield break;
        }

        for (int i = 0; i < context.ActiveActions.Count; i++)
        {
            MonsterCombatActionBase action = context.ActiveActions[i];
            if (action == null)
            {
                continue;
            }

            activeAction = action;
            context.ActiveAction = action;
            action.ResetExecutionResult();
            action.BindContext(context);

            if (!action.CanExecute(context))
            {
                action.OnSkipped();
                NotifyCycle(action, action.ExecutionResult);
                context.ActiveAction = null;
                activeAction = null;
                continue;
            }

            actionCompleted = false;
            completionHandler = HandleActiveActionCompleted;
            action.OnActionCompleted += completionHandler;
            action.StartAction();

            yield return new WaitUntil(() => actionCompleted);

            UnsubscribeActiveAction();
            NotifyCycle(action, action.ExecutionResult);

            context.ActiveAction = null;
            activeAction = null;

            if (action.PostActionDelay > 0f)
            {
                yield return new WaitForSeconds(action.PostActionDelay);
            }
        }

        executionRoutine = null;
        CompleteAction();
    }

    private void HandleActiveActionCompleted()
    {
        actionCompleted = true;
    }

    private void NotifyCycle(
        MonsterCombatActionBase action,
        MonsterCombatExecutionResult result)
    {
        if (result == MonsterCombatExecutionResult.Executed)
        {
            ExecutedCombatActionThisSequence = true;
        }

        combatCycle?.NotifySelectedActionFinished(action, result);
    }

    private void UnsubscribeActiveAction()
    {
        if (activeAction != null && completionHandler != null)
        {
            activeAction.OnActionCompleted -= completionHandler;
        }

        completionHandler = null;
    }

    private void StopExecutionRoutine()
    {
        if (executionRoutine != null)
        {
            StopCoroutine(executionRoutine);
            executionRoutine = null;
        }
    }

    private void OnDisable()
    {
        StopExecutionRoutine();
        UnsubscribeActiveAction();
        activeAction?.CancelAction();
        activeAction = null;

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
        ExecutedCombatActionThisSequence = false;
        StopExecutionRoutine();
        UnsubscribeActiveAction();
        activeAction = null;
        actionCompleted = false;
    }

    private void ResolveReferences()
    {
        if (combatCycle == null)
        {
            combatCycle = GetComponentInParent<MonsterCombatCycleAction>();
        }
    }
}
