using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class MonsterInfoUI : MonoBehaviour
{
    [Header("意图来源")]
    [Tooltip("提供怪物当前意图的动作管理器；留空时自动从父级查找。")]
    [SerializeField] private MonsterActionManager actionManager;

    [Header("生命显示")]
    [Tooltip("当前生命值血条。")]
    [SerializeField] private Image currentHpBar;
    [Tooltip("伤害预览时显示预计损失血量的底层血条。")]
    [SerializeField] private Image previewHpBar;
    [Tooltip("生命值文本，例如 15/20。")]
    [SerializeField] private TextMeshProUGUI hpText;

    /// <summary>血条左沿在信息画布中的位置。侧边图标不继承血条背景的纵向压缩。</summary>
    public Vector3 HealthBarLeft
    {
        get
        {
            if (!currentHpBar) return Vector3.zero;
            var bar = currentHpBar.rectTransform;
            var frame = bar.parent as RectTransform;
            if (!frame || frame == transform) frame = bar;
            Vector3 left = transform.InverseTransformPoint(
                frame.TransformPoint(new Vector3(frame.rect.xMin, frame.rect.center.y)));
            left.y = transform.InverseTransformPoint(bar.TransformPoint(bar.rect.center)).y;
            return left;
        }
    }

    [Header("意图显示")]
    [Tooltip("意图区域的根节点。")]
    [SerializeField] private GameObject intentRoot;
    [Tooltip("意图图标模板，用于运行时生成列表项。")]
    [SerializeField] private Image intentIcon;
    [Tooltip("意图数值文本模板，用于运行时生成列表项。")]
    [SerializeField] private TextMeshProUGUI intentValueText;

    [Header("意图列表布局")]
    [Tooltip("意图列表容器；留空时运行时在 IntentRoot 下创建。")]
    [SerializeField] private RectTransform intentContainer;
    [SerializeField, Min(1f)] private float intentItemWidth = 96f;
    [Tooltip("Item 根节点间距。允许负值以压缩 Item 的中心距离。")]
    [SerializeField] private float intentItemSpacing = 8f;

    // Map001 Robot_1 的单项布局，坐标相对于 IntentArea 中心。
    [SerializeField] private Vector2 iconPosition = new Vector2(-16.7f, 23.2f);
    [SerializeField] private Vector2 valuePosition = new Vector2(67f, 14f);
    [SerializeField, Min(1f)] private float intentValueFontSize = 18.3f;

    [Header("意图类型图标与颜色配置")]
    [SerializeField, FormerlySerializedAs("attackIcon")]
    private Sprite meleeAttackIcon;
    [SerializeField, FormerlySerializedAs("attackColor")]
    private Color meleeAttackColor = Color.white;

    [SerializeField, FormerlySerializedAs("attack2Icon")]
    private Sprite aoeAttackIcon;
    [SerializeField, FormerlySerializedAs("attack2Color")]
    private Color aoeAttackColor = Color.white;

    [SerializeField, FormerlySerializedAs("attack3Icon")]
    private Sprite remoteAttackIcon;
    [SerializeField, FormerlySerializedAs("attack3Color")]
    private Color remoteAttackColor = Color.white;

    [SerializeField] private Sprite defendIcon;
    [SerializeField] private Color defendColor = Color.white;

    [SerializeField] private Sprite buffIcon;
    [SerializeField] private Color buffColor = Color.white;

    [SerializeField] private Sprite debuffIcon;
    [SerializeField] private Color debuffColor = Color.white;

    [Header("伤害预览显示")]
    [Tooltip("伤害预览的根节点。")]
    [SerializeField] private GameObject previewDamageRoot;
    [Tooltip("预计伤害文本。")]
    [SerializeField] private TextMeshProUGUI previewDamageText;

    [Header("显示设置")]
    [Tooltip("是否始终朝向当前主摄像机。")]
    [SerializeField] private bool billboardToCamera = true;

    private MonsterStats monsterStats;
    private MonsterWarnAction warning;
    private CanvasGroup intentFade;
    private float intentBaseAlpha;
    private TurnManager subscribedTurnManager;
    private readonly List<IntentItemView> intentItems =
        new List<IntentItemView>();
    private IntentBackground background1;
    private IntentBackground background2;
    private bool intentTemplatesInitialized;

    private Camera MainCamera => MainCameraAppoint.Current;

    private void Awake()
    {
        monsterStats = GetComponentInParent<MonsterStats>();
        ResolveActionManager();
    }

    private void OnEnable()
    {
        warning = GetComponentInParent<MonsterWarnAction>();
        if (warning) warning.IntentVisibilityChanged += RefreshIntentForCurrentTurn;
        BindTurnManager();
        RefreshIntentForCurrentTurn();
    }

    private void OnDisable()
    {
        if (warning) warning.IntentVisibilityChanged -= RefreshIntentForCurrentTurn;
        UnbindTurnManager();
    }

    private void Start()
    {
        ResolveActionManager();
        BindTurnManager();

        if (monsterStats != null)
        {
            UpdateHpDisplay(monsterStats.currentHp, monsterStats.maxHp);
        }

        HideDamagePreview();
        RefreshIntentForCurrentTurn();
    }

    private void LateUpdate()
    {
        if (billboardToCamera && MainCamera != null)
        {
            transform.forward = MainCamera.transform.forward;
        }
    }

    public void UpdateHpDisplay(int currentHp, int maxHp)
    {
        if (maxHp <= 0)
        {
            return;
        }

        float fillRatio = (float)currentHp / maxHp;
        if (currentHpBar != null)
        {
            currentHpBar.fillAmount = fillRatio;
        }

        if (previewHpBar != null)
        {
            previewHpBar.fillAmount = fillRatio;
        }

        if (hpText != null)
        {
            hpText.text = $"{currentHp}/{maxHp}";
        }
    }

    public void HideIntent()
    {
        if (intentRoot != null)
        {
            intentRoot.SetActive(false);
        }
    }

    // 只淡入意图区域，血条、伤害预览和左侧警报不受影响。
    internal void SetIntentReveal(float progress)
    {
        if (!intentRoot || !intentRoot.activeSelf) return;
        if (!intentFade)
        {
            if (!intentRoot.TryGetComponent(out intentFade))
                intentFade = intentRoot.AddComponent<CanvasGroup>();
            intentBaseAlpha = intentFade.alpha;
        }
        intentFade.alpha = intentBaseAlpha * Mathf.Clamp01(progress);
    }

    private void ResolveActionManager()
    {
        if (actionManager == null)
        {
            actionManager = GetComponentInParent<MonsterActionManager>();
        }
    }

    private void BindTurnManager()
    {
        if (subscribedTurnManager != null)
        {
            return;
        }

        subscribedTurnManager = TurnManager.Instance;
        if (subscribedTurnManager != null)
        {
            subscribedTurnManager.TurnStateChanged += HandleTurnStateChanged;
        }
    }

    private void UnbindTurnManager()
    {
        if (subscribedTurnManager == null)
        {
            return;
        }

        subscribedTurnManager.TurnStateChanged -= HandleTurnStateChanged;
        subscribedTurnManager = null;
    }

    private void HandleTurnStateChanged(TurnState turnState)
    {
        if (turnState == TurnState.Player)
        {
            RefreshIntentForCurrentTurn();
            return;
        }

        HideIntent();
    }

    private void RefreshIntentForCurrentTurn()
    {
        if (intentFade) intentFade.alpha = intentBaseAlpha;
        if ((warning && warning.HidesIntent) || (monsterStats && monsterStats.IsDead) ||
            (TurnManager.Instance != null && TurnManager.Instance.IsEnemyTurn))
        {
            HideIntent();
            return;
        }

        ResolveActionManager();
        IReadOnlyList<MonsterCombatActionBase> intents =
            actionManager?.PresentationIntentActions;
        if (intents == null || intents.Count == 0)
        {
            HideIntent();
            return;
        }

        InitializeIntentTemplates();
        if (intentContainer == null)
        {
            HideIntent();
            return;
        }

        List<MonsterCombatAction> actions =
            new List<MonsterCombatAction>();
        for (int i = 0; i < intents.Count; i++)
        {
            if (intents[i] is MonsterCombatAction action)
            {
                actions.Add(action);
            }
        }

        if (actions.Count == 0)
        {
            HideIntent();
            return;
        }

        intentRoot.SetActive(true);
        EnsureIntentItemCount(actions.Count);

        for (int i = 0; i < actions.Count; i++)
        {
            BindIntentItem(intentItems[i], actions[i]);
        }

        for (int i = actions.Count; i < intentItems.Count; i++)
        {
            intentItems[i].Root.gameObject.SetActive(false);
        }

        ApplyIntentLayout(actions.Count);
    }

    private void InitializeIntentTemplates()
    {
        if (intentTemplatesInitialized ||
            intentRoot == null ||
            intentIcon == null ||
            intentValueText == null)
        {
            return;
        }

        if (intentContainer == null)
        {
            GameObject containerObject = new GameObject(
                "IntentContainer",
                typeof(RectTransform));
            containerObject.layer = intentRoot.layer;
            intentContainer =
                containerObject.GetComponent<RectTransform>();
            intentContainer.SetParent(intentRoot.transform, false);
        }

        ConfigureCenteredRect(intentContainer);
        intentContainer.pivot = new Vector2(0f, 0.5f);
        intentContainer.anchoredPosition = iconPosition - Vector2.right * (intentItemWidth * 0.5f);
        background1 = new IntentBackground(intentRoot.transform.Find("IntentBackground1") as RectTransform);
        background2 = new IntentBackground(intentRoot.transform.Find("IntentBackground2") as RectTransform);
        intentIcon.gameObject.SetActive(false);
        intentValueText.gameObject.SetActive(false);
        intentTemplatesInitialized = true;
    }

    private readonly struct IntentBackground
    {
        private readonly RectTransform rect;
        private readonly float initialWidth;
        private readonly Vector2 initialPosition;

        public IntentBackground(RectTransform rect)
        {
            this.rect = rect;
            initialWidth = rect != null ? rect.sizeDelta.x : 0f;
            initialPosition = rect != null ? rect.anchoredPosition : Vector2.zero;
        }

        public void SetRightEdge(float rightEdge)
        {
            if (rect == null || rect.localScale.x <= 0f)
                return;

            // 从原始右边缘计算变化量，补偿缩放和轴心，保持左边缘不动。
            float initialRight = initialPosition.x + initialWidth * rect.localScale.x * (1f - rect.pivot.x);
            float distance = rightEdge - initialRight;
            rect.sizeDelta = new Vector2(initialWidth + distance / rect.localScale.x, rect.sizeDelta.y);
            rect.anchoredPosition = initialPosition + Vector2.right * (distance * rect.pivot.x);
        }
    }

    private void EnsureIntentItemCount(int requiredCount)
    {
        while (intentItems.Count < requiredCount)
        {
            intentItems.Add(CreateIntentItem());
        }
    }

    private IntentItemView CreateIntentItem()
    {
        GameObject itemObject = new GameObject(
            "IntentItem",
            typeof(RectTransform));
        itemObject.layer = intentRoot.layer;

        RectTransform itemRect =
            itemObject.GetComponent<RectTransform>();
        itemRect.SetParent(intentContainer, false);
        ConfigureCenteredRect(itemRect);
        itemRect.anchorMin = itemRect.anchorMax = new Vector2(0f, 0.5f);
        itemRect.sizeDelta = new Vector2(
            intentItemWidth,
            72f);

        GameObject iconObject = Instantiate(
            intentIcon.gameObject,
            itemRect,
            false);
        iconObject.name = "Icon";
        iconObject.SetActive(true);
        Image icon = iconObject.GetComponent<Image>();
        RectTransform iconRect = iconObject.GetComponent<RectTransform>();
        ConfigureCenteredRect(iconRect);
        iconRect.sizeDelta = intentIcon.rectTransform.sizeDelta;
        iconRect.localScale = intentIcon.rectTransform.localScale;
        icon.preserveAspect = true;

        GameObject valueObject = Instantiate(
            intentValueText.gameObject,
            itemRect,
            false);
        valueObject.name = "Value";
        valueObject.SetActive(true);
        TextMeshProUGUI valueText =
            valueObject.GetComponent<TextMeshProUGUI>();
        RectTransform valueRect =
            valueObject.GetComponent<RectTransform>();
        ConfigureCenteredRect(valueRect);
        valueRect.sizeDelta = new Vector2(200f, 50f);
        valueRect.anchoredPosition = valuePosition - iconPosition;
        valueText.enableAutoSizing = false;
        valueText.fontSize = intentValueFontSize;
        valueText.alignment = TextAlignmentOptions.TopLeft;

        return new IntentItemView
        {
            Root = itemRect,
            Icon = icon,
            Value = valueText
        };
    }

    private void BindIntentItem(
        IntentItemView item,
        MonsterCombatAction action)
    {
        item.Root.gameObject.SetActive(true);
        (Sprite icon, Color color) =
            ResolveIntentStyle(action);

        if (icon != null)
        {
            item.Icon.sprite = icon;
        }
        item.Icon.color = color;

        bool showValue = action.IntentValue > 0;
        item.Value.gameObject.SetActive(showValue);
        item.Value.text = showValue
            ? action.IntentValue.ToString()
            : string.Empty;
        item.Value.color = color;
    }

    private void ApplyIntentLayout(int count)
    {
        const float twoIntentSpacingReduction = 30f;
        float spacing = count == 2 ? intentItemSpacing - twoIntentSpacingReduction : intentItemSpacing;
        float step = Mathf.Max(1f, intentItemWidth + spacing);
        float extension = (count - 1) * step;
        intentContainer.sizeDelta = new Vector2(intentItemWidth + extension, 72f);
        const float rightPadding = 19f;
        RectTransform icon = intentIcon.rectTransform;
        float rightEdge = iconPosition.x + extension + icon.rect.width * Mathf.Abs(icon.localScale.x) * 0.5f + rightPadding;
        background1.SetRightEdge(rightEdge);
        background2.SetRightEdge(rightEdge);

        for (int i = 0; i < count; i++)
        {
            intentItems[i].Root.anchoredPosition =
                new Vector2(intentItemWidth * 0.5f + i * step, 0f);
        }
    }

    private static void ConfigureCenteredRect(RectTransform rect)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.localRotation = Quaternion.identity;
    }

    private (Sprite, Color) ResolveIntentStyle(
        MonsterIntentType intentType)
    {
        return intentType switch
        {
            MonsterIntentType.AOEAttack =>
                (aoeAttackIcon, aoeAttackColor),
            MonsterIntentType.RemoteAttack =>
                (remoteAttackIcon, remoteAttackColor),
            MonsterIntentType.Defend => (defendIcon, defendColor),
            MonsterIntentType.BuffSelf => (buffIcon, buffColor),
            MonsterIntentType.DebuffPlayer =>
                (debuffIcon, debuffColor),
            _ => (meleeAttackIcon, meleeAttackColor)
        };
    }

    private (Sprite, Color) ResolveIntentStyle(
        MonsterCombatAction action)
    {
        return ResolveIntentStyle(action?.IntentType ??
            MonsterIntentType.MeleeAttack);
    }

    public void ShowDamagePreview(int estimatedDamage)
    {
        if (monsterStats == null || estimatedDamage <= 0)
        {
            return;
        }

        int currentHp = monsterStats.currentHp;
        int maxHp = monsterStats.maxHp;
        int currentArmor = monsterStats.currentArmor;
        int realHpDamage = Mathf.Max(0, estimatedDamage - currentArmor);
        int expectedHp = Mathf.Max(0, currentHp - realHpDamage);

        if (currentHpBar != null)
        {
            currentHpBar.fillAmount = (float)expectedHp / maxHp;
        }

        if (previewDamageRoot != null)
        {
            previewDamageRoot.SetActive(true);
        }

        if (previewDamageText != null)
        {
            previewDamageText.text = $"-{estimatedDamage}";
        }
    }

    public void HideDamagePreview()
    {
        if (monsterStats != null)
        {
            float fillRatio = (float)monsterStats.currentHp / monsterStats.maxHp;
            if (currentHpBar != null)
            {
                currentHpBar.fillAmount = fillRatio;
            }

            if (previewHpBar != null)
            {
                previewHpBar.fillAmount = fillRatio;
            }
        }

        if (previewDamageRoot != null)
        {
            previewDamageRoot.SetActive(false);
        }
    }

    private sealed class IntentItemView
    {
        public RectTransform Root;
        public Image Icon;
        public TextMeshProUGUI Value;
    }
}
