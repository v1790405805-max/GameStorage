using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Activates a fixed reinforcement wave after every monster in the first wave
/// has been defeated. The controller does not change the original death,
/// turn, or monster-action systems; it only listens to their existing events.
/// </summary>
[DefaultExecutionOrder(-250)]
[DisallowMultipleComponent]
public sealed class Guide_MonsterSummonController : MonoBehaviour
{
    [Header("首波怪物")]
    [Tooltip("这些怪物全部死亡后触发增援。必须包含本场战斗中的全部首波目标。")]
    [SerializeField] private List<MonsterIdentityManager> firstWaveMonsters =
        new List<MonsterIdentityManager>();

    [Header("增援怪物")]
    [Tooltip("首波全部死亡后按列表顺序激活的固定怪物。部署在场景中的增援会在开始时自动隐藏。")]
    [SerializeField] private List<MonsterIdentityManager> reinforcementMonsters =
        new List<MonsterIdentityManager>();

    [Header("召唤节奏")]
    [Tooltip("相邻两个增援激活之间的间隔，单位为秒。设为 0 时在同一帧依次激活。")]
    [SerializeField, Min(0f)] private float reinforcementInterval = 0.25f;

    [Header("引导界面触发")]
    [Tooltip("接收本触发节点的界面管理器。留空时自动查找场景中的实例。")]
    [SerializeField] private GuideUIManger guideUIManger;
    [Tooltip("与 GuideUIManger 中 UI Stage 的外部触发标识一致。留空时不触发界面。")]
    [SerializeField] private string guideUITriggerId = "DogWaveCleared";

    [Header("调试")]
    [Tooltip("在 Console 中记录首波清理、增援激活和 Guide UI 触发结果。")]
    [SerializeField] private bool logStateChanges = true;

    private bool waveTriggered;
    private bool waveCheckPending;
    private bool subscribedToDeaths;
    private bool missingReferenceLogged;
    private bool waitingForPlayerEndTurn;
    private bool observedPlayerActionPhase;
    private bool reinforcementsReady;

    private void Awake()
    {
        ResolveGuideUIManager();
        PrepareReinforcements();
    }

    private void OnEnable()
    {
        if (waveTriggered || subscribedToDeaths)
        {
            return;
        }

        MonsterStats.OnAnyMonsterDied += HandleAnyMonsterDied;
        subscribedToDeaths = true;
    }

    private void OnDisable()
    {
        UnsubscribeFromDeaths();
    }

    private void OnDestroy()
    {
        UnsubscribeFromDeaths();
    }

    private void Update()
    {
        if (!waitingForPlayerEndTurn)
        {
            return;
        }

        TurnManager turnManager = TurnManager.Instance;
        if (turnManager == null)
        {
            return;
        }

        if (turnManager.IsPlayerActionPhase)
        {
            observedPlayerActionPhase = true;
            return;
        }

        if (!observedPlayerActionPhase || !reinforcementsReady)
        {
            return;
        }

        waitingForPlayerEndTurn = false;
        observedPlayerActionPhase = false;
        TriggerGuideUI();
    }

    private void PrepareReinforcements()
    {
        foreach (MonsterIdentityManager monster in reinforcementMonsters)
        {
            if (monster != null && monster.gameObject.activeSelf)
            {
                monster.gameObject.SetActive(false);
            }
        }
    }

    private void HandleAnyMonsterDied()
    {
        if (waveTriggered || waveCheckPending)
        {
            return;
        }

        waveCheckPending = true;
        StartCoroutine(EvaluateWaveAfterDeathRoutine());
    }

    private IEnumerator EvaluateWaveAfterDeathRoutine()
    {
        // Wait through the current action so every death raised by the same
        // push/damage resolution is visible before evaluating the wave.
        yield return new WaitForEndOfFrame();

        waveCheckPending = false;
        if (waveTriggered || !AreAllFirstWaveMonstersDefeated())
        {
            yield break;
        }

        waveTriggered = true;
        UnsubscribeFromDeaths();

        if (logStateChanges)
        {
            Debug.Log("[Guide_MonsterSummonController] 首波怪物已全部击败，开始召唤增援。");
        }

        waitingForPlayerEndTurn = true;
        reinforcementsReady = false;
        observedPlayerActionPhase =
            TurnManager.Instance != null &&
            TurnManager.Instance.IsPlayerActionPhase;
        StartCoroutine(SummonReinforcementsRoutine());
    }

    private bool AreAllFirstWaveMonstersDefeated()
    {
        if (firstWaveMonsters == null || firstWaveMonsters.Count == 0)
        {
            LogMissingReferences("首波怪物列表为空，无法判断首波是否结束。");
            return false;
        }

        foreach (MonsterIdentityManager monster in firstWaveMonsters)
        {
            if (monster == null)
            {
                LogMissingReferences("首波怪物列表包含空引用，无法判断首波是否结束。");
                return false;
            }

            MonsterStats stats = monster.GetComponent<MonsterStats>();
            if (stats == null)
            {
                LogMissingReferences($"怪物 [{monster.monsterId}] 缺少 MonsterStats 组件。");
                return false;
            }

            if (!stats.IsDead)
            {
                return false;
            }
        }

        return true;
    }

    private IEnumerator SummonReinforcementsRoutine()
    {
        if (reinforcementMonsters == null || reinforcementMonsters.Count == 0)
        {
            LogMissingReferences("增援怪物列表为空，没有可激活的增援。");
        }
        else
        {
            for (int i = 0; i < reinforcementMonsters.Count; i++)
            {
                ActivateReinforcement(reinforcementMonsters[i]);

                if (reinforcementInterval > 0f &&
                    i < reinforcementMonsters.Count - 1)
                {
                    yield return new WaitForSecondsRealtime(reinforcementInterval);
                }
            }
        }

        reinforcementsReady = true;

        if (logStateChanges)
        {
            Debug.Log(
                "[Guide_MonsterSummonController] 增援已激活，等待玩家结束当前回合后触发 Guide UI。");
        }
    }

    private void ActivateReinforcement(MonsterIdentityManager monster)
    {
        if (monster == null)
        {
            LogMissingReferences("增援怪物列表包含空引用。");
            return;
        }

        if (!monster.gameObject.activeSelf)
        {
            monster.gameObject.SetActive(true);
        }

        MonsterActionManager actionManager = monster.GetComponent<MonsterActionManager>();
        if (actionManager != null)
        {
            TurnManager.Instance?.RegisterEnemyBehaviour(actionManager);
        }

        if (logStateChanges)
        {
            Debug.Log(
                $"[Guide_MonsterSummonController] 已召唤增援 [{monster.monsterId}]。");
        }
    }

    private void TriggerGuideUI()
    {
        if (string.IsNullOrEmpty(guideUITriggerId))
        {
            return;
        }

        ResolveGuideUIManager();
        if (guideUIManger == null)
        {
            LogMissingReferences("场景中未找到 GuideUIManger，无法触发增援界面。");
            return;
        }

        if (!guideUIManger.TriggerExternalStages(guideUITriggerId))
        {
            LogMissingReferences(
                $"未找到外部触发标识为 [{guideUITriggerId}] 的 Guide UI Stage。");
            return;
        }

        if (logStateChanges)
        {
            Debug.Log(
                $"[Guide_MonsterSummonController] 已触发 Guide UI [{guideUITriggerId}]。");
        }
    }

    private void ResolveGuideUIManager()
    {
        if (guideUIManger != null)
        {
            return;
        }

        guideUIManger = GuideUIManger.Instance;
        if (guideUIManger == null)
        {
            guideUIManger = FindFirstObjectByType<GuideUIManger>();
        }
    }

    private void UnsubscribeFromDeaths()
    {
        if (!subscribedToDeaths)
        {
            return;
        }

        MonsterStats.OnAnyMonsterDied -= HandleAnyMonsterDied;
        subscribedToDeaths = false;
    }

    private void LogMissingReferences(string message)
    {
        if (missingReferenceLogged)
        {
            return;
        }

        missingReferenceLogged = true;
        Debug.LogError($"[Guide_MonsterSummonController] {message}");
    }
}
