using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public enum GuideTurnRequirement
{
    [InspectorName("不限回合")]
    Any,

    [InspectorName("仅玩家回合")]
    PlayerTurn,

    [InspectorName("仅敌方回合")]
    EnemyTurn
}

[Serializable]
public sealed class GuideTextStep
{
    [Header("显示内容")]
    [Tooltip("该步骤显示的 UI。留空时继续使用 Stage 的 UITarget。")]
    [FormerlySerializedAs("stepRoot")]
    [SerializeField] private GameObject stepUI;

    [Tooltip("Stage 配置了文本组件时，该步骤显示的文字。")]
    [SerializeField, TextArea(2, 8)] private string text;

    [Header("推进方式")]
    [Tooltip("鼠标左键点击任意位置时切换到下一步。最后一步点击后隐藏整个 Stage。")]
    [SerializeField] private bool advanceOnPointerClick = true;

    [Tooltip("大于 0 时，等待该秒数后自动进入下一步。为 0 时不自动推进。")]
    [SerializeField, Min(0f)] private float autoAdvanceDelay;

    [Header("触发延时")]
    [Tooltip("Stage 激活或切换到该步骤后，延迟多少秒再显示该步骤。")]
    [SerializeField, Min(0f)] private float triggerDelay;

    [Header("回合限制")]
    [Tooltip("进入或自动切换到该步骤前，TurnManager 必须处于对应回合。")]
    [SerializeField] private GuideTurnRequirement turnRequirement;

    public GameObject StepUI => stepUI;
    public string Text => text;
    public bool AdvanceOnPointerClick => advanceOnPointerClick;
    public float AutoAdvanceDelay => autoAdvanceDelay;
    public float TriggerDelay => Mathf.Max(0f, triggerDelay);
    public GuideTurnRequirement TurnRequirement => turnRequirement;
}

[Serializable]
public sealed class GuideUIStage
{
    [Header("基础信息")]
    [Tooltip("用于 Inspector 中识别该 UI Stage 的名称。")]
    [SerializeField] private string stageName;

    [Header("外部触发")]
    [Tooltip("外部触发节点使用该标识直接显示本 Stage。留空时只由 Show Phase 驱动。")]
    [SerializeField] private string externalTriggerId;

    [Header("显示的UI目标")]
    [Tooltip("该 Stage 直接控制显示的 UI 目标。")]
    [FormerlySerializedAs("root")]
    [SerializeField] private GameObject uiTarget;

    [Header("显示时机")]
    [FormerlySerializedAs("phase")]
    [Tooltip("当前引导行为进入该阶段时，显示对应的 UI。")]
    [SerializeField] private GuideBehaviorPhase showPhase;

    [Header("隐藏时机")]
    [Tooltip("勾选后，该 UI 显示后不会自动隐藏，也不会阻塞 Guide 进入下一步。")]
    [SerializeField] private bool dontHide;
    [InspectorName("战斗胜利时隐藏")]
    [Tooltip("确认本场战斗胜利时隐藏此阶段的 UI。勾选 Dont Hide 时也生效。")]
    [SerializeField] private bool hideOnVictory;
    [Tooltip("选择朝向时暂时隐藏，取消时恢复。一旦开始手动移动，本次提示即结束。适用于不含文本步骤的常驻 UI。")]
    [SerializeField] private bool hideWhileSelectingFacing;
    [Tooltip("鼠标左键在屏幕任意位置按下时隐藏该 UI。")]
    [SerializeField] private bool hideOnAnyPointerClick;
    [Tooltip("当前引导行为进入这些阶段时，隐藏该 UI。可以配置多个隐藏触发阶段。")]
    [SerializeField] private List<GuideBehaviorPhase> hidePhases =
        new List<GuideBehaviorPhase>();

    [Header("对话判断")]
    [Tooltip("标记为纯文本界面。该 UI 可见期间阻止卡牌、格子和场景操作。")]
    [FormerlySerializedAs("isPureDialogue")]
    [SerializeField] private bool isPureText;
    [Tooltip("文本组件。配置 Steps 后，每一步会写入对应文本。")]
    [SerializeField] private TMP_Text sequenceText;

    [Header("纯文本类分步信息")]
    [Tooltip("按顺序切换的文本内容。")]
    [FormerlySerializedAs("steps")]
    [SerializeField] private List<GuideTextStep> textSteps =
        new List<GuideTextStep>();

    public GuideBehaviorPhase ShowPhase => showPhase;
    public string StageName => stageName;
    public string ExternalTriggerId => externalTriggerId;
    public bool DontHide => dontHide;
    public bool HideOnVictory => hideOnVictory;
    public bool HideWhileSelectingFacing => dontHide && hideWhileSelectingFacing;
    public IReadOnlyList<GuideBehaviorPhase> HidePhases => hidePhases;
    public bool HideOnAnyPointerClick => hideOnAnyPointerClick;
    public GameObject UITarget => uiTarget;
    public TMP_Text SequenceText => sequenceText;
    public IReadOnlyList<GuideTextStep> TextSteps => textSteps;
    public bool IsPureText => isPureText;

    public bool ShouldHideOn(GuideBehaviorPhase phase)
    {
        if (dontHide || hidePhases == null)
        {
            return false;
        }

        foreach (GuideBehaviorPhase hidePhase in hidePhases)
        {
            if (hidePhase == phase)
            {
                return true;
            }
        }

        return false;
    }
}

[Serializable]
public sealed class GuideUIBinding
{
    [Header("基础信息")]
    [Tooltip("用于 Inspector 中识别该行为绑定的名称。")]
    [SerializeField] private string bindingName;

    [Header("行为绑定")]
    [Tooltip("对应 GuideManager 行为列表中的序号，从 1 开始。第二个行为填写 2。")]
    [SerializeField, Min(1)] private int guideBehaviorNumber = 1;

    [Tooltip("可选。填写后优先按行为名称匹配，行为重新排序时仍可保持绑定。")]
    [SerializeField] private string guideBehaviorName;

    [Header("播放方式")]
    [Tooltip("按 Stage 列表顺序播放。dontHide Stage 显示后保留并继续；含文本步骤的 Stage 完成后继续。")]
    [SerializeField] private bool showStagesSequentially;

    [Header("界面配置")]
    [Tooltip("该引导行为包含的所有 Stage。")]
    [FormerlySerializedAs("stages")]
    [SerializeField] private List<GuideUIStage> uiStages =
        new List<GuideUIStage>();

    public int BehaviorIndex => Mathf.Max(0, guideBehaviorNumber - 1);
    public string BindingName => bindingName;
    public string BehaviorName => guideBehaviorName;
    public bool ShowStagesSequentially => showStagesSequentially;
    public IReadOnlyList<GuideUIStage> UIStages => uiStages;

    public bool Matches(GuidePhaseContext context)
    {
        if (context.Behavior == null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(guideBehaviorName))
        {
            return string.Equals(
                context.Behavior.BehaviorName,
                guideBehaviorName,
                StringComparison.Ordinal);
        }

        return context.BehaviorIndex == BehaviorIndex;
    }
}

/// <summary>
/// 仅负责引导界面显示与隐藏。每个 Stage 独立绑定一个 UI，
/// 并根据显示阶段和隐藏阶段直接控制该 UI 的状态。
/// </summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class GuideUIManger : MonoBehaviour
{
    private const float PendingHideFallbackDelay = 0.25f;

    private sealed class ActiveGuideStage
    {
        public GuideUIBinding Binding;
        public GuideUIStage Stage;
        public int BehaviorIndex;
        public int ShownFrame;
        public int CurrentStepIndex = -1;
        public int StepShownFrame = -1;
        public float AutoAdvanceTime = -1f;
        public int PendingStepIndex = -1;
        public float PendingStepTriggerTime = -1f;
        public bool PendingHide;
        public float PendingHideDeadline;
        public GameObject CurrentStepUI;
    }

    private sealed class SequentialGuideStagePlayback
    {
        public GuideUIBinding Binding;
        public GuideBehaviorPhase Phase;
        public int BehaviorIndex;
        public int NextStageIndex;
        public ActiveGuideStage BlockingStage;
    }

    public static GuideUIManger Instance { get; private set; }

    [Header("引导引用")]
    [Tooltip("引导行为与输入权限管理器。留空时自动查找。")]
    [SerializeField] private GuideManager guideManager;
    [Tooltip("用于检测手动移动开始，结束对应的移动提示。")]
    [SerializeField] private PlayerMoveController playerMoveController;

    [Header("引导界面行为绑定")]
    [Tooltip("每个引导行为对应的 Stage 集合，与 GuideManager 行为列表分离维护。")]
    [SerializeField] private List<GuideUIBinding> guideUIBindings =
        new List<GuideUIBinding>();

    private readonly List<ActiveGuideStage> activeGuideStages =
        new List<ActiveGuideStage>();
    private SequentialGuideStagePlayback sequentialGuideStagePlayback;
    private BattleConditionManager battle;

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

    private void OnEnable()
    {
        battle = BattleConditionManager.Instance;
        if (battle != null)
        {
            battle.BattleWon += HideVictoryStages;
            if (battle.HasWon) HideVictoryStages();
        }
        BindGuideManager();
    }

    private void HideVictoryStages()
    {
        for (int i = activeGuideStages.Count - 1; i >= 0; i--)
        {
            ActiveGuideStage active = activeGuideStages[i];
            if (active?.Stage == null || !active.Stage.HideOnVictory) continue;

            if (sequentialGuideStagePlayback?.BlockingStage == active)
                sequentialGuideStagePlayback = null;
            HideStageAt(i);
        }
    }

    private void Start()
    {
        BindGuideManager();
        PrewarmStageEffects();
        ApplyCurrentGuidePhase();
    }

    private void Update()
    {
        if (GameSettingsManager.InputBlocked) return;
        if (activeGuideStages.Count == 0)
        {
            return;
        }

        bool pointerPressed =
            Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame;

        for (int index = activeGuideStages.Count - 1; index >= 0; index--)
        {
            if (index >= activeGuideStages.Count)
            {
                continue;
            }

            ActiveGuideStage activeStage = activeGuideStages[index];
            if (activeStage == null || activeStage.Stage == null)
            {
                continue;
            }

            if (activeStage.PendingHide)
            {
                if (Time.unscaledTime >= activeStage.PendingHideDeadline)
                {
                    int behaviorIndex = activeStage.BehaviorIndex;
                    HideStageAt(index);
                    NotifyVisibilityForBehavior(behaviorIndex);
                }

                continue;
            }

            if (activeStage.CurrentStepIndex >= 0)
            {
                UpdateActiveStep(index, pointerPressed);
                continue;
            }

            if (HasTextSteps(activeStage))
            {
                TryActivatePendingTextStage(index);
                continue;
            }

            if (activeStage.Stage.HideWhileSelectingFacing)
            {
                // 确认和取消都会关闭朝向按钮，先判断是否已开始移动。
                if (playerMoveController != null && playerMoveController.IsManualMoveInProgress)
                {
                    HideStageAt(index);
                    continue;
                }

                var orientation = PlayerOrientationController.Instance;
                bool visible = orientation == null || !orientation.ButtonsVisible;
                GameObject target = activeStage.Stage.UITarget;
                if (target != null && target.activeSelf != visible)
                {
                    target.SetActive(visible);
                }
                continue;
            }

            if (pointerPressed &&
                !activeStage.Stage.DontHide &&
                activeStage.Stage.HideOnAnyPointerClick &&
                activeStage.ShownFrame < Time.frameCount)
            {
                HideStageAtAndNotify(index);
            }
        }
    }

    private void OnDisable()
    {
        if (battle != null) battle.BattleWon -= HideVictoryStages;
        UnbindGuideManager();
        HideAllStages();
    }

    private void OnDestroy()
    {
        UnbindGuideManager();
        HideAllStages();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void ResolveGuideReferences()
    {
        if (guideManager == null)
        {
            guideManager = GuideManager.Instance;
        }

        if (guideManager == null)
        {
            guideManager = FindFirstObjectByType<GuideManager>();
        }
    }

    private void PrewarmStageEffects()
    {
        if (guideUIBindings == null)
        {
            return;
        }

        foreach (GuideUIBinding binding in guideUIBindings)
        {
            if (binding?.UIStages == null)
            {
                continue;
            }

            foreach (GuideUIStage stage in binding.UIStages)
            {
                if (stage?.UITarget == null)
                {
                    continue;
                }

                GuideCircleCutout[] cutouts =
                    stage.UITarget.GetComponentsInChildren<GuideCircleCutout>(true);
                foreach (GuideCircleCutout cutout in cutouts)
                {
                    cutout.Prewarm();
                }
            }
        }
    }

    private void BindGuideManager()
    {
        ResolveGuideReferences();
        if (guideManager == null)
        {
            return;
        }

        guideManager.GuidePhaseChanged -= HandleGuidePhaseChanged;
        guideManager.GuidePhaseChanged += HandleGuidePhaseChanged;
        guideManager.GuideCompleted -= HandleGuideCompleted;
        guideManager.GuideCompleted += HandleGuideCompleted;
    }

    private void UnbindGuideManager()
    {
        if (guideManager == null)
        {
            return;
        }

        guideManager.GuidePhaseChanged -= HandleGuidePhaseChanged;
        guideManager.GuideCompleted -= HandleGuideCompleted;
    }

    private void ApplyCurrentGuidePhase()
    {
        if (guideManager == null || !guideManager.IsGuideActive)
        {
            HideAllStages();
            return;
        }

        HandleGuidePhaseChanged(guideManager.CurrentGuidePhaseContext);
    }

    internal void RestoreUnlockedUI(IReadOnlyList<GuideBehavior> behaviors, int completed)
    {
        // Restore persistent controls only. The current step still waits for its trigger.
        for (int i = 0; i < completed && i < behaviors.Count; i++)
        {
            var context = new GuidePhaseContext(behaviors[i], i, GuideBehaviorPhase.Completed, null, null);
            var binding = ResolveGuideUIBinding(context);
            if (binding?.UIStages == null) continue;

            foreach (var stage in binding.UIStages)
            {
                if (stage?.UITarget == null || !stage.DontHide || stage.HideWhileSelectingFacing ||
                    stage.IsPureText || HasTextSteps(stage) || !string.IsNullOrEmpty(stage.ExternalTriggerId) ||
                    IsStageActive(binding, stage))
                    continue;

                ShowStage(binding, stage, i);
            }
        }
    }

    private void HandleGuidePhaseChanged(GuidePhaseContext context)
    {
        if (guideManager == null ||
            context.Phase == GuideBehaviorPhase.None)
        {
            HideAllStages();
            return;
        }

        GuideUIBinding binding = ResolveGuideUIBinding(context);
        if (binding == null)
        {
            return;
        }

        HideStagesForPhase(binding, context.Phase);
        ShowStagesForPhase(binding, context.Phase, context.BehaviorIndex);
        NotifyVisibilityForBehavior(context.BehaviorIndex);
    }

    private void HideStagesForPhase(
        GuideUIBinding binding,
        GuideBehaviorPhase phase)
    {
        for (int index = activeGuideStages.Count - 1; index >= 0; index--)
        {
            ActiveGuideStage activeStage = activeGuideStages[index];
            if (activeStage == null ||
                activeStage.Binding != binding ||
                !activeStage.Stage.ShouldHideOn(phase))
            {
                continue;
            }

            HideStageAt(index);
        }
    }

    private void ShowStagesForPhase(
        GuideUIBinding binding,
        GuideBehaviorPhase phase,
        int behaviorIndex)
    {
        if (binding.UIStages == null)
        {
            return;
        }

        if (sequentialGuideStagePlayback != null &&
            (!binding.ShowStagesSequentially ||
             sequentialGuideStagePlayback.Binding != binding ||
             sequentialGuideStagePlayback.Phase != phase ||
             sequentialGuideStagePlayback.BehaviorIndex != behaviorIndex))
        {
            sequentialGuideStagePlayback = null;
        }

        if (binding.ShowStagesSequentially)
        {
            ShowSequentialStagesForPhase(
                binding,
                phase,
                behaviorIndex);
            return;
        }

        foreach (GuideUIStage stage in binding.UIStages)
        {
            if (stage == null ||
                stage.UITarget == null ||
                stage.ShowPhase != phase ||
                IsStageActive(binding, stage))
            {
                continue;
            }

            ShowStage(binding, stage, behaviorIndex);
        }
    }

    private void ShowSequentialStagesForPhase(
        GuideUIBinding binding,
        GuideBehaviorPhase phase,
        int behaviorIndex)
    {
        if (sequentialGuideStagePlayback == null ||
            sequentialGuideStagePlayback.Binding != binding ||
            sequentialGuideStagePlayback.Phase != phase ||
            sequentialGuideStagePlayback.BehaviorIndex != behaviorIndex)
        {
            sequentialGuideStagePlayback =
                new SequentialGuideStagePlayback
                {
                    Binding = binding,
                    Phase = phase,
                    BehaviorIndex = behaviorIndex
                };
        }

        AdvanceSequentialStagePlayback();
    }

    private void AdvanceSequentialStagePlayback()
    {
        while (sequentialGuideStagePlayback != null &&
               sequentialGuideStagePlayback.BlockingStage == null)
        {
            GuideUIBinding binding =
                sequentialGuideStagePlayback.Binding;
            if (binding?.UIStages == null)
            {
                return;
            }

            while (sequentialGuideStagePlayback.NextStageIndex <
                   binding.UIStages.Count)
            {
                int stageIndex =
                    sequentialGuideStagePlayback.NextStageIndex++;
                GuideUIStage stage = binding.UIStages[stageIndex];
                if (stage == null ||
                    stage.UITarget == null ||
                    stage.ShowPhase !=
                    sequentialGuideStagePlayback.Phase)
                {
                    continue;
                }

                ActiveGuideStage activeStage =
                    FindActiveGuideStage(binding, stage);
                if (activeStage == null)
                {
                    ShowStage(
                        binding,
                        stage,
                        sequentialGuideStagePlayback.BehaviorIndex);
                    activeStage = FindActiveGuideStage(binding, stage);
                }

                if (activeStage == null)
                {
                    return;
                }

                if (SequentialStageRequiresCompletion(stage))
                {
                    sequentialGuideStagePlayback.BlockingStage =
                        activeStage;
                    return;
                }
            }

            sequentialGuideStagePlayback.BlockingStage = null;
            return;
        }
    }

    private void CompleteSequentialBlockingStage(
        ActiveGuideStage activeStage)
    {
        if (sequentialGuideStagePlayback == null ||
            sequentialGuideStagePlayback.BlockingStage != activeStage)
        {
            return;
        }

        sequentialGuideStagePlayback.BlockingStage = null;
        AdvanceSequentialStagePlayback();
    }

    private static bool SequentialStageRequiresCompletion(
        GuideUIStage stage)
    {
        return stage != null &&
               (!stage.DontHide || HasTextSteps(stage));
    }

    private ActiveGuideStage FindActiveGuideStage(
        GuideUIBinding binding,
        GuideUIStage stage)
    {
        foreach (ActiveGuideStage activeStage in activeGuideStages)
        {
            if (activeStage != null &&
                activeStage.Binding == binding &&
                activeStage.Stage == stage)
            {
                return activeStage;
            }
        }

        return null;
    }

    private bool IsStageActive(
        GuideUIBinding binding,
        GuideUIStage stage)
    {
        return FindActiveGuideStage(binding, stage) != null;
    }

    private bool ShowStage(
        GuideUIBinding binding,
        GuideUIStage stage,
        int behaviorIndex)
    {
        if (stage.HideOnVictory && battle != null && battle.HasWon) return false;

        bool hasTextSteps =
            stage.TextSteps != null &&
            stage.TextSteps.Count > 0;

        // Keep the stage queued but hidden until step zero becomes eligible.
        // Never skip it and begin the sequence from a later step.
        activeGuideStages.Add(new ActiveGuideStage
        {
            Binding = binding,
            Stage = stage,
            BehaviorIndex = behaviorIndex,
            ShownFrame = Time.frameCount
        });

        ActiveGuideStage activeStage =
            activeGuideStages[activeGuideStages.Count - 1];
        bool canShowStage = !hasTextSteps ||
                            TryTriggerStep(activeStage, 0);

        stage.UITarget.SetActive(canShowStage);
        if (canShowStage)
        {
            FlushPendingStages(stage.UITarget);
        }

        return true;
    }

    private void FlushPendingStages(GameObject nextUITarget)
    {
        for (int index = activeGuideStages.Count - 1; index >= 0; index--)
        {
            ActiveGuideStage activeStage = activeGuideStages[index];
            if (activeStage == null || !activeStage.PendingHide)
            {
                continue;
            }

            if (activeStage.Stage != null &&
                activeStage.Stage.UITarget == nextUITarget)
            {
                activeGuideStages.RemoveAt(index);
                continue;
            }

            HideStageAt(index);
        }
    }

    private void UpdateActiveStep(
        int activeStageIndex,
        bool pointerPressed)
    {
        ActiveGuideStage activeStage = activeGuideStages[activeStageIndex];
        GuideTextStep step = GetCurrentStep(activeStage);
        if (step == null)
        {
            if (activeStage.Stage.DontHide)
            {
                CompleteSequentialBlockingStage(activeStage);
            }
            else
            {
                HideStageAtAndNotify(activeStageIndex);
            }

            return;
        }

        if (!IsTurnRequirementMet(step.TurnRequirement))
        {
            AdvanceToEligibleStepOrHide(activeStageIndex);
            return;
        }

        bool autoAdvance =
            activeStage.AutoAdvanceTime >= 0f &&
            Time.unscaledTime >= activeStage.AutoAdvanceTime;
        bool clickAdvance =
            pointerPressed &&
            activeStage.StepShownFrame < Time.frameCount &&
            step.AdvanceOnPointerClick;

        if (autoAdvance || clickAdvance)
        {
            AdvanceActiveStep(activeStageIndex);
        }
    }

    private GuideTextStep GetCurrentStep(
        ActiveGuideStage activeStage)
    {
        if (activeStage == null ||
            activeStage.Stage == null ||
            activeStage.Stage.TextSteps == null ||
            activeStage.CurrentStepIndex < 0 ||
            activeStage.CurrentStepIndex >= activeStage.Stage.TextSteps.Count)
        {
            return null;
        }

        return activeStage.Stage.TextSteps[activeStage.CurrentStepIndex];
    }

    private bool TryTriggerStep(
        ActiveGuideStage activeStage,
        int stepIndex)
    {
        if (activeStage == null ||
            activeStage.Stage == null ||
            activeStage.Stage.TextSteps == null ||
            stepIndex < 0 ||
            stepIndex >= activeStage.Stage.TextSteps.Count)
        {
            return false;
        }

        GuideTextStep step = activeStage.Stage.TextSteps[stepIndex];
        if (step == null ||
            !IsTurnRequirementMet(step.TurnRequirement))
        {
            if (activeStage.PendingStepIndex == stepIndex)
            {
                activeStage.PendingStepIndex = -1;
                activeStage.PendingStepTriggerTime = -1f;
            }

            return false;
        }

        if (step.TriggerDelay > 0f)
        {
            if (activeStage.PendingStepIndex != stepIndex)
            {
                activeStage.PendingStepIndex = stepIndex;
                activeStage.PendingStepTriggerTime =
                    Time.unscaledTime + step.TriggerDelay;
            }

            if (Time.unscaledTime <
                activeStage.PendingStepTriggerTime)
            {
                return false;
            }
        }

        activeStage.PendingStepIndex = -1;
        activeStage.PendingStepTriggerTime = -1f;
        ShowStepAt(activeStage, stepIndex);
        return true;
    }

    private void ShowStepAt(
        ActiveGuideStage activeStage,
        int stepIndex)
    {
        if (activeStage == null ||
            activeStage.Stage == null ||
            activeStage.Stage.TextSteps == null ||
            stepIndex < 0 ||
            stepIndex >= activeStage.Stage.TextSteps.Count)
        {
            return;
        }

        foreach (GuideTextStep textStep in activeStage.Stage.TextSteps)
        {
            if (textStep?.StepUI == null ||
                textStep.StepUI == activeStage.Stage.UITarget)
            {
                continue;
            }

            textStep.StepUI.SetActive(false);
        }

        GuideTextStep step = activeStage.Stage.TextSteps[stepIndex];
        activeStage.CurrentStepIndex = stepIndex;
        activeStage.StepShownFrame = Time.frameCount;
        activeStage.CurrentStepUI = step.StepUI;
        activeStage.PendingStepIndex = -1;
        activeStage.PendingStepTriggerTime = -1f;
        activeStage.AutoAdvanceTime = step.AutoAdvanceDelay > 0f
            ? Time.unscaledTime + step.AutoAdvanceDelay
            : -1f;

        if (activeStage.CurrentStepUI != null &&
            activeStage.CurrentStepUI != activeStage.Stage.UITarget)
        {
            activeStage.CurrentStepUI.SetActive(true);
        }

        if (activeStage.Stage.SequenceText != null)
        {
            activeStage.Stage.SequenceText.text = step.Text;
        }
    }

    private void AdvanceActiveStep(int activeStageIndex)
    {
        ActiveGuideStage activeStage = activeGuideStages[activeStageIndex];
        int nextStepIndex = activeStage.CurrentStepIndex + 1;

        if (activeStage.Stage.TextSteps != null &&
            nextStepIndex < activeStage.Stage.TextSteps.Count)
        {
            GuideTextStep nextStep =
                activeStage.Stage.TextSteps[nextStepIndex];
            if (nextStep == null ||
                !IsTurnRequirementMet(nextStep.TurnRequirement))
            {
                return;
            }

            TryTriggerStep(activeStage, nextStepIndex);
            return;
        }

        if (activeStage.Stage.DontHide)
        {
            activeStage.AutoAdvanceTime = -1f;
            CompleteSequentialBlockingStage(activeStage);
            return;
        }

        HideStageAtAndNotify(activeStageIndex);
    }

    private void AdvanceToEligibleStepOrHide(int activeStageIndex)
    {
        ActiveGuideStage activeStage = activeGuideStages[activeStageIndex];
        if (activeStage == null ||
            activeStage.Stage == null ||
            activeStage.Stage.TextSteps == null)
        {
            return;
        }

        int nextEligibleStepIndex = FindEligibleStepIndex(
            activeStage.Stage,
            activeStage.CurrentStepIndex + 1);
        if (nextEligibleStepIndex >= 0)
        {
            TryTriggerStep(activeStage, nextEligibleStepIndex);
            return;
        }

        if (!activeStage.Stage.DontHide)
        {
            HideStageAtAndNotify(activeStageIndex);
            return;
        }

        CompleteSequentialBlockingStage(activeStage);
    }

    private void TryActivatePendingTextStage(int activeStageIndex)
    {
        ActiveGuideStage activeStage = activeGuideStages[activeStageIndex];
        if (!HasTextSteps(activeStage))
        {
            return;
        }

        GuideTextStep initialStep = activeStage.Stage.TextSteps[0];
        if (initialStep == null ||
            !IsTurnRequirementMet(initialStep.TurnRequirement))
        {
            return;
        }

        if (!TryTriggerStep(activeStage, 0))
        {
            return;
        }

        activeStage.Stage.UITarget.SetActive(true);
        FlushPendingStages(activeStage.Stage.UITarget);
    }

    private static bool HasTextSteps(ActiveGuideStage activeStage)
    {
        return activeStage != null &&
               HasTextSteps(activeStage.Stage);
    }

    private static bool HasTextSteps(GuideUIStage stage)
    {
        return stage != null &&
               stage.TextSteps != null &&
               stage.TextSteps.Count > 0;
    }

    private static int FindEligibleStepIndex(
        GuideUIStage stage,
        int startIndex)
    {
        if (stage == null ||
            stage.TextSteps == null)
        {
            return -1;
        }

        int firstIndex = Mathf.Max(0, startIndex);
        for (int index = firstIndex;
             index < stage.TextSteps.Count;
             index++)
        {
            GuideTextStep step = stage.TextSteps[index];
            if (step != null &&
                IsTurnRequirementMet(step.TurnRequirement))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsTurnRequirementMet(
        GuideTurnRequirement requirement)
    {
        if (requirement == GuideTurnRequirement.Any)
        {
            return true;
        }

        TurnManager turnManager = TurnManager.Instance;
        if (turnManager == null)
        {
            return false;
        }

        return requirement switch
        {
            GuideTurnRequirement.PlayerTurn => turnManager.IsPlayerTurn,
            GuideTurnRequirement.EnemyTurn => turnManager.IsEnemyTurn,
            _ => false
        };
    }

    private void HideStageAt(int index)
    {
        ActiveGuideStage activeStage = activeGuideStages[index];
        activeGuideStages.RemoveAt(index);

        if (activeStage == null || activeStage.Stage == null)
        {
            return;
        }

        if (activeStage.CurrentStepUI != null &&
            activeStage.CurrentStepUI != activeStage.Stage.UITarget)
        {
            activeStage.CurrentStepUI.SetActive(false);
        }

        if (activeStage.Stage.UITarget != null)
        {
            activeStage.Stage.UITarget.SetActive(false);
        }
    }

    private void HideStageAtAndNotify(int index)
    {
        ActiveGuideStage activeStage = activeGuideStages[index];
        int behaviorIndex = activeStage != null
            ? activeStage.BehaviorIndex
            : -1;
        bool wasPreActionStage =
            activeStage != null &&
            activeStage.Stage != null &&
            activeStage.Stage.ShowPhase == GuideBehaviorPhase.PreAction;

        if (activeStage.Stage != null && activeStage.Stage.DontHide)
        {
            return;
        }

        activeStage.PendingHide = true;
        activeStage.PendingHideDeadline =
            Time.unscaledTime + PendingHideFallbackDelay;
        CompleteSequentialBlockingStage(activeStage);

        if (behaviorIndex < 0)
        {
            return;
        }

        NotifyVisibilityForBehavior(behaviorIndex);

        if (wasPreActionStage && guideManager != null)
        {
            guideManager.NotifyGuidePreActionUIFinished(behaviorIndex);
        }
    }

    private void HideAllStages()
    {
        sequentialGuideStagePlayback = null;
        HashSet<int> affectedBehaviors = new HashSet<int>();

        for (int index = activeGuideStages.Count - 1; index >= 0; index--)
        {
            ActiveGuideStage activeStage = activeGuideStages[index];
            if (activeStage == null ||
                activeStage.Stage == null ||
                activeStage.Stage.DontHide)
            {
                continue;
            }

            affectedBehaviors.Add(activeStage.BehaviorIndex);
            HideStageAt(index);
        }

        foreach (int behaviorIndex in affectedBehaviors)
        {
            NotifyVisibilityForBehavior(behaviorIndex);
        }
    }

    public bool HasVisibleStagesForBehavior(int behaviorIndex)
    {
        foreach (ActiveGuideStage activeStage in activeGuideStages)
        {
            if (activeStage != null &&
                activeStage.Stage != null &&
                !activeStage.PendingHide &&
                !activeStage.Stage.DontHide &&
                activeStage.BehaviorIndex == behaviorIndex)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasVisibleStageForPhase(
        int behaviorIndex,
        GuideBehaviorPhase phase)
    {
        foreach (ActiveGuideStage activeStage in activeGuideStages)
        {
            if (activeStage != null &&
                activeStage.Stage != null &&
                !activeStage.PendingHide &&
                !activeStage.Stage.DontHide &&
                activeStage.BehaviorIndex == behaviorIndex &&
                activeStage.Stage.ShowPhase == phase)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasVisiblePureTextStageForBehavior(int behaviorIndex)
    {
        foreach (ActiveGuideStage activeStage in activeGuideStages)
        {
            if (activeStage != null &&
                activeStage.Stage != null &&
                !activeStage.PendingHide &&
                activeStage.Stage.IsPureText &&
                !activeStage.Stage.DontHide &&
                activeStage.BehaviorIndex == behaviorIndex)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasStageForPhase(
        GuideBehavior behavior,
        int behaviorIndex,
        GuideBehaviorPhase phase)
    {
        return HasStageForPhaseInternal(
            behavior,
            behaviorIndex,
            phase,
            requireBlocking: false);
    }

    public bool HasBlockingStageForPhase(
        GuideBehavior behavior,
        int behaviorIndex,
        GuideBehaviorPhase phase)
    {
        return HasStageForPhaseInternal(
            behavior,
            behaviorIndex,
            phase,
            requireBlocking: true);
    }

    private bool HasStageForPhaseInternal(
        GuideBehavior behavior,
        int behaviorIndex,
        GuideBehaviorPhase phase,
        bool requireBlocking)
    {
        if (behavior == null)
        {
            return false;
        }

        GuidePhaseContext context = new GuidePhaseContext(
            behavior,
            behaviorIndex,
            phase,
            null,
            null);
        GuideUIBinding binding = ResolveGuideUIBinding(context);
        if (binding == null ||
            binding.UIStages == null)
        {
            return false;
        }

        foreach (GuideUIStage stage in binding.UIStages)
        {
            if (stage != null &&
                stage.UITarget != null &&
                stage.ShowPhase == phase &&
                (!requireBlocking || !stage.DontHide))
            {
                return true;
            }
        }

        return false;
    }

    public bool HasPureTextStageForPhase(
        GuideBehavior behavior,
        int behaviorIndex,
        GuideBehaviorPhase phase)
    {
        if (behavior == null)
        {
            return false;
        }

        GuidePhaseContext context = new GuidePhaseContext(
            behavior,
            behaviorIndex,
            phase,
            null,
            null);
        GuideUIBinding binding = ResolveGuideUIBinding(context);
        if (binding == null ||
            binding.UIStages == null)
        {
            return false;
        }

        foreach (GuideUIStage stage in binding.UIStages)
        {
            if (stage != null &&
                stage.UITarget != null &&
                stage.ShowPhase == phase &&
                stage.IsPureText &&
                !stage.DontHide)
            {
                return true;
            }
        }

        return false;
    }

    private void NotifyVisibilityForBehavior(int behaviorIndex)
    {
        if (guideManager == null)
        {
            return;
        }

        guideManager.NotifyGuideBehaviorUIVisibilityChanged(
            behaviorIndex,
            HasVisibleStagesForBehavior(behaviorIndex));
    }

    private GuideUIBinding ResolveGuideUIBinding(GuidePhaseContext context)
    {
        if (guideUIBindings == null || context.Behavior == null)
        {
            return null;
        }

        GuideUIBinding indexedBinding = null;

        foreach (GuideUIBinding binding in guideUIBindings)
        {
            if (binding == null)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(binding.BehaviorName))
            {
                if (binding.Matches(context))
                {
                    return binding;
                }

                continue;
            }

            if (binding.BehaviorIndex == context.BehaviorIndex)
            {
                indexedBinding = binding;
            }
        }

        return indexedBinding;
    }

    private void HandleGuideCompleted()
    {
        HideAllStages();
    }

    public bool TriggerExternalStages(string triggerId)
    {
        if (string.IsNullOrEmpty(triggerId) ||
            guideUIBindings == null)
        {
            return false;
        }

        bool triggered = false;

        foreach (GuideUIBinding binding in guideUIBindings)
        {
            if (binding?.UIStages == null)
            {
                continue;
            }

            foreach (GuideUIStage stage in binding.UIStages)
            {
                if (stage == null ||
                    stage.UITarget == null ||
                    !string.Equals(
                        stage.ExternalTriggerId,
                        triggerId,
                        StringComparison.Ordinal) ||
                    IsStageActive(binding, stage))
                {
                    continue;
                }

                triggered |= ShowStage(binding, stage, -1);
            }
        }

        return triggered;
    }

    public void HideGuideUI(GameObject uiTarget)
    {
        if (uiTarget == null)
        {
            return;
        }

        HashSet<int> affectedBehaviors = new HashSet<int>();

        for (int index = activeGuideStages.Count - 1; index >= 0; index--)
        {
            ActiveGuideStage activeStage = activeGuideStages[index];
            if (activeStage == null ||
                activeStage.Stage == null ||
                activeStage.Stage.UITarget != uiTarget)
            {
                continue;
            }

            affectedBehaviors.Add(activeStage.BehaviorIndex);
            HideStageAt(index);
        }

        foreach (int behaviorIndex in affectedBehaviors)
        {
            NotifyVisibilityForBehavior(behaviorIndex);
        }

    }
}
