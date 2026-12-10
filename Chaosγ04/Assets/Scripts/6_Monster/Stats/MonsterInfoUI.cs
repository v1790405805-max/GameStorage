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
    [Tooltip("意图图标。")]
    [SerializeField] private Image intentIcon;
    [Tooltip("意图数值文本。")]
    [SerializeField] private TextMeshProUGUI intentValueText;

    [Header("副意图显示")]
    [SerializeField] private GameObject secondaryIntentRoot;
    [SerializeField] private Image secondaryIntentIcon;
    [SerializeField] private TextMeshProUGUI secondaryIntentValueText;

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

    public void SetIntent(MonsterIntentType intentType, int value, bool showValue = true)
    {
        (Sprite targetIcon, Color targetColor) =
            ResolveIntentStyle(intentType);

        bool shouldShowVal = showValue && value > 0;
        SetIntent(targetIcon, targetColor, value, shouldShowVal);
    }

    public void SetIntent(Sprite icon, int value, bool showValue = true)
    {
        SetIntent(icon, Color.white, value, showValue);
    }

    public void SetIntent(Sprite icon, Color iconColor, int value, bool showValue = true)
    {
        if (intentRoot != null)
        {
            intentRoot.SetActive(true);
        }

        if (intentIcon != null)
        {
            if (icon != null)
            {
                intentIcon.sprite = icon;
            }
            intentIcon.color = iconColor;
        }

        if (intentValueText != null)
        {
            intentValueText.gameObject.SetActive(showValue);
            intentValueText.text = value > 0 ? value.ToString() : string.Empty;
            intentValueText.color = iconColor; // 【新增】数值文本同步跟随意图颜色
        }
    }

    public void HideIntent()
    {
        if (intentRoot != null)
        {
            intentRoot.SetActive(false);
        }

        HideSecondaryIntent();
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

        MonsterCombatAction primary = FindPrimaryIntent(intents);
        if (primary == null)
        {
            HideIntent();
            return;
        }

        SetPrimaryIntent(primary);
        MonsterCombatAction secondary = FindSecondaryIntent(
            intents,
            primary);
        SetSecondaryIntent(secondary);
    }

    private void SetPrimaryIntent(MonsterCombatAction action)
    {
        (Sprite icon, Color color) = ResolveIntentStyle(action);
        SetIntent(
            icon,
            color,
            action.IntentValue,
            action.IntentValue > 0);
    }

    private static MonsterCombatAction FindPrimaryIntent(
        IReadOnlyList<MonsterCombatActionBase> intents)
    {
        for (int i = 0; i < intents.Count; i++)
        {
            if (intents[i] is MonsterCombatAction action &&
                action.IsOffensiveAction)
            {
                return action;
            }
        }

        for (int i = 0; i < intents.Count; i++)
        {
            if (intents[i] is MonsterCombatAction action)
            {
                return action;
            }
        }

        return null;
    }

    private static MonsterCombatAction FindSecondaryIntent(
        IReadOnlyList<MonsterCombatActionBase> intents,
        MonsterCombatAction primary)
    {
        for (int i = 0; i < intents.Count; i++)
        {
            if (intents[i] is MonsterCombatAction action &&
                action != primary)
            {
                return action;
            }
        }

        return null;
    }

    private void SetSecondaryIntent(MonsterCombatAction action)
    {
        if (secondaryIntentRoot == null)
        {
            return;
        }

        if (action == null)
        {
            HideSecondaryIntent();
            return;
        }

        secondaryIntentRoot.SetActive(true);
        (Sprite icon, Color color) =
            ResolveIntentStyle(action);
        if (secondaryIntentIcon != null)
        {
            if (icon != null)
            {
                secondaryIntentIcon.sprite = icon;
            }
            secondaryIntentIcon.color = color;
        }

        if (secondaryIntentValueText != null)
        {
            bool showValue = action.IntentValue > 0;
            secondaryIntentValueText.gameObject.SetActive(showValue);
            secondaryIntentValueText.text = showValue
                ? action.IntentValue.ToString()
                : string.Empty;
            secondaryIntentValueText.color = color;
        }
    }

    private void HideSecondaryIntent()
    {
        if (secondaryIntentRoot != null)
        {
            secondaryIntentRoot.SetActive(false);
        }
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
}
