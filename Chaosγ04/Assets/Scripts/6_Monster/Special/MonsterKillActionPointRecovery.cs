using System;
using UnityEngine;

/// <summary>
/// 指定怪物被击杀后，将行动点恢复为指定值，并在当前场景内持续生效。
/// 该组件应挂在不会被目标怪物死亡流程禁用的场景对象上。
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterKillActionPointRecovery : MonoBehaviour
{
    [Header("触发条件")]
    [Tooltip("目标怪物的 GameObject 名称或 MonsterIdentityManager.monsterId")]
    [SerializeField] private string targetMonsterName;

    [Header("行动点恢复")]
    [SerializeField, Min(1)] private int restoredActionPoint = 5;

    private CombatStatsManager combatStats;
    private bool isActiveInCurrentScene;
    private bool isRestoring;

    private void OnEnable()
    {
        combatStats = CombatStatsManager.Instance;
        MonsterStats.OnAnyMonsterDiedWithStats += HandleMonsterDied;

        if (combatStats != null)
        {
            combatStats.OnStatsChanged += HandleStatsChanged;
        }
    }

    private void OnDisable()
    {
        MonsterStats.OnAnyMonsterDiedWithStats -= HandleMonsterDied;

        if (combatStats != null)
        {
            combatStats.OnStatsChanged -= HandleStatsChanged;
        }
    }

    private void HandleMonsterDied(MonsterStats monster)
    {
        if (isActiveInCurrentScene || !IsTargetMonster(monster))
        {
            return;
        }

        isActiveInCurrentScene = true;
        RestoreActionPoint();
        Debug.Log($"[MonsterKillActionPointRecovery] 已击杀 {targetMonsterName}，当前场景行动点耗尽后将恢复至 {restoredActionPoint}。");
    }

    private void HandleStatsChanged()
    {
        if (!isActiveInCurrentScene || isRestoring)
        {
            return;
        }

        if (combatStats == null)
        {
            combatStats = CombatStatsManager.Instance;
        }

        if (combatStats != null && combatStats.currentActionPoint <= 0)
        {
            RestoreActionPoint();
        }
    }

    private void RestoreActionPoint()
    {
        if (isRestoring)
        {
            return;
        }

        if (combatStats == null)
        {
            combatStats = CombatStatsManager.Instance;
        }

        if (combatStats == null)
        {
            return;
        }

        isRestoring = true;
        combatStats.currentActionPoint = Mathf.Max(1, restoredActionPoint);
        combatStats.TriggerStatsChanged();
        isRestoring = false;
    }

    private bool IsTargetMonster(MonsterStats monster)
    {
        if (monster == null || string.IsNullOrWhiteSpace(targetMonsterName))
        {
            return false;
        }

        string targetName = targetMonsterName.Trim();
        string objectName = monster.gameObject.name;
        if (MatchesName(objectName, targetName) ||
            MatchesName(RemoveCloneSuffix(objectName), targetName))
        {
            return true;
        }

        MonsterIdentityManager identity = monster.GetComponent<MonsterIdentityManager>();
        return identity != null && MatchesName(identity.monsterId, targetName);
    }

    private static bool MatchesName(string candidate, string target)
    {
        return !string.IsNullOrEmpty(candidate) &&
               string.Equals(candidate, target, StringComparison.OrdinalIgnoreCase);
    }

    private static string RemoveCloneSuffix(string objectName)
    {
        int cloneIndex = objectName.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase);
        return cloneIndex >= 0
            ? objectName.Substring(0, cloneIndex).Trim()
            : objectName;
    }
}
