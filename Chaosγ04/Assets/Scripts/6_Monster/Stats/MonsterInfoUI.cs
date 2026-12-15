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
    private TurnManager subscribedTurnManager;
    private readonly List<IntentItemView> intentItems =
        new List<IntentItemView>();
    private bool intentTemplatesInitialized;

    private Camera MainCamera => MainCameraAppoint.Current;

    private void Awake()
    {
        monsterStats = GetComponentInParent<MonsterStats>();
        ResolveActionManager();
    }

    private void OnEnable()
    {
        BindTurnManager();
    }

    private void OnDisable()
    {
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
            RefreshIntentForCurrentTurn();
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
        if (TurnManager.Instance != null &&
            TurnManager.Instance.IsEnemyTurn)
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

        ApplySymmetricIntentLayout(actions.Count);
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
        intentContainer.anchoredPosition = new Vector2(
            0f,
            ResolveTemplateIntentVerticalOffset());
        intentIcon.gameObject.SetActive(false);
        intentValueText.gameObject.SetActive(false);
        intentTemplatesInitialized = true;
    }

    private float ResolveTemplateIntentVerticalOffset()
    {
        float iconY = intentIcon.rectTransform.anchoredPosition.y;
        float valueY = intentValueText.rectTransform.anchoredPosition.y;
        return (iconY + valueY) * 0.5f;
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
        valueRect.sizeDelta = new Vector2(
            intentItemWidth * 0.46f,
            48f);
        valueRect.localScale = intentValueText.rectTransform.localScale;
        valueText.alignment = TextAlignmentOptions.Center;

        return new IntentItemView
        {
            Root = itemRect,
            Icon = icon,
            IconRect = iconRect,
            Value = valueText,
            ValueRect = valueRect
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

        item.IconRect.anchoredPosition = new Vector2(
            showValue ? -intentItemWidth * 0.22f : 0f,
            0f);
        item.ValueRect.anchoredPosition = new Vector2(
            intentItemWidth * 0.18f,
            0f);
    }

    private void ApplySymmetricIntentLayout(int count)
    {
        if (intentContainer == null || count <= 0)
        {
            return;
        }

        float step = intentItemWidth + intentItemSpacing;
        float totalWidth =
            count * intentItemWidth +
            (count - 1) * intentItemSpacing;
        float startX =
            -(totalWidth - intentItemWidth) * 0.5f;

        intentContainer.sizeDelta = new Vector2(
            totalWidth,
            72f);

        for (int i = 0; i < count; i++)
        {
            intentItems[i].Root.anchoredPosition =
                new Vector2(startX + i * step, 0f);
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
        public RectTransform IconRect;
        public TextMeshProUGUI Value;
        public RectTransform ValueRect;
    }
}
