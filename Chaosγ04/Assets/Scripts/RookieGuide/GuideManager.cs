using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public enum GuideTriggerMode
{
    [InspectorName("上一行为完成后")]
    AfterPreviousBehavior,

    [InspectorName("玩家到达指定格")]
    PlayerAtCell,

    [InspectorName("玩家回合开始")]
    PlayerTurnStarted,

    [InspectorName("进入反击阶段")]
    CounterStageStarted,

    [InspectorName("指定名称怪物被击杀")]
    MonsterKilledByName
}

public enum GuideBehaviorMode
{
    [InspectorName("使用卡牌")]
    UseCard,

    [InspectorName("移动到目标格")]
    MoveToTargetCell,

    [InspectorName("启用发牌")]
    EnableCardDraw,

    [InspectorName("结束回合")]
    EndTurn,

    [InspectorName("仅展示内容")]
    PresentationOnly
}

public enum GuideBehaviorPhase
{
    [InspectorName("无")]
    None,

    [InspectorName("行为触发前")]
    WaitingForTrigger,

    [InspectorName("准备操作")]
    Ready,

    [InspectorName("卡牌拖出")]
    CardDragging,

    [InspectorName("选择卡牌目标")]
    CardTargeting,

    [InspectorName("悬停卡牌目标")]
    CardHovering,

    [InspectorName("卡牌结算")]
    CardResolving,

    [InspectorName("选择角色格")]
    MoveSelectingSource,

    [InspectorName("选择移动目标")]
    MoveSelectingTarget,

    [InspectorName("选择朝向")]
    MoveSelectingFacing,

    [InspectorName("移动结算")]
    MoveResolving,

    [InspectorName("行为完成")]
    Completed,

    [InspectorName("行动前界面")]
    PreAction,

    [InspectorName("发牌中")]
    CardDrawing
}

public readonly struct GuidePhaseContext
{
    public GuidePhaseContext(
        GuideBehavior behavior,
        int behaviorIndex,
        GuideBehaviorPhase phase,
        CardUI cardView,
        CellManager hoverCell)
    {
        Behavior = behavior;
        BehaviorIndex = behaviorIndex;
        Phase = phase;
        CardView = cardView;
        HoverCell = hoverCell;
    }

    public GuideBehavior Behavior { get; }
    public int BehaviorIndex { get; }
    public GuideBehaviorPhase Phase { get; }
    public CardUI CardView { get; }
    public CellManager HoverCell { get; }
}

[Serializable]
public sealed class GuideCellReference : ISerializationCallbackReceiver
{
    private const int CurrentCellReferenceVersion = 1;

    [SerializeField, HideInInspector] private int cellReferenceVersion;
    [Tooltip("对应格子名称中的 Z 序号，从 1 开始。")]
    [SerializeField, FormerlySerializedAs("z")] private int cellZ;
    [Tooltip("对应格子名称中的 X 序号，从 1 开始。")]
    [SerializeField, FormerlySerializedAs("x")] private int cellX;
    [Tooltip("对应格子的逻辑层号，与名称中的 L{层号} 一致。")]
    [SerializeField] private int layer;

    /// <summary>One-based Z sequence matching Cell_{Z}_{X}_L{Layer}.</summary>
    public int Z => cellZ;

    /// <summary>One-based X sequence matching Cell_{Z}_{X}_L{Layer}.</summary>
    public int X => cellX;

    public int Layer => layer;
    public bool IsValid => cellZ >= 1 && cellX >= 1;

    public GuideCellReference()
    {
    }

    public GuideCellReference(int gridX, int gridZ, int layer)
    {
        Set(gridX, gridZ, layer);
    }

    public GuideCellReference(GridCoord coord)
    {
        Set(coord);
    }

    /// <summary>Set from zero-based GridCoord X/Z values.</summary>
    public void Set(int gridX, int gridZ, int layer)
    {
        cellX = gridX + 1;
        cellZ = gridZ + 1;
        this.layer = layer;
        cellReferenceVersion = CurrentCellReferenceVersion;
    }

    public void Set(GridCoord coord)
    {
        Set(coord.X, coord.Z, coord.Layer);
    }

    /// <summary>Set directly from the one-based Cell_{Z}_{X}_L{Layer} name.</summary>
    public void SetCellSequence(int zSequence, int xSequence, int layer)
    {
        cellZ = zSequence;
        cellX = xSequence;
        this.layer = layer;
        cellReferenceVersion = CurrentCellReferenceVersion;
    }

    public GridCoord ToGridCoord()
    {
        return new GridCoord(cellX - 1, cellZ - 1, layer);
    }

    public string GetCellName()
    {
        return IsValid ? $"Cell_{cellZ}_{cellX}_L{layer}" : "（未设置）";
    }

    public void OnBeforeSerialize()
    {
        cellReferenceVersion = CurrentCellReferenceVersion;
    }

    public void OnAfterDeserialize()
    {
        if (cellReferenceVersion >= CurrentCellReferenceVersion)
        {
            return;
        }

        // Previous data stored zero-based X/Z. Convert it to one-based cell
        // sequence values while preserving the same logical GridCoord.
        if (cellZ >= 0)
        {
            cellZ++;
        }

        if (cellX >= 0)
        {
            cellX++;
        }

        cellReferenceVersion = CurrentCellReferenceVersion;
    }
}

internal sealed class GuideCardDrawTurnListener : MonoBehaviour, ITurnStateListener
{
    private GuideManager guideManager;
    private TurnManager turnManager;

    public void Initialize(GuideManager owner)
    {
        guideManager = owner;
        turnManager = TurnManager.Instance;
        turnManager?.RegisterPlayerBehaviour(this);
    }

    public void OnTurnActivated()
    {
        guideManager?.HandleGuideTurnActivatedForCardDrawBlock();
    }

    public void OnTurnDeactivated()
    {
    }

    private void OnDestroy()
    {
        turnManager?.UnregisterPlayerBehaviour(this);
    }
}
[Serializable]
public sealed class GuideCardTarget
{
    [Tooltip("本行为要求玩家使用的卡牌资产。运行时按卡牌 ID 或名称匹配手牌。")]
    [SerializeField] private CardData sourceCard;
    [Tooltip("可选的卡牌 ID。留空时使用卡牌引用中的 ID。")]
    [SerializeField] private string cardID;
    [Tooltip("可选的卡牌名称。卡牌 ID 也为空时使用该名称匹配。")]
    [SerializeField] private string cardName;
    [Tooltip("同一张卡在手牌中出现多次时，指定从 0 开始的匹配序号。")]
    [SerializeField, Min(0)] private int occurrence;

    public CardData SourceCard => sourceCard;
    public string CardID => cardID;
    public string CardName => cardName;
    public int Occurrence => Mathf.Max(0, occurrence);
    public bool IsConfigured =>
        sourceCard != null ||
        !string.IsNullOrEmpty(cardID) ||
        !string.IsNullOrEmpty(cardName);

    public GuideCardTarget()
    {
    }

    public GuideCardTarget(CardData sourceCard, int occurrence = 0)
    {
        this.sourceCard = sourceCard;
        cardID = sourceCard != null ? sourceCard.cardID : string.Empty;
        cardName = sourceCard != null ? sourceCard.cardName : string.Empty;
        this.occurrence = Mathf.Max(0, occurrence);
    }

    public GuideCardTarget(string cardID, string cardName = null, int occurrence = 0)
    {
        this.cardID = cardID ?? string.Empty;
        this.cardName = cardName ?? string.Empty;
        this.occurrence = Mathf.Max(0, occurrence);
    }

    public bool Matches(CardData card)
    {
        if (card == null)
        {
            return false;
        }

        string targetCardID = !string.IsNullOrEmpty(cardID)
            ? cardID
            : sourceCard != null
                ? sourceCard.cardID
                : string.Empty;

        if (!string.IsNullOrEmpty(targetCardID))
        {
            return card.cardID == targetCardID;
        }

        string targetCardName = !string.IsNullOrEmpty(cardName)
            ? cardName
            : sourceCard != null
                ? sourceCard.cardName
                : string.Empty;

        return !string.IsNullOrEmpty(targetCardName) &&
               card.cardName == targetCardName;
    }
}

[Serializable]
public sealed class GuideBehaviorTrigger
{
    [Tooltip("选择上一行为完成后自动开始、等待玩家进入指定格、等待指定回合、等待进入反击阶段，或等待指定名称的怪物被击杀。")]
    [SerializeField] private GuideTriggerMode mode = GuideTriggerMode.AfterPreviousBehavior;
    [Tooltip("玩家格触发模式使用的格子。其他触发模式会忽略该引用。")]
    [SerializeField] private GuideCellReference playerCell = new GuideCellReference();
    [Tooltip("玩家回合开始模式等待的目标回合数，从 1 开始。")]
    [SerializeField, Min(1)] private int targetRound = 2;
    [Tooltip("怪物被击杀模式使用的 GameObject 名称关键字。名称包含该关键字即视为匹配。")]
    [SerializeField] private string targetMonsterNameKeyword;

    public GuideTriggerMode Mode => mode;
    public GuideCellReference PlayerCell => playerCell;
    public int TargetRound => Mathf.Max(1, targetRound);
    public string TargetMonsterNameKeyword => targetMonsterNameKeyword;

    public GuideBehaviorTrigger()
    {
    }

    public GuideBehaviorTrigger(GridCoord playerCell)
    {
        mode = GuideTriggerMode.PlayerAtCell;
        this.playerCell.Set(playerCell);
    }

    public bool IsConfigured()
    {
        if (mode == GuideTriggerMode.AfterPreviousBehavior)
        {
            return true;
        }

        if (mode == GuideTriggerMode.PlayerTurnStarted)
        {
            return targetRound >= 1;
        }

        if (mode == GuideTriggerMode.CounterStageStarted)
        {
            return true;
        }

        if (mode == GuideTriggerMode.MonsterKilledByName)
        {
            return !string.IsNullOrWhiteSpace(targetMonsterNameKeyword);
        }

        return playerCell != null && playerCell.IsValid;
    }
}

[Serializable]
public sealed class GuideBehavior
{
    [Header("基础信息")]
    [Tooltip("仅用于识别该行为用途的名称。")]
    [SerializeField] private string behaviorName;

    [Header("触发条件")]
    [Tooltip("决定该行为何时开始。默认等待上一行为完成后自动开始。")]
    [SerializeField] private GuideBehaviorTrigger trigger = new GuideBehaviorTrigger();

    [Header("行为模式")]
    [Tooltip("使用卡牌只会开放目标卡牌；移动到目标格只会开放玩家格和指定目标格。")]
    [SerializeField] private GuideBehaviorMode mode = GuideBehaviorMode.UseCard;

    [Header("使用卡牌")]
    [Tooltip("使用卡牌模式下必须配置的目标卡牌。移动到目标格模式会忽略该引用。")]
    [SerializeField] private GuideCardTarget cardTarget = new GuideCardTarget();

    [Header("移动到目标格")]
    [Tooltip("移动到目标格模式必须配置的最终目标格。使用卡牌模式会忽略该引用。")]
    [SerializeField] private GuideCellReference moveTargetCell = new GuideCellReference();

    [Header("结束回合")]
    [Tooltip("结束回合行为中唯一允许点击的按钮。其他模式会忽略该引用。")]
    [SerializeField] private Selectable endTurnButton;

    public string BehaviorName => behaviorName;
    public GuideBehaviorTrigger Trigger => trigger;
    public GuideBehaviorMode Mode => mode;
    public GuideCardTarget CardTarget => cardTarget;
    public GuideCellReference MoveTargetCell => moveTargetCell;
    public Selectable EndTurnButton => endTurnButton;

    public GuideBehavior()
    {
    }

    public GuideBehavior(
        string behaviorName,
        GuideBehaviorMode mode,
        GuideBehaviorTrigger trigger,
        GuideCardTarget cardTarget,
        GuideCellReference moveTargetCell)
    {
        this.behaviorName = behaviorName;
        this.mode = mode;
        this.trigger = trigger ?? new GuideBehaviorTrigger();
        this.cardTarget = cardTarget ?? new GuideCardTarget();
        this.moveTargetCell = moveTargetCell ?? new GuideCellReference();
    }
}

/// <summary>
/// 按顺序执行 GuideBehavior 集合，并在每个行为期间只开放该行为所需的交互。
/// 原始卡牌、移动和网格脚本不增加任何逻辑端口。
/// </summary>
[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public sealed class GuideManager : MonoBehaviour
{
    private sealed class GuideCardViewState
    {
        public CardUI Card;
        public CanvasGroup CanvasGroup;
        public bool CardEnabled;
        public bool BlocksRaycasts;
        public bool Interactable;
        public int SiblingIndex;
        public Transform Parent;
    }

    public static GuideManager Instance { get; private set; }

    public event Action GuideStarted;
    public event Action<GuideBehavior> GuideBehaviorStarted;
    public event Action<GuideBehavior> GuideBehaviorCompleted;
    public event Action<GuidePhaseContext> GuidePhaseChanged;
    public event Action GuideCompleted;

    [Header("引导引用")]
    [Tooltip("网格管理器。留空时自动查找。")]
    [SerializeField] private GridManager gridManager;
    [Tooltip("卡牌管理器。留空时自动查找。")]
    [SerializeField] private CardManager cardManager;
    [Tooltip("玩家移动控制器。留空时自动查找。")]
    [SerializeField] private PlayerMoveController playerMoveController;

    [Header("进入场景自动触发引导开关")]
    [Tooltip("运行开始时自动启动整个引导集合。首个行为若配置了触发格，仍会等待触发。")]
    [SerializeField] private bool startGuideAutomatically = false;

    [Header("进入场景禁用发牌开关")]
    [Tooltip("场景中存在 GuideManager 时，首个玩家回合暂缓发牌，直到执行“启用发牌”行为。")]
    [FormerlySerializedAs("blockInitialCardDrawUntilEnabled")]
    [SerializeField] private bool blockIntialCardDrawWhenStart = true;

    [Header("引导行为集合")]
    [Tooltip("按列表顺序执行的行为集合。")]
    [SerializeField] private List<GuideBehavior> guideBehaviors = new List<GuideBehavior>();


    [Header("移动到目标格行为的目标格Layer层级")]
    [Tooltip("仅用于 Guide 交互代理碰撞体的空闲物理层，必须与 GridManager.cellLayer 不同。")]
    [SerializeField, Range(0, 31)] private int guideCellLayer = 10;

    [Header("引导完成延时")]
    [Tooltip("目标行为进入稳定完成状态后，额外等待的时间。")]
    [SerializeField, Min(0f)] private float guideCompletionDelay = 0.15f;

    [Header("引导进行时的 UI 权限")]
    [Tooltip("禁用除白名单以外的所有 Selectable 控件。")]
    [SerializeField] private bool blockOtherSelectables = true;
    [Tooltip("引导作用域激活期间保持可用的 Selectable 控件。")]
    [SerializeField] private List<Selectable> allowedSelectables = new List<Selectable>();
    [Tooltip("自动允许 PlayerOrientationController 的四个朝向按钮。")]
    [SerializeField] private bool allowOrientationButtons = true;

    [Header("引导进行时的世界输入权限")]
    [Tooltip("引导行为激活期间，临时禁用地图检视和怪物范围检视输入。")]
    [SerializeField] private bool blockDefaultWorldInspectors = true;
    [Tooltip("引导行为激活期间需要额外禁用的输入组件。")]
    [SerializeField] private List<MonoBehaviour> additionalInputsToBlock = new List<MonoBehaviour>();

    private readonly Dictionary<CardUI, GuideCardViewState> guideCardViewStates =
        new Dictionary<CardUI, GuideCardViewState>();
    private readonly Dictionary<Selectable, bool> guideSelectableStates =
        new Dictionary<Selectable, bool>();
    private readonly Dictionary<MonoBehaviour, bool> guideInputStates =
        new Dictionary<MonoBehaviour, bool>();
    private readonly bool[] guideLayerCollisionStates = new bool[32];
    private readonly List<MonoBehaviour> guideCollectedInputs = new List<MonoBehaviour>();
    private readonly HashSet<Selectable> guideAllowedSelectableSet = new HashSet<Selectable>();
    private readonly HashSet<Selectable> guidePhaseAllowedSelectableSet =
        new HashSet<Selectable>();
    private readonly HashSet<string> killedMonsterNames =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private bool guideSequenceActive;
    private bool guideBehaviorRunning;
    private int guideBehaviorIndex = -1;
    private GuideBehavior guideCurrentBehavior;

    private bool guideScopeActive;
    private bool guideLayerCollisionCaptured;
    private int guideOriginalGridCellLayer = -1;

    private CardUI guideCardView;
    private CellManager guideFocusedCell;
    private GameObject guideCellColliderObject;
    private GridCoord guideMovementSource = GridCoord.Invalid;
    private GridCoord guideMovementTarget = GridCoord.Invalid;
    private bool guideMovementTargetFocused;
    private bool guideMovementStarted;
    private int guideCardsPlayedAtBehaviorStart;
    private bool guideCardDragGridUnlocked;
    private bool guideCardEffectTriggered;
    private bool guideCoreActionCompleted;
    private bool guideEndTurnActionCompleted;
    private bool guideWaitingForPreActionUI;
    private bool guideWaitingForTriggerAnnounced;
    private bool guideWaitingTriggerDialogueScopeActive;
    private bool guidePendingTriggerInteractionReleased;
    private float guideCompletionDeadline = -1f;
    private GuideBehaviorPhase guideCurrentPhase = GuideBehaviorPhase.None;
    private CellManager guidePhaseHoverCell;
    private PlayerOrientationController guidePureTextOrientationController;
    private bool guidePureTextOrientationWasEnabled;
    private GuideCardDrawTurnListener guideCardDrawTurnListener;
    private int guideSavedDrawCount;
    private List<CardData> guideSavedSpecialCards = new List<CardData>();
    private bool guideInitialCardDrawBlockApplied;
    private bool guideInitialCardDrawBlockConsumed;
    private bool guideSkipDrawBlockForSavedGame;
    private bool guideCardDrawActionStarted;
    private bool guideCardDrawActionCompleted;

    public bool IsGuideActive => guideSequenceActive;
    public bool IsGuideBehaviorActive => guideBehaviorRunning;
    public int CurrentGuideBehaviorIndex => guideBehaviorIndex;
    public GuideBehavior CurrentGuideBehavior => guideCurrentBehavior;
    public CardUI GuideCardView => guideCardView;
    public CellManager GuideFocusedCell => guideFocusedCell;
    public IReadOnlyList<GuideBehavior> GuideBehaviors => guideBehaviors;
    public GuideBehaviorPhase CurrentGuidePhase => guideCurrentPhase;
    public GuidePhaseContext CurrentGuidePhaseContext =>
        BuildGuidePhaseContext(guideCurrentPhase, guidePhaseHoverCell);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ResolveGuideReferences();
    }

    private IEnumerator Start()
    {
        ResolveGuideReferences();
        InitializeGuideCardDrawBlocking();

        if (guideSkipDrawBlockForSavedGame || !startGuideAutomatically)
        {
            yield break;
        }

        // GridManager.Start builds its coordinate index after this component's
        // negative execution order Start runs. Wait one frame before starting.
        yield return null;
        StartGuide();
    }

    private void InitializeGuideCardDrawBlocking()
    {
        guideSkipDrawBlockForSavedGame =
            CombatStatsManager.Instance != null &&
            CombatStatsManager.Instance.hasSavedGame;

        if (!blockIntialCardDrawWhenStart ||
            guideSkipDrawBlockForSavedGame ||
            TurnManager.Instance == null)
        {
            return;
        }

        guideCardDrawTurnListener =
            gameObject.AddComponent<GuideCardDrawTurnListener>();
        guideCardDrawTurnListener.Initialize(this);
    }

    public void HandleGuideTurnActivatedForCardDrawBlock()
    {
        if (!blockIntialCardDrawWhenStart ||
            guideSkipDrawBlockForSavedGame ||
            guideInitialCardDrawBlockConsumed ||
            guideInitialCardDrawBlockApplied ||
            cardManager == null)
        {
            return;
        }

        guideSavedDrawCount = cardManager.cardsDrawnEachTurn;
        guideSavedSpecialCards.Clear();
        if (cardManager.specialCards != null)
        {
            guideSavedSpecialCards.AddRange(cardManager.specialCards);
        }

        cardManager.cardsDrawnEachTurn = 0;
        cardManager.specialCards?.Clear();
        guideInitialCardDrawBlockApplied = true;
    }

    private void EnableGuideCardDraw()
    {
        guideCardDrawActionStarted = true;
        guideCardDrawActionCompleted = false;

        if (cardManager == null || !guideInitialCardDrawBlockApplied)
        {
            guideCardDrawActionCompleted = true;
            return;
        }

        if (cardManager.IsDealingCards)
        {
            return;
        }

        StartGuideCardDrawAfterBlock();
    }

    private void StartGuideCardDrawAfterBlock()
    {
        if (!guideInitialCardDrawBlockApplied ||
            cardManager == null ||
            cardManager.IsDealingCards)
        {
            return;
        }

        cardManager.cardsDrawnEachTurn = guideSavedDrawCount;
        cardManager.specialCards?.Clear();
        if (guideSavedSpecialCards.Count > 0)
        {
            cardManager.specialCards?.AddRange(guideSavedSpecialCards);
        }

        guideInitialCardDrawBlockApplied = false;
        guideInitialCardDrawBlockConsumed = true;
        cardManager.StartDrawPhase();
    }

    private void Update()
    {
        if (GameSettingsManager.InputBlocked) return;
        if (!guideSequenceActive)
        {
            return;
        }

        if (!guideBehaviorRunning)
        {
            ReconcileGuideCardAccess();
            TryStartCurrentGuideBehavior();
            return;
        }

        ReconcileGuideCardAccess();

        if (guideCurrentBehavior == null)
        {
            return;
        }

        switch (guideCurrentBehavior.Mode)
        {
            case GuideBehaviorMode.UseCard:
                UpdateGuideCardBehavior();
                break;

            case GuideBehaviorMode.MoveToTargetCell:
                UpdateGuideMovementBehavior();
                break;

            case GuideBehaviorMode.EnableCardDraw:
                UpdateGuideEnableCardDrawBehavior();
                break;

            case GuideBehaviorMode.EndTurn:
                UpdateGuideEndTurnBehavior();
                break;

            case GuideBehaviorMode.PresentationOnly:
                UpdateGuidePresentationOnlyBehavior();
                break;
        }

        TryFinishGuideBehaviorAutomatically();
    }

    private void OnEnable()
    {
        MonsterStats.OnAnyMonsterDiedWithStats += HandleAnyMonsterDied;
    }

    private void OnDisable()
    {
        MonsterStats.OnAnyMonsterDiedWithStats -= HandleAnyMonsterDied;
        StopGuide();
    }

    private void OnDestroy()
    {
        StopGuide();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    internal bool CanCheckpoint => !guideInitialCardDrawBlockApplied &&
        (!guideSequenceActive || !guideBehaviorRunning || !guideCoreActionCompleted);

    internal void CaptureGuide(SaveData data)
    {
        data.guideIndex = guideSequenceActive ? guideBehaviorIndex : -1;
        data.guideKills = new List<string>(killedMonsterNames);
    }

    internal void ResumeGuide(SaveData data)
    {
        // An auto-start guide has no current step after it finishes.
        int completed = data.guideIndex < 0 && startGuideAutomatically
            ? guideBehaviors.Count
            : data.guideIndex;
        if (completed > 0 && GuideUIManger.Instance)
            GuideUIManger.Instance.RestoreUnlockedUI(guideBehaviors, completed);

        if (data.guideIndex >= 0) BeginAt(data.guideIndex, data.guideKills);
    }

    public bool StartGuide() => BeginAt(0, null);

    private bool BeginAt(int index, List<string> kills)
    {
        ResolveGuideReferences();

        if (guideBehaviors == null || guideBehaviors.Count == 0)
        {
            Debug.LogError("[GuideManager] Guide behavior collection is empty.");
            return false;
        }

        StopGuide();
        guideSequenceActive = true;
        guideBehaviorIndex = index;
        if (kills != null) killedMonsterNames.UnionWith(kills);
        guideBehaviorRunning = false;
        guideCurrentBehavior = null;
        guideWaitingForTriggerAnnounced = false;
        guidePendingTriggerInteractionReleased = false;
        ReconcileGuideCardAccess();
        GuideStarted?.Invoke();
        TryStartCurrentGuideBehavior();
        return true;
    }

    public void StopGuide()
    {
        EndGuideScope();

        guideSequenceActive = false;
        killedMonsterNames.Clear();
        guideBehaviorRunning = false;
        guideWaitingForPreActionUI = false;
        guideWaitingForTriggerAnnounced = false;
        guideWaitingTriggerDialogueScopeActive = false;
        guidePendingTriggerInteractionReleased = false;
        RestorePlayerOrientationAfterPureText();
        guideBehaviorIndex = -1;
        guideCurrentBehavior = null;
        SetGuidePhase(GuideBehaviorPhase.None);
    }

    public void CompleteCurrentGuideBehavior()
    {
        if (!guideBehaviorRunning)
        {
            return;
        }

        TryMarkCurrentGuideActionCompleted();
    }

    public void NotifyGuideBehaviorUIVisibilityChanged(
        int behaviorIndex,
        bool hasVisibleUI)
    {
        if (!guideBehaviorRunning ||
            behaviorIndex != guideBehaviorIndex ||
            hasVisibleUI ||
            !guideCoreActionCompleted)
        {
            return;
        }

        FinishCurrentGuideBehavior();
    }

    public void NotifyGuidePreActionUIFinished(int behaviorIndex)
    {
        if (!guideSequenceActive ||
            !guideWaitingForPreActionUI ||
            behaviorIndex != guideBehaviorIndex)
        {
            return;
        }

        GuideBehavior behavior = guideCurrentBehavior;
        if (behavior == null &&
            guideBehaviors != null &&
            behaviorIndex >= 0 &&
            behaviorIndex < guideBehaviors.Count)
        {
            behavior = guideBehaviors[behaviorIndex];
        }

        guideWaitingForPreActionUI = false;

        if (behavior == null || !StartGuideBehavior(behavior))
        {
            StopGuide();
        }
    }

    /// <summary>
    /// Applies the interactive controls exposed by the current presentation phase.
    /// Informational UI should pass an empty list.
    /// </summary>
    public void ApplyGuidePhaseSelectables(IReadOnlyList<Selectable> selectables)
    {
        if (!guideScopeActive || !blockOtherSelectables)
        {
            return;
        }

        guidePhaseAllowedSelectableSet.Clear();

        if (selectables != null)
        {
            foreach (Selectable selectable in selectables)
            {
                if (selectable == null)
                {
                    continue;
                }

                guidePhaseAllowedSelectableSet.Add(selectable);

                if (!guideSelectableStates.ContainsKey(selectable))
                {
                    guideSelectableStates[selectable] = selectable.interactable;
                }
            }
        }

        ReconcileGuideSelectableAccess();
    }

    private void SetGuidePhase(
        GuideBehaviorPhase phase,
        CellManager hoverCell = null)
    {
        if (guideCurrentPhase == phase &&
            guidePhaseHoverCell == hoverCell)
        {
            return;
        }

        guideCurrentPhase = phase;
        guidePhaseHoverCell = hoverCell;
        GuidePhaseChanged?.Invoke(
            BuildGuidePhaseContext(phase, hoverCell));
    }

    private GuidePhaseContext BuildGuidePhaseContext(
        GuideBehaviorPhase phase,
        CellManager hoverCell)
    {
        GuideBehavior behavior = guideCurrentBehavior;
        int behaviorIndex = guideBehaviorIndex;

        if (behavior == null &&
            guideSequenceActive &&
            guideBehaviors != null &&
            behaviorIndex >= 0 &&
            behaviorIndex < guideBehaviors.Count)
        {
            behavior = guideBehaviors[behaviorIndex];
        }

        return new GuidePhaseContext(
            behavior,
            behaviorIndex,
            phase,
            guideCardView,
            hoverCell);
    }

    private void TryStartCurrentGuideBehavior()
    {
        if (!guideSequenceActive ||
            guideBehaviorIndex < 0 ||
            guideBehaviors == null ||
            guideBehaviorIndex >= guideBehaviors.Count)
        {
            return;
        }

        GuideBehavior behavior = guideBehaviors[guideBehaviorIndex];
        if (behavior == null)
        {
            Debug.LogError(
                $"[GuideManager] Guide behavior at index {guideBehaviorIndex} is null.");
            StopGuide();
            return;
        }

        if (guideWaitingForPreActionUI)
        {
            return;
        }

        if (!CanEvaluatePendingGuideTrigger(behavior))
        {
            return;
        }

        if (!guideWaitingForTriggerAnnounced)
        {
            guideWaitingForTriggerAnnounced = true;

            if (HasPureTextStageForPhase(behavior))
            {
                if (!guideScopeActive && !BeginGuideScope())
                {
                    StopGuide();
                    return;
                }

                guideWaitingTriggerDialogueScopeActive = true;
                DisablePlayerOrientationForPureText();
                ReconcileGuideCardAccess();
            }
            else
            {
                EnsureGuideInteractionReleasedForPendingTrigger();
            }

            SetGuidePhase(GuideBehaviorPhase.WaitingForTrigger);
            return;
        }

        if (HasVisiblePureTextUI())
        {
            SetGuidePhase(GuideBehaviorPhase.WaitingForTrigger);
            return;
        }

        if (guideWaitingTriggerDialogueScopeActive &&
            !IsGuideTriggerSatisfied(behavior))
        {
            guideWaitingTriggerDialogueScopeActive = false;
            RestorePlayerOrientationAfterPureText();
            EndGuideScope();
            SetGuidePhase(GuideBehaviorPhase.WaitingForTrigger);
            return;
        }

        if (!IsGuideTriggerSatisfied(behavior))
        {
            EnsureGuideInteractionReleasedForPendingTrigger();
            SetGuidePhase(GuideBehaviorPhase.WaitingForTrigger);
            return;
        }

        if (HasVisibleWaitingTriggerUI(behavior))
        {
            return;
        }

        bool hasPreActionUI = HasPreActionUI(behavior);
        bool shouldWaitForPreActionUI = ShouldWaitForPreActionUI(behavior);

        if (hasPreActionUI)
        {
            if (!guideScopeActive && !BeginGuideScope())
            {
                StopGuide();
                return;
            }

            guideCurrentBehavior = behavior;
            ReconcileGuideCardAccess();
            SetGuidePhase(GuideBehaviorPhase.PreAction);

            if (shouldWaitForPreActionUI)
            {
                guideWaitingForPreActionUI = true;
                return;
            }
        }

        if (!StartGuideBehavior(behavior))
        {
            StopGuide();
        }
    }

    private bool HasPureTextStageForPhase(GuideBehavior behavior)
    {
        GuideUIManger guideUIManger = GuideUIManger.Instance;
        return guideUIManger != null &&
               guideUIManger.HasPureTextStageForPhase(
                   behavior,
                   guideBehaviorIndex,
                   GuideBehaviorPhase.WaitingForTrigger);
    }

    private bool HasVisiblePureTextUI()
    {
        GuideUIManger guideUIManger = GuideUIManger.Instance;
        return guideUIManger != null &&
               guideUIManger.HasVisiblePureTextStageForBehavior(
                   guideBehaviorIndex);
    }

    private void DisablePlayerOrientationForPureText()
    {
        if (guidePureTextOrientationController != null)
        {
            return;
        }

        guidePureTextOrientationController =
            PlayerOrientationController.Instance;
        if (guidePureTextOrientationController == null)
        {
            return;
        }

        guidePureTextOrientationWasEnabled =
            guidePureTextOrientationController.enabled;
        guidePureTextOrientationController.enabled = false;
    }

    private void RestorePlayerOrientationAfterPureText()
    {
        if (guidePureTextOrientationController == null)
        {
            return;
        }

        guidePureTextOrientationController.enabled =
            guidePureTextOrientationWasEnabled;
        guidePureTextOrientationController = null;
        guidePureTextOrientationWasEnabled = false;
    }

    private bool HasVisibleWaitingTriggerUI(GuideBehavior behavior)
    {
        GuideUIManger guideUIManger = GuideUIManger.Instance;
        return guideUIManger != null &&
               guideUIManger.HasVisibleStageForPhase(
                   guideBehaviorIndex,
                   GuideBehaviorPhase.WaitingForTrigger);
    }

    private bool ShouldWaitForPreActionUI(GuideBehavior behavior)
    {
        GuideUIManger guideUIManger = GuideUIManger.Instance;
        return guideUIManger != null &&
               guideUIManger.HasBlockingStageForPhase(
                   behavior,
                   guideBehaviorIndex,
                   GuideBehaviorPhase.PreAction);
    }

    private bool HasPreActionUI(GuideBehavior behavior)
    {
        GuideUIManger guideUIManger = GuideUIManger.Instance;
        return guideUIManger != null &&
               guideUIManger.HasStageForPhase(
                   behavior,
                   guideBehaviorIndex,
                   GuideBehaviorPhase.PreAction);
    }

    private bool IsGuideTriggerSatisfied(GuideBehavior behavior)
    {
        GuideBehaviorTrigger trigger = behavior.Trigger;
        if (trigger == null ||
            trigger.Mode == GuideTriggerMode.AfterPreviousBehavior)
        {
            return true;
        }

        if (trigger.Mode == GuideTriggerMode.PlayerTurnStarted)
        {
            TurnManager turnManager = TurnManager.Instance;
            return turnManager != null &&
                   turnManager.CurrentTurn == TurnState.Player &&
                   turnManager.currentRoundCount >= trigger.TargetRound;
        }

        if (trigger.Mode == GuideTriggerMode.CounterStageStarted)
        {
            CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
            return counterTimeManager != null &&
                   counterTimeManager.IsCounterStageActive;
        }

        if (trigger.Mode == GuideTriggerMode.MonsterKilledByName)
        {
            return MatchesKilledMonsterName(
                trigger.TargetMonsterNameKeyword);
        }

        if (trigger.PlayerCell == null || !trigger.PlayerCell.IsValid)
        {
            return false;
        }

        if (!TryResolveGuidePlayerCell(out CellManager playerCell) ||
            playerMoveController.IsMoving ||
            playerMoveController.IsMovementFlowActive)
        {
            return false;
        }

        if (CardDragController.Instance != null &&
            CardDragController.Instance.IsDragging)
        {
            return false;
        }

        if (cardManager != null &&
            (cardManager.IsDealingCards ||
             cardManager.IsCardActionInProgress))
        {
            return false;
        }

        return playerCell.Coord == trigger.PlayerCell.ToGridCoord();
    }

    private bool CanEvaluatePendingGuideTrigger(GuideBehavior behavior)
    {
        GuideBehaviorTrigger trigger = behavior?.Trigger;
        if (trigger != null &&
            trigger.Mode == GuideTriggerMode.CounterStageStarted)
        {
            // The counter guide must open while the counter window is active.
            return true;
        }

        if (cardManager != null &&
            (cardManager.IsDealingCards ||
             cardManager.IsCardActionInProgress))
        {
            return false;
        }

        if (IsGuideCardDiscardAnimationRunning())
        {
            return false;
        }

        CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
        return counterTimeManager == null ||
               !counterTimeManager.IsCounterStageActive;
    }

    private void HandleAnyMonsterDied(MonsterStats monster)
    {
        if (!guideSequenceActive || monster == null)
        {
            return;
        }

        string monsterName = monster.gameObject.name;
        if (!string.IsNullOrEmpty(monsterName))
        {
            killedMonsterNames.Add(monsterName);
        }
    }

    private bool MatchesKilledMonsterName(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return false;
        }

        foreach (string monsterName in killedMonsterNames)
        {
            if (monsterName.IndexOf(
                    keyword,
                    StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool StartGuideBehavior(GuideBehavior behavior)
    {
        if (!guideScopeActive && !BeginGuideScope())
        {
            return false;
        }

        guideWaitingForPreActionUI = false;
        guideWaitingForTriggerAnnounced = false;
        guideWaitingTriggerDialogueScopeActive = false;
        guidePendingTriggerInteractionReleased = false;
        RestorePlayerOrientationAfterPureText();
        guideCurrentBehavior = behavior;
        guideBehaviorRunning = true;
        ResetGuideBehaviorRuntimeState();

        switch (behavior.Mode)
        {
            case GuideBehaviorMode.UseCard:
                if (behavior.CardTarget == null ||
                    !behavior.CardTarget.IsConfigured)
                {
                    Debug.LogError(
                        $"[GuideManager] Guide behavior [{behavior.BehaviorName}] has no card target.");
                    EndGuideScope();
                    return false;
                }

                guideCardsPlayedAtBehaviorStart = cardManager != null
                    ? cardManager.CardsPlayedThisTurn
                    : 0;
                ReconcileGuideCardAccess();
                SetGuidePhase(GuideBehaviorPhase.Ready);
                break;

            case GuideBehaviorMode.MoveToTargetCell:
                if (behavior.MoveTargetCell == null ||
                    !behavior.MoveTargetCell.IsValid)
                {
                    Debug.LogError(
                        $"[GuideManager] Guide behavior [{behavior.BehaviorName}] has no movement target.");
                    EndGuideScope();
                    return false;
                }

                if (!TryResolveGuideCell(
                        behavior.MoveTargetCell.ToGridCoord(),
                        out _))
                {
                    EndGuideScope();
                    return false;
                }

                if (!TryResolveGuidePlayerCell(out CellManager playerCell))
                {
                    Debug.LogError(
                        $"[GuideManager] Guide behavior [{behavior.BehaviorName}] cannot resolve the player cell.");
                    EndGuideScope();
                    return false;
                }

                guideMovementSource = playerCell.Coord;
                guideMovementTarget = behavior.MoveTargetCell.ToGridCoord();
                ReconcileGuideCardAccess();

                if (!FocusGuideCell(playerCell))
                {
                    EndGuideScope();
                    return false;
                }

                SetGuidePhase(GuideBehaviorPhase.MoveSelectingSource);
                break;

            case GuideBehaviorMode.EnableCardDraw:
                EnableGuideCardDraw();
                SetGuidePhase(GuideBehaviorPhase.CardDrawing);
                break;

            case GuideBehaviorMode.EndTurn:
                if (behavior.EndTurnButton == null)
                {
                    Debug.LogError(
                        $"[GuideManager] Guide behavior [{behavior.BehaviorName}] has no end-turn button.");
                    EndGuideScope();
                    return false;
                }

                TurnManager turnManager = TurnManager.Instance;
                if (turnManager == null || !turnManager.IsPlayerActionPhase)
                {
                    Debug.LogError(
                        $"[GuideManager] Guide behavior [{behavior.BehaviorName}] requires the player action phase.");
                    EndGuideScope();
                    return false;
                }

                guidePhaseAllowedSelectableSet.Clear();
                guidePhaseAllowedSelectableSet.Add(behavior.EndTurnButton);
                if (!guideSelectableStates.ContainsKey(behavior.EndTurnButton))
                {
                    guideSelectableStates[behavior.EndTurnButton] =
                        behavior.EndTurnButton.interactable;
                }

                ReconcileGuideSelectableAccess();
                SetGuidePhase(GuideBehaviorPhase.Ready);
                break;

            case GuideBehaviorMode.PresentationOnly:
                SetGuidePhase(GuideBehaviorPhase.Ready);
                ScheduleGuideCompletion();
                break;
        }

        GuideBehaviorStarted?.Invoke(behavior);
        return true;
    }

    private void ReleaseGuideInteractionForPendingTrigger()
    {
        // A trigger-only wait must not retain the previous behavior's UI scope.
        if (guideScopeActive)
        {
            EndGuideScope();
        }
        else
        {
            ClearGuideCardAccess();
            RestoreGuideInputState();
            RestoreGuideSelectableState();
        }

        foreach (CardUI view in GetGuideCardViews())
        {
            if (view == null)
            {
                continue;
            }

            view.enabled = true;
            CanvasGroup canvasGroup = view.GetComponent<CanvasGroup>();
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = true;
                canvasGroup.interactable = true;
            }

            if (view.IsDragging)
            {
                view.ResetToOriginalState();
            }
        }

    }

    private void EnsureGuideInteractionReleasedForPendingTrigger()
    {
        if (guidePendingTriggerInteractionReleased)
        {
            return;
        }

        bool isPointerDragging =
            CardDragController.Instance != null &&
            CardDragController.Instance.IsDragging &&
            UnityEngine.InputSystem.Mouse.current != null &&
            UnityEngine.InputSystem.Mouse.current.leftButton.isPressed;
        if (isPointerDragging)
        {
            return;
        }

        if (CardDragController.Instance != null &&
            CardDragController.Instance.IsDragging)
        {
            CardDragController.Instance.OnCardDragEnd();
        }

        ReleaseGuideInteractionForPendingTrigger();
        guidePendingTriggerInteractionReleased = true;
    }

    private bool BeginGuideScope()
    {
        ResolveGuideReferences();

        if (!ValidateGuideEnvironment())
        {
            return false;
        }

        guideOriginalGridCellLayer = gridManager.cellLayer;
        guideScopeActive = true;

        CaptureGuideInputState();
        CaptureGuideSelectableState();
        CaptureGuideLayerCollisionState();

        GridHoverController hoverController = GridHoverController.Instance;
        if (hoverController != null)
        {
            hoverController.ClearContext();
            hoverController.ForceRestoreHover();
        }

        SetGuideGridLayer(false);
        return true;
    }

    private bool ValidateGuideEnvironment()
    {
        ResolveGuideReferences();

        if (gridManager == null)
        {
            Debug.LogError("[GuideManager] GridManager was not found.");
            return false;
        }

        if (cardManager == null)
        {
            Debug.LogError("[GuideManager] CardManager was not found.");
            return false;
        }

        if (guideCellLayer < 0 || guideCellLayer > 31)
        {
            Debug.LogError($"[GuideManager] Invalid guide cell layer: {guideCellLayer}.");
            return false;
        }

        if (guideCellLayer == gridManager.cellLayer)
        {
            Debug.LogError(
                "[GuideManager] guideCellLayer must differ from GridManager.cellLayer.");
            return false;
        }

        return true;
    }

    private void ResolveGuideReferences()
    {
        if (gridManager == null)
        {
            gridManager = FindFirstObjectByType<GridManager>();
        }

        if (cardManager == null)
        {
            cardManager = CardManager.Instance;
        }

        if (cardManager == null)
        {
            cardManager = FindFirstObjectByType<CardManager>();
        }

        if (playerMoveController == null)
        {
            playerMoveController = FindFirstObjectByType<PlayerMoveController>();
        }
    }

    private void UpdateGuideCardBehavior()
    {
        if (cardManager == null)
        {
            return;
        }

        CardDragController dragController = CardDragController.Instance;
        bool isCardViewDragging = guideCardView != null && guideCardView.IsDragging;
        bool isDragControllerDragging =
            dragController != null && dragController.IsDragging;
        bool isDragging = isCardViewDragging || isDragControllerDragging;

        if (cardManager.CardsPlayedThisTurn > guideCardsPlayedAtBehaviorStart)
        {
            guideCardEffectTriggered = true;

            if (guideCardDragGridUnlocked)
            {
                guideCardDragGridUnlocked = false;
                SetGuideGridLayer(false);
            }

            SetGuidePhase(GuideBehaviorPhase.CardResolving);
            ReconcileGuideCardAccess();
            ScheduleGuideCompletion();
            return;
        }

        if (isDragging && !guideCardDragGridUnlocked)
        {
            guideCardDragGridUnlocked = true;
            // CardDragController builds its targeting context when the card
            // leaves the hand. Switch the ray layer before that happens, but
            // never clear the hover context here.
            SetGuideGridLayer(true, clearHoverContext: false);
        }

        if (guideCardDragGridUnlocked && !isDragging)
        {
            guideCardDragGridUnlocked = false;
            SetGuideGridLayer(false);
        }

        if (isDragControllerDragging)
        {
            if (TryGetGuideCardHoverCell(out CellManager hoverCell))
            {
                SetGuidePhase(GuideBehaviorPhase.CardHovering, hoverCell);
            }
            else
            {
                SetGuidePhase(GuideBehaviorPhase.CardTargeting);
            }
        }
        else if (isCardViewDragging)
        {
            SetGuidePhase(GuideBehaviorPhase.CardDragging);
        }
        else
        {
            SetGuidePhase(GuideBehaviorPhase.Ready);
        }
    }

    private bool TryGetGuideCardHoverCell(out CellManager hoverCell)
    {
        GridHoverController hoverController = GridHoverController.Instance;
        if (hoverController != null &&
            hoverController.TryGetCurrentValidTargetCell(out hoverCell))
        {
            return true;
        }

        hoverCell = null;
        return false;
    }

    private void UpdateGuideMovementBehavior()
    {
        if (playerMoveController == null)
        {
            return;
        }

        bool orientationButtonsVisible =
            PlayerOrientationController.Instance != null &&
            PlayerOrientationController.Instance.ButtonsVisible;

        if (guideMovementTargetFocused &&
            !guideMovementStarted &&
            !playerMoveController.HasActiveMovementSelection &&
            !playerMoveController.IsMovementFlowActive &&
            !orientationButtonsVisible)
        {
            if (FocusGuideCellByCoord(guideMovementSource))
            {
                guideMovementTargetFocused = false;
            }
        }

        if (!guideMovementTargetFocused &&
            playerMoveController.HasActiveMovementSelection)
        {
            guideMovementTargetFocused =
                FocusGuideCellByCoord(
                    guideMovementTarget,
                    preserveHoverContext: true);
        }

        if (playerMoveController.IsMoving)
        {
            guideMovementStarted = true;
        }

        if (guideMovementStarted)
        {
            SetGuidePhase(GuideBehaviorPhase.MoveResolving);
        }
        else if (orientationButtonsVisible)
        {
            SetGuidePhase(GuideBehaviorPhase.MoveSelectingFacing);
        }
        else if (playerMoveController.HasActiveMovementSelection)
        {
            SetGuidePhase(GuideBehaviorPhase.MoveSelectingTarget);
        }
        else
        {
            SetGuidePhase(GuideBehaviorPhase.MoveSelectingSource);
        }

        if (!guideMovementTargetFocused ||
            !guideMovementStarted ||
            playerMoveController.IsMoving ||
            playerMoveController.IsMovementFlowActive ||
            !IsPlayerAtGuideMovementTarget())
        {
            return;
        }

        ScheduleGuideCompletion();
    }

    private void UpdateGuideEnableCardDrawBehavior()
    {
        if (!guideCardDrawActionStarted)
        {
            EnableGuideCardDraw();
        }

        if (guideInitialCardDrawBlockApplied &&
            cardManager != null &&
            !cardManager.IsDealingCards)
        {
            StartGuideCardDrawAfterBlock();
        }

        if (cardManager != null && cardManager.IsDealingCards)
        {
            guideCardDrawActionCompleted = false;
            SetGuidePhase(GuideBehaviorPhase.CardDrawing);
            return;
        }

        if (guideCardDrawActionCompleted)
        {
            ScheduleGuideCompletion();
        }
        else
        {
            guideCardDrawActionCompleted = true;
            ScheduleGuideCompletion();
        }
    }

    private void UpdateGuideEndTurnBehavior()
    {
        if (guideEndTurnActionCompleted)
        {
            return;
        }

        TurnManager turnManager = TurnManager.Instance;
        if (turnManager == null || turnManager.IsPlayerActionPhase)
        {
            return;
        }

        guideEndTurnActionCompleted = true;
        ScheduleGuideCompletion();
    }

    private void UpdateGuidePresentationOnlyBehavior()
    {
        if (!guideCoreActionCompleted)
        {
            ScheduleGuideCompletion();
        }
    }

    private void ScheduleGuideCompletion()
    {
        if (guideCompletionDeadline >= 0f)
        {
            return;
        }

        guideCompletionDeadline =
            Time.unscaledTime + Mathf.Max(0f, guideCompletionDelay);
    }

    private void TryFinishGuideBehaviorAutomatically()
    {
        if (guideCompletionDeadline < 0f ||
            Time.unscaledTime < guideCompletionDeadline ||
            !IsGuideBehaviorCompletionStable())
        {
            return;
        }

        TryMarkCurrentGuideActionCompleted();
    }

    private void TryMarkCurrentGuideActionCompleted()
    {
        if (!guideBehaviorRunning ||
            guideCurrentBehavior == null ||
            guideCoreActionCompleted)
        {
            return;
        }

        guideCoreActionCompleted = true;
        SetGuidePhase(GuideBehaviorPhase.Completed);

        if (HasVisibleGuideUIForCurrentBehavior())
        {
            return;
        }

        FinishCurrentGuideBehavior();
    }

    private bool HasVisibleGuideUIForCurrentBehavior()
    {
        GuideUIManger guideUIManger = GuideUIManger.Instance;
        return guideUIManger != null &&
               guideUIManger.HasVisibleStagesForBehavior(guideBehaviorIndex);
    }

    private bool IsGuideBehaviorCompletionStable()
    {
        if (guideCurrentBehavior == null)
        {
            return false;
        }

        if (cardManager != null &&
            (cardManager.IsDealingCards ||
             cardManager.IsCardActionInProgress))
        {
            return false;
        }

        if (IsGuideCardDiscardAnimationRunning())
        {
            return false;
        }

        CardDragController dragController = CardDragController.Instance;
        if (dragController != null &&
            (dragController.IsDragging || dragController.EndedCardDragThisFrame))
        {
            return false;
        }

        if (playerMoveController != null && playerMoveController.IsMoving)
        {
            return false;
        }

        if (guideCurrentBehavior.Mode == GuideBehaviorMode.UseCard)
        {
            return guideCardEffectTriggered;
        }

        if (guideCurrentBehavior.Mode == GuideBehaviorMode.EnableCardDraw)
        {
            return guideCardDrawActionCompleted &&
                   (cardManager == null || !cardManager.IsDealingCards);
        }

        if (guideCurrentBehavior.Mode == GuideBehaviorMode.EndTurn)
        {
            return guideEndTurnActionCompleted;
        }

        if (guideCurrentBehavior.Mode == GuideBehaviorMode.PresentationOnly)
        {
            return !HasVisibleGuideUIForCurrentBehavior();
        }

        return guideMovementTargetFocused &&
               guideMovementStarted &&
               playerMoveController != null &&
               !playerMoveController.IsMovementFlowActive &&
               IsPlayerAtGuideMovementTarget();
    }

    private bool IsGuideCardDiscardAnimationRunning()
    {
        if (cardManager == null ||
            cardManager.handUIContainer == null ||
            cardManager.handUIContainer.parent == null)
        {
            return false;
        }

        return cardManager.handUIContainer.parent.Find(
            "PlayedCardFlightLayer") != null;
    }

    private void FinishCurrentGuideBehavior()
    {
        if (!guideBehaviorRunning ||
            guideCurrentBehavior == null ||
            !guideCoreActionCompleted ||
            HasVisibleGuideUIForCurrentBehavior())
        {
            return;
        }

        bool firstDeal = guideCardDrawActionStarted && guideCardDrawActionCompleted;
        GuideBehavior completedBehavior = guideCurrentBehavior;
        EndGuideScope();
        guideBehaviorRunning = false;
        guideCurrentBehavior = null;

        guideBehaviorIndex++;
        guideWaitingForTriggerAnnounced = false;
        guidePendingTriggerInteractionReleased = false;
        bool isGuideComplete =
            guideBehaviors == null ||
            guideBehaviorIndex >= guideBehaviors.Count;

        if (isGuideComplete)
        {
            guideSequenceActive = false;
            guideBehaviorIndex = -1;
        }

        GuideBehaviorCompleted?.Invoke(completedBehavior);
        if (firstDeal && SLManager.Instance && TurnManager.Instance.IsPlayerActionPhase)
        {
            // The introductory guide can hold the initial draw for several steps.
            SLManager.Instance.CaptureSnapshot();
            SaveManager.Checkpoint();
        }

        if (!guideSequenceActive)
        {
            GuideCompleted?.Invoke();
            return;
        }

        ReconcileGuideCardAccess();
        TryStartCurrentGuideBehavior();
    }

    private void ResetGuideBehaviorRuntimeState()
    {
        guideCardView = null;
        guideFocusedCell = null;
        guideMovementSource = GridCoord.Invalid;
        guideMovementTarget = GridCoord.Invalid;
        guideMovementTargetFocused = false;
        guideMovementStarted = false;
        guideCardsPlayedAtBehaviorStart = cardManager != null
            ? cardManager.CardsPlayedThisTurn
            : 0;
        guideCardDragGridUnlocked = false;
        guideCardEffectTriggered = false;
        guideCoreActionCompleted = false;
        guideEndTurnActionCompleted = false;
        guideWaitingForPreActionUI = false;
        guideWaitingForTriggerAnnounced = false;
        guideWaitingTriggerDialogueScopeActive = false;
        guidePendingTriggerInteractionReleased = false;
        guideCardDrawActionStarted = false;
        guideCardDrawActionCompleted = false;
        guideCompletionDeadline = -1f;
    }

    private void SetGuideGridLayer(
        bool useOriginalLayer,
        bool clearHoverContext = true)
    {
        if (!guideScopeActive || gridManager == null)
        {
            return;
        }

        gridManager.cellLayer = useOriginalLayer
            ? guideOriginalGridCellLayer
            : guideCellLayer;

        if (!clearHoverContext)
        {
            return;
        }

        GridHoverController hoverController = GridHoverController.Instance;
        if (hoverController != null)
        {
            hoverController.ClearContext();
            hoverController.ForceRestoreHover();
        }
    }

    private bool TryResolveGuideCell(GridCoord coord, out CellManager cell)
    {
        cell = null;
        if (gridManager == null || !coord.IsValid)
        {
            Debug.LogError($"[GuideManager] Invalid guide cell coordinate: {coord}.");
            return false;
        }

        gridManager.EnsureGridSystemInitialized();
        cell = gridManager.GetCellManagerAt(coord);
        if (cell != null)
        {
            return true;
        }

        CellManager[] cells = FindObjectsByType<CellManager>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (CellManager candidate in cells)
        {
            if (candidate == null)
            {
                continue;
            }

            var (candidateX, candidateZ) =
                gridManager.GetCellGridPosition(candidate);
            int candidateLayer = gridManager.GetCellLayer(candidate);

            if (candidateX != coord.X ||
                candidateZ != coord.Z ||
                candidateLayer != coord.Layer)
            {
                continue;
            }

            cell = candidate;
            return true;
        }

        Debug.LogError($"[GuideManager] Guide cell {coord} was not found.");
        return false;
    }

    private bool FocusGuideCellByCoord(
        GridCoord coord,
        bool preserveHoverContext = false)
    {
        if (!TryResolveGuideCell(coord, out CellManager cell))
        {
            return false;
        }

        return FocusGuideCell(cell, preserveHoverContext);
    }

    private bool FocusGuideCell(
        CellManager cell,
        bool preserveHoverContext = false)
    {
        if (!guideScopeActive || cell == null)
        {
            return false;
        }

        if (guideFocusedCell == cell && guideCellColliderObject != null)
        {
            return true;
        }

        if (!preserveHoverContext)
        {
            GridHoverController.Instance?.ClearContext();
        }

        if (guideCellColliderObject != null)
        {
            guideCellColliderObject.SetActive(false);
            Destroy(guideCellColliderObject);
            guideCellColliderObject = null;
        }

        GameObject colliderObject = new GameObject("GuideCellTarget");
        colliderObject.layer = guideCellLayer;
        colliderObject.transform.SetParent(cell.transform, false);

        BoxCollider guideCollider = colliderObject.AddComponent<BoxCollider>();
        CopyGuideCellCollider(cell, guideCollider);
        guideCollider.isTrigger = true;

        guideCellColliderObject = colliderObject;
        guideFocusedCell = cell;
        SetGuideGridLayer(
            false,
            clearHoverContext: !preserveHoverContext);
        Physics.SyncTransforms();
        return true;
    }

    private static void CopyGuideCellCollider(CellManager cell, BoxCollider guideCollider)
    {
        Collider sourceCollider = cell.GetComponent<Collider>();
        if (sourceCollider is BoxCollider sourceBox)
        {
            guideCollider.center = sourceBox.center;
            guideCollider.size = sourceBox.size;
            return;
        }

        if (sourceCollider != null)
        {
            Bounds bounds = sourceCollider.bounds;
            Vector3 lossyScale = cell.transform.lossyScale;
            guideCollider.center = cell.transform.InverseTransformPoint(bounds.center);
            guideCollider.size = new Vector3(
                Mathf.Abs(lossyScale.x) > 0.0001f ? bounds.size.x / Mathf.Abs(lossyScale.x) : bounds.size.x,
                Mathf.Abs(lossyScale.y) > 0.0001f ? bounds.size.y / Mathf.Abs(lossyScale.y) : bounds.size.y,
                Mathf.Abs(lossyScale.z) > 0.0001f ? bounds.size.z / Mathf.Abs(lossyScale.z) : bounds.size.z);
            return;
        }

        guideCollider.center = Vector3.zero;
        guideCollider.size = new Vector3(1f, 1f, 0.05f);
    }

    private bool IsPlayerAtGuideMovementTarget()
    {
        return TryResolveGuidePlayerCell(out CellManager playerCell) &&
               playerCell.Coord == guideMovementTarget;
    }

    private bool TryResolveGuidePlayerCell(out CellManager playerCell)
    {
        playerCell = null;

        if (gridManager == null || playerMoveController == null)
        {
            return false;
        }

        playerCell = playerMoveController.PlayerOccupiedCell;
        if (playerCell != null)
        {
            return true;
        }

        Transform playerTransform = playerMoveController.PlayerTransform;
        if (playerTransform != null)
        {
            playerCell = gridManager.GetClosestCellAt(playerTransform.position);
            if (playerCell != null)
            {
                playerMoveController.SyncCellPosition(playerCell);
                return true;
            }
        }

        Vector2Int playerGrid = playerMoveController.PlayerGridPos;
        foreach (CellManager candidate in
                 gridManager.GetCellManagersInColumn(playerGrid.x, playerGrid.y))
        {
            if (candidate == null)
            {
                continue;
            }

            playerCell = candidate;
            playerMoveController.SyncCellPosition(playerCell);
            return true;
        }

        return false;
    }

    private void CaptureGuideLayerCollisionState()
    {
        guideLayerCollisionCaptured = true;

        for (int layer = 0; layer < 32; layer++)
        {
            guideLayerCollisionStates[layer] =
                Physics.GetIgnoreLayerCollision(guideCellLayer, layer);
            Physics.IgnoreLayerCollision(guideCellLayer, layer, true);
        }
    }

    private void RestoreGuideLayerCollisionState()
    {
        if (!guideLayerCollisionCaptured)
        {
            return;
        }

        for (int layer = 0; layer < 32; layer++)
        {
            Physics.IgnoreLayerCollision(
                guideCellLayer,
                layer,
                guideLayerCollisionStates[layer]);
        }

        guideLayerCollisionCaptured = false;
    }

    private void CaptureGuideInputState()
    {
        guideInputStates.Clear();
        guideCollectedInputs.Clear();

        if (blockDefaultWorldInspectors)
        {
            if (BattleCameraController.Instance != null)
            {
                AddGuideInput(BattleCameraController.Instance);
            }
            else
            {
                BattleCameraController battleCamera = FindFirstObjectByType<BattleCameraController>();
                AddGuideInput(battleCamera);
            }

            AddGuideInput(FindFirstObjectByType<MonsterAttackRangeVisualizer>());
        }

        if (additionalInputsToBlock != null)
        {
            foreach (MonoBehaviour input in additionalInputsToBlock)
            {
                AddGuideInput(input);
            }
        }

        foreach (MonoBehaviour input in guideCollectedInputs)
        {
            guideInputStates[input] = input.enabled;
            input.enabled = false;
        }
    }

    private void AddGuideInput(MonoBehaviour input)
    {
        if (input == null ||
            input == this ||
            guideCollectedInputs.Contains(input))
        {
            return;
        }

        guideCollectedInputs.Add(input);
    }

    private void RestoreGuideInputState()
    {
        foreach (KeyValuePair<MonoBehaviour, bool> entry in guideInputStates)
        {
            if (entry.Key != null)
            {
                entry.Key.enabled = entry.Value;
            }
        }

        guideInputStates.Clear();
        guideCollectedInputs.Clear();
    }

    private void CaptureGuideSelectableState()
    {
        guideSelectableStates.Clear();
        guideAllowedSelectableSet.Clear();
        guidePhaseAllowedSelectableSet.Clear();

        if (allowedSelectables != null)
        {
            foreach (Selectable selectable in allowedSelectables)
            {
                if (selectable != null)
                {
                    guideAllowedSelectableSet.Add(selectable);
                }
            }
        }

        if (allowOrientationButtons)
        {
            PlayerOrientationController orientationController =
                FindFirstObjectByType<PlayerOrientationController>();
            if (orientationController != null)
            {
                foreach (Button button in orientationController.GetComponentsInChildren<Button>(true))
                {
                    guideAllowedSelectableSet.Add(button);
                }
            }
        }

        if (!blockOtherSelectables)
        {
            return;
        }

        Selectable[] selectables = FindObjectsByType<Selectable>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (Selectable selectable in selectables)
        {
            if (selectable == null || guideSelectableStates.ContainsKey(selectable) ||
                selectable.GetComponentInParent<EndTurnConfirmUI>(true) != null ||
                selectable.GetComponentInParent<SettingsUIManager>(true) != null)
            {
                continue;
            }

            guideSelectableStates[selectable] = selectable.interactable;
        }

        ReconcileGuideSelectableAccess();
    }

    private void ReconcileGuideSelectableAccess()
    {
        foreach (KeyValuePair<Selectable, bool> entry in guideSelectableStates)
        {
            Selectable selectable = entry.Key;
            if (selectable == null)
            {
                continue;
            }

            selectable.interactable =
                guideAllowedSelectableSet.Contains(selectable) ||
                guidePhaseAllowedSelectableSet.Contains(selectable);
        }
    }

    private void RestoreGuideSelectableState()
    {
        foreach (KeyValuePair<Selectable, bool> entry in guideSelectableStates)
        {
            if (entry.Key != null)
            {
                entry.Key.interactable = entry.Value;
            }
        }

        guideSelectableStates.Clear();
        guideAllowedSelectableSet.Clear();
        guidePhaseAllowedSelectableSet.Clear();
    }

    private void ReconcileGuideCardAccess()
    {
        if (!guideSequenceActive ||
            !guideScopeActive ||
            cardManager == null ||
            cardManager.handUIContainer == null ||
            cardManager.IsDealingCards ||
            cardManager.IsCardActionInProgress)
        {
            return;
        }

        List<CardUI> views = GetGuideCardViews();
        guideCardView = guideBehaviorRunning &&
                        guideCurrentBehavior != null &&
                        guideCurrentBehavior.Mode == GuideBehaviorMode.UseCard
            ? ResolveGuideCardView(guideCurrentBehavior.CardTarget, views)
            : null;

        foreach (CardUI view in views)
        {
            if (view == null || guideCardViewStates.ContainsKey(view))
            {
                continue;
            }

            CanvasGroup canvasGroup = view.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = view.gameObject.AddComponent<CanvasGroup>();
            }

            guideCardViewStates[view] = new GuideCardViewState
            {
                Card = view,
                CanvasGroup = canvasGroup,
                CardEnabled = view.enabled,
                BlocksRaycasts = canvasGroup.blocksRaycasts,
                Interactable = canvasGroup.interactable,
                SiblingIndex = view.transform.GetSiblingIndex(),
                Parent = view.transform.parent
            };
        }

        List<CardUI> detachedCards = null;
        foreach (KeyValuePair<CardUI, GuideCardViewState> entry in guideCardViewStates)
        {
            GuideCardViewState state = entry.Value;
            if (state.Card == null)
            {
                continue;
            }

            // Discard and draw animations temporarily reparent cards. Once a
            // card leaves its tracked hand parent, animation code owns its
            // transform, CanvasGroup and raycast state.
            if (state.Card.transform.parent != state.Parent)
            {
                detachedCards ??= new List<CardUI>();
                detachedCards.Add(state.Card);
                continue;
            }

            bool allowed = state.Card == guideCardView;
            if (state.Card.enabled && !allowed)
            {
                // A disabled CardUI no longer receives OnPointerExit, so clear
                // any active hover displacement before blocking interaction.
                state.Card.ResetToOriginalState();
            }

            state.Card.enabled = allowed;
            state.CanvasGroup.blocksRaycasts = true;
            state.CanvasGroup.interactable = allowed;
        }

        if (detachedCards != null)
        {
            foreach (CardUI detachedCard in detachedCards)
            {
                guideCardViewStates.Remove(detachedCard);
            }
        }

        if (guideCardView != null &&
            guideCardView.transform.parent == cardManager.handUIContainer)
        {
            guideCardView.transform.SetAsLastSibling();
        }
    }

    private List<CardUI> GetGuideCardViews()
    {
        List<CardUI> views = new List<CardUI>();
        if (cardManager == null || cardManager.handUIContainer == null)
        {
            return views;
        }

        foreach (Transform child in cardManager.handUIContainer)
        {
            CardUI view = child.GetComponent<CardUI>();
            if (view != null)
            {
                views.Add(view);
            }
        }

        return views;
    }

    private CardUI ResolveGuideCardView(GuideCardTarget target, List<CardUI> views)
    {
        if (target == null || views == null || views.Count == 0)
        {
            return null;
        }

        int matchedOccurrence = 0;
        if (cardManager != null && cardManager.hand != null)
        {
            foreach (CardData handCard in cardManager.hand)
            {
                if (!target.Matches(handCard))
                {
                    continue;
                }

                if (matchedOccurrence != target.Occurrence)
                {
                    matchedOccurrence++;
                    continue;
                }

                foreach (CardUI view in views)
                {
                    if (view != null && view.CurrentCardData == handCard)
                    {
                        return view;
                    }
                }

                break;
            }
        }

        matchedOccurrence = 0;
        foreach (CardUI view in views)
        {
            if (view == null || !target.Matches(view.CurrentCardData))
            {
                continue;
            }

            if (matchedOccurrence == target.Occurrence)
            {
                return view;
            }

            matchedOccurrence++;
        }

        return null;
    }

    private void ClearGuideCardAccess()
    {
        foreach (KeyValuePair<CardUI, GuideCardViewState> entry in guideCardViewStates)
        {
            GuideCardViewState state = entry.Value;
            if (state.Card == null)
            {
                continue;
            }

            if (state.Card.transform.parent != state.Parent)
            {
                continue;
            }

            state.Card.enabled = state.CardEnabled;

            if (state.CanvasGroup != null)
            {
                state.CanvasGroup.blocksRaycasts = state.BlocksRaycasts;
                state.CanvasGroup.interactable = state.Interactable;
            }

            if (state.Parent != null && state.Parent.childCount > 0)
            {
                state.Card.transform.SetSiblingIndex(
                    Mathf.Clamp(state.SiblingIndex, 0, state.Parent.childCount - 1));
            }
        }

        guideCardViewStates.Clear();
        guideCardView = null;

        if (HandCardArcLayout.Instance != null)
        {
            HandCardArcLayout.Instance.RefreshLayout();
        }
    }

    private void EndGuideScope()
    {
        if (!guideScopeActive)
        {
            ClearGuideCardAccess();
            return;
        }

        guideScopeActive = false;

        ClearGuideCardAccess();
        RestoreGuideInputState();
        RestoreGuideSelectableState();

        GridHoverController hoverController = GridHoverController.Instance;
        if (hoverController != null)
        {
            hoverController.ClearContext();
            hoverController.ForceRestoreHover();
        }

        if (guideCellColliderObject != null)
        {
            guideCellColliderObject.SetActive(false);
            Destroy(guideCellColliderObject);
            guideCellColliderObject = null;
        }

        if (gridManager != null && guideOriginalGridCellLayer >= 0)
        {
            gridManager.cellLayer = guideOriginalGridCellLayer;
        }

        RestoreGuideLayerCollisionState();
        Physics.SyncTransforms();

        guideOriginalGridCellLayer = -1;
        guideFocusedCell = null;
        guideCardDragGridUnlocked = false;
        RestorePlayerOrientationAfterPureText();
    }
}
