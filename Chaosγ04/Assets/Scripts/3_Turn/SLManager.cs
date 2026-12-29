using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class SLManager : MonoBehaviour, ITurnStateListener
{
    public static SLManager Instance { get; private set; }
    public static event System.Action TurnSnapshotRestored;

    [Header("SL 功能开关")]
    [Tooltip("是否只允许在玩家回合内进行读档")]
    [SerializeField] private bool onlyAllowLoadDuringPlayerTurn = true;

    [Header("是否发送调试数据")]
    [SerializeField] private bool logDebugInfo = true;

    [Header("存档状态")]
    [SerializeField] private bool hasSnapshot;
    public bool HasSnapshot => hasSnapshot;

    // ================= 快照数据字段 =================
    [Header("快照 - 玩家状态（仅供 Inspector 预览）")]
    [SerializeField] private int snapshotHP;
    [FormerlySerializedAs("snapshotBlock")]
    [SerializeField] private int snapshotArmor;
    [SerializeField] private int snapshotEnergy;
    [SerializeField] private int snapshotActionPoint;
    [SerializeField] private int snapshotUsedActionPointCount;
    [SerializeField] private int snapshotSturdy;
    [SerializeField] private int snapshotAttackBuff;
    [SerializeField] private int snapshotComboCount;

    // 玩家朝向（唯一逻辑数据）快照
    [SerializeField] private Vector2Int snapshotOrientation;

    // 回合数快照
    [SerializeField] private int snapshotRoundCount;
    private BattleConditionManager.Progress snapshotBattleProgress;
    private List<CollapsedCell.State> snapshotCells;
    private int snapshotMaxEnergy, snapshotMaxActionPoint;

    [Header("快照 - 卡组状态（仅供 Inspector 预览）")]
    [SerializeField] private List<CardData> snapshotHand = new List<CardData>();
    [SerializeField] private List<CardData> snapshotDrawPile = new List<CardData>();
    [SerializeField] private List<CardData> snapshotDiscardPile = new List<CardData>();
    [SerializeField] private List<CardData> snapshotExhaustPile = new List<CardData>();
    [SerializeField] private List<CardData> snapshotSpecialCards = new List<CardData>();

    [Header("快照 - 位置状态（仅供 Inspector 预览）")]
    [SerializeField] private Vector3 snapshotPlayerPosition;
    [SerializeField] private Quaternion snapshotPlayerRotation;

    [Header("快照 - 怪物完整状态（仅供 Inspector 预览）")]
    [SerializeField] private List<MonsterStateSnapshot> snapshotMonsters = new List<MonsterStateSnapshot>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        if (TurnManager.Instance != null)
        {
            TurnManager.Instance.RegisterPlayerBehaviour(this);
        }
        else
        {
            Debug.LogWarning("[SLManager] 未找到 TurnManager 实例。");
        }

        if (!hasSnapshot && !CombatStatsManager.Instance.hasSavedGame)
        {
            StartCoroutine(CaptureTurnStartSnapshotRoutine());
        }
    }

    public void OnTurnActivated()
    {
        hasSnapshot = false;
        StopAllCoroutines();
        StartCoroutine(CaptureTurnStartSnapshotRoutine());
    }

    public void OnTurnDeactivated() { }

    private System.Collections.IEnumerator CaptureTurnStartSnapshotRoutine()
    {
        yield return null;

        // 回合开始时换手动画会先保留旧手牌，随后才弃牌并抽出新牌。
        // 必须等发牌流程结束，避免快照拿到上一回合的手牌数据。
        yield return new WaitUntil(() =>
            CardManager.Instance == null ||
            (!CardManager.Instance.IsDealingCards &&
             !CardManager.Instance.IsCardActionInProgress));

        if (TurnManager.Instance && !TurnManager.Instance.IsPlayerActionPhase)
            yield return new WaitUntil(() => TurnManager.Instance.IsPlayerActionPhase);
        if (!hasSnapshot)
        {
            CaptureSnapshot();
            // A stage transition or delayed spawn can outlast the draw animation.
            while (SaveManager.Active && TurnManager.Instance.IsPlayerActionPhase &&
                   (TurnManager.Instance.IsDeployingEnemies ||
                    (BattleConditionManager.Instance && BattleConditionManager.Instance.IsSettling &&
                     !BattleConditionManager.Instance.HasWon)))
                yield return null;
            if (TurnManager.Instance.IsPlayerActionPhase) SaveManager.Checkpoint();
        }
    }

    public void CaptureSnapshot()
    {
        ImportSnapshotData(CaptureLive(), false);
    }

    internal TurnStartSnapshotData CaptureLive()
    {
        var stats = CombatStatsManager.Instance;
        var cards = CardManager.Instance;
        stats.CapturePlayerOrientation();
        var player = GameObject.FindGameObjectWithTag("Player").transform.root;
        var data = new TurnStartSnapshotData
        {
            cells = CaptureCells(), battleProgress = BattleConditionManager.Instance?.CaptureProgress(),
            roundCount = TurnManager.Instance.currentRoundCount,
            hp = stats.currentHP, armor = stats.currentArmor, orientation = stats.Orientation,
            energy = stats.currentEnergy, maxEnergy = stats.maxEnergy,
            actionPoint = stats.currentActionPoint, maxActionPoint = stats.maxActionPoint,
            usedActionPointCount = stats.UsedActionPointCount,
            sturdy = PlayerBuffManager.Instance.Sturdy, attackBuff = PlayerBuffManager.Instance.AttackBuff,
            playerPosition = player.position, playerRotation = player.rotation
        };
        if (cards)
        {
            data.hand = cards.hand;
            data.drawPile = cards.drawPile;
            data.discardPile = cards.discardPile;
            data.exhaustPile = cards.exhaustPile;
            data.specialCards = cards.specialCards;
            data.comboCount = cards.CardsPlayedThisTurn;
        }
        foreach (var monster in FindObjectsByType<MonsterIdentityManager>(
            FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            data.monsters.Add(MonsterStateSnapshot.Capture(monster));
        return data;
    }

    private List<CardData> CloneCardList(List<CardData> source)
    {
        List<CardData> result = new List<CardData>();
        if (source == null) return result;
        foreach (CardData card in source)
        {
            if (card == null) continue;
            result.Add(card.Clone());
        }
        return result;
    }

    public TurnStartSnapshotData ExportSnapshotData()
    {
        TurnStartSnapshotData data = new TurnStartSnapshotData();

        data.cells = snapshotCells;
        data.maxEnergy = snapshotMaxEnergy;
        data.maxActionPoint = snapshotMaxActionPoint;
        data.roundCount = snapshotRoundCount;
        data.battleProgress = snapshotBattleProgress;
        data.hp = snapshotHP;
        data.armor = snapshotArmor;
        data.energy = snapshotEnergy;
        data.actionPoint = snapshotActionPoint;
        data.usedActionPointCount = snapshotUsedActionPointCount;
        data.sturdy = snapshotSturdy;
        data.attackBuff = snapshotAttackBuff;
        data.comboCount = snapshotComboCount;
        data.hand = CloneCardList(snapshotHand);
        data.drawPile = CloneCardList(snapshotDrawPile);
        data.discardPile = CloneCardList(snapshotDiscardPile);
        data.exhaustPile = CloneCardList(snapshotExhaustPile);
        data.specialCards = CloneCardList(snapshotSpecialCards);
        data.playerPosition = snapshotPlayerPosition;
        data.playerRotation = snapshotPlayerRotation;
        data.orientation = snapshotOrientation;
        data.monsters = CloneMonsterSnapshotList(snapshotMonsters);
        return data;
    }

    public void ImportSnapshotData(TurnStartSnapshotData data, bool restoreRound = true)
    {
        if (data == null) return;

        hasSnapshot = true;
        snapshotCells = data.cells;
        snapshotMaxEnergy = data.maxEnergy;
        snapshotMaxActionPoint = data.maxActionPoint;
        snapshotRoundCount = data.roundCount;
        snapshotBattleProgress = data.battleProgress;
        snapshotHP = data.hp;
        snapshotArmor = data.armor;
        snapshotEnergy = data.energy;
        snapshotActionPoint = data.actionPoint;
        snapshotUsedActionPointCount = data.usedActionPointCount;
        snapshotSturdy = data.sturdy;
        snapshotAttackBuff = data.attackBuff;
        snapshotComboCount = data.comboCount;
        snapshotHand = CloneCardList(data.hand);
        snapshotDrawPile = CloneCardList(data.drawPile);
        snapshotDiscardPile = CloneCardList(data.discardPile);
        snapshotExhaustPile = CloneCardList(data.exhaustPile);
        snapshotSpecialCards = CloneCardList(data.specialCards);
        snapshotPlayerPosition = data.playerPosition;
        snapshotPlayerRotation = data.playerRotation;
        snapshotOrientation = data.orientation;
        snapshotMonsters = CloneMonsterSnapshotList(data.monsters);

        if (restoreRound && TurnManager.Instance != null)
        {
            TurnManager.Instance.RestoreRoundCount(snapshotRoundCount);
        }
    }

    public void OnSLButtonPressed()
    {
        if (GameSettingsManager.InputBlocked ||
            (BattleConditionManager.Instance && BattleConditionManager.Instance.HasWon)) return;
        if (!hasSnapshot)
        {
            Debug.LogWarning("[SLManager] 当前没有可用的存档，无法读档。");
            return;
        }

        if (onlyAllowLoadDuringPlayerTurn &&
            TurnManager.Instance != null &&
            TurnManager.Instance.CurrentTurn != TurnState.Player)
        {
            Debug.LogWarning("[SLManager] 当前不是玩家回合，暂不允许读档。");
            return;
        }

        PlayerMoveController playerMove = FindFirstObjectByType<PlayerMoveController>();
        if (playerMove != null && playerMove.IsMoving)
        {
            Debug.LogWarning("[SLManager] 玩家正在移动中，无法进行 SL 重置操作！");
            return;
        }

        ApplySnapshot();
        TurnSnapshotRestored?.Invoke();
        TurnManager.Instance.RestoreActionOrder(snapshotMonsters);
    }

    internal void ResumeBattle(SaveData save)
    {
        ImportSnapshotData(save.battle);
        ApplySnapshot();
        ImportSnapshotData(save.turnStart);
        foreach (var wave in FindObjectsByType<Guide_MonsterSummonController>(FindObjectsSortMode.None))
            wave.RestoreDeployment();
        TurnManager.Instance.RestoreActionOrder(save.battle.monsters);
    }

    static List<CollapsedCell.State> CaptureCells()
    {
        var result = new List<CollapsedCell.State>();
        foreach (var cell in FindObjectsByType<CollapsedCell>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            result.Add(cell.Capture());
        return result;
    }

    void ApplySnapshot()
    {
        var cells = new Dictionary<string, CollapsedCell>();
        foreach (var cell in FindObjectsByType<CollapsedCell>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            cells.Add(cell.Capture().key, cell);
        foreach (var state in snapshotCells) cells[state.key].Restore(state);
        RestorePlayerStats();
        RestoreCardState();
        RestorePositions();
        RestoreEnemyStates();
        BattleConditionManager.Instance?.RestoreProgress(snapshotBattleProgress);

        if (TurnManager.Instance != null)
        {
            TurnManager.Instance.RestoreRoundCount(snapshotRoundCount);
        }

        Physics.SyncTransforms();
        BattleCameraController.Instance?.FocusOnPlayerCell();

        if (logDebugInfo)
        {
            Debug.Log("[SLManager] 已恢复到回合开始时的状态。");
        }
    }

    private void RestorePlayerStats()
    {
        PlayerBuffManager.Instance?.SetSturdy(snapshotSturdy);
        PlayerBuffManager.Instance?.SetAttackBuff(snapshotAttackBuff);

        var stats = CombatStatsManager.Instance;
        if (stats == null) return;
        stats.maxHP = RunDataManager.Instance ? RunDataManager.Instance.playerMaxHP : stats.maxHP;
        stats.maxEnergy = snapshotMaxEnergy;
        stats.maxActionPoint = snapshotMaxActionPoint;
        stats.currentHP = snapshotHP;
        stats.currentArmor = snapshotArmor;
        stats.currentEnergy = snapshotEnergy;
        stats.currentActionPoint = snapshotActionPoint;
        stats.RestoreUsedActionPointCount(snapshotUsedActionPointCount);
        stats.RestorePlayerOrientation(snapshotOrientation);
        stats.TriggerStatsChanged();
    }

    private void RestoreCardState()
    {
        var cards = CardManager.Instance;
        if (cards == null) return;
        cards.RestoreDeckFromSnapshot(
            snapshotHand,
            snapshotDrawPile,
            snapshotDiscardPile,
            snapshotExhaustPile,
            snapshotSpecialCards);
        cards.RestoreComboCount(snapshotComboCount);
    }

    private void RestorePositions()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null)
        {
            Transform playerRoot = playerObj.transform.root;
            playerRoot.position = snapshotPlayerPosition;
            playerRoot.rotation = snapshotPlayerRotation;
            Physics.SyncTransforms();

            PlayerMoveController playerMove = playerObj.GetComponentInParent<PlayerMoveController>();
            if (playerMove == null)
                playerMove = FindFirstObjectByType<PlayerMoveController>();
            if (playerMove != null)
            {
                playerMove.SyncPlayerGridPositionFromTransform();
                playerMove.ForceClearHoverState();
            }
        }
    }

    private void RestoreEnemyStates()
    {
        MonsterIdentityManager[] currentMonsters =
            FindObjectsByType<MonsterIdentityManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        Dictionary<string, MonsterIdentityManager> currentById =
            new Dictionary<string, MonsterIdentityManager>();

        foreach (MonsterIdentityManager monster in currentMonsters)
        {
            if (monster != null) currentById.Add(monster.SaveKey, monster);
        }

        HashSet<MonsterIdentityManager> handledMonsters =
            new HashSet<MonsterIdentityManager>();

        foreach (MonsterStateSnapshot snapshot in snapshotMonsters)
        {
            if (!currentById.TryGetValue(snapshot.key, out var monster))
            {
                if (string.IsNullOrEmpty(snapshot.summonedBy))
                    throw new System.IO.InvalidDataException("Missing monster: " + snapshot.key);
                monster = currentById[snapshot.summonedBy]
                    .GetComponentInChildren<SummonDogAction>(true).RestoreDog(snapshot);
            }
            snapshot.ApplyTo(monster);
            handledMonsters.Add(monster);
        }

        foreach (MonsterIdentityManager monster in currentMonsters)
        {
            if (monster == null || handledMonsters.Contains(monster)) continue;

            // 本回合开始时不存在的怪物（例如之后新召唤的怪），直接移除。
            monster.gameObject.SetActive(false);
            Destroy(monster.gameObject);
        }
    }

    private List<MonsterStateSnapshot> CloneMonsterSnapshotList(List<MonsterStateSnapshot> source)
    {
        List<MonsterStateSnapshot> result = new List<MonsterStateSnapshot>();
        if (source == null) return result;

        foreach (MonsterStateSnapshot snapshot in source)
        {
            if (snapshot != null)
            {
                result.Add(snapshot.Clone());
            }
        }

        return result;
    }

    public void ClearSnapshot()
    {
        hasSnapshot = false;
        snapshotRoundCount = 0;
        snapshotBattleProgress = null;
        snapshotUsedActionPointCount = 0;
        snapshotSturdy = 0;
        snapshotAttackBuff = 0;
        snapshotComboCount = 0;
        snapshotOrientation = Vector2Int.zero;
        snapshotHand.Clear();
        snapshotDrawPile.Clear();
        snapshotDiscardPile.Clear();
        snapshotExhaustPile.Clear();
        snapshotSpecialCards.Clear();
        snapshotMonsters.Clear();
    }
}
