using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;
using DG.Tweening;

public class CardUI : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    private static CardUI currentlySelectedCard = null;

    [Header("状态配置")]
    [Tooltip("是否仅用于展示（勾选后无法打出，也不触发费用高亮和位移）")]
    public bool isDisplayOnly = false;
    [Tooltip("是否处于选牌模式：禁止拖拽出牌")]
    public bool isSelectingMode = false;

    [Header("区域引用配置")]
    [Tooltip("手牌区域的 RectTransform，划出该区域即视为触发预选出牌")]
    public RectTransform handAreaRect;

    [Header("UI 文本组件")]
    public TextMeshProUGUI costText;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI descText;

    [Header("卡面插图组件")]
    [Tooltip("卡牌上用于展示主卡面/立绘插图的 Image 组件")]
    public Image cardArtworkImage;

    [Header("卡牌类型展示")]
    [Tooltip("显示当前卡牌类型图标的 Image 组件")]
    public Image CardType_Icon;
    [Tooltip("显示当前卡牌类型名称的文本组件")]
    public TextMeshProUGUI CardType_Discribe;

    [Tooltip("攻击卡类型图标")]
    public Sprite attackTypeSprite;
    [Tooltip("技能卡类型图标")]
    public Sprite skillTypeSprite;
    [Tooltip("位移卡类型图标")]
    public Sprite movementTypeSprite;
    [Tooltip("特殊卡类型图标")]
    public Sprite specialTypeSprite;
    [Tooltip("能力卡类型图标")]
    public Sprite abilityTypeSprite;

    [Header("卡牌描边对象")]
    [Tooltip("卡框发光描边物体")]
    public GameObject CardOutlineGlow;
    [Tooltip("卡框基础描边物体")]
    public GameObject CardOutlineBasic;
    [Tooltip("描边透明度淡入淡出时长（秒）")]
    [SerializeField, Min(0f)] private float outlineFadeDuration = 0.4f;
    [Tooltip("抽牌阶段卡框描边淡入时长（秒）")]
    [SerializeField, Min(0f)] private float drawOutlineFadeDuration = 0.4f;

    [Header("特殊激活状态的颜色调节（如反击、连击等）")]
    [Tooltip("发光描边在 Trigger 条件满足时使用的 HDR 颜色")]
    [ColorUsage(true, true)]
    public Color TarggerColorGlow = new Color(2.2f, 1.6f, 0.2f, 1f);
    [Tooltip("基础描边在 Trigger 条件满足时使用的 HDR 颜色")]
    [ColorUsage(true, true)]
    public Color TarggerColorBasic = new Color(2.2f, 1.6f, 0.2f, 1f);
    [Tooltip("反击阶段可用反击卡的基础放大倍率")]
    [SerializeField, Min(1f)] private float counterCardScaleMultiplier = 1.08f;

    [Header("平移与缩放配置")]
    [Tooltip("按住移出 HandArea 后，向上平移的 Y 轴距离")]
    public float offsetY = 60f;
    [Tooltip("移出 HandArea 预选状态时的缩放倍率")]
    public float shiftedScaleMultiplier = 1.2f;
    [Tooltip("动画时长")]
    public float tweenDuration = 0.2f;

    private CardData currentCardData;
    private Vector3 originalLocalPos;
    private Vector3 originalLocalRot;
    private Vector3 originalScale = Vector3.one;
    private RectTransform rectTransform;
    private bool isDragging = false;
    private bool hasShifted = false;
    private bool hasCustomHomeTransform = false; // 坐标保护锁
    private bool isTriggerConditionMet = false;
    private bool isCounterCardUsable = false;
    private bool isCardCurrentlyUsable = false;
    private Image cardOutlineGlowImage;
    private Image cardOutlineBasicImage;
    private Color cardOutlineGlowDefaultColor = Color.white;
    private Color cardOutlineBasicDefaultColor = Color.white;
    private float cardOutlineGlowTargetAlpha = -1f;
    private float cardOutlineBasicTargetAlpha = -1f;
    private Tweener cardOutlineGlowFadeTween;
    private Tweener cardOutlineBasicFadeTween;
    private bool outlineDefaultsCaptured = false;
    private bool isOutlinePresentationEnabled = false;
    private TurnState lastObservedTurnState = TurnState.Player;
    private bool hasObservedTurnState = false;
    private TurnPhase lastObservedTurnPhase = TurnPhase.None;
    private bool hasObservedTurnPhase = false;
    private Tween cardScaleTween;
    private Camera uiCamera;

    public CardData CurrentCardData => currentCardData;
    public bool IsDragging => isDragging;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        originalScale = transform.localScale;

        // 清理此前残留的 Canvas 组件，确保渲染稳定
        Canvas extraCanvas = GetComponent<Canvas>();
        if (extraCanvas != null) Destroy(extraCanvas);
        GraphicRaycaster extraRaycaster = GetComponent<GraphicRaycaster>();
        if (extraRaycaster != null) Destroy(extraRaycaster);

        CaptureOutlineDefaults();
    }

    private void Start()
    {
        // 核心修复：仅当未被 HandCardArcLayout 赋予弧线基准坐标时，才使用初始 localPosition
        if (!hasCustomHomeTransform)
        {
            originalLocalPos = transform.localPosition;
            originalLocalRot = transform.localEulerAngles;
        }

        if (originalScale == Vector3.zero)
        {
            originalScale = Vector3.one;
        }

        Canvas parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            uiCamera = parentCanvas.worldCamera;
        }

        if (handAreaRect == null)
        {
            Transform parentHand = transform.parent;
            if (parentHand != null)
            {
                handAreaRect = parentHand.GetComponent<RectTransform>();
            }
        }

        RefreshCardOutlines();

        if (CombatStatsManager.Instance != null)
        {
            CombatStatsManager.Instance.OnActionPointCountChanged += HandleActionPointCountChanged;
            CombatStatsManager.Instance.OnStatsChanged += HandleCombatStatsChanged;
        }

        RefreshCostDisplay();
    }

    public void Setup(CardData data, bool animateScale = true)
    {
        currentCardData = data;
        RefreshCostDisplay();
        if (nameText != null) nameText.text = data.cardName;
        if (descText != null) descText.text = data.description;

        // 刷新卡面插图显示
        if (cardArtworkImage != null)
        {
            if (data != null && data.cardArtwork != null)
            {
                cardArtworkImage.sprite = data.cardArtwork;
                cardArtworkImage.gameObject.SetActive(true);
            }
            else
            {
                cardArtworkImage.gameObject.SetActive(false); // 无插图时自动隐藏，防止留白
            }
        }

        if (data != null)
        {
            UpdateCardTypeDisplay(data.type);
        }

        isCounterCardUsable = EvaluateCounterCardCondition();
        isTriggerConditionMet = EvaluateComboTriggerCondition() || isCounterCardUsable;
        RefreshCardOutlines();
        if (animateScale)
        {
            AnimateCardScale(GetBaseDisplayScale(), Ease.OutCubic);
        }
    }

    private void UpdateCardTypeDisplay(CardType type)
    {
        if (CardType_Discribe != null)
        {
            CardType_Discribe.text = type.ToString().ToUpperInvariant();
        }

        if (CardType_Icon == null)
        {
            return;
        }

        Sprite typeSprite = null;
        switch (type)
        {
            case CardType.Attack:
                typeSprite = attackTypeSprite;
                break;
            case CardType.Skill:
                typeSprite = skillTypeSprite;
                break;
            case CardType.Movement:
                typeSprite = movementTypeSprite;
                break;
            case CardType.Special:
                typeSprite = specialTypeSprite;
                break;
            case CardType.Ability:
                typeSprite = abilityTypeSprite;
                break;
        }

        CardType_Icon.sprite = typeSprite;
    }

    private void Update()
    {
        TurnManager turnManager = TurnManager.Instance;
        TurnState currentTurnState = turnManager != null
            ? turnManager.CurrentTurn
            : TurnState.Player;
        bool turnStateChanged = !hasObservedTurnState ||
            currentTurnState != lastObservedTurnState;
        if (turnStateChanged)
        {
            hasObservedTurnState = true;
            lastObservedTurnState = currentTurnState;
        }

        TurnPhase currentTurnPhase = turnManager != null
            ? turnManager.CurrentPhase
            : TurnPhase.None;
        bool turnPhaseChanged = !hasObservedTurnPhase ||
            currentTurnPhase != lastObservedTurnPhase;
        if (turnPhaseChanged)
        {
            hasObservedTurnPhase = true;
            lastObservedTurnPhase = currentTurnPhase;
        }

        bool nextCounterCardUsable = EvaluateCounterCardCondition();
        bool nextTriggerState = EvaluateComboTriggerCondition() || nextCounterCardUsable;
        bool nextCardUsable = EvaluateCanUseCardForOutline(turnManager);
        if (!turnStateChanged &&
            !turnPhaseChanged &&
            nextTriggerState == isTriggerConditionMet &&
            nextCounterCardUsable == isCounterCardUsable &&
            nextCardUsable == isCardCurrentlyUsable)
        {
            return;
        }

        isTriggerConditionMet = nextTriggerState;
        bool counterUsabilityChanged = nextCounterCardUsable != isCounterCardUsable;
        isCounterCardUsable = nextCounterCardUsable;
        isCardCurrentlyUsable = nextCardUsable;
        RefreshCardOutlines();

        if (counterUsabilityChanged)
        {
            AnimateCardScale(GetBaseDisplayScale(), Ease.OutCubic);
        }
    }

    /// <summary>
    /// 由 HandCardArcLayout 布局组件调用：更新卡牌在弧线上的归位基准位置与旋转
    /// </summary>
    public void UpdateHomeTransform(Vector3 pos, Vector3 rot)
    {
        originalLocalPos = pos;
        originalLocalRot = rot;
        hasCustomHomeTransform = true; // 锁定基准坐标，避免被 Start() 的瞬时飞行坐标冲掉
    }

    // --- 1. 鼠标悬停阅牌效果 ---
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isDisplayOnly || isDragging || (currentlySelectedCard != null && currentlySelectedCard != this))
            return;

        // 悬停瞬间置顶
        if (HandCardArcLayout.Instance != null)
        {
            HandCardArcLayout.Instance.BringCardToFront(this);
        }

        transform.DOKill();

        // 悬停时：轻微放大、回正旋转、向上平滑浮起 35 像素
        AnimateCardScale(GetBaseDisplayScale() * 1.15f, Ease.OutBack);
        transform.DOLocalRotate(Vector3.zero, tweenDuration).SetEase(Ease.OutBack);
        transform.DOLocalMove(originalLocalPos + new Vector3(0f, 35f, 0f), tweenDuration).SetEase(Ease.OutBack);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (isDisplayOnly || isDragging) return;

        // 移出后还原至原本的物理层级
        if (HandCardArcLayout.Instance != null)
        {
            HandCardArcLayout.Instance.RestoreCardOrder(this);
        }

        transform.DOKill();

        // 移出鼠标平滑归位至弧线标准基准点
        AnimateCardScale(GetBaseDisplayScale(), Ease.OutCubic);
        transform.DOLocalMove(originalLocalPos, tweenDuration).SetEase(Ease.OutCubic);
        transform.DOLocalRotate(originalLocalRot, tweenDuration).SetEase(Ease.OutCubic);
    }

    // --- 2. 拖拽交互 ---
    public void OnBeginDrag(PointerEventData eventData)
    {
        if (PlayerOrientationController.Instance != null && PlayerOrientationController.Instance.ButtonsVisible)
            return;

        if (isDisplayOnly || isSelectingMode)
            return;

        if (CardManager.Instance != null &&
            (CardManager.Instance.IsDealingCards ||
             CardManager.Instance.IsCardActionInProgress))
            return;

        TurnManager turnManager = TurnManager.Instance;
        bool canInteractByPhase =
            turnManager == null ||
            turnManager.IsPlayerActionPhase;

        if (turnManager != null && !canInteractByPhase)
        {
            CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
            canInteractByPhase =
                turnManager.IsCounterPhase &&
                counterTimeManager != null &&
                counterTimeManager.CanUseCard(currentCardData);

            if (!canInteractByPhase)
            {
                return;
            }
        }

        currentlySelectedCard = this;
        isDragging = true;
        hasShifted = false;
        RefreshCardOutlines();

        if (HandCardArcLayout.Instance != null)
        {
            HandCardArcLayout.Instance.BringCardToFront(this);
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (isDisplayOnly || !isDragging) return;

        RectTransform targetArea = handAreaRect != null ? handAreaRect : rectTransform;
        bool isInsideHandArea = RectTransformUtility.RectangleContainsScreenPoint(
            targetArea,
            eventData.position,
            uiCamera
        );

        if (!isInsideHandArea && !hasShifted)
        {
            TriggerShiftUp();
        }
        else if (isInsideHandArea && hasShifted)
        {
            CancelShift();
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (isDisplayOnly || !isDragging) return;

        isDragging = false;
        RefreshCardOutlines();
        RectTransform targetArea = handAreaRect != null ? handAreaRect : rectTransform;
        bool isOutsideHandArea = !RectTransformUtility.RectangleContainsScreenPoint(
            targetArea,
            eventData.position,
            uiCamera
        );

        if (isOutsideHandArea && hasShifted)
        {
            if (CardDragController.Instance != null)
            {
                CardDragController.Instance.OnCardReleased(this);
            }
            else
            {
                ResetToOriginalState();
            }
        }
        else
        {
            ResetToOriginalState();
        }

        if (currentlySelectedCard == this)
        {
            currentlySelectedCard = null;
        }

        if (HandCardArcLayout.Instance != null)
        {
            HandCardArcLayout.Instance.RestoreCardOrder(this);
        }
    }

    // --- 3. 动画与逻辑状态控制 ---
    private void TriggerShiftUp()
    {
        hasShifted = true;
        Vector3 targetPos = originalLocalPos + new Vector3(0, offsetY, 0);
        RefreshCardOutlines();
        transform.DOKill();

        transform.DOLocalMove(targetPos, tweenDuration).SetEase(Ease.OutBack);
        transform.DOLocalRotate(Vector3.zero, tweenDuration).SetEase(Ease.OutBack);
        AnimateCardScale(GetBaseDisplayScale() * shiftedScaleMultiplier, Ease.OutBack);

        if (CardDragController.Instance != null)
        {
            CardDragController.Instance.OnCardDragging(currentCardData);
        }
    }

    private void CancelShift()
    {
        hasShifted = false;
        RefreshCardOutlines();
        transform.DOKill();

        transform.DOLocalMove(originalLocalPos, tweenDuration).SetEase(Ease.OutCubic);
        transform.DOLocalRotate(originalLocalRot, tweenDuration).SetEase(Ease.OutCubic);
        AnimateCardScale(GetBaseDisplayScale() * 1.15f, Ease.OutCubic);

        if (CardDragController.Instance != null)
        {
            CardDragController.Instance.OnCardDragEnd();
        }
    }

    public void ResetToOriginalState()
    {
        isDragging = false;
        if (currentlySelectedCard == this)
        {
            currentlySelectedCard = null;
        }

        hasShifted = false;
        RefreshCardOutlines();
        transform.DOKill();

        if (HandCardArcLayout.Instance != null)
        {
            HandCardArcLayout.Instance.RestoreCardOrder(this);
        }

        transform.DOLocalMove(originalLocalPos, tweenDuration).SetEase(Ease.OutCubic);
        transform.DOLocalRotate(originalLocalRot, tweenDuration).SetEase(Ease.OutCubic);
        AnimateCardScale(GetBaseDisplayScale(), Ease.OutCubic);

        if (CardDragController.Instance != null)
        {
            CardDragController.Instance.OnCardDragEnd();
        }
    }

    public void DisableCardOutlineForExitAnimation()
    {
        SetCardOutlinePresentationEnabled(false);
    }

    public void SetCardOutlinePresentationEnabled(bool enabled)
    {
        bool isEnteringPresentation =
            enabled &&
            !isOutlinePresentationEnabled &&
            TurnManager.Instance != null &&
            TurnManager.Instance.CurrentPhase == TurnPhase.Draw;

        isOutlinePresentationEnabled = enabled;

        if (isEnteringPresentation)
        {
            ResetOutlineAlphaForDrawFade(
                cardOutlineGlowImage,
                ref cardOutlineGlowFadeTween,
                ref cardOutlineGlowTargetAlpha);
            ResetOutlineAlphaForDrawFade(
                cardOutlineBasicImage,
                ref cardOutlineBasicFadeTween,
                ref cardOutlineBasicTargetAlpha);
        }

        RefreshCardOutlines();
    }

    private static void ResetOutlineAlphaForDrawFade(
        Image outlineImage,
        ref Tweener fadeTween,
        ref float targetAlpha)
    {
        if (outlineImage == null)
        {
            return;
        }

        fadeTween?.Kill();
        fadeTween = null;
        targetAlpha = 0f;

        Color color = outlineImage.color;
        color.a = 0f;
        outlineImage.color = color;
    }

    private void RefreshCardOutlines()
    {
        CaptureOutlineDefaults();

        TurnManager turnManager = TurnManager.Instance;
        bool canEvaluateOutline = isOutlinePresentationEnabled &&
            !isDisplayOnly &&
            currentCardData != null &&
            turnManager != null;
        bool canUseCard = canEvaluateOutline &&
            EvaluateCanUseCardForOutline(turnManager);
        bool showBaseOutline = canUseCard;
        isCardCurrentlyUsable = canUseCard;

        bool showTriggerColor = showBaseOutline &&
            canUseCard &&
            isTriggerConditionMet &&
            !isDragging &&
            !hasShifted;
        float activeOutlineFadeDuration =
            turnManager != null &&
            turnManager.CurrentPhase == TurnPhase.Draw
                ? drawOutlineFadeDuration
                : outlineFadeDuration;

        ApplyCardOutlineState(
            CardOutlineGlow,
            cardOutlineGlowImage,
            cardOutlineGlowDefaultColor,
            TarggerColorGlow,
            showBaseOutline,
            showTriggerColor,
            activeOutlineFadeDuration,
            ref cardOutlineGlowFadeTween,
            ref cardOutlineGlowTargetAlpha);
        ApplyCardOutlineState(
            CardOutlineBasic,
            cardOutlineBasicImage,
            cardOutlineBasicDefaultColor,
            TarggerColorBasic,
            showBaseOutline,
            showTriggerColor,
            activeOutlineFadeDuration,
            ref cardOutlineBasicFadeTween,
            ref cardOutlineBasicTargetAlpha);
    }

    private void ApplyCardOutlineState(
        GameObject outlineObject,
        Image outlineImage,
        Color defaultColor,
        Color triggerColorValue,
        bool visible,
        bool useTriggerColor,
        float fadeDuration,
        ref Tweener fadeTween,
        ref float targetAlpha)
    {
        if (outlineImage == null)
        {
            return;
        }

        Color targetColor = useTriggerColor ? triggerColorValue : defaultColor;
        float desiredAlpha = visible ? targetColor.a : 0f;
        float currentAlpha = outlineImage.color.a;

        if (visible && outlineObject != null && !outlineObject.activeSelf)
        {
            outlineObject.SetActive(true);
            currentAlpha = 0f;
        }

        outlineImage.color = new Color(
            targetColor.r,
            targetColor.g,
            targetColor.b,
            currentAlpha);

        bool sameTarget = Mathf.Approximately(targetAlpha, desiredAlpha);
        bool tweenActive = fadeTween != null && fadeTween.IsActive();
        if (sameTarget && (tweenActive || Mathf.Approximately(currentAlpha, desiredAlpha)))
        {
            return;
        }

        fadeTween?.Kill();
        fadeTween = null;
        targetAlpha = desiredAlpha;

        if (Mathf.Approximately(currentAlpha, desiredAlpha))
        {
            Color finalColor = outlineImage.color;
            finalColor.a = desiredAlpha;
            outlineImage.color = finalColor;
            return;
        }

        fadeTween = DOTween.To(
                () => outlineImage.color.a,
                value =>
                {
                    Color color = outlineImage.color;
                    color.a = value;
                    outlineImage.color = color;
                },
                desiredAlpha,
                fadeDuration)
            .SetEase(Ease.OutCubic);
    }

    private void CaptureOutlineDefaults()
    {
        if (outlineDefaultsCaptured)
        {
            return;
        }

        if (CardOutlineGlow != null)
        {
            cardOutlineGlowImage = CardOutlineGlow.GetComponent<Image>();
            if (cardOutlineGlowImage != null)
            {
                cardOutlineGlowDefaultColor = cardOutlineGlowImage.color;
                cardOutlineGlowImage.raycastTarget = false;
            }
        }

        if (CardOutlineBasic != null)
        {
            cardOutlineBasicImage = CardOutlineBasic.GetComponent<Image>();
            if (cardOutlineBasicImage != null)
            {
                cardOutlineBasicDefaultColor = cardOutlineBasicImage.color;
                cardOutlineBasicImage.raycastTarget = false;
            }
        }

        outlineDefaultsCaptured = true;
    }

    private Vector3 GetBaseDisplayScale()
    {
        return originalScale * (isCounterCardUsable ? counterCardScaleMultiplier : 1f);
    }

    private void AnimateCardScale(Vector3 targetScale, Ease ease)
    {
        cardScaleTween?.Kill();
        cardScaleTween = transform
            .DOScale(targetScale, tweenDuration)
            .SetEase(ease);
    }

    private bool EvaluateComboTriggerCondition()
    {
        if (isDisplayOnly || currentCardData == null)
        {
            return false;
        }

        return currentCardData.combo > 0 &&
            (currentCardData.effectFlags & CardEffectType.Combo) != 0 &&
            CardManager.Instance != null &&
            CardManager.Instance.MeetsCombo(currentCardData.combo);
    }

    private bool EvaluateCounterCardCondition()
    {
        if (isDisplayOnly || currentCardData == null)
        {
            return false;
        }

        CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
        return counterTimeManager != null &&
            counterTimeManager.IsCounterStageActive &&
            currentCardData.isCounterCard &&
            counterTimeManager.CanUseCard(currentCardData);
    }

    private bool CanUseCurrentCard()
    {
        if (currentCardData == null || CombatStatsManager.Instance == null)
        {
            return false;
        }

        if (CombatStatsManager.Instance.currentEnergy < currentCardData.GetEffectiveCost())
        {
            return false;
        }

        return CardDragController.Instance != null &&
               CardDragController.Instance.HasAnyUsableTarget(currentCardData);
    }

    private bool EvaluateCanUseCardForOutline(TurnManager turnManager)
    {
        if (isDisplayOnly ||
            currentCardData == null ||
            turnManager == null)
        {
            return false;
        }

        switch (turnManager.CurrentPhase)
        {
            case TurnPhase.PlayerAction:
                return turnManager.IsPlayerTurn &&
                       CanUseCurrentCard();

            case TurnPhase.Counter:
                return currentCardData.isCounterCard &&
                       EvaluateCounterCardCondition() &&
                       CardDragController.Instance != null &&
                       CardDragController.Instance.HasAnyUsableTarget(currentCardData);

            default:
                return false;
        }
    }

    private void HandleCombatStatsChanged()
    {
        RefreshCostDisplay();

        bool nextCounterCardUsable = EvaluateCounterCardCondition();
        bool nextTriggerState = EvaluateComboTriggerCondition() || nextCounterCardUsable;
        bool counterUsabilityChanged = nextCounterCardUsable != isCounterCardUsable;

        isTriggerConditionMet = nextTriggerState;
        isCounterCardUsable = nextCounterCardUsable;
        RefreshCardOutlines();

        if (counterUsabilityChanged)
        {
            AnimateCardScale(GetBaseDisplayScale(), Ease.OutCubic);
        }
    }

    private void HandleActionPointCountChanged(int usedActionPointCount)
    {
        RefreshCostDisplay();
        bool nextCounterCardUsable = EvaluateCounterCardCondition();
        bool counterUsabilityChanged = nextCounterCardUsable != isCounterCardUsable;
        isCounterCardUsable = nextCounterCardUsable;
        isTriggerConditionMet = EvaluateComboTriggerCondition() || isCounterCardUsable;
        RefreshCardOutlines();

        if (counterUsabilityChanged)
        {
            AnimateCardScale(GetBaseDisplayScale(), Ease.OutCubic);
        }
    }

    private void RefreshCostDisplay()
    {
        if (costText == null || currentCardData == null) return;
        costText.text = currentCardData.GetCostDisplayText();
    }

    private void OnDestroy()
    {
        if (currentlySelectedCard == this)
        {
            currentlySelectedCard = null;
        }

        if (CombatStatsManager.Instance != null)
        {
            CombatStatsManager.Instance.OnActionPointCountChanged -= HandleActionPointCountChanged;
            CombatStatsManager.Instance.OnStatsChanged -= HandleCombatStatsChanged;
        }

        cardScaleTween?.Kill();
        cardOutlineGlowFadeTween?.Kill();
        cardOutlineBasicFadeTween?.Kill();
        transform.DOKill();
    }
}
