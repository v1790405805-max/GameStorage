using System;
using System.Collections.Generic;
using UnityEngine;

public enum MonsterAttackCycleAdvancePolicy
{
    AfterTurn,
    AfterAttackExecuted
}

[Serializable]
public sealed class MonsterAttackCycleStep
{
    [SerializeField] private MonsterAttackActionBase attack;

    public MonsterAttackActionBase Attack => attack;

    public MonsterAttackCycleStep()
    {
    }

    public MonsterAttackCycleStep(MonsterAttackActionBase attack)
    {
        this.attack = attack;
    }
}

[DisallowMultipleComponent]
public class MonsterAttackCycleAction :
    MonsterActionBase,
    IMonsterIntentProvider,
    IMonsterAttackCollectionProvider
{
    [Header("攻击循环")]
    [SerializeField]
    private List<MonsterAttackCycleStep> attackSteps =
        new List<MonsterAttackCycleStep>();

    [Tooltip("循环到末尾后是否回到第一个攻击。")]
    [SerializeField] private bool loop = true;

    [Tooltip("AfterTurn 表示每个正常完成的敌方回合都推进；AfterAttackExecuted 只在攻击真正执行后推进。")]
    [SerializeField]
    private MonsterAttackCycleAdvancePolicy advancePolicy =
        MonsterAttackCycleAdvancePolicy.AfterTurn;

    private MonsterActionManager actionManager;
    private int currentIndex;
    private bool selectionEvaluatedThisSequence;
    private bool attackExecutedThisSequence;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Planning;
    public override float PostActionDelay => 0f;
    public int CurrentIndex => currentIndex;
    public MonsterAttackActionBase IntentAttack => CurrentStep?.Attack;
    public IReadOnlyList<MonsterAttackActionBase> AttackActions =>
        CollectAttackActions();

    private MonsterAttackCycleStep CurrentStep
    {
        get
        {
            IReadOnlyList<MonsterAttackCycleStep> steps = attackSteps;
            if (steps == null ||
                steps.Count == 0 ||
                currentIndex < 0 ||
                currentIndex >= steps.Count)
            {
                return null;
            }

            return steps[currentIndex];
        }
    }

    public override bool CanExecute(MonsterActionContext context)
    {
        MonsterAttackCycleStep currentStep = CurrentStep;
        return context != null &&
               currentStep != null &&
               currentStep.Attack != null;
    }

    protected override void OnStart()
    {
        selectionEvaluatedThisSequence = false;
        attackExecutedThisSequence = false;

        MonsterAttackCycleStep currentStep = CurrentStep;
        if (Context == null ||
            currentStep == null ||
            currentStep.Attack == null)
        {
            if (Context != null)
            {
                Context.ActiveAttack = null;
            }

            CompleteAction();
            return;
        }

        Context.ActiveAttack = currentStep.Attack;
        selectionEvaluatedThisSequence = true;
        CompleteAction();
    }

    public override void OnSkipped()
    {
        if (Context != null)
        {
            Context.ActiveAttack = null;
        }

        selectionEvaluatedThisSequence = false;
        attackExecutedThisSequence = false;
    }

    public override void ResetTurnState()
    {
        selectionEvaluatedThisSequence = false;
        attackExecutedThisSequence = false;
        IntentAttack?.ResetTurnState();
    }

    public void NotifySelectedAttackFinished(
        MonsterAttackActionBase attack,
        MonsterAttackExecutionResult result)
    {
        if (attack == null || attack != IntentAttack)
        {
            return;
        }

        attackExecutedThisSequence =
            result == MonsterAttackExecutionResult.Executed;
    }

    public void RestoreIndex(int index)
    {
        if (attackSteps == null || attackSteps.Count == 0)
        {
            currentIndex = 0;
            return;
        }

        currentIndex = Mathf.Clamp(index, 0, attackSteps.Count - 1);
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (actionManager == null)
        {
            return;
        }

        actionManager.OnSequenceCompleted += HandleSequenceCompleted;
    }

    private void OnDisable()
    {
        if (actionManager != null)
        {
            actionManager.OnSequenceCompleted -= HandleSequenceCompleted;
        }

        selectionEvaluatedThisSequence = false;
        attackExecutedThisSequence = false;
    }

    private void HandleSequenceCompleted()
    {
        bool shouldAdvance =
            selectionEvaluatedThisSequence &&
            (advancePolicy == MonsterAttackCycleAdvancePolicy.AfterTurn ||
             (advancePolicy == MonsterAttackCycleAdvancePolicy.AfterAttackExecuted &&
              attackExecutedThisSequence));

        if (shouldAdvance)
        {
            Advance();
        }

        selectionEvaluatedThisSequence = false;
        attackExecutedThisSequence = false;
    }

    private void Advance()
    {
        if (attackSteps == null || attackSteps.Count == 0)
        {
            return;
        }

        int nextIndex = currentIndex + 1;
        if (nextIndex >= attackSteps.Count)
        {
            nextIndex = loop ? 0 : attackSteps.Count - 1;
        }

        currentIndex = nextIndex;
    }

    private List<MonsterAttackActionBase> CollectAttackActions()
    {
        List<MonsterAttackActionBase> result =
            new List<MonsterAttackActionBase>();
        HashSet<MonsterAttackActionBase> added =
            new HashSet<MonsterAttackActionBase>();
        if (attackSteps == null)
        {
            return result;
        }

        for (int i = 0; i < attackSteps.Count; i++)
        {
            MonsterAttackActionBase attack = attackSteps[i]?.Attack;
            if (attack != null && added.Add(attack))
            {
                result.Add(attack);
            }
        }

        return result;
    }

    private void ResolveReferences()
    {
        if (actionManager == null)
        {
            actionManager = GetComponent<MonsterActionManager>();
        }

    }
}
