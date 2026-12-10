using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public enum MonsterIntentType
{
    MeleeAttack,  // 近战攻击
    AOEAttack,    // 范围攻击
    RemoteAttack, // 远程攻击
    Defend,       // 叠甲
    BuffSelf,     // 加攻/强化
    DebuffPlayer  // 给玩家上减益
}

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
        (Sprite targetIcon, Color targetColor) = intentType switch
        {
            MonsterIntentType.AOEAttack => (aoeAttackIcon, aoeAttackColor),
            MonsterIntentType.RemoteAttack => (remoteAttackIcon, remoteAttackColor),
            MonsterIntentType.Defend => (defendIcon, defendColor),
            MonsterIntentType.BuffSelf => (buffIcon, buffColor),
            MonsterIntentType.DebuffPlayer => (debuffIcon, debuffColor),
            _ => (meleeAttackIcon, meleeAttackColor)
        };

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
        MonsterAttackAction intentAction =
            actionManager != null
                ? actionManager.PresentationIntentAttack as MonsterAttackAction
                : null;

        if (intentAction == null)
        {
            HideIntent();
            return;
        }

        SetIntent(
            intentAction.IntentType,
            intentAction.IntentValue);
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
