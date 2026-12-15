using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Serializes card use and owns the asynchronous card-resolution lifecycle.
/// Context, track, hit and result types stay nested so the card system has one
/// orchestration entry instead of several small runtime helper scripts.
/// </summary>
[DisallowMultipleComponent]
public sealed class CardActionManager : MonoBehaviour
{
    #region Runtime Types

    public sealed class CardPlayRequest
    {
        public CardData Card { get; }
        public GameObject CardUIObject { get; }
        public CardTarget Target { get; }
        public IReadOnlyCollection<CellManager> CastTargetCells { get; }

        public CardPlayRequest(
            CardData card,
            GameObject cardUIObject,
            CardTarget target,
            IReadOnlyCollection<CellManager> castTargetCells)
        {
            Card = card;
            CardUIObject = cardUIObject;
            Target = target;
            CastTargetCells = castTargetCells;
        }
    }

    public sealed class CardActionResult
    {
        public CardData Card { get; internal set; }
        public int ResolvedAttackHits { get; internal set; }
        public int ExpectedAttackHits { get; internal set; }
        public int RecordedDamageEvents { get; internal set; }
        public int TotalHpDamage { get; internal set; }
        public int TotalArmorDamage { get; internal set; }
        public int KilledMonsters { get; internal set; }
        public int PlayerHpDelta { get; internal set; }
        public int PlayerArmorDelta { get; internal set; }
        public int PlayerEnergyDelta { get; internal set; }
        public int PlayerActionPointDelta { get; internal set; }
        public int SturdyDelta { get; internal set; }
        public int AttackBuffDelta { get; internal set; }
        public float Duration { get; internal set; }
        public bool Succeeded { get; internal set; }
        public string FailureReason { get; internal set; }
    }

    public sealed class CardActionContext
    {
        private readonly List<MonsterDeathController> pendingDeaths =
            new List<MonsterDeathController>();
        private readonly List<Action> legacyHitCallbacks = new List<Action>();
        private readonly List<MonsterStats.DamageResult> damageResults =
            new List<MonsterStats.DamageResult>();
        private readonly int startHp;
        private readonly int startArmor;
        private readonly int startEnergy;
        private readonly int startActionPoint;
        private readonly int startSturdy;
        private readonly int startAttackBuff;

        public int ActionId { get; }
        public CardData Card { get; }
        public GameObject CardUIObject { get; }
        public CardTarget Target { get; }
        public IReadOnlyCollection<CellManager> CastTargetCells { get; }
        public int CardsPlayedBefore { get; }
        public Vector2Int StartGrid { get; }
        public CellManager StartCell { get; }
        public List<CardResolutionStep> Steps { get; }
        public float StartedAt { get; }

        public int ActiveTrackCount { get; set; }
        public bool CardUseAnimationFinished { get; set; }
        public int ResolvedAttackHits { get; set; }
        public int ExpectedAttackHits { get; set; }
        public int AttackDamageBonus { get; private set; }
        public bool Failed { get; set; }
        public string FailureReason { get; set; }
        public IReadOnlyList<MonsterStats.DamageResult> DamageResults => damageResults;
        public IReadOnlyList<MonsterDeathController> PendingDeaths => pendingDeaths;
        public int PlayerHpDelta => GetPlayerHp() - startHp;
        public int PlayerArmorDelta => GetPlayerArmor() - startArmor;
        public int PlayerEnergyDelta => GetPlayerEnergy() - startEnergy;
        public int PlayerActionPointDelta => GetPlayerActionPoint() - startActionPoint;
        public int SturdyDelta => GetSturdy() - startSturdy;
        public int AttackBuffDelta => GetAttackBuff() - startAttackBuff;

        public CardActionContext(
            int actionId,
            CardPlayRequest request,
            int cardsPlayedBefore,
            Vector2Int startGrid,
            CellManager startCell,
            List<CardResolutionStep> steps)
        {
            ActionId = actionId;
            Card = request.Card;
            CardUIObject = request.CardUIObject;
            Target = request.Target;
            CastTargetCells = request.CastTargetCells;
            CardsPlayedBefore = cardsPlayedBefore;
            StartGrid = startGrid;
            StartCell = startCell;
            Steps = steps;
            StartedAt = Time.time;
            CombatStatsManager stats = CombatStatsManager.Instance;
            PlayerBuffManager buffs = PlayerBuffManager.Instance;
            startHp = stats != null ? stats.currentHP : 0;
            startArmor = stats != null ? stats.currentArmor : 0;
            startEnergy = stats != null ? stats.currentEnergy : 0;
            startActionPoint = stats != null ? stats.currentActionPoint : 0;
            startSturdy = buffs != null ? buffs.Sturdy : 0;
            startAttackBuff = buffs != null ? buffs.AttackBuff : 0;
        }

        public void AddAttackDamageBonus(int amount)
        {
            if (amount == 0)
            {
                return;
            }

            AttackDamageBonus += amount;
        }

        public void RegisterLegacyHitCallback(Action callback)
        {
            if (callback == null)
            {
                return;
            }

            legacyHitCallbacks.Add(callback);
        }

        public int FlushLegacyHitCallbacks()
        {
            if (legacyHitCallbacks.Count == 0)
            {
                return 0;
            }

            List<Action> callbacks = new List<Action>(legacyHitCallbacks);
            legacyHitCallbacks.Clear();
            foreach (Action callback in callbacks)
            {
                callback?.Invoke();
            }

            return callbacks.Count;
        }

        public void RecordDamage(MonsterStats target, MonsterStats.DamageResult result)
        {
            if (target == null || !result.hasValue)
            {
                return;
            }

            damageResults.Add(result);
            if (!result.killed)
            {
                return;
            }

            MonsterDeathController deathController =
                target.GetComponent<MonsterDeathController>();
            if (deathController != null && !pendingDeaths.Contains(deathController))
            {
                pendingDeaths.Add(deathController);
            }
        }

        private static int GetPlayerHp() =>
            CombatStatsManager.Instance != null
                ? CombatStatsManager.Instance.currentHP
                : 0;

        private static int GetPlayerArmor() =>
            CombatStatsManager.Instance != null
                ? CombatStatsManager.Instance.currentArmor
                : 0;

        private static int GetPlayerEnergy() =>
            CombatStatsManager.Instance != null
                ? CombatStatsManager.Instance.currentEnergy
                : 0;

        private static int GetPlayerActionPoint() =>
            CombatStatsManager.Instance != null
                ? CombatStatsManager.Instance.currentActionPoint
                : 0;

        private static int GetSturdy() =>
            PlayerBuffManager.Instance != null
                ? PlayerBuffManager.Instance.Sturdy
                : 0;

        private static int GetAttackBuff() =>
            PlayerBuffManager.Instance != null
                ? PlayerBuffManager.Instance.AttackBuff
                : 0;
    }

    #endregion

    #region Queue And Lifecycle

    public static CardActionManager Instance { get; private set; }

    private readonly Queue<CardPlayRequest> pendingRequests =
        new Queue<CardPlayRequest>();
    private CardManager cardManager;
    private Coroutine queueCoroutine;
    private int nextActionId;

    public bool IsBusy { get; private set; }
    public CardActionContext ActiveContext { get; private set; }

    public event Action<CardActionContext> CardActionStarted;
    public event Action<CardActionResult> CardActionCompleted;

    public static CardActionManager EnsureOn(CardManager manager)
    {
        if (manager == null)
        {
            return null;
        }

        CardActionManager actionManager =
            manager.GetComponent<CardActionManager>();
        if (actionManager == null)
        {
            actionManager = manager.gameObject.AddComponent<CardActionManager>();
        }

        actionManager.cardManager = manager;
        return actionManager;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        cardManager = GetComponent<CardManager>();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool TryEnqueue(CardPlayRequest request)
    {
        if (!ValidateRequest(request, out string failureReason))
        {
            Debug.LogWarning($"[CardActionManager] 卡牌请求被拒绝：{failureReason}");
            return false;
        }

        pendingRequests.Enqueue(request);
        IsBusy = true;
        if (queueCoroutine == null)
        {
            queueCoroutine = StartCoroutine(ProcessQueueRoutine());
        }

        return true;
    }

    public void RegisterLegacyHitCallback(Action callback)
    {
        CardActionContext context = ActiveContext;
        if (context == null)
        {
            callback?.Invoke();
            return;
        }

        context.RegisterLegacyHitCallback(callback);
    }

    public void RecordDamage(MonsterStats target, MonsterStats.DamageResult result)
    {
        ActiveContext?.RecordDamage(target, result);
    }

    private IEnumerator ProcessQueueRoutine()
    {
        try
        {
            while (pendingRequests.Count > 0)
            {
                CardPlayRequest request = pendingRequests.Dequeue();
                if (!ValidateRequest(request, out string failureReason))
                {
                    Debug.LogWarning($"[CardActionManager] 队列中的卡牌失效：{failureReason}");
                    continue;
                }

                yield return ExecuteRequestRoutine(request);
            }
        }
        finally
        {
            ActiveContext = null;
            queueCoroutine = null;
            IsBusy = false;
        }
    }

    private bool ValidateRequest(
        CardPlayRequest request,
        out string failureReason)
    {
        failureReason = string.Empty;
        if (request == null || request.Card == null)
        {
            failureReason = "卡牌为空。";
            return false;
        }

        if (cardManager == null)
        {
            cardManager = GetComponent<CardManager>();
        }

        if (cardManager == null)
        {
            failureReason = "缺少 CardManager。";
            return false;
        }

        if (cardManager.IsDealingCards)
        {
            failureReason = "当前正在发牌。";
            return false;
        }

        if (!cardManager.ContainsInHand(request.Card))
        {
            failureReason = "卡牌已不在手牌中。";
            return false;
        }

        TurnManager turnManager = TurnManager.Instance;
        if (turnManager != null &&
            !turnManager.IsPlayerActionPhase &&
            !turnManager.IsCounterPhase)
        {
            failureReason = "当前不是玩家出牌阶段。";
            return false;
        }

        CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
        if (counterTimeManager != null &&
            counterTimeManager.IsActive &&
            !counterTimeManager.CanUseCard(request.Card))
        {
            failureReason = "当前反击窗口不允许使用该卡牌。";
            return false;
        }

        CombatStatsManager combatStats = CombatStatsManager.Instance;
        if (combatStats == null)
        {
            failureReason = "缺少 CombatStatsManager。";
            return false;
        }

        int repeatCount = request.Card.IsVariableCost
            ? combatStats.currentEnergy
            : 1;
        int requiredEnergy = request.Card.IsVariableCost
            ? repeatCount
            : request.Card.GetEffectiveCost();
        if (repeatCount <= 0 || combatStats.currentEnergy < requiredEnergy)
        {
            failureReason = $"能量不足，需要 {requiredEnergy}，当前 {combatStats.currentEnergy}。";
            return false;
        }

        if (request.Card.combo > 0 &&
            request.Card.effectFlags.HasFlag(CardEffectType.Combo) &&
            !cardManager.MeetsCombo(request.Card.combo))
        {
            failureReason = $"未达到连击要求 {request.Card.combo}。";
            return false;
        }

        if (!CardEffectCore.CanPlayAll(request.Card, request.Target))
        {
            failureReason = "卡牌额外效果不允许在当前位置使用。";
            return false;
        }

        return true;
    }

    private IEnumerator ExecuteRequestRoutine(CardPlayRequest request)
    {
        CombatStatsManager combatStats = CombatStatsManager.Instance;
        TurnManager turnManager = TurnManager.Instance;
        int repeatCount = request.Card.IsVariableCost
            ? combatStats.currentEnergy
            : 1;
        int requiredEnergy = request.Card.IsVariableCost
            ? repeatCount
            : request.Card.GetEffectiveCost();

        if (!combatStats.ConsumeEnergy(requiredEnergy))
        {
            Debug.LogWarning("[CardActionManager] 能量在入队后发生变化，卡牌取消。");
            yield break;
        }

        if (!cardManager.ReserveCardFromHand(request.Card))
        {
            Debug.LogWarning("[CardActionManager] 卡牌在结算开始前离开手牌，卡牌取消。");
            yield break;
        }

        Vector2Int startGrid = GetPlayerGrid();
        PlayerMoveController moveController =
            FindFirstObjectByType<PlayerMoveController>();
        CellManager startCell = moveController != null
            ? moveController.PlayerOccupiedCell
            : null;
        if (startCell == null)
        {
            GridManager gridManager = FindFirstObjectByType<GridManager>();
            if (gridManager != null)
            {
                startCell = gridManager.GetCellManagerAt(
                    startGrid.x,
                    startGrid.y);
            }
        }

        List<CardResolutionStep> steps =
            request.Card.resolutionSteps != null
                ? new List<CardResolutionStep>(request.Card.resolutionSteps)
                : new List<CardResolutionStep>();
        steps.RemoveAll(step => step == null);
        steps.Sort((left, right) => left.delay.CompareTo(right.delay));
        bool hasCustomSteps = steps.Count > 0;
        CardActionContext context = new CardActionContext(
            ++nextActionId,
            request,
            CardManager.Instance.CardsPlayedThisTurn,
            startGrid,
            startCell,
            steps);
        context.ExpectedAttackHits = hasCustomSteps
            ? steps.Count
            : (request.Card.effectFlags.HasFlag(CardEffectType.Attack)
                ? 1
                : 0);

        ActiveContext = context;
        CardManager.Instance.BeginCardAction(request.Card);
        CardManager.Instance.SetPlayStart(startGrid, startCell);
        CardActionStarted?.Invoke(context);

        float startedAt = Time.time;
        StartManagedTrack(context, RunAnimationTrack(context));
        StartManagedTrack(context, RunCardUseAnimationTrack(context));
        StartManagedTrack(context, RunExtraEffectsTrack(context));
        StartManagedTrack(context, RunHitTrack(context, steps));

        bool hasExtraEffects =
            request.Card.extraEffects != null &&
            request.Card.extraEffects.Count > 0;
        if (request.Card.effectFlags.HasFlag(CardEffectType.Movement) &&
            !hasExtraEffects)
        {
            StartManagedTrack(context, RunDefaultMovementTrack(context));
        }

        while (context.ActiveTrackCount > 0)
        {
            yield return null;
        }

        yield return WaitForPendingDeaths(context);

        CardActionResult result = Reconcile(context, Time.time - startedAt);
        ActiveContext = context;

        yield return FinalizeCardRoutine(context);

        result.Duration = Time.time - startedAt;
        CardActionCompleted?.Invoke(result);
        ActiveContext = null;

        if (turnManager != null && combatStats != null)
        {
            CounterTimeManager.Instance?.NotifyCardPlayed(request.Card);
        }
    }

    #endregion

    #region Resolution Tracks

    private void StartManagedTrack(
        CardActionContext context,
        IEnumerator routine)
    {
        context.ActiveTrackCount++;
        StartCoroutine(WrapTrack(context, routine));
    }

    private IEnumerator WrapTrack(
        CardActionContext context,
        IEnumerator routine)
    {
        try
        {
            yield return StartCoroutine(routine);
        }
        finally
        {
            context.ActiveTrackCount = Mathf.Max(
                0,
                context.ActiveTrackCount - 1);
        }
    }

    private IEnumerator RunAnimationTrack(CardActionContext context)
    {
        CardData card = context.Card;
        bool hasAnimation = card.animationEffects != null &&
                            card.animationEffects.Count > 0;
        bool hasVfx = card.vfxEffects != null &&
                      card.vfxEffects.Count > 0;
        if (!hasAnimation && !hasVfx)
        {
            yield break;
        }

        CardAnimationCore.PlayAll(card, context.Target.Grid);
        CardVFXCore.PlayAll(card, context.Target.Grid);
        float duration = card.animationDuration > 0f
            ? card.animationDuration
            : 0.9f;
        yield return new WaitForSeconds(duration);
    }

    private IEnumerator RunDefaultMovementTrack(CardActionContext context)
    {
        PlayerMoveController moveController =
            FindFirstObjectByType<PlayerMoveController>();
        if (moveController == null)
        {
            context.Failed = true;
            context.FailureReason = "缺少 PlayerMoveController。";
            yield break;
        }

        CellManager targetCell = context.Target.Cell;
        if (targetCell == null)
        {
            GridManager gridManager = FindFirstObjectByType<GridManager>();
            if (gridManager != null)
            {
                targetCell = gridManager.GetCellManagerAt(
                    context.Target.Grid.x,
                    context.Target.Grid.y);
            }
        }

        if (targetCell == null)
        {
            context.Failed = true;
            context.FailureReason = "移动目标格无效。";
            yield break;
        }

        bool moved = false;
        yield return moveController.MoveCardToTargetCellRoutine(
            targetCell,
            success => moved = success);
        if (!moved)
        {
            context.Failed = true;
            context.FailureReason = "玩家移动未成功完成。";
        }
    }

    private IEnumerator RunExtraEffectsTrack(CardActionContext context)
    {
        if (context.Card.extraEffects != null)
        {
            foreach (ExtraCardEffect extra in context.Card.extraEffects)
            {
                if (IsPostHitEffect(extra))
                {
                    continue;
                }

                yield return ExecuteExtraEffect(context, extra);
            }
        }
    }

    private IEnumerator RunHitTrack(
        CardActionContext context,
        List<CardResolutionStep> steps)
    {
        if (steps.Count > 0)
        {
            foreach (CardResolutionStep step in steps)
            {
                if (step == null)
                {
                    continue;
                }

                float targetTime =
                    context.StartedAt + Mathf.Max(0f, step.delay);
                while (Time.time < targetTime)
                {
                    yield return null;
                }

                yield return ResolveEffect(
                    context,
                    step.effectType);
                context.ResolvedAttackHits++;
            }

            yield return ExecutePostHitEffects(context);
            yield break;
        }

        while (!context.CardUseAnimationFinished)
        {
            yield return null;
        }

        yield return ResolveOriginalCardEffects(context);
        yield return ExecutePostHitEffects(context);
    }

    private IEnumerator ExecutePostHitEffects(CardActionContext context)
    {
        if (context.Card.extraEffects == null)
        {
            yield break;
        }

        foreach (ExtraCardEffect extra in context.Card.extraEffects)
        {
            if (IsPostHitEffect(extra))
            {
                yield return ExecuteExtraEffect(context, extra);
            }
        }
    }

    private static bool IsPostHitEffect(ExtraCardEffect extra)
    {
        if (string.IsNullOrEmpty(extra.effectTypeName))
        {
            return false;
        }

        Type effectType = Type.GetType(extra.effectTypeName);
        return effectType == typeof(PushEffect) ||
               effectType == typeof(OnPushRecoverEnergyEffect);
    }

    private IEnumerator ResolveOriginalCardEffects(CardActionContext context)
    {
        CardData card = context.Card;
        if (card.effectFlags.HasFlag(CardEffectType.Attack))
        {
            ResolveAttackEffect(context, card.damage);
            context.ResolvedAttackHits++;
        }

        if (card.effectFlags.HasFlag(CardEffectType.Defense) &&
            card.armor != 0)
        {
            CombatStatsManager.Instance?.AddArmor(card.armor);
        }

        if (card.effectFlags.HasFlag(CardEffectType.Sturdy) &&
            card.sturdy != 0)
        {
            PlayerBuffManager.Instance?.AddSturdy(card.sturdy);
        }

        if (card.effectFlags.HasFlag(CardEffectType.AttackBuff) &&
            card.attackBuffChange != 0)
        {
            PlayerBuffManager.Instance?.AddAttackBuff(card.attackBuffChange);
        }

        if (card.effectFlags.HasFlag(CardEffectType.Health) &&
            card.healthChange != 0)
        {
            if (card.healthChange > 0)
            {
                CombatStatsManager.Instance?.Heal(card.healthChange);
            }
            else
            {
                CombatStatsManager.Instance?.TakeSelfDamage(-card.healthChange);
            }
        }

        if (card.effectFlags.HasFlag(CardEffectType.Energy) &&
            card.energyChange != 0)
        {
            CombatStatsManager.Instance?.ModifyEnergy(
                card.energyChange,
                allowExceedMax: true);
        }

        if (card.effectFlags.HasFlag(CardEffectType.ActionPoint) &&
            card.actionPointChange != 0)
        {
            CombatStatsManager.Instance?.ModifyActionPoint(
                card.actionPointChange,
                allowExceedMax: true);
        }

        if (card.effectFlags.HasFlag(CardEffectType.DrawCard) &&
            card.drawAmount > 0)
        {
            yield return cardManager.DrawCardsRoutine(card.drawAmount);
        }

        if (card.effectFlags.HasFlag(CardEffectType.DiscardCard) &&
            card.discardAmount > 0)
        {
            cardManager.DiscardRandomCards(card.discardAmount);
        }
    }

    private IEnumerator ResolveEffect(
        CardActionContext context,
        CardEffectType effectType)
    {
        int value = context.Card.GetEffectValue(effectType);
        if (effectType.HasFlag(CardEffectType.Attack))
        {
            ResolveAttackEffect(context, value);
        }

        if (effectType.HasFlag(CardEffectType.Defense) && value != 0)
        {
            CombatStatsManager.Instance?.AddArmor(value);
        }

        if (effectType.HasFlag(CardEffectType.Sturdy) && value != 0)
        {
            PlayerBuffManager.Instance?.AddSturdy(value);
        }

        if (effectType.HasFlag(CardEffectType.AttackBuff) && value != 0)
        {
            PlayerBuffManager.Instance?.AddAttackBuff(value);
        }

        if (effectType.HasFlag(CardEffectType.Health) && value != 0)
        {
            if (value > 0)
            {
                CombatStatsManager.Instance?.Heal(value);
            }
            else
            {
                CombatStatsManager.Instance?.TakeSelfDamage(-value);
            }
        }

        if (effectType.HasFlag(CardEffectType.Energy) && value != 0)
        {
            CombatStatsManager.Instance?.ModifyEnergy(
                value,
                allowExceedMax: true);
        }

        if (effectType.HasFlag(CardEffectType.ActionPoint) && value != 0)
        {
            CombatStatsManager.Instance?.ModifyActionPoint(
                value,
                allowExceedMax: true);
        }

        if (effectType.HasFlag(CardEffectType.DrawCard) && value > 0)
        {
            yield return cardManager.DrawCardsRoutine(value);
        }

        if (effectType.HasFlag(CardEffectType.DiscardCard) && value > 0)
        {
            cardManager.DiscardRandomCards(value);
        }
    }

    private void ResolveAttackEffect(CardActionContext context, int damage)
    {
        context.FlushLegacyHitCallbacks();
        CardManager.Instance.SetPlayStart(
            context.StartGrid,
            context.StartCell);

        GridManager gridManager = FindFirstObjectByType<GridManager>();
        if (gridManager == null || MonsterIdentitySystem.Instance == null)
        {
            context.Failed = true;
            context.FailureReason = "攻击结算缺少 GridManager 或 MonsterIdentitySystem。";
            return;
        }

        HashSet<CellManager> attackTargetCells =
            context.CastTargetCells != null && context.CastTargetCells.Count > 0
                ? new HashSet<CellManager>(context.CastTargetCells)
                : new HashSet<CellManager>();
        if (attackTargetCells.Count == 0 && context.Target.Cell != null)
        {
            attackTargetCells.Add(context.Target.Cell);
        }

        int playerAttackBuff = PlayerBuffManager.Instance != null
            ? PlayerBuffManager.Instance.AttackBuff
            : 0;
        int finalDamage = Mathf.Max(0, damage + playerAttackBuff);
        finalDamage = Mathf.Max(0, finalDamage + context.AttackDamageBonus);

        List<MonsterIdentityManager> monsters =
            new List<MonsterIdentityManager>(
                MonsterIdentitySystem.Instance.GetAllMonsters());
        foreach (MonsterIdentityManager monster in monsters)
        {
            if (monster == null || !monster.gameObject.activeInHierarchy)
            {
                continue;
            }

            CellManager monsterCell =
                MonsterGridNavigation.FindMonsterCell(gridManager, monster);
            if (monsterCell == null)
            {
                monsterCell = gridManager.GetClosestCellAt(monster.transform.position);
            }
            if (monsterCell == null || !attackTargetCells.Contains(monsterCell))
            {
                continue;
            }

            MonsterStats stats = monster.GetComponent<MonsterStats>();
            if (stats == null || stats.IsDead)
            {
                continue;
            }

            stats.TakeDamageDetailed(finalDamage, playerAttributed: true);
            SpawnHitVfx(context.Card, monster.transform.position);
        }
    }

    #endregion

    #region Effects And Finalization

    private IEnumerator ExecuteExtraEffect(
        CardActionContext context,
        ExtraCardEffect extra)
    {
        if (string.IsNullOrEmpty(extra.effectTypeName))
        {
            yield break;
        }

        if (AbilityCore.TryActivate(context.Card, extra))
        {
            yield break;
        }

        Type effectType = Type.GetType(extra.effectTypeName);
        if (effectType == null ||
            !typeof(CardEffectCore).IsAssignableFrom(effectType) ||
            effectType.IsAbstract)
        {
            yield break;
        }

        CardEffectCore instance =
            ScriptableObject.CreateInstance(effectType) as CardEffectCore;
        if (instance == null)
        {
            yield break;
        }

        try
        {
            yield return instance.ExecuteRoutine(context);
        }
        finally
        {
            Destroy(instance);
        }
    }

    private IEnumerator WaitForPendingDeaths(CardActionContext context)
    {
        foreach (MonsterDeathController deathController in context.PendingDeaths)
        {
            if (deathController == null)
            {
                continue;
            }

            yield return deathController.WaitForPresentationCompleted();
        }
    }

    private CardActionResult Reconcile(
        CardActionContext context,
        float duration)
    {
        int hpDamage = 0;
        int armorDamage = 0;
        int kills = 0;
        foreach (MonsterStats.DamageResult damage in context.DamageResults)
        {
            hpDamage += damage.hpLost;
            armorDamage += damage.armorLost;
            if (damage.killed)
            {
                kills++;
            }
        }

        bool allHitsResolved =
            context.ResolvedAttackHits == context.ExpectedAttackHits;
        if (!allHitsResolved)
        {
            context.Failed = true;
            context.FailureReason =
                $"攻击命中数量不一致，期望 {context.ExpectedAttackHits}，" +
                $"实际 {context.ResolvedAttackHits}。";
        }

        if (context.Failed)
        {
            Debug.LogWarning(
                $"[CardActionManager] 卡牌 [{context.Card.cardName}] " +
                $"结算存在异常：{context.FailureReason}");
        }

        return new CardActionResult
        {
            Card = context.Card,
            ResolvedAttackHits = context.ResolvedAttackHits,
            ExpectedAttackHits = context.ExpectedAttackHits,
            RecordedDamageEvents = context.DamageResults.Count,
            TotalHpDamage = hpDamage,
            TotalArmorDamage = armorDamage,
            KilledMonsters = kills,
            PlayerHpDelta = context.PlayerHpDelta,
            PlayerArmorDelta = context.PlayerArmorDelta,
            PlayerEnergyDelta = context.PlayerEnergyDelta,
            PlayerActionPointDelta = context.PlayerActionPointDelta,
            SturdyDelta = context.SturdyDelta,
            AttackBuffDelta = context.AttackBuffDelta,
            Duration = duration,
            Succeeded = !context.Failed,
            FailureReason = context.FailureReason
        };
    }

    private IEnumerator FinalizeCardRoutine(CardActionContext context)
    {
        cardManager.CommitPlayedCard(context.Card);

        if (context.Card.actionTailDelay > 0f)
        {
            yield return new WaitForSeconds(context.Card.actionTailDelay);
        }
    }

    private IEnumerator RunCardUseAnimationTrack(CardActionContext context)
    {
        try
        {
            CardUI cardUI = context.CardUIObject != null
                ? context.CardUIObject.GetComponent<CardUI>()
                : null;
            if (cardUI != null && HandCardArcLayout.Instance != null)
            {
                float duration = context.Card.animationDuration > 0f
                    ? context.Card.animationDuration
                    : 0.9f;
                yield return HandCardArcLayout.Instance
                    .PlayCardDiscardAnimationRoutine(cardUI, duration);
            }
            else if (context.CardUIObject != null)
            {
                Destroy(context.CardUIObject);
            }
        }
        finally
        {
            context.CardUseAnimationFinished = true;
        }
    }

    private static Vector2Int GetPlayerGrid()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        GridManager gridManager = UnityEngine.Object.FindFirstObjectByType<GridManager>();
        if (player == null || gridManager == null)
        {
            return new Vector2Int(-1, -1);
        }

        gridManager.EnsureGridSystemInitialized();
        Vector3 logicPosition = player.transform.position - gridManager.cellOffset;
        var (x, z) = gridManager.GetGridPosition(logicPosition);
        return new Vector2Int(x, z);
    }

    private static void SpawnHitVfx(CardData card, Vector3 targetPosition)
    {
        if (card == null || card.hitVFXPrefab == null)
        {
            return;
        }

        Vector3 spawnPosition = targetPosition + card.hitVFXOffset;
        GameObject vfx = UnityEngine.Object.Instantiate(
            card.hitVFXPrefab,
            spawnPosition,
            Quaternion.identity);
        UnityEngine.Object.Destroy(vfx, 0.5f);
    }

    #endregion
}
