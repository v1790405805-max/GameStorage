using UnityEngine;

/// <summary>
/// Chooses RobotElite's attack for the current sequence before combat planning.
/// The cycle is per-instance and advances only after an attack completes.
/// </summary>
[DisallowMultipleComponent]
public sealed class RobotEliteAttackCycleAction : MonsterActionBase
{
    private enum AttackPhase
    {
        Normal,
        NormalWithBuff,
        Sweep
    }

    [Header("攻击引用")]
    [SerializeField] private MonsterAttackActionBase normalAttack;
    [SerializeField] private MonsterAttackActionBase sweepAttack;

    [Header("第二段增益")]
    [SerializeField, Min(0)] private int attackBuffAmount = 2;

    private MonsterActionManager actionManager;
    private MonsterStats monsterStats;
    private MonsterAttackActionBase currentAttack;
    private AttackPhase currentPhase = AttackPhase.Normal;
    private bool temporaryBuffApplied;
    private bool attackExecutedThisSequence;
    private bool modeEvaluatedThisSequence;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Planning;
    public override float PostActionDelay => 0f;

    public override bool CanExecute(MonsterActionContext context)
    {
        ResolveReferences();
        return context != null &&
               normalAttack != null &&
               sweepAttack != null &&
               actionManager != null &&
               monsterStats != null;
    }

    protected override void OnStart()
    {
        ResolveReferences();

        if (Context == null)
        {
            CompleteAction();
            return;
        }

        currentAttack = ResolveAttack(currentPhase);
        Context.ActiveAttack = currentAttack;
        modeEvaluatedThisSequence = true;

        if (currentPhase == AttackPhase.NormalWithBuff)
        {
            ApplyTemporaryBuff();
        }

        CompleteAction();
    }

    public override void OnSkipped()
    {
        if (Context != null)
        {
            Context.ActiveAttack = null;
        }
    }

    private void OnEnable()
    {
        ResolveReferences();

        if (actionManager == null)
        {
            return;
        }

        actionManager.OnSequenceStarted += HandleSequenceStarted;
        actionManager.OnActionFinished += HandleActionFinished;
        actionManager.OnSequenceFinished += HandleSequenceFinished;
    }

    private void OnDisable()
    {
        if (actionManager != null)
        {
            actionManager.OnSequenceStarted -= HandleSequenceStarted;
            actionManager.OnActionFinished -= HandleActionFinished;
            actionManager.OnSequenceFinished -= HandleSequenceFinished;
        }

        RemoveTemporaryBuff();
        attackExecutedThisSequence = false;
    }

    private void HandleSequenceStarted()
    {
        attackExecutedThisSequence = false;
        modeEvaluatedThisSequence = false;
        currentAttack = ResolveAttack(currentPhase);
    }

    private void HandleActionFinished(MonsterActionBase action)
    {
        if (action != null && action == currentAttack)
        {
            attackExecutedThisSequence = true;
        }
    }

    private void HandleSequenceFinished()
    {
        RemoveTemporaryBuff();

        bool sweepSequenceConsumed =
            currentPhase == AttackPhase.Sweep &&
            modeEvaluatedThisSequence;

        if (attackExecutedThisSequence || sweepSequenceConsumed)
        {
            currentPhase = GetNextPhase(currentPhase);
        }

        attackExecutedThisSequence = false;
        modeEvaluatedThisSequence = false;
        currentAttack = ResolveAttack(currentPhase);
    }

    private MonsterAttackActionBase ResolveAttack(AttackPhase phase)
    {
        if (normalAttack == null || sweepAttack == null)
        {
            Debug.LogError(
                $"[{name}] RobotEliteAttackCycleAction 缺少普通攻击或横扫引用。");
            return null;
        }

        return phase == AttackPhase.Sweep
            ? sweepAttack
            : normalAttack;
    }

    private static AttackPhase GetNextPhase(AttackPhase phase)
    {
        switch (phase)
        {
            case AttackPhase.Normal:
                return AttackPhase.NormalWithBuff;
            case AttackPhase.NormalWithBuff:
                return AttackPhase.Sweep;
            default:
                return AttackPhase.Normal;
        }
    }

    private void ApplyTemporaryBuff()
    {
        if (temporaryBuffApplied || attackBuffAmount <= 0)
        {
            return;
        }

        monsterStats.AddAttackBuff(attackBuffAmount);
        temporaryBuffApplied = true;
    }

    private void RemoveTemporaryBuff()
    {
        if (!temporaryBuffApplied || monsterStats == null)
        {
            return;
        }

        monsterStats.AddAttackBuff(-attackBuffAmount);
        temporaryBuffApplied = false;
    }

    private void ResolveReferences()
    {
        if (actionManager == null)
        {
            actionManager = GetComponent<MonsterActionManager>();
        }

        if (monsterStats == null)
        {
            monsterStats = GetComponent<MonsterStats>();
        }
    }
}
