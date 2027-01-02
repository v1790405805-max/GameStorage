using System;
using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

public enum QuestConditionType
{
    TutorialPhase1Done,     // 教学一阶段：打出反击牌且怪物行动完进入下一回合
    KillAllMonsters,        // 击杀当前场上所有怪物
    KillMonstersByName,     // 击杀所有名字包含指定关键词的怪
    KillMonstersByTag,      // 击杀所有指定 Tag 的怪
    ReachGridPosition       // 玩家到达指定地格
}

[Serializable]
public class BattleQuestData
{
    public string description;
    public QuestConditionType conditionType;

    [Tooltip("当类型为 KillMonstersByTag 时填写 Unity 的 Tag 名称")]
    public string targetTag;

    [Tooltip("当类型为 KillMonstersByName 时填写怪物在 Hierarchy 中的名称关键词")]
    public string targetNameKeyword;

    [Tooltip("当类型为 ReachGridPosition 时，直接把目标地格物体拖到这里")]
    public GameObject targetGridCell;

    [HideInInspector] public bool isCompleted = false;
    [HideInInspector] public QuestItemUI uiInstance;
}

[Serializable]
public class QuestStageData
{
    public string stageName = "阶段";
    public List<BattleQuestData> quests = new List<BattleQuestData>();
}

public class BattleQuestManager : MonoBehaviour
{
    public static BattleQuestManager Instance { get; private set; }

    [Header("UI 引用")]
    public Transform questContainer;      // 左上角任务栏父容器（挂 VerticalLayoutGroup）
    public GameObject questItemPrefab;    // 挂载了 QuestItemUI 的预制体

    [Header("滑入滑出动效配置")]
    [Tooltip("拖入包含背景和任务目标的整个面板（即 Hierarchy 中的【左上信息栏】）")]
    public RectTransform questPanelRoot;
    [Tooltip("从第几个阶段开始才显示任务栏（从 0 开始计：0=第一阶段就显示，1=第二阶段才滑出）")]
    public int firstVisibleStageIndex = 1;
    [Tooltip("隐藏时向左缩进的距离（像素）")]
    public float hiddenOffsetX = -380f;
    [Tooltip("滑出和收回的动画时长（秒）")]
    public float slideDuration = 0.4f;

    [Header("关卡任务阶段配置（普通关配1个阶段，教学关配多个阶段）")]
    public List<QuestStageData> stages = new List<QuestStageData>();

    private BattleConditionManager battle;
    private PlayerMoveController player;
    private bool started;

    private CanvasGroup panelCanvasGroup;
    private int currentStageIndex = 0;
    public int CurrentQuestStage => currentStageIndex + 1;
    private bool isTransitioningStage = false;
    private bool tutorialCounterCardPlayed = false;

    private Vector2 panelShownPos;
    private Vector2 panelHiddenPos;
    private bool isPanelShown = false;

    private void Awake()
    {
        Instance = this;

        if (questPanelRoot != null)
        {
            panelShownPos = questPanelRoot.anchoredPosition;
            panelHiddenPos = new Vector2(panelShownPos.x + hiddenOffsetX, panelShownPos.y);

            panelCanvasGroup = questPanelRoot.GetComponent<CanvasGroup>();
            if (panelCanvasGroup == null)
            {
                panelCanvasGroup = questPanelRoot.gameObject.AddComponent<CanvasGroup>();
            }
        }
    }

    private void OnGuideBehaviorStarted(GuideBehavior behavior)
    {
        if (behavior != null && behavior.BehaviorName == "第二回合提示")
        {
            CheckCondition(QuestConditionType.TutorialPhase1Done);
        }
    }

    private void OnEnable()
    {
        if (GuideManager.Instance != null)
            GuideManager.Instance.GuideBehaviorStarted += OnGuideBehaviorStarted;
        MonsterStats.OnAnyMonsterDied += OnMonsterDied;
        if (started) SubscribeToObjectives();
    }

    private void OnDisable()
    {
        if (GuideManager.Instance != null)
            GuideManager.Instance.GuideBehaviorStarted -= OnGuideBehaviorStarted;
        MonsterStats.OnAnyMonsterDied -= OnMonsterDied;
        if (battle != null) battle.ConditionCompleted -= OnConditionCompleted;
        if (player != null) player.MovementCompleted -= OnMovementCompleted;
    }

    private void SubscribeToObjectives()
    {
        battle = BattleConditionManager.Instance;
        player = FindFirstObjectByType<PlayerMoveController>();
        if (battle != null) battle.ConditionCompleted += OnConditionCompleted;
        if (player != null) player.MovementCompleted += OnMovementCompleted;
    }

    private void OnConditionCompleted(BattleConditionManager.ConditionType type, CellManager cell)
    {
        if (type == BattleConditionManager.ConditionType.ReachGridPosition && cell != null)
            NotifyPlayerMovedToTile(cell.gameObject);
        else if (type == BattleConditionManager.ConditionType.KillAllMonsters)
            CheckCondition(QuestConditionType.KillAllMonsters, confirmed: true);
    }

    private void OnMovementCompleted(CellManager cell)
    {
        // Standalone travel quests still work without a battle objective.
        if (battle != null && battle.HasCondition(BattleConditionManager.ConditionType.ReachGridPosition, cell))
            return;
        NotifyPlayerMovedToTile(cell.gameObject);
    }

    private void Start()
    {
        started = true;
        SubscribeToObjectives();
        if (stages.Count > 0)
        {
            bool shouldShowInitially = firstVisibleStageIndex <= 0;
            SetPanelImmediateState(shouldShowInitially);
            LoadStage(0, playFlash: false);
        }
    }

    private void SetPanelImmediateState(bool visible)
    {
        isPanelShown = visible;
        if (questPanelRoot == null) return;

        questPanelRoot.DOKill();
        questPanelRoot.gameObject.SetActive(true);
        questPanelRoot.anchoredPosition = visible ? panelShownPos : panelHiddenPos;

        if (panelCanvasGroup != null)
        {
            panelCanvasGroup.DOKill();
            panelCanvasGroup.alpha = visible ? 1f : 0f;
            panelCanvasGroup.blocksRaycasts = visible;
        }
    }

    private void SlidePanelIn(Action onComplete = null)
    {
        if (questPanelRoot == null)
        {
            onComplete?.Invoke();
            return;
        }

        isPanelShown = true;
        questPanelRoot.DOKill();
        questPanelRoot.gameObject.SetActive(true);
        questPanelRoot.anchoredPosition = panelHiddenPos;

        if (panelCanvasGroup != null)
        {
            panelCanvasGroup.DOKill();
            panelCanvasGroup.alpha = 0f;
            panelCanvasGroup.blocksRaycasts = true;
            panelCanvasGroup.DOFade(1f, slideDuration).SetEase(Ease.OutCubic);
        }

        questPanelRoot.DOAnchorPos(panelShownPos, slideDuration)
            .SetEase(Ease.OutCubic)
            .OnComplete(() => onComplete?.Invoke());
    }

    private void SlidePanelOut(Action onComplete = null)
    {
        if (questPanelRoot == null || !isPanelShown)
        {
            onComplete?.Invoke();
            return;
        }

        isPanelShown = false;
        questPanelRoot.DOKill();
        float outDuration = slideDuration * 0.85f;

        if (panelCanvasGroup != null)
        {
            panelCanvasGroup.DOKill();
            panelCanvasGroup.blocksRaycasts = false;
            panelCanvasGroup.DOFade(0f, outDuration).SetEase(Ease.InCubic);
        }

        questPanelRoot.DOAnchorPos(panelHiddenPos, outDuration)
            .SetEase(Ease.InCubic)
            .OnComplete(() => onComplete?.Invoke());
    }

    private void LoadStage(int index, bool playFlash)
    {
        currentStageIndex = index;
        isTransitioningStage = false;

        foreach (Transform child in questContainer)
        {
            Destroy(child.gameObject);
        }

        QuestStageData stage = stages[currentStageIndex];
        foreach (var q in stage.quests)
        {
            q.isCompleted = false;
            GameObject obj = Instantiate(questItemPrefab, questContainer);
            QuestItemUI itemUI = obj.GetComponent<QuestItemUI>();
            itemUI.Setup(q.description, playFlash);
            q.uiInstance = itemUI;
        }
    }

    // ==================== 外部事件触发入口 ====================

    public void NotifyTutorialCounterCardPlayed()
    {
        tutorialCounterCardPlayed = true;
    }

    public void NotifyNewPlayerTurnStarted()
    {
        if (tutorialCounterCardPlayed)
        {
            CheckCondition(QuestConditionType.TutorialPhase1Done);
        }
    }

    private void OnMonsterDied()
    {
        Invoke(nameof(EvaluateMonsterQuests), 0.05f);
    }

    private void EvaluateMonsterQuests()
    {
        if (battle == null || !battle.HasCondition(BattleConditionManager.ConditionType.KillAllMonsters))
            CheckCondition(QuestConditionType.KillAllMonsters);
        CheckCondition(QuestConditionType.KillMonstersByName);
        CheckCondition(QuestConditionType.KillMonstersByTag);
    }

    public void NotifyPlayerMovedToTile(GameObject landedTile)
    {
        if (currentStageIndex >= stages.Count || isTransitioningStage || landedTile == null) return;

        foreach (var q in stages[currentStageIndex].quests)
        {
            if (!q.isCompleted && q.conditionType == QuestConditionType.ReachGridPosition)
            {
                if (q.targetGridCell == landedTile)
                {
                    CompleteQuest(q);
                }
            }
        }
    }

    public void NotifyPlayerMovedToWorldPos(Vector3 playerWorldPos)
    {
        if (currentStageIndex >= stages.Count || isTransitioningStage) return;

        foreach (var q in stages[currentStageIndex].quests)
        {
            if (!q.isCompleted && q.conditionType == QuestConditionType.ReachGridPosition && q.targetGridCell != null)
            {
                Vector3 targetPos = q.targetGridCell.transform.position;
                float distXZ = Vector2.Distance(
                    new Vector2(playerWorldPos.x, playerWorldPos.z),
                    new Vector2(targetPos.x, targetPos.z)
                );

                if (distXZ < 0.5f)
                {
                    CompleteQuest(q);
                }
            }
        }
    }

    // ==================== 核心判定逻辑 ====================

    private void CheckCondition(QuestConditionType type, bool confirmed = false)
    {
        if (currentStageIndex >= stages.Count || isTransitioningStage) return;

        foreach (var q in stages[currentStageIndex].quests)
        {
            if (q.isCompleted || q.conditionType != type) continue;

            bool met = false;
            switch (type)
            {
                case QuestConditionType.TutorialPhase1Done:
                    met = true;
                    break;

                case QuestConditionType.KillAllMonsters:
                    if (confirmed)
                    {
                        met = true;
                        break;
                    }
                    MonsterStats[] allMonsters = FindObjectsByType<MonsterStats>(FindObjectsSortMode.None);
                    bool anyAlive = false;
                    foreach (var m in allMonsters)
                    {
                        if (!m.IsDead)
                        {
                            anyAlive = true;
                            break;
                        }
                    }
                    met = !anyAlive;
                    break;

                case QuestConditionType.KillMonstersByName:
                    if (string.IsNullOrEmpty(q.targetNameKeyword)) break;
                    MonsterStats[] aliveByName = FindObjectsByType<MonsterStats>(FindObjectsSortMode.None);
                    bool anyNameAlive = false;
                    foreach (var m in aliveByName)
                    {
                        if (!m.IsDead && m.gameObject.name.Contains(q.targetNameKeyword))
                        {
                            anyNameAlive = true;
                            break;
                        }
                    }
                    met = !anyNameAlive;
                    break;

                case QuestConditionType.KillMonstersByTag:
                    if (string.IsNullOrEmpty(q.targetTag)) break;
                    MonsterStats[] aliveByTag = FindObjectsByType<MonsterStats>(FindObjectsSortMode.None);
                    bool anyTagAlive = false;
                    foreach (var m in aliveByTag)
                    {
                        if (!m.IsDead && m.gameObject.CompareTag(q.targetTag))
                        {
                            anyTagAlive = true;
                            break;
                        }
                    }
                    met = !anyTagAlive;
                    break;
            }

            if (met) CompleteQuest(q);
        }
    }

    private void CompleteQuest(BattleQuestData quest)
    {
        quest.isCompleted = true;

        bool allDone = true;
        foreach (var q in stages[currentStageIndex].quests)
        {
            if (!q.isCompleted)
            {
                allDone = false;
                break;
            }
        }

        bool hasNextStage = (currentStageIndex + 1) < stages.Count;
        if (allDone && hasNextStage)
        {
            isTransitioningStage = true;
            int nextIndex = currentStageIndex + 1;
            bool nextStageShouldShow = nextIndex >= firstVisibleStageIndex;

            // 如果当前面板还处于隐藏状态（比如刚结束隐藏的第一阶段，正要进入第二阶段）
            if (!isPanelShown)
            {
                LoadStage(nextIndex, playFlash: false);
                if (nextStageShouldShow)
                {
                    SlidePanelIn();
                }
                return;
            }

            // 面板当前可见：先播放任务打勾+粒子动画 -> 整个面板向左收回 -> 刷新下一阶段任务 -> 面板从左侧滑出
            quest.uiInstance.PlayCompleteAnimation(() =>
            {
                SlidePanelOut(() =>
                {
                    LoadStage(nextIndex, playFlash: false);
                    if (nextStageShouldShow)
                    {
                        SlidePanelIn();
                    }
                });
            });
        }
        else
        {
            quest.uiInstance.PlayCompleteAnimation();
        }
    }
}
#if UNITY_EDITOR
[UnityEditor.CustomPropertyDrawer(typeof(BattleQuestData))]
public class BattleQuestDataDrawer : UnityEditor.PropertyDrawer
{
    public override float GetPropertyHeight(UnityEditor.SerializedProperty property, GUIContent label)
    {
        if (!property.isExpanded)
            return UnityEditor.EditorGUIUtility.singleLineHeight;

        int lineCount = 3;
        var typeProp = property.FindPropertyRelative("conditionType");
        var conditionType = (QuestConditionType)typeProp.enumValueIndex;

        if (conditionType == QuestConditionType.KillMonstersByTag ||
            conditionType == QuestConditionType.KillMonstersByName ||
            conditionType == QuestConditionType.ReachGridPosition)
        {
            lineCount += 1;
        }

        return lineCount * UnityEditor.EditorGUIUtility.singleLineHeight
             + (lineCount - 1) * UnityEditor.EditorGUIUtility.standardVerticalSpacing + 4f;
    }

    public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
    {
        UnityEditor.EditorGUI.BeginProperty(position, label, property);

        float lineHeight = UnityEditor.EditorGUIUtility.singleLineHeight;
        float spacing = UnityEditor.EditorGUIUtility.standardVerticalSpacing;

        Rect foldoutRect = new Rect(position.x, position.y, position.width, lineHeight);
        property.isExpanded = UnityEditor.EditorGUI.Foldout(foldoutRect, property.isExpanded, label, true);

        if (property.isExpanded)
        {
            UnityEditor.EditorGUI.indentLevel++;

            var descProp = property.FindPropertyRelative("description");
            var typeProp = property.FindPropertyRelative("conditionType");

            Rect descRect = new Rect(position.x, position.y + (lineHeight + spacing) * 1, position.width, lineHeight);
            UnityEditor.EditorGUI.PropertyField(descRect, descProp, new GUIContent("任务描述 (Description)"));

            Rect typeRect = new Rect(position.x, position.y + (lineHeight + spacing) * 2, position.width, lineHeight);
            UnityEditor.EditorGUI.PropertyField(typeRect, typeProp, new GUIContent("完成条件 (Condition Type)"));

            var conditionType = (QuestConditionType)typeProp.enumValueIndex;
            Rect extraRect = new Rect(position.x, position.y + (lineHeight + spacing) * 3, position.width, lineHeight);

            switch (conditionType)
            {
                case QuestConditionType.KillMonstersByTag:
                    UnityEditor.EditorGUI.PropertyField(extraRect, property.FindPropertyRelative("targetTag"), new GUIContent("目标怪物 Tag"));
                    break;
                case QuestConditionType.KillMonstersByName:
                    UnityEditor.EditorGUI.PropertyField(extraRect, property.FindPropertyRelative("targetNameKeyword"), new GUIContent("怪物名称关键词"));
                    break;
                case QuestConditionType.ReachGridPosition:
                    UnityEditor.EditorGUI.PropertyField(extraRect, property.FindPropertyRelative("targetGridCell"), new GUIContent("目标地格物体"));
                    break;
            }

            UnityEditor.EditorGUI.indentLevel--;
        }

        UnityEditor.EditorGUI.EndProperty();
    }
}
#endif