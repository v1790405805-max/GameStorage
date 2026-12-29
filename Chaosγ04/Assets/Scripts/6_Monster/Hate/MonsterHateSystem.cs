using System.Collections.Generic;
using UnityEngine;

public enum MonsterTargetKind
{
    Self,
    Player,
    Monster
}

public sealed class MonsterTarget
{
    public MonsterTargetKind Kind { get; }
    public CellManager Cell { get; }
    public MonsterIdentityManager Monster { get; }

    public bool IsSelf => Kind == MonsterTargetKind.Self;
    public bool IsPlayer => Kind == MonsterTargetKind.Player;

    public string Key =>
        IsSelf
            ? "Self"
            : IsPlayer
            ? MonsterHateSystem.PlayerTargetKey
            : (Monster != null && !string.IsNullOrEmpty(Monster.monsterId)
                ? Monster.monsterId
                : Monster != null
                    ? Monster.GetInstanceID().ToString()
                    : "Unknown");

    public string DisplayName =>
        IsSelf
            ? "Self"
            : IsPlayer
            ? "Player"
            : (Monster != null ? Monster.monsterId : "Unknown Monster");

    public MonsterTarget(MonsterTargetKind kind, CellManager cell, MonsterIdentityManager monster)
    {
        Kind = kind;
        Cell = cell;
        Monster = monster;
    }

    public static MonsterTarget ForSelf(
        CellManager cell,
        MonsterIdentityManager self)
    {
        return new MonsterTarget(MonsterTargetKind.Self, cell, self);
    }

    public static MonsterTarget ForPlayer(CellManager cell)
    {
        return new MonsterTarget(MonsterTargetKind.Player, cell, null);
    }
}

public sealed class MonsterHateDebugEntry
{
    public string TargetKey { get; }
    public string DisplayName { get; }
    public int Distance { get; }
    public int BaselineHate { get; }
    public int HitHate { get; }
    public int ProximityHate { get; }

    public bool HasDistance => Distance != int.MaxValue;
    public int TotalHate => BaselineHate + HitHate + ProximityHate;

    public MonsterHateDebugEntry(
        string targetKey,
        string displayName,
        int distance,
        int baselineHate,
        int hitHate,
        int proximityHate)
    {
        TargetKey = targetKey;
        DisplayName = displayName;
        Distance = distance;
        BaselineHate = baselineHate;
        HitHate = hitHate;
        ProximityHate = proximityHate;
    }
}

/// <summary>
/// Per-monster aggro state. A target score is:
/// baseline hate (initial faction hate)
/// + hit hate (accumulated from being attacked)
/// + current proximity hate (+3 at distance 1, +2 at distance 2, +1 at distance 3).
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterHateSystem : MonoBehaviour
{
    public const string PlayerTargetKey = "Player";

    private readonly Dictionary<string, int> baselineHateScores = new Dictionary<string, int>();
    private readonly Dictionary<string, int> hitHateScores = new Dictionary<string, int>();
    private MonsterIdentityManager selfIdentity;
    private BaseHateManager baseHateManager;
    private bool baselineApplied;

    [System.Serializable]
    public struct SavedScore
    {
        public string target;
        public int baseline, hits;
    }

    internal void CaptureScores(MonsterStateSnapshot snapshot)
    {
        snapshot.baselineApplied = baselineApplied;
        var targets = new HashSet<string>(baselineHateScores.Keys);
        targets.UnionWith(hitHateScores.Keys);
        foreach (var key in targets)
        {
            baselineHateScores.TryGetValue(key, out int baseline);
            hitHateScores.TryGetValue(key, out int hits);
            snapshot.hate.Add(new SavedScore { target = key, baseline = baseline, hits = hits });
        }
    }

    internal void RestoreScores(MonsterStateSnapshot snapshot)
    {
        baselineApplied = snapshot.baselineApplied;
        baselineHateScores.Clear();
        hitHateScores.Clear();
        foreach (var score in snapshot.hate)
        {
            AddBaselineHate(score.target, score.baseline);
            AddHitHate(score.target, score.hits);
        }
    }

    private void Awake()
    {
        selfIdentity = GetComponent<MonsterIdentityManager>();
        baseHateManager = GetComponent<BaseHateManager>();
    }

    public static MonsterHateSystem EnsureOn(MonsterIdentityManager monster)
    {
        if (monster == null)
        {
            return null;
        }

        MonsterHateSystem system = monster.GetComponent<MonsterHateSystem>();
        if (system == null)
        {
            system = monster.gameObject.AddComponent<MonsterHateSystem>();
        }

        return system;
    }

    public void RegisterHit(MonsterIdentityManager attacker)
    {
        if (attacker != null && selfIdentity != null && selfIdentity.IsHostileTo(attacker))
        {
            AddHitHate(GetMonsterKey(attacker), 5);
        }
        else
        {
            AddHitHate(PlayerTargetKey, 5);
        }
    }

    public void AddBaselineHateForPlayer(int amount)
    {
        AddBaselineHate(PlayerTargetKey, amount);
    }

    public List<MonsterTarget> GetHostileTargets(GridManager gridManager)
    {
        List<MonsterTarget> targets = new List<MonsterTarget>();
        if (selfIdentity == null || gridManager == null)
        {
            return targets;
        }

        EnsureBaselineHate();

        MonsterIdentitySystem monsterSystem = MonsterIdentitySystem.Instance;
        if (monsterSystem != null)
        {
            foreach (MonsterIdentityManager other in monsterSystem.GetAllMonsters())
            {
                if (other == null ||
                    other == selfIdentity ||
                    !other.gameObject.activeInHierarchy ||
                    !selfIdentity.IsHostileTo(other))
                {
                    continue;
                }

                CellManager cell = MonsterGridNavigation.FindMonsterCell(gridManager, other);
                if (cell != null)
                {
                    targets.Add(new MonsterTarget(MonsterTargetKind.Monster, cell, other));
                }
            }
        }

        if (selfIdentity.IsHostileToPlayer())
        {
            CellManager playerCell = MonsterGridNavigation.FindPlayerCell(gridManager);
            if (playerCell != null)
            {
                targets.Add(new MonsterTarget(MonsterTargetKind.Player, playerCell, null));
            }
        }

        return targets;
    }

    public bool TrySelectTarget(
        GridManager gridManager,
        int maxPathDistance,
        bool includePlayer,
        out MonsterTarget selectedTarget,
        out int selectedDistance,
        out int selectedHate,
        bool ignoreUnitBlockers = false)
    {
        selectedTarget = null;
        selectedDistance = int.MaxValue;
        selectedHate = 0;

        if (selfIdentity == null || gridManager == null || maxPathDistance < 0)
        {
            return false;
        }

        gridManager.EnsureGridSystemInitialized();

        CellManager selfCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);
        if (selfCell == null)
        {
            return false;
        }

        int bestHate = int.MinValue;
        int bestDistance = int.MaxValue;

        foreach (MonsterTarget target in GetHostileTargets(gridManager))
        {
            if (target.IsPlayer && !includePlayer)
            {
                continue;
            }

            int distance = MonsterGridNavigation.GetPathDistance(
                gridManager,
                selfIdentity,
                selfCell,
                target.Cell,
                ignoreUnitBlockers: ignoreUnitBlockers);

            if (distance == int.MaxValue || distance > maxPathDistance)
            {
                continue;
            }

            int hate = GetTotalHate(target, distance);

            bool better =
                hate > bestHate ||
                (hate == bestHate && distance < bestDistance);

            if (better)
            {
                bestHate = hate;
                bestDistance = distance;
                selectedTarget = target;
                selectedDistance = distance;
                selectedHate = hate;
            }
        }

        return selectedTarget != null;
    }

    public int GetBaselineHate(MonsterTarget target)
    {
        if (target == null)
        {
            return 0;
        }

        return baselineHateScores.TryGetValue(target.Key, out int hate) ? hate : 0;
    }

    public int GetHitHate(MonsterTarget target)
    {
        if (target == null)
        {
            return 0;
        }

        return hitHateScores.TryGetValue(target.Key, out int hate) ? hate : 0;
    }

    public int GetTotalHate(MonsterTarget target, int distance)
    {
        return GetBaselineHate(target) + GetHitHate(target) + GetProximityHate(distance);
    }

    /// <summary>
    /// Read-only snapshot for the custom Inspector during Play mode.
    /// </summary>
    public List<MonsterHateDebugEntry> BuildDebugSnapshot(GridManager gridManager)
    {
        List<MonsterHateDebugEntry> result = new List<MonsterHateDebugEntry>();
        if (selfIdentity == null)
        {
            return result;
        }

        if (!Application.isPlaying)
        {
            return result;
        }

        EnsureBaselineHate();

        HashSet<string> coveredKeys = new HashSet<string>();
        if (gridManager != null)
        {
            gridManager.EnsureGridSystemInitialized();
            CellManager selfCell = MonsterGridNavigation.FindMonsterCell(gridManager, selfIdentity);

            foreach (MonsterTarget target in GetHostileTargets(gridManager))
            {
                int distance = selfCell == null
                    ? int.MaxValue
                    : MonsterGridNavigation.GetPathDistance(
                        gridManager,
                        selfIdentity,
                        selfCell,
                        target.Cell);

                int baselineHate = GetBaselineHate(target);
                int hitHate = GetHitHate(target);
                int proximityHate = GetProximityHate(distance);
                result.Add(new MonsterHateDebugEntry(
                    target.Key,
                    target.DisplayName,
                    distance,
                    baselineHate,
                    hitHate,
                    proximityHate));
                coveredKeys.Add(target.Key);
            }
        }

        HashSet<string> allHateKeys = new HashSet<string>(baselineHateScores.Keys);
        allHateKeys.UnionWith(hitHateScores.Keys);

        foreach (string hateKey in allHateKeys)
        {
            if (coveredKeys.Contains(hateKey))
            {
                continue;
            }

            int baselineHate = baselineHateScores.TryGetValue(hateKey, out int storedBaseline)
                ? storedBaseline
                : 0;
            int hitHate = hitHateScores.TryGetValue(hateKey, out int storedHit)
                ? storedHit
                : 0;

            result.Add(new MonsterHateDebugEntry(
                hateKey,
                hateKey,
                int.MaxValue,
                baselineHate,
                hitHate,
                0));
        }

        result.Sort((left, right) =>
        {
            int totalCompare = right.TotalHate.CompareTo(left.TotalHate);
            if (totalCompare != 0)
            {
                return totalCompare;
            }

            return string.Compare(left.DisplayName, right.DisplayName, System.StringComparison.Ordinal);
        });

        return result;
    }

    private int GetProximityHate(int distance)
    {
        switch (distance)
        {
            case 1:
                return 10;
            case 2:
                return 5;
            case 3:
                return 2;
            default:
                return 0;
        }
    }

    private void EnsureBaselineHate()
    {
        if (baselineApplied || selfIdentity == null)
        {
            return;
        }

        if (baseHateManager == null)
        {
            baseHateManager = GetComponent<BaseHateManager>();
        }

        if (baseHateManager == null)
        {
            return;
        }

        baselineApplied = true;

        MonsterIdentitySystem monsterSystem = MonsterIdentitySystem.Instance;
        if (monsterSystem == null)
        {
            return;
        }

        foreach (MonsterIdentityManager other in monsterSystem.GetAllMonsters())
        {
            if (other != null &&
                other != selfIdentity &&
                selfIdentity.IsHostileTo(other))
            {
                int baselineHate = baseHateManager.GetHate(other.faction);
                if (baselineHate != 0)
                {
                    AddBaselineHate(GetMonsterKey(other), baselineHate);
                }
            }
        }

        if (selfIdentity.IsHostileToPlayer())
        {
            int playerBaselineHate = baseHateManager.GetPlayerHate();
            if (playerBaselineHate != 0)
            {
                AddBaselineHate(PlayerTargetKey, playerBaselineHate);
            }
        }
    }

    private void AddBaselineHate(string targetKey, int amount)
    {
        AddHate(baselineHateScores, targetKey, amount);
    }

    private void AddHitHate(string targetKey, int amount)
    {
        AddHate(hitHateScores, targetKey, amount);
    }

    private static void AddHate(Dictionary<string, int> hateTable, string targetKey, int amount)
    {
        if (string.IsNullOrEmpty(targetKey) || amount == 0)
        {
            return;
        }

        if (hateTable.TryGetValue(targetKey, out int current))
        {
            hateTable[targetKey] = current + amount;
        }
        else
        {
            hateTable[targetKey] = amount;
        }
    }

    private string GetMonsterKey(MonsterIdentityManager monster)
    {
        if (monster == null)
        {
            return string.Empty;
        }

        return string.IsNullOrEmpty(monster.monsterId)
            ? monster.GetInstanceID().ToString()
            : monster.monsterId;
    }
}
