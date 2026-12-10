using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditorInternal;
#endif

public enum MonsterCombatCycleAdvancePolicy
{
    AfterTurn,
    AfterCombatActionExecuted
}

[Serializable]
public sealed class MonsterCombatCycleStep
{
    [SerializeField, HideInInspector]
    private MonsterCombatActionBase attack;

    [SerializeField]
    private List<MonsterCombatActionBase> actions =
        new List<MonsterCombatActionBase>();

    public IReadOnlyList<MonsterCombatActionBase> Actions =>
        actions.Count > 0
            ? actions
            : attack != null
                ? new[] { attack }
                : Array.Empty<MonsterCombatActionBase>();

    public MonsterCombatCycleStep()
    {
    }

    public MonsterCombatCycleStep(
        IEnumerable<MonsterCombatActionBase> combatActions)
    {
        if (combatActions == null)
        {
            return;
        }

        actions.AddRange(combatActions);
    }
}

[DisallowMultipleComponent]
public class MonsterCombatCycleAction :
    MonsterActionBase,
    IMonsterIntentProvider,
    IMonsterCombatActionCollectionProvider
{
    [Header("行为循环")]
    [Tooltip("每个循环项可配置同一回合内依次执行的一组战斗行为。")]
    [SerializeField, FormerlySerializedAs("attackSteps")]
    private List<MonsterCombatCycleStep> combatSteps =
        new List<MonsterCombatCycleStep>();

    [Tooltip("循环到末尾后是否回到第一个行为模式。")]
    [SerializeField] private bool loop = true;

    [Tooltip("AfterTurn 表示每个正常完成的敌方回合都推进；AfterCombatActionExecuted 只在至少一个行为真正执行后推进。")]
    [SerializeField]
    private MonsterCombatCycleAdvancePolicy advancePolicy =
        MonsterCombatCycleAdvancePolicy.AfterTurn;

    private MonsterActionManager actionManager;
    private int currentIndex;
    private bool selectionEvaluatedThisSequence;
    private bool combatActionExecutedThisSequence;

    public override MonsterActionCategory Category =>
        MonsterActionCategory.Planning;
    public override float PostActionDelay => 0f;
    public int CurrentIndex => currentIndex;
    public IReadOnlyList<MonsterCombatActionBase> IntentActions =>
        GetCurrentActions();
    public IReadOnlyList<MonsterCombatActionBase> CombatActions =>
        CollectCombatActions();

    private MonsterCombatCycleStep CurrentStep
    {
        get
        {
            if (combatSteps == null ||
                combatSteps.Count == 0 ||
                currentIndex < 0 ||
                currentIndex >= combatSteps.Count)
            {
                return null;
            }

            return combatSteps[currentIndex];
        }
    }

    public override bool CanExecute(MonsterActionContext context)
    {
        return context != null && GetCurrentActions().Count > 0;
    }

    protected override void OnStart()
    {
        selectionEvaluatedThisSequence = false;
        combatActionExecutedThisSequence = false;

        List<MonsterCombatActionBase> currentActions =
            GetCurrentActions();
        if (Context == null || currentActions.Count == 0)
        {
            if (Context != null)
            {
                Context.ActiveActions = null;
            }

            CompleteAction();
            return;
        }

        Context.ActiveActions = currentActions;
        selectionEvaluatedThisSequence = true;
        CompleteAction();
    }

    public override void OnSkipped()
    {
        if (Context != null)
        {
            Context.ActiveActions = null;
        }

        selectionEvaluatedThisSequence = false;
        combatActionExecutedThisSequence = false;
    }

    public override void ResetTurnState()
    {
        selectionEvaluatedThisSequence = false;
        combatActionExecutedThisSequence = false;

        List<MonsterCombatActionBase> currentActions =
            GetCurrentActions();
        for (int i = 0; i < currentActions.Count; i++)
        {
            currentActions[i]?.ResetTurnState();
        }
    }

    public void NotifySelectedActionFinished(
        MonsterCombatActionBase action,
        MonsterCombatExecutionResult result)
    {
        if (action == null ||
            !ContainsAction(GetCurrentActions(), action))
        {
            return;
        }

        if (result == MonsterCombatExecutionResult.Executed)
        {
            combatActionExecutedThisSequence = true;
        }
    }

    public void RestoreIndex(int index)
    {
        if (combatSteps == null || combatSteps.Count == 0)
        {
            currentIndex = 0;
            return;
        }

        currentIndex = Mathf.Clamp(index, 0, combatSteps.Count - 1);
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (actionManager == null)
        {
            return;
        }

        actionManager.OnSequenceCompleted += HandleSequenceCompleted;
    }

    private void OnDisable()
    {
        if (actionManager != null)
        {
            actionManager.OnSequenceCompleted -= HandleSequenceCompleted;
        }

        selectionEvaluatedThisSequence = false;
        combatActionExecutedThisSequence = false;
    }

    private void HandleSequenceCompleted()
    {
        bool shouldAdvance =
            selectionEvaluatedThisSequence &&
            (advancePolicy == MonsterCombatCycleAdvancePolicy.AfterTurn ||
             (advancePolicy ==
              MonsterCombatCycleAdvancePolicy.AfterCombatActionExecuted &&
              combatActionExecutedThisSequence));

        if (shouldAdvance)
        {
            Advance();
        }

        selectionEvaluatedThisSequence = false;
        combatActionExecutedThisSequence = false;
    }

    private void Advance()
    {
        if (combatSteps == null || combatSteps.Count == 0)
        {
            return;
        }

        int nextIndex = currentIndex + 1;
        if (nextIndex >= combatSteps.Count)
        {
            nextIndex = loop ? 0 : combatSteps.Count - 1;
        }

        currentIndex = nextIndex;
    }

    private List<MonsterCombatActionBase> GetCurrentActions()
    {
        List<MonsterCombatActionBase> result =
            new List<MonsterCombatActionBase>();
        MonsterCombatCycleStep step = CurrentStep;
        if (step == null || step.Actions == null)
        {
            return result;
        }

        for (int i = 0; i < step.Actions.Count; i++)
        {
            MonsterCombatActionBase action = step.Actions[i];
            if (action != null && !result.Contains(action))
            {
                result.Add(action);
            }
        }

        return result;
    }

    private List<MonsterCombatActionBase> CollectCombatActions()
    {
        List<MonsterCombatActionBase> result =
            new List<MonsterCombatActionBase>();
        HashSet<MonsterCombatActionBase> added =
            new HashSet<MonsterCombatActionBase>();
        if (combatSteps == null)
        {
            return result;
        }

        for (int i = 0; i < combatSteps.Count; i++)
        {
            MonsterCombatCycleStep step = combatSteps[i];
            if (step == null || step.Actions == null)
            {
                continue;
            }

            for (int actionIndex = 0;
                 actionIndex < step.Actions.Count;
                 actionIndex++)
            {
                MonsterCombatActionBase action =
                    step.Actions[actionIndex];
                if (action != null && added.Add(action))
                {
                    result.Add(action);
                }
            }
        }

        return result;
    }

    private static bool ContainsAction(
        IReadOnlyList<MonsterCombatActionBase> actions,
        MonsterCombatActionBase target)
    {
        if (actions == null || target == null)
        {
            return false;
        }

        for (int i = 0; i < actions.Count; i++)
        {
            if (actions[i] == target)
            {
                return true;
            }
        }

        return false;
    }

    private void ResolveReferences()
    {
        if (actionManager == null)
        {
            actionManager = GetComponent<MonsterActionManager>();
        }
    }
}

#if UNITY_EDITOR
[CustomPropertyDrawer(typeof(MonsterCombatCycleStep))]
public sealed class MonsterCombatCycleStepDrawer : PropertyDrawer
{
    private readonly Dictionary<string, ReorderableList> actionLists =
        new Dictionary<string, ReorderableList>();

    public override float GetPropertyHeight(
        SerializedProperty property,
        GUIContent label)
    {
        ReorderableList actionList = GetOrCreateList(property);
        return EditorGUIUtility.singleLineHeight +
               EditorGUIUtility.standardVerticalSpacing +
               actionList.GetHeight();
    }

    public override void OnGUI(
        Rect position,
        SerializedProperty property,
        GUIContent label)
    {
        ReorderableList actionList = GetOrCreateList(property);
        EditorGUI.BeginProperty(position, label, property);

        float lineHeight = EditorGUIUtility.singleLineHeight;
        float spacing = EditorGUIUtility.standardVerticalSpacing;
        Rect labelRect = new Rect(
            position.x,
            position.y,
            position.width,
            lineHeight);
        EditorGUI.LabelField(labelRect, label, EditorStyles.boldLabel);

        Rect listRect = new Rect(
            position.x,
            labelRect.yMax + spacing,
            position.width,
            actionList.GetHeight());
        actionList.DoList(listRect);

        EditorGUI.EndProperty();
    }

    private ReorderableList GetOrCreateList(
        SerializedProperty property)
    {
        string cacheKey =
            $"{property.serializedObject.targetObject.GetInstanceID()}:" +
            property.propertyPath;
        if (actionLists.TryGetValue(
                cacheKey,
                out ReorderableList cachedList))
        {
            return cachedList;
        }

        SerializedProperty actions =
            property.FindPropertyRelative("actions");
        ReorderableList actionList = new ReorderableList(
            actions.serializedObject,
            actions,
            draggable: true,
            displayHeader: true,
            displayAddButton: true,
            displayRemoveButton: true);

        actionList.drawHeaderCallback = rect =>
            EditorGUI.LabelField(
                rect,
                $"Combat Actions ({actions.arraySize})",
                EditorStyles.boldLabel);

        actionList.drawElementCallback =
            (rect, index, isActive, isFocused) =>
            {
                SerializedProperty element =
                    actions.GetArrayElementAtIndex(index);
                MonsterCombatActionBase action =
                    element.objectReferenceValue as
                    MonsterCombatActionBase;

                string actionID =
                    action != null &&
                    !string.IsNullOrWhiteSpace(action.ActionID)
                        ? action.ActionID
                        : "(No Action ID)";
                string tooltip = action != null
                    ? $"{action.name} [{action.GetType().Name}]"
                    : "Assign a monster combat action.";

                Rect fieldRect = new Rect(
                    rect.x,
                    rect.y + 2f,
                    rect.width,
                    EditorGUIUtility.singleLineHeight);
                EditorGUI.PropertyField(
                    fieldRect,
                    element,
                    new GUIContent(actionID, tooltip));
            };

        actionList.elementHeight =
            EditorGUIUtility.singleLineHeight + 4f;
        actionLists[cacheKey] = actionList;
        return actionList;
    }
}
#endif
