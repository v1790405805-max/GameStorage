using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

public class CardManager : MonoBehaviour
{
    public static CardManager Instance;

    [Header("回合抽牌配置")]
    [Tooltip("每回合默认抽取的普通卡牌数量")]
    public int cardsDrawnEachTurn = 5;

    [Header("卡组数据资产配置")]
    [Tooltip("引用的 CardDeckData 资源（包含初始卡组和全卡池数据）")]
    public CardDeckData cardDeckData;

    [Header("实时卡组构成")]
    [Tooltip("实时显示当前所有牌堆（抽牌堆+手牌+弃牌堆+消耗堆）中的卡牌汇总分类与数量")]
    [SerializeField]
    private List<CardData> allCardsInGame = new List<CardData>();

    [Header("牌堆数据")]
    [Tooltip("手牌")]
    public List<CardData> hand = new List<CardData>();
    [Tooltip("抽牌堆")]
    public List<CardData> drawPile = new List<CardData>();
    [Tooltip("弃牌堆")]
    public List<CardData> discardPile = new List<CardData>();
    [Tooltip("消耗牌堆（本小局不可重复使用）")]
    public List<CardData> exhaustPile = new List<CardData>();
    [Tooltip("常驻特殊卡牌（每回合固定抽取，不进入抽牌弃牌循环）")]
    public List<CardData> specialCards = new List<CardData>();

    [Header("UI 引用")]
    public Transform handUIContainer;
    public GameObject cardPrefab;

    [Header("卡牌生成视觉控制")]
    [Tooltip("生成卡牌的统一缩放大小")]
    public float cardSpawnScale = 1f;
    [Tooltip("生成卡牌在手牌区内的局部高度偏移 (Y轴)")]
    public float cardHeightOffset = 0f;

    [Tooltip("玩家打出当前卡牌前的起始格（在位移效果执行前记录，供直线类效果读取）")]
    public Vector2Int playStartGrid = new Vector2Int(-1, -1);
    /// <summary>Exact cell occupied before this card starts resolving.</summary>
    public CellManager playStartCell { get; private set; }

    public event Action<int, int> OnPileCountChanged;
    /// <summary>
    /// 一张牌已通过费用与阶段校验，即将开始结算。
    /// 第二个参数是该牌打出前的本回合出牌数。
    /// </summary>
    public static event Action<CardData, int> CardPlayed;

    private int cardsPlayedThisTurn;
    private CardActionManager actionManager;
    public bool IsDealingCards =>
        HandCardArcLayout.Instance != null &&
        HandCardArcLayout.Instance.IsPlaying;
    public bool IsCardActionInProgress =>
        actionManager != null && actionManager.IsBusy;
    public bool HasPlayedCardThisTurn => cardsPlayedThisTurn > 0;
    public int CardsPlayedThisTurn => cardsPlayedThisTurn;
    /// <summary>本回合已打出的卡牌数；卡牌结算期间包含当前卡。</summary>
    public int ComboCount => cardsPlayedThisTurn;
    /// <summary>下一张打出的卡牌将成为本回合的第几张牌。</summary>
    public int NextCombo => cardsPlayedThisTurn + 1;

    /// <summary>用于出牌前判断下一张牌是否达到连击要求。</summary>
    public bool MeetsCombo(int requiredCombo)
    {
        return requiredCombo <= 0 || NextCombo >= requiredCombo;
    }

    /// <summary>用于卡牌结算期间判断当前牌是否达到连击要求。</summary>
    public bool MeetsCurrentCombo(int requiredCombo)
    {
        return requiredCombo <= 0 || ComboCount >= requiredCombo;
    }

    public void RestoreComboCount(int count)
    {
        cardsPlayedThisTurn = Mathf.Max(0, count);
    }

    private void Awake()
    {
        Instance = Instance == null ? this : Instance;
        actionManager = CardActionManager.EnsureOn(this);
        AbilityCore.BeginCombat();
        if (SaveManager.Active) cardDeckData = RunDataManager.Instance.initialDeckConfig;
        if (!CombatStatsManager.Instance.hasSavedGame) InitializeDeck();
    }

    private void OnDestroy()
    {
        AbilityCore.EndCombat();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void InitializeDeck()
    {
        drawPile.Clear();
        hand.Clear();
        discardPile.Clear();
        exhaustPile.Clear();
        specialCards.Clear();

        List<CardData> sourceDeck = null;

        if (RunDataManager.Instance != null && RunDataManager.Instance.playerGlobalDeck != null && RunDataManager.Instance.playerGlobalDeck.Count > 0)
        {
            sourceDeck = RunDataManager.Instance.playerGlobalDeck;
        }
        else if (cardDeckData != null)
        {
            sourceDeck = (List<CardData>)cardDeckData.InitialDeck;
        }

        if (sourceDeck == null || sourceDeck.Count == 0) return;

        foreach (CardData cardData in sourceDeck)
        {
            if (cardData == null) continue;
            CardData clonedCard = cardData.Clone();
            if (clonedCard.type == CardType.Special)
                specialCards.Add(clonedCard);
            else
                drawPile.Add(clonedCard);
        }

        Shuffle(drawPile);
        NotifyUIUpdate();
    }

    #region 卡牌增删与全卡池随机抽取
    public void AddCardToDrawPile(CardData card)
    {
        if (card == null) return;
        CardData newCard = card.Clone();
        drawPile.Add(newCard);
        NotifyUIUpdate();
    }

    public void AddCardToHand(CardData card)
    {
        if (card == null) return;
        CardData newCard = card.Clone();
        hand.Add(newCard);
        InstantiateCardUI(newCard);
        NotifyUIUpdate();
    }

    public bool RemoveCard(CardData card)
    {
        if (card == null) return false;

        CardData target = hand.Find(c => c == card || c.cardName == card.cardName);
        if (target != null)
        {
            hand.Remove(target);
            RefreshHandUI();
            NotifyUIUpdate();
            return true;
        }

        target = drawPile.Find(c => c == card || c.cardName == card.cardName);
        if (target != null)
        {
            drawPile.Remove(target);
            NotifyUIUpdate();
            return true;
        }

        target = discardPile.Find(c => c == card || c.cardName == card.cardName);
        if (target != null)
        {
            discardPile.Remove(target);
            NotifyUIUpdate();
            return true;
        }

        return false;
    }

    public List<CardData> GetRandomRewardCards(int count)
    {
        List<CardData> rewardCards = new List<CardData>();
        if (cardDeckData == null || cardDeckData.AllAvailableCards == null || cardDeckData.AllAvailableCards.Count == 0)
            return rewardCards;

        List<CardData> tempPool = new List<CardData>(cardDeckData.AllAvailableCards);
        int drawCount = Mathf.Min(count, tempPool.Count);

        for (int i = 0; i < drawCount; i++)
        {
            int randomIndex = Random.Range(0, tempPool.Count);
            rewardCards.Add(tempPool[randomIndex].Clone());
            tempPool.RemoveAt(randomIndex);
        }

        return rewardCards;
    }

    private void UpdateAllCardsInGamePreview()
    {
        allCardsInGame.Clear();
        allCardsInGame.AddRange(drawPile);
        allCardsInGame.AddRange(hand);
        allCardsInGame.AddRange(discardPile);
        allCardsInGame.AddRange(exhaustPile);
        allCardsInGame.AddRange(specialCards);
    }

    private void RefreshHandUI()
    {
        if (handUIContainer == null) return;
        foreach (Transform child in handUIContainer)
            Destroy(child.gameObject);

        foreach (CardData card in hand)
            InstantiateCardUI(card);
    }
    #endregion

    public void StartDrawPhase()
    {
        if (IsDealingCards)
        {
            return;
        }

        ResetCardsPlayedThisTurn();

        HandCardArcLayout handLayout = HandCardArcLayout.Instance;
        if (handLayout == null)
        {
            Debug.LogError("[CardManager] 缺少 HandCardArcLayout，无法执行统一抽牌动画。");
            return;
        }

        if (!handLayout.TryPlayDrawPhase(this))
        {
            Debug.LogError("[CardManager] HandCardArcLayout 无法启动统一抽牌动画。");
        }
    }

    public bool StartDiscardPhase()
    {
        if (IsDealingCards)
        {
            return false;
        }

        HandCardArcLayout handLayout = HandCardArcLayout.Instance;
        if (handLayout == null)
        {
            Debug.LogError("[CardManager] 缺少 HandCardArcLayout，无法执行弃牌阶段动画。");
            return false;
        }

        bool started = handLayout.TryPlayDiscardPhase(this);
        if (!started)
        {
            Debug.LogError("[CardManager] HandCardArcLayout 无法启动弃牌阶段动画。");
        }

        return started;
    }

    public void ResetCardsPlayedThisTurn()
    {
        cardsPlayedThisTurn = 0;
    }

    public void DrawCards(int count, bool useDrawPileAnimation = true)
    {
        StartCoroutine(DrawCardsRoutine(count, useDrawPileAnimation));
    }

    public IEnumerator DrawCardsRoutine(
        int count,
        bool useDrawPileAnimation = true)
    {
        int animatedDraws = 0;
        int completedAnimatedDraws = 0;
        for (int i = 0; i < count; i++)
        {
            if (!TryTakeNextDrawCard(out CardData drawnCard)) break;
            CardData cardToAdd = drawnCard;

            bool animationStarted =
                useDrawPileAnimation &&
                HandCardArcLayout.Instance != null &&
                HandCardArcLayout.Instance.PlayDrawCardFromPile(
                    cardToAdd,
                    () => hand.Add(cardToAdd),
                    () => completedAnimatedDraws++);
            if (!animationStarted)
            {
                hand.Add(cardToAdd);
                InstantiateCardUI(cardToAdd);
            }
            else
            {
                animatedDraws++;
            }
        }

        float timeout = Mathf.Max(1f, animatedDraws * 0.75f);
        float elapsed = 0f;
        while (completedAnimatedDraws < animatedDraws && elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (completedAnimatedDraws < animatedDraws)
        {
            Debug.LogWarning(
                $"[CardManager] 抽牌动画未在 {timeout:0.0}s 内全部完成，" +
                $"已完成 {completedAnimatedDraws}/{animatedDraws}。");
        }
        NotifyUIUpdate();
    }

    /// <summary>
    /// 预设发牌跨越牌堆周期时，先整堆回收弃牌，再安排指定牌序。
    /// 不会克隆卡牌，也不会移除未指定的卡牌，因此完整牌组构成保持不变。
    /// </summary>
    public int PrepareScheduledDraw(IReadOnlyList<CardData> requestedCards)
    {
        if (requestedCards == null || requestedCards.Count == 0)
        {
            return 0;
        }

        int validCount = 0;
        foreach (var card in requestedCards)
            if (card != null && card.type != CardType.Special) validCount++;

        bool recycled = drawPile.Count < validCount && RecycleDiscardPile();
        List<CardData> scheduledCards = new List<CardData>(validCount);
        foreach (CardData requestedCard in requestedCards)
        {
            if (requestedCard == null || requestedCard.type == CardType.Special)
            {
                continue;
            }

            if (TryTakeMatchingCard(drawPile, requestedCard, out CardData matchingCard) ||
                TryTakeMatchingCard(discardPile, requestedCard, out matchingCard))
            {
                scheduledCards.Add(matchingCard);
                continue;
            }

            Debug.LogWarning(
                $"[CardManager] 指定发牌卡牌 [{requestedCard.cardName}] 不在当前抽牌堆或弃牌堆中，" +
                "将使用牌堆中的其他可用卡牌补足本次抽牌数量。");
        }

        if (scheduledCards.Count > 0 || recycled)
        {
            drawPile.InsertRange(0, scheduledCards);
            NotifyUIUpdate();
        }

        return scheduledCards.Count;
    }

    private bool RecycleDiscardPile()
    {
        if (discardPile.Count == 0) return false;

        // 只洗回收的牌，保留原抽牌堆中剩余牌的先后顺序。
        Shuffle(discardPile);
        drawPile.AddRange(discardPile);
        discardPile.Clear();
        return true;
    }

    public bool TryTakeNextDrawCard(out CardData drawnCard)
    {
        drawnCard = null;

        if (drawPile.Count == 0 && !RecycleDiscardPile()) return false;

        drawnCard = drawPile[0];
        drawPile.RemoveAt(0);
        NotifyUIUpdate();
        return true;
    }

    private static bool TryTakeMatchingCard(
        List<CardData> pile,
        CardData requestedCard,
        out CardData matchingCard)
    {
        for (int i = 0; i < pile.Count; i++)
        {
            if (!CardMatches(pile[i], requestedCard))
            {
                continue;
            }

            matchingCard = pile[i];
            pile.RemoveAt(i);
            return true;
        }

        matchingCard = null;
        return false;
    }

    private static bool CardMatches(CardData runtimeCard, CardData requestedCard)
    {
        if (runtimeCard == null || requestedCard == null)
        {
            return false;
        }

        if (runtimeCard == requestedCard)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(runtimeCard.cardID) &&
            !string.IsNullOrEmpty(requestedCard.cardID))
        {
            return runtimeCard.cardID == requestedCard.cardID;
        }

        return !string.IsNullOrEmpty(runtimeCard.cardName) &&
               runtimeCard.cardName == requestedCard.cardName;
    }

    private void InstantiateCardUI(CardData data)
    {
        if (cardPrefab == null || handUIContainer == null) return;
        GameObject cardObj = Instantiate(cardPrefab, handUIContainer);

        RectTransform rect = cardObj.GetComponent<RectTransform>();
        if (rect != null)
        {
            rect.localScale = new Vector3(cardSpawnScale, cardSpawnScale, 1f);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, cardHeightOffset);
        }

        CardUI cardUI = cardObj.GetComponent<CardUI>();
        if (cardUI != null)
        {
            cardUI.Setup(data);
            cardUI.SetCardOutlinePresentationEnabled(true);
        }
    }

    public void SetHandCardOutlinePresentationEnabled(bool enabled)
    {
        if (handUIContainer == null)
        {
            return;
        }

        foreach (Transform child in handUIContainer)
        {
            CardUI cardUI = child.GetComponent<CardUI>();
            if (cardUI != null)
            {
                cardUI.SetCardOutlinePresentationEnabled(enabled);
            }
        }
    }

    /// <summary>
    /// 兼容旧调用者的出牌入口。实际结算由 CardActionManager 顺序执行。
    /// </summary>
    public void PlayCard(
        CardData card,
        GameObject cardUIObj,
        CardTarget target,
        IReadOnlyCollection<CellManager> castTargetCells = null)
    {
        TryPlayCard(card, cardUIObj, target, castTargetCells);
    }

    public bool TryPlayCard(
        CardData card,
        GameObject cardUIObj,
        CardTarget target,
        IReadOnlyCollection<CellManager> castTargetCells = null)
    {
        if (card == null)
        {
            return false;
        }

        GridManager gridManager = FindFirstObjectByType<GridManager>();
        if (!target.IsExact && target.Coord.IsValid && gridManager != null)
        {
            target = CardTarget.FromCoord(gridManager, target.Coord);
        }

        if (actionManager == null)
        {
            actionManager = CardActionManager.EnsureOn(this);
        }

        return actionManager != null &&
               actionManager.TryEnqueue(new CardActionManager.CardPlayRequest(
                   card,
                   cardUIObj,
                   target,
                   castTargetCells));
    }

    public bool ContainsInHand(CardData card)
    {
        return card != null && hand.Contains(card);
    }

    public void AddCardReferenceToHand(CardData card)
    {
        if (card == null || hand.Contains(card))
        {
            return;
        }

        hand.Add(card);
    }

    public void ClearHandReferences()
    {
        hand.Clear();
        NotifyUIUpdate();
    }

    public bool ReserveCardFromHand(CardData card)
    {
        if (card == null || !hand.Remove(card))
        {
            return false;
        }

        NotifyUIUpdate();
        return true;
    }

    public void BeginCardAction(CardData card)
    {
        int cardsPlayedBeforeThisCard = cardsPlayedThisTurn;
        cardsPlayedThisTurn++;
        CardPlayed?.Invoke(card, cardsPlayedBeforeThisCard);
        AbilityCore.NotifyCardPlayed(
            card,
            actionManager != null && actionManager.ActiveContext != null
                ? actionManager.ActiveContext.Target
                : CardTarget.FromGrid(FindFirstObjectByType<GridManager>(), playStartGrid));
    }

    public void SetPlayStart(Vector2Int startGrid, CellManager startCell)
    {
        playStartGrid = startGrid;
        playStartCell = startCell;
    }

    public void CommitPlayedCard(CardData card)
    {
        if (card == null)
        {
            return;
        }

        bool cardHasAbility = AbilityCore.HasAbilityEffect(card);
        if (cardHasAbility || card.type == CardType.Ability)
        {
            if (!exhaustPile.Contains(card))
            {
                exhaustPile.Add(card);
            }
        }
        else if (card.type == CardType.Special)
        {
            Debug.Log($"{card.cardName} 是 Special 卡牌，用完即销毁。");
        }
        else if (!discardPile.Contains(card))
        {
            discardPile.Add(card);
        }

        CombatStatsManager.Instance?.TriggerStatsChanged();
        NotifyUIUpdate();
    }

    public bool DiscardCardFromHand(CardData card)
    {
        if (card == null || !hand.Remove(card))
        {
            return false;
        }

        if (card.type != CardType.Special && !discardPile.Contains(card))
        {
            discardPile.Add(card);
        }

        NotifyUIUpdate();
        return true;
    }

    public int DiscardRandomCards(int count)
    {
        if (count <= 0)
        {
            return 0;
        }

        int discarded = 0;
        while (discarded < count)
        {
            List<int> candidates = new List<int>();
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i] != null && hand[i].type != CardType.Special)
                {
                    candidates.Add(i);
                }
            }

            if (candidates.Count == 0)
            {
                break;
            }

            int handIndex = candidates[Random.Range(0, candidates.Count)];
            CardData card = hand[handIndex];
            hand.RemoveAt(handIndex);
            if (!discardPile.Contains(card))
            {
                discardPile.Add(card);
            }
            discarded++;
        }

        if (discarded > 0)
        {
            RefreshHandUI();
            CombatStatsManager.Instance?.TriggerStatsChanged();
            NotifyUIUpdate();
        }

        return discarded;
    }

    private void ResolveCardEffects(
        CardData card,
        CardTarget target,
        IReadOnlyCollection<CellManager> castTargetCells,
        bool hasExtraEffects)
    {
        CombatStatsManager combatStats = CombatStatsManager.Instance;

        // 1. 基础移动效果
        if (card.effectFlags.HasFlag(CardEffectType.Movement) && !hasExtraEffects)
        {
            PlayerMoveController moveController = FindFirstObjectByType<PlayerMoveController>();
            if (moveController != null)
            {
                if (target.Cell != null)
                {
                    moveController.MoveToTargetCellByCard(target.Cell);
                }
                else
                {
                    moveController.MoveToTargetGridByCard(target.Grid);
                }
            }
        }

        // 2. 攻击效果（动画击中帧兑现扣血与受击爆点）
        if (card.effectFlags.HasFlag(CardEffectType.Attack))
        {
            GridManager gridMgr = FindFirstObjectByType<GridManager>();
            if (gridMgr != null && MonsterIdentitySystem.Instance != null)
            {
                HashSet<CellManager> attackTargetCells =
                    castTargetCells != null && castTargetCells.Count > 0
                        ? new HashSet<CellManager>(castTargetCells)
                        : new HashSet<CellManager>();
                if (attackTargetCells.Count == 0 && target.Cell != null)
                {
                    attackTargetCells.Add(target.Cell);
                }

                List<MonsterIdentityManager> monsters =
                    new List<MonsterIdentityManager>(MonsterIdentitySystem.Instance.GetAllMonsters());

                // 挂起到主角 OnHit 动画关键帧执行
                PlayerCombatReceiver.ExecuteOnHit(() =>
                {
                    foreach (MonsterIdentityManager monster in monsters)
                    {
                        if (monster == null) continue;

                        CellManager monsterCell =
                            MonsterGridNavigation.FindMonsterCell(gridMgr, monster);
                        if (monsterCell == null)
                        {
                            monsterCell =
                                gridMgr.GetClosestCellAt(monster.transform.position);
                        }
                        if (monsterCell == null || !attackTargetCells.Contains(monsterCell)) continue;

                        // 扣血并触发怪物自身平滑闪红
                        MonsterStats stats = monster.GetComponent<MonsterStats>();
                        if (stats != null) stats.TakeDamage(card.damage);

                        // 👉 根据当前打出的卡牌，在怪物胸口生成专属爆点特效
                        if (card.hitVFXPrefab != null)
                        {
                            Vector3 spawnPos = monster.transform.position + card.hitVFXOffset;
                            GameObject vfx = Instantiate(card.hitVFXPrefab, spawnPos, Quaternion.identity);
                            Destroy(vfx, 0.5f);
                        }
                    }
                });
            }
        }

        // 3. 护甲效果
        if (card.effectFlags.HasFlag(CardEffectType.Defense) && card.armor != 0)
        {
            combatStats.AddArmor(card.armor);
        }

        // 4. 坚固增益
        if (card.effectFlags.HasFlag(CardEffectType.Sturdy) && card.sturdy != 0)
        {
            PlayerBuffManager.Instance?.AddSturdy(card.sturdy);
        }

        // 5. 生命值变化
        if (card.effectFlags.HasFlag(CardEffectType.Health) && card.healthChange != 0)
        {
            if (card.healthChange > 0)
            {
                combatStats.Heal(card.healthChange);
            }
            else
            {
                combatStats.TakeSelfDamage(-card.healthChange);
            }
        }

        // 6. 能量变化
        if (card.effectFlags.HasFlag(CardEffectType.Energy) && card.energyChange != 0)
        {
            combatStats.ModifyEnergy(card.energyChange, allowExceedMax: true);
        }

        // 7. 行动力变化
        if (card.effectFlags.HasFlag(CardEffectType.ActionPoint) && card.actionPointChange != 0)
        {
            combatStats.ModifyActionPoint(card.actionPointChange, allowExceedMax: true);
        }

        // 8. 抽牌效果
        if (card.effectFlags.HasFlag(CardEffectType.DrawCard) && card.drawAmount > 0)
        {
            DrawCards(card.drawAmount);
        }

        // 9. 弃牌效果
        if (card.effectFlags.HasFlag(CardEffectType.DiscardCard) && card.discardAmount > 0)
        {
            Debug.Log($"[卡牌效果] 需要手动或随机弃牌 {card.discardAmount} 张");
        }

        // 10. 额外效果
        if (!hasExtraEffects)
        {
            return;
        }

        foreach (var extra in card.extraEffects)
        {
            if (string.IsNullOrEmpty(extra.effectTypeName)) continue;
            if (AbilityCore.TryActivate(card, extra)) continue;

            System.Type effectType = System.Type.GetType(extra.effectTypeName);
            if (effectType == null || !typeof(CardEffectCore).IsAssignableFrom(effectType)) continue;

            CardEffectCore instance = ScriptableObject.CreateInstance(effectType) as CardEffectCore;
            if (instance == null) continue;

            bool success = instance.Execute(card, target);
            Destroy(instance);

            if (!success)
            {
                Debug.LogWarning($"[CardManager] 卡牌 [{card.cardName}] 的额外效果 [{extra.effectTypeName}] 执行失败。");
            }
        }
    }

    public void DiscardHand()
    {
        foreach (CardData card in hand)
        {
            if (card.type != CardType.Special) discardPile.Add(card);
        }

        hand.Clear();
        if (handUIContainer != null)
        {
            foreach (Transform child in handUIContainer) Destroy(child.gameObject);
        }

        if (CombatStatsManager.Instance != null) CombatStatsManager.Instance.TriggerStatsChanged();
        NotifyUIUpdate();
    }

    private Vector2Int GetPlayerGridPosition()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        GridManager gridMgr = FindFirstObjectByType<GridManager>();
        if (playerObj == null || gridMgr == null) return new Vector2Int(-1, -1);

        gridMgr.EnsureGridSystemInitialized();
        Vector3 logicPos = playerObj.transform.position - gridMgr.cellOffset;
        var (px, pz) = gridMgr.GetGridPosition(logicPos);
        return new Vector2Int(px, pz);
    }

    private void Shuffle(List<CardData> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            CardData temp = list[i];
            int randomIndex = Random.Range(i, list.Count);
            list[i] = list[randomIndex];
            list[randomIndex] = temp;
        }
    }

    private void NotifyUIUpdate()
    {
        UpdateAllCardsInGamePreview();
        OnPileCountChanged?.Invoke(drawPile.Count, discardPile.Count);
    }

    public void NotifyPileStateChanged()
    {
        NotifyUIUpdate();
    }

    public void RestoreDeckFromSave(
        List<CardData> savedHand,
        List<CardData> savedDraw,
        List<CardData> savedDiscard,
        List<CardData> savedExhaust)
    {
        RestoreCardPiles(savedHand, savedDraw, savedDiscard, savedExhaust, null);
    }

    public void RestoreDeckFromSnapshot(
        List<CardData> savedHand,
        List<CardData> savedDraw,
        List<CardData> savedDiscard,
        List<CardData> savedExhaust,
        List<CardData> savedSpecial)
    {
        RestoreCardPiles(savedHand, savedDraw, savedDiscard, savedExhaust, savedSpecial);
    }

    private void RestoreCardPiles(
        List<CardData> savedHand,
        List<CardData> savedDraw,
        List<CardData> savedDiscard,
        List<CardData> savedExhaust,
        List<CardData> savedSpecial)
    {
        AbilityCore.EndCombat();

        hand.Clear();
        drawPile.Clear();
        discardPile.Clear();
        exhaustPile.Clear();

        if (handUIContainer != null)
        {
            foreach (Transform child in handUIContainer) Destroy(child.gameObject);
        }

        if (savedDraw != null)
        {
            foreach (CardData card in savedDraw) drawPile.Add(card.Clone());
        }

        if (savedDiscard != null)
        {
            foreach (CardData card in savedDiscard) discardPile.Add(card.Clone());
        }

        if (savedExhaust != null)
        {
            foreach (CardData card in savedExhaust)
            {
                CardData clonedCard = card.Clone();
                exhaustPile.Add(clonedCard);
                AbilityCore.ActivateFromCard(clonedCard);
            }
        }

        if (savedSpecial != null)
        {
            specialCards.Clear();
            foreach (CardData card in savedSpecial) specialCards.Add(card.Clone());
        }

        if (savedHand != null)
        {
            foreach (CardData card in savedHand)
            {
                CardData cloned = card.Clone();
                hand.Add(cloned);
                InstantiateCardUI(cloned);
            }
        }

        NotifyUIUpdate();
    }
}
