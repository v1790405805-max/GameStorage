using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

[Serializable]
public struct MonsterSaveData
{
    public string monsterId;
    public MonsterIdentityManager.MonsterFaction monsterFaction;
    public Vector3 position;
    public int hp;
    [FormerlySerializedAs("block")]
    public int armor;
    [FormerlySerializedAs("attackCycleIndex")]
    public int combatCycleIndex;
}

[Serializable]
public class MonsterStateSnapshot
{
    public string monsterId;
    public MonsterIdentityManager.MonsterFaction faction;
    public Vector3 position;
    public Quaternion rotation;
    public bool activeSelf;
    public int maxHp;
    public int currentHp;
    [FormerlySerializedAs("currentBlock")]
    public int currentArmor;
    public int mobility;
    [FormerlySerializedAs("attackDamageBonus")]
    public int attackBuff;
    [FormerlySerializedAs("attackCycleIndex")]
    public int combatCycleIndex;

    public static MonsterStateSnapshot Capture(MonsterIdentityManager monster)
    {
        MonsterStateSnapshot snapshot = new MonsterStateSnapshot();
        if (monster == null)
        {
            return snapshot;
        }

        snapshot.monsterId = monster.monsterId;
        snapshot.faction = monster.faction;
        snapshot.position = monster.transform.position;
        snapshot.rotation = monster.transform.rotation;
        snapshot.activeSelf = monster.gameObject.activeSelf;

        MonsterStats stats = monster.GetComponentInChildren<MonsterStats>(true);
        if (stats != null)
        {
            snapshot.maxHp = stats.maxHp;
            snapshot.currentHp = stats.currentHp;
            snapshot.currentArmor = stats.currentArmor;
            snapshot.mobility = stats.mobility;
            snapshot.attackBuff = stats.AttackBuff;
        }

        MonsterCombatCycleAction combatCycle =
            monster.GetComponentInChildren<MonsterCombatCycleAction>(true);
        if (combatCycle != null)
        {
            snapshot.combatCycleIndex = combatCycle.CurrentIndex;
        }

        return snapshot;
    }

    public void ApplyTo(MonsterIdentityManager monster)
    {
        if (monster == null)
        {
            return;
        }

        Transform monsterTransform = monster.transform;
        monsterTransform.SetPositionAndRotation(position, rotation);

        MonsterStats stats = monster.GetComponentInChildren<MonsterStats>(true);
        if (stats != null)
        {
            stats.maxHp = maxHp;
            stats.currentHp = currentHp;
            stats.currentArmor = currentArmor;
            stats.mobility = mobility;
            stats.SetAttackBuff(attackBuff);
        }

        MonsterCombatCycleAction combatCycle =
            monster.GetComponentInChildren<MonsterCombatCycleAction>(true);
        combatCycle?.RestoreIndex(combatCycleIndex);

        monster.gameObject.SetActive(activeSelf);

        if (activeSelf)
        {
            MonsterDeathController deathController =
                monster.GetComponentInChildren<MonsterDeathController>(true);
            deathController?.RestoreAfterSnapshot();

            MonsterInfoUI infoUI = monster.GetComponentInChildren<MonsterInfoUI>(true);
            if (infoUI != null)
            {
                int maxHpForUi = stats != null ? stats.maxHp : maxHp;
                int currentHpForUi = stats != null ? stats.currentHp : currentHp;
                infoUI.UpdateHpDisplay(currentHpForUi, maxHpForUi);
                infoUI.HideDamagePreview();
            }
        }
    }

    public MonsterStateSnapshot Clone()
    {
        return (MonsterStateSnapshot)MemberwiseClone();
    }
}

[Serializable]
public class TurnStartSnapshotData
{
    public BattleConditionManager.Progress battleProgress;
    // ==========================================
    // 【核心新增】快照里要存回合数
    // ==========================================
    public int roundCount;
    public int hp;
    [FormerlySerializedAs("block")]
    public int armor;
    public int energy;
    public int actionPoint;
    public int usedActionPointCount;
    public int sturdy;
    public int attackBuff;
    public int comboCount;
    public List<CardData> hand = new List<CardData>();
    public List<CardData> drawPile = new List<CardData>();
    public List<CardData> discardPile = new List<CardData>();
    public List<CardData> exhaustPile = new List<CardData>();
    public List<CardData> specialCards = new List<CardData>();
    public Vector3 playerPosition;
    public Quaternion playerRotation;
    public Vector2Int orientation;
    public List<MonsterStateSnapshot> monsters = new List<MonsterStateSnapshot>();
}

/// <summary>
/// 战斗状态与快照管理器：
/// 负责所有"只在战斗场景有意义"的数据，包括实时战斗属性、怪物位置、手牌快照及中途存档恢复。
///
/// 【职责边界】本类只负责数值的记录与增减计算（护甲/生命/能量/行动点等）。
/// 护甲获取统一经过 PlayerBuffManager，以便坚固等 Buff 影响所有护甲来源。
/// </summary>
public class CombatStatsManager : MonoBehaviour
{
    private static CombatStatsManager _instance;
    private static bool _isQuitting = false;
    public static CombatStatsManager Instance
    {
        get
        {
            if (_isQuitting) return null;
            if (_instance == null)
            {
                _instance = FindFirstObjectByType<CombatStatsManager>();
                if (_instance == null)
                {
                    GameObject managerGo = new GameObject("[CombatStatsManager]");
                    _instance = managerGo.AddComponent<CombatStatsManager>();
                }
            }
            return _instance;
        }
    }

    [Header("--- 玩家战斗临时属性 ---")]
    public int maxHP = 50;
    public int currentHP;
    [FormerlySerializedAs("currentBlock")]
    public int currentArmor;
    public int maxEnergy = 3;
    public int currentEnergy;
    public int maxActionPoint = 5;
    public int currentActionPoint;

    [Header("--- 本回合行动力统计 ---")]
    [SerializeField] private int usedActionPointCount;
    public int UsedActionPointCount => usedActionPointCount;

    [Header("玩家朝向（Orientation 为网格逻辑方向；H/V 为 2D 表现）")]
    public Vector2Int Orientation { get; private set; }
    public float Horizontal;
    public float Vertical;

    [Header("--- 战斗中途存档快照 (Save & Quit 数据) ---")]
    public bool hasSavedGame = false;
    public string savedSceneName;
    public Vector3 savedPlayerPosition;
    public List<MonsterSaveData> savedMonsters = new List<MonsterSaveData>();
    public List<CardData> savedHand = new List<CardData>();
    public List<CardData> savedDrawPile = new List<CardData>();
    public List<CardData> savedDiscardPile = new List<CardData>();
    public List<CardData> savedExhaustPile = new List<CardData>();
    public TurnStartSnapshotData savedTurnStartSnapshot;
    public BattleConditionManager.Progress savedBattleProgress;
    public Vector2Int savedOrientation;
    public int savedSturdy;
    public int savedAttackBuff;
    public int savedComboCount;

    [Range(0f, 1f)] public float armorRetentionRate = 0.5f;
    public event Action<int, int> OnArmorDecayed;
    public event Action<MonsterIdentityManager, Vector2Int> AttackFullyAbsorbedByArmor;
    public event Action OnStatsChanged;
    public event Action<int> OnActionPointCountChanged;
    public event Action<int> OnEnergySpent;
    public event Action<int> OnActionPointSpent;

    private void Awake()
    {
        _isQuitting = false;
        if (_instance == null)
        {
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else if (_instance != this)
        {
            Destroy(gameObject);
            return;
        }
    }

    private void OnApplicationQuit() => _isQuitting = true;
    private void OnDestroy() { if (_instance == this) _isQuitting = true; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoInitialize() { _ = Instance; }

    public void InitializeCombatStats()
    {
        var run = RunDataManager.Instance;
        if (run != null) maxHP = run.playerMaxHP;
        currentHP = run != null ? run.playerCurrentHP : maxHP;
        currentEnergy = maxEnergy;
        currentActionPoint = maxActionPoint;
        currentArmor = 0;
        savedSturdy = 0;
        savedAttackBuff = 0;
        savedComboCount = 0;
        PlayerBuffManager.Instance?.ResetForNewLevel();
        Orientation = Vector2Int.zero;
        Horizontal = 0f;
        Vertical = 0f;
        savedOrientation = Vector2Int.zero;
        hasSavedGame = false;
        savedTurnStartSnapshot = null;
        ResetUsedActionPointCount();
        TriggerStatsChanged();
        Debug.Log("[CombatStatsManager] 战斗属性已初始化（全新战斗）。");
    }

    // ===================================================================
    // 玩家朝向（Orientation 为逻辑方向，Animator H/V 为 2D 表现）
    // ===================================================================

    /// <summary>
    /// 将当前逻辑朝向同步到存档字段和 2D Animator。
    /// </summary>
    public void SetPlayerOrientation(Vector2Int value)
    {
        if (!OrientationCore.TryNormalize(value, out Vector2Int orientation))
        {
            Orientation = Vector2Int.zero;
            Horizontal = 0f;
            Vertical = 0f;
            ApplyPlayerOrientationToAnimator();
            return;
        }

        Orientation = orientation;
        OrientationCore.ToAnimator(
            orientation,
            out Horizontal,
            out Vertical);
        ApplyPlayerOrientationToAnimator();
    }

    /// <summary>
    /// 显式同步一次朝向。运行时应由 PlayerOrientationController 驱动，
    /// 不再每帧从 Animator 反向读取表现数据。
    /// </summary>
    public void CapturePlayerOrientation()
    {
        if (PlayerOrientationController.Instance != null)
        {
            SetPlayerOrientation(PlayerOrientationController.Instance.Orientation);
        }
    }

    /// <summary>
    /// 从同一份 Orientation 数据恢复逻辑朝向和表现。
    /// </summary>
    public void RestorePlayerOrientation(Vector2Int orientation)
    {
        if (PlayerOrientationController.Instance != null)
        {
            PlayerOrientationController.Instance.SetOrientation(orientation);
            return;
        }

        SetPlayerOrientation(orientation);
    }

    private void ApplyPlayerOrientationToAnimator()
    {
        Animator animator = GetPlayerAnimator();
        if (animator == null ||
            !OrientationCore.HasFloatParameter(animator, "Horizontal") ||
            !OrientationCore.HasFloatParameter(animator, "Vertical"))
        {
            return;
        }

        animator.SetFloat("Horizontal", Horizontal);
        animator.SetFloat("Vertical", Vertical);
    }

    private Animator GetPlayerAnimator()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj == null) return null;
        return playerObj.GetComponentInChildren<Animator>();
    }

    #region 属性修改与扣减核心方法（纯数值计算，传入多少改多少）

    public bool ConsumeEnergy(int amount)
    {
        if (currentEnergy >= amount)
        {
            currentEnergy -= amount;
            if (amount > 0)
            {
                OnEnergySpent?.Invoke(amount);
            }
            TriggerStatsChanged();
            return true;
        }
        return false;
    }

    public void AddArmor(int amount)
    {
        PlayerBuffManager buffManager = PlayerBuffManager.Instance;
        if (amount > 0 && buffManager != null)
        {
            amount = buffManager.ApplyArmorGainBonus(amount);
        }

        currentArmor += amount;
        TriggerStatsChanged();
    }

    public void Heal(int amount)
    {
        currentHP = Mathf.Min(maxHP, currentHP + amount);
        TriggerStatsChanged();
    }

    public void TakeSelfDamage(int amount)
    {
        currentHP = Mathf.Max(0, currentHP - amount);
        TriggerStatsChanged();

        // 自伤同样触发受击闪红反馈
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        playerObj?.GetComponent<UniversalHitFlash>()?.TriggerFlash();

        if (currentHP <= 0)
        {
            Debug.Log("[CombatStatsManager] 玩家生命值归零，触发死亡逻辑。");
        }
    }

    public void ModifyEnergy(int amount, bool allowExceedMax = false)
    {
        int previousEnergy = currentEnergy;
        currentEnergy += amount;
        if (!allowExceedMax)
        {
            currentEnergy = Mathf.Min(currentEnergy, maxEnergy);
        }
        currentEnergy = Mathf.Max(0, currentEnergy);

        int spentAmount = previousEnergy - currentEnergy;
        if (spentAmount > 0)
        {
            OnEnergySpent?.Invoke(spentAmount);
        }

        TriggerStatsChanged();
    }

    public bool HasEnoughActionPoint(int amount)
    {
        return currentActionPoint >= amount;
    }

    public bool ConsumeActionPoint(int amount)
    {
        if (HasEnoughActionPoint(amount))
        {
            currentActionPoint -= amount;
            AddUsedActionPoint(amount);
            if (amount > 0)
            {
                OnActionPointSpent?.Invoke(amount);
            }
            TriggerStatsChanged();
            return true;
        }
        return false;
    }

    public void ModifyActionPoint(int amount, bool allowExceedMax = false)
    {
        int previousActionPoint = currentActionPoint;
        currentActionPoint += amount;
        if (!allowExceedMax)
        {
            currentActionPoint = Mathf.Min(currentActionPoint, maxActionPoint);
        }
        currentActionPoint = Mathf.Max(0, currentActionPoint);

        if (amount < 0)
        {
            int spentAmount = previousActionPoint - currentActionPoint;
            AddUsedActionPoint(spentAmount);
            if (spentAmount > 0)
            {
                OnActionPointSpent?.Invoke(spentAmount);
            }
        }

        TriggerStatsChanged();
    }

    /// <summary>
    /// 战斗规则强制清空行动力。该清零不计入“已消耗行动点”，
    /// 因此不会触发依赖主动移动消耗的效果。
    /// </summary>
    public void ClearActionPoint()
    {
        if (currentActionPoint == 0)
        {
            return;
        }

        currentActionPoint = 0;
        TriggerStatsChanged();
    }

    #endregion

    /// <summary>
    /// 核心功能：打包当前战斗的所有快照并退回主菜单
    /// </summary>
    public void SaveCombatAndExit(string mainMenuSceneName = "0_MainMenu_Scene")
    {
        if (CardManager.Instance != null &&
            CardManager.Instance.IsCardActionInProgress)
        {
            Debug.LogWarning("[CombatStatsManager] 卡牌行动期间不能保存并退出。");
            return;
        }

        savedSceneName = SceneManager.GetActiveScene().name;

        MonsterIdentityManager[] allMonsters = FindObjectsByType<MonsterIdentityManager>(FindObjectsSortMode.None);

        var battle = BattleConditionManager.Instance;
        if (battle == null || battle.HasWon)
        {
            hasSavedGame = false;
            savedMonsters.Clear();
            savedHand.Clear();
            savedDrawPile.Clear();
            savedDiscardPile.Clear();
            savedExhaustPile.Clear();
            savedTurnStartSnapshot = null;
            savedOrientation = Vector2Int.zero;
            savedSturdy = 0;
            savedAttackBuff = 0;
            savedComboCount = 0;
            PlayerBuffManager.Instance?.ResetForNewLevel();
            Debug.Log("【CombatStatsManager】当前处于大地图或非战斗状态，已清理战斗残留标记，安全退回主菜单。");
            SceneManager.LoadScene(mainMenuSceneName);
            return;
        }

        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null) savedPlayerPosition = playerObj.transform.root.position;

        // 只保存逻辑朝向，H/V 始终由 Orientation 派生。
        CapturePlayerOrientation();
        savedOrientation = Orientation;
        savedSturdy = PlayerBuffManager.Instance != null
            ? PlayerBuffManager.Instance.Sturdy
            : 0;
        savedAttackBuff = PlayerBuffManager.Instance != null
            ? PlayerBuffManager.Instance.AttackBuff
            : 0;
        savedComboCount = CardManager.Instance != null
            ? CardManager.Instance.CardsPlayedThisTurn
            : 0;

        savedMonsters.Clear();
        foreach (var monster in allMonsters)
        {
            MonsterStats stats = monster.GetComponent<MonsterStats>();
            int currentHp = stats != null ? stats.currentHp : 20;
            int currentArmor = stats != null ? stats.currentArmor : 0;
            MonsterCombatCycleAction combatCycle =
                monster.GetComponentInChildren<MonsterCombatCycleAction>(true);

            savedMonsters.Add(new MonsterSaveData
            {
                monsterId = monster.monsterId,
                monsterFaction = monster.faction,
                position = monster.transform.position,
                hp = currentHp,
                armor = currentArmor,
                combatCycleIndex = combatCycle != null
                    ? combatCycle.CurrentIndex
                    : 0
            });
        }

        if (CardManager.Instance != null)
        {
            savedHand = CloneCardList(CardManager.Instance.hand);
            savedDrawPile = CloneCardList(CardManager.Instance.drawPile);
            savedDiscardPile = CloneCardList(CardManager.Instance.discardPile);
            savedExhaustPile = CloneCardList(CardManager.Instance.exhaustPile);
        }

        if (SLManager.Instance != null && SLManager.Instance.HasSnapshot)
        {
            savedTurnStartSnapshot = SLManager.Instance.ExportSnapshotData();
        }
        else
        {
            savedTurnStartSnapshot = null;
        }

        savedBattleProgress = battle.CaptureProgress();
        hasSavedGame = true;
        Debug.Log("【CombatStatsManager】战斗快照打包完毕，安全退回主菜单。");
        SceneManager.LoadScene(mainMenuSceneName);
    }

    private List<CardData> CloneCardList(List<CardData> source)
    {
        List<CardData> result = new List<CardData>();
        foreach (var card in source)
        {
            if (card != null) result.Add(card.Clone());
        }
        return result;
    }

    public void ResetForNewTurn(bool decayArmor)
    {
        currentEnergy = maxEnergy;
        currentActionPoint = maxActionPoint;

        if (decayArmor && currentArmor > 0)
        {
            int previous = currentArmor;
            currentArmor = Mathf.FloorToInt(previous * Mathf.Clamp01(armorRetentionRate));
            if (currentArmor < previous)
                OnArmorDecayed?.Invoke(previous, currentArmor);
        }

        ResetUsedActionPointCount();
        TriggerStatsChanged();
    }

    public void RestoreUsedActionPointCount(int count)
    {
        usedActionPointCount = Mathf.Max(0, count);
        OnActionPointCountChanged?.Invoke(usedActionPointCount);
    }

    private void AddUsedActionPoint(int amount)
    {
        if (amount <= 0) return;

        usedActionPointCount += amount;
        OnActionPointCountChanged?.Invoke(usedActionPointCount);
    }

    private void ResetUsedActionPointCount()
    {
        if (usedActionPointCount == 0) return;

        usedActionPointCount = 0;
        OnActionPointCountChanged?.Invoke(usedActionPointCount);
    }

    public void TriggerStatsChanged() => OnStatsChanged?.Invoke();

    public void TakeDamage(int damageAmount)
    {
        TakeDamage(damageAmount, null, null);
    }

    public void TakeDamage(int damageAmount, MonsterIdentityManager attacker, Vector2Int? attackerGrid)
    {
        int remainingDamage = damageAmount;

        if (currentArmor > 0)
        {
            if (currentArmor >= remainingDamage)
            {
                currentArmor -= remainingDamage;
                remainingDamage = 0;
            }
            else
            {
                remainingDamage -= currentArmor;
                currentArmor = 0;
            }
        }

        if (remainingDamage > 0)
        {
            currentHP = Mathf.Max(0, currentHP - remainingDamage);
            Debug.Log($"[CombatStatsManager] 玩家受到 {remainingDamage} 点伤害，剩余HP: {currentHP}");

            // 触发主角受击闪红反馈
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            playerObj?.GetComponent<UniversalHitFlash>()?.TriggerFlash();
        }

        TriggerStatsChanged();

        if (damageAmount > 0 && remainingDamage == 0 && attacker != null && attackerGrid.HasValue)
            AttackFullyAbsorbedByArmor?.Invoke(attacker, attackerGrid.Value);

        if (currentHP <= 0)
        {
            Debug.Log("[CombatStatsManager] 玩家死亡，触发失败结算！");
            if (BattleConditionManager.Instance != null)
                BattleConditionManager.Instance.TriggerDefeat();
        }
    }
}
