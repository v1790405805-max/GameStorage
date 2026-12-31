using System.Collections.Generic;
using UnityEngine;

/// <summary>组内共享警报和显示边界，不共享仇恨、攻击目标或行动次数。</summary>
[DefaultExecutionOrder(100)]
public sealed class MonsterWarnGroup : MonoBehaviour
{
    [Header("警戒群组设置")]
    [Tooltip("拖入共享警戒范围的怪物。任一成员发现敌人后，全组进入战斗，各自按仇恨选择目标。")]
    [SerializeField] private List<MonsterWarnAction> members = new List<MonsterWarnAction>();

    internal const int DefaultFadeDistance = 10;
    internal const float DefaultFadeDelay = 1f;

    [Header("按玩家移动路程渐隐")]
    [Tooltip("从最短路线的入口排起算。0 表示入口排就开始渐隐，1 表示仅入口排保持原始强度，每增加 1 多保留一排。")]
    [SerializeField, Min(0f)] private float fullOpacityBand = 1f;
    [Tooltip("从全强度区域末端起，沿可通行地格走多少步后完全隐藏。只影响显示，不限制警戒判定和玩家本回合的移动。")]
    [SerializeField, Min(1)] private int fadeDepth = DefaultFadeDistance;
    [Tooltip("横轴从全强度区域末端到完全隐藏处，纵轴为预制体各图层的不透明度倍率。")]
    [SerializeField] private AnimationCurve fadeCurve = DefaultFade();

    [Header("惊动后警戒范围淡出")]
    [Tooltip("未播放特写时，惊动后保持警戒标记的秒数。特写期间一直保留至玩家落脚。")]
    [SerializeField, Min(0f)] private float alertFadeDelay = DefaultFadeDelay;
    [Tooltip("玩家落脚或等待结束后，警戒标记与感叹号同步淡出的秒数。0 表示直接消失。")]
    [SerializeField, Min(0f)] private float alertFadeDuration = .40f;

    internal static AnimationCurve DefaultFade() => new AnimationCurve(
        new Keyframe(0, 1), new Keyframe(1f / 3, .6f),
        new Keyframe(2f / 3, .25f), new Keyframe(1, 0));

    internal readonly WarningArea Area = new WarningArea();
    public bool IsAlerted { get; private set; }
    internal IReadOnlyList<MonsterWarnAction> Members => members;
    internal float FadeDuration => alertFadeDuration;

    private void Awake()
    {
        foreach (var member in members)
        {
            if (!member) continue;
            if (member.Group != null)
            {
                Debug.LogWarning($"警戒成员 {member.name} 重复配置，已忽略。", this);
                continue;
            }
            member.Group = this;
        }
    }

    internal void SetAlerted(bool value, bool animate = false)
    {
        if (value && animate && isActiveAndEnabled) Area.BeginFadeOut(alertFadeDelay, alertFadeDuration);
        else Area.Clear();
        IsAlerted = value;
        foreach (var member in members)
            if (member && member.Group == this)
                member.SetAlerted(value);
    }

    private void LateUpdate() => Area.Refresh(fadeDepth, fadeCurve, fullOpacityBand);
    private void OnDisable() => Area.Clear();
    private void OnEnable() => Area.Dirty = true;
    private void OnValidate() => Area.Dirty = true;
}

// 一个群组或一只独立怪物共用同一种显示逻辑。完全透明的格仍参与警戒。
internal sealed class WarningArea
{
    internal bool Dirty;
    private float fadeDuration;
    private float elapsed;
    private float opacity = 1f;
    internal bool IsHeld { get; private set; }
    private CellManager playerCell;

    internal void SetPlayerCell(CellManager cell)
    {
        if (cell == playerCell) return;
        playerCell = cell;
        Dirty = true;
    }
    private readonly Dictionary<MonsterWarnAction, HashSet<CellManager>> ranges = new();
    private readonly HashSet<CellManager> shown = new();
    private static readonly Dictionary<CellManager, Marker> markers = new();
    private static readonly Vector2Int[] directions =
        { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

    internal static bool IsMarked(CellManager cell) => markers.ContainsKey(cell);

    internal void Set(MonsterWarnAction source, HashSet<CellManager> cells)
    {
        ranges[source] = cells;
        Dirty = true;
    }

    internal void Remove(MonsterWarnAction source)
    {
        if (!ranges.Remove(source)) return;
        Dirty = true;
        if (ranges.Count == 0) Clear();
    }

    internal void Clear()
    {
        IsHeld = false;
        fadeDuration = 0f;
        elapsed = 0f;
        opacity = 1f;
        foreach (var cell in shown) Release(cell);
        shown.Clear();
        Dirty = false;
    }

    // 解除成员的范围计算前，先留住最后绘制的格子，其他组仍可更新自己的权重。
    internal void Hold()
    {
        IsHeld = true;
        ranges.Clear();
        Dirty = false;
    }

    internal void SetOpacity(float value)
    {
        opacity = value;
        foreach (var cell in shown)
            if (markers.TryGetValue(cell, out var marker)) marker.Apply();
    }

    // 冻结触发前的显示权重，避免玩家进入警戒格时重新计算距离导致闪亮。
    internal void BeginFadeOut(float delay, float duration)
    {
        if (IsHeld) return;
        ranges.Clear();
        Dirty = false;
        if ((delay <= 0f && duration <= 0f) || shown.Count == 0) { Clear(); return; }
        // 负值为等待阶段，跨过零点时保留本帧剩余的淡出时间。
        elapsed = -Mathf.Max(0f, delay);
        fadeDuration = Mathf.Max(0f, duration);
    }

    private void AdvanceFade(float deltaTime)
    {
        elapsed += deltaTime;
        if (elapsed < 0f) return;
        if (elapsed >= fadeDuration) { Clear(); return; }
        SetOpacity(Mathf.SmoothStep(1f, 0f, elapsed / fadeDuration));
    }

    // 换格事件驱动刷新。初次显示或恢复存档时，玩家可能已经在格内。
    internal void Refresh(int depth, AnimationCurve curve, float fullOpacityBand = 1f)
    {
        if (IsHeld) return;
        if (elapsed < 0f || fadeDuration > 0f) { AdvanceFade(Time.deltaTime); return; }
        if (!Dirty) return;
        Dirty = false;
        var union = new Dictionary<CellManager, GameObject>();
        GridManager grid = null;
        foreach (var pair in ranges)
        {
            grid = pair.Key.Grid;
            foreach (var cell in pair.Value)
                if (cell && cell.isActiveAndEnabled) union[cell] = pair.Key.Icon;
        }

        if (!grid || union.Count == 0)
        {
            Clear();
            return;
        }
        if (!playerCell || !playerCell.IsPlayerInside)
            playerCell = MonsterGridNavigation.FindPlayerCell(grid);
        if (!playerCell)
        {
            Clear();
            return;
        }

        var steps = GetFadeSteps(grid, playerCell, union);
        float fadeStart = Mathf.Max(0f, fullOpacityBand) - 1f;
        foreach (var cell in shown)
            if (!union.ContainsKey(cell)) Release(cell);
        shown.Clear();
        foreach (var pair in union)
        {
            var cell = pair.Key;
            if (!steps.TryGetValue(cell, out int cost)) { Release(cell); continue; }
            float distance = cost - fadeStart;
            float alpha = distance <= 0f ? 1f : distance >= depth ? 0f : Mathf.Clamp01(curve.Evaluate(distance / depth));
            if (alpha <= 0 || !pair.Value) { Release(cell); continue; }
            if (!markers.TryGetValue(cell, out var marker))
            {
                marker = new Marker(Object.Instantiate(pair.Value, cell.transform, false));
                markers.Add(cell, marker);
                RefreshHover(cell);
            }
            shown.Add(cell);
            marker.Weights[this] = alpha;
            marker.Apply();
        }
    }

    // 与玩家移动相同，四向每步消耗 1。仅显示使用，不受本回合移动点数限制。
    private static IEnumerable<CellManager> Walkable(GridManager grid, CellManager cell)
    {
        foreach (var next in Neighbors(grid, cell))
        {
            if (next.BlocksPlayer) continue;
            if (next.HasMonsterInside ? AbilityCore.CanTraverseCell(next) : AbilityCore.CanLandOnCell(next))
                yield return next;
        }
    }

    private static Dictionary<CellManager, int> GetFadeSteps(GridManager grid, CellManager player,
        Dictionary<CellManager, GameObject> area)
    {
        var approach = new Dictionary<CellManager, int> { [player] = 0 };
        var queue = new Queue<CellManager>();
        queue.Enqueue(player);
        var entrances = new Queue<(CellManager cell, int dx, int dz)>();
        var seen = new HashSet<(CellManager, int, int)>();
        int nearest = int.MaxValue;

        // 从安全区接近，记录所有并列最短的入口及进入方向。
        while (queue.Count > 0 && !area.ContainsKey(player))
        {
            var cell = queue.Dequeue();
            int cost = approach[cell] + 1;
            foreach (var next in Walkable(grid, cell))
            {
                if (!area.ContainsKey(next))
                {
                    if (approach.TryAdd(next, cost)) queue.Enqueue(next);
                    continue;
                }
                if (cost > nearest) continue;
                nearest = cost;
                var (x, z) = grid.GetCellGridPosition(cell);
                var (nx, nz) = grid.GetCellGridPosition(next);
                entrances.Enqueue((next, nx - x, nz - z));
            }
        }

        // 入口横向延伸，遇到拐角、断层或不再朝向安全格时停止。
        var steps = new Dictionary<CellManager, int>();
        if (area.ContainsKey(player)) steps[player] = 0;
        while (entrances.Count > 0)
        {
            var entry = entrances.Dequeue();
            if (!seen.Add(entry)) continue;
            var (cell, dx, dz) = entry;
            if (steps.TryAdd(cell, 0)) queue.Enqueue(cell);
            var (x, z) = grid.GetCellGridPosition(cell);
            foreach (var next in Walkable(grid, cell))
            {
                if (!area.ContainsKey(next)) continue;
                var (nx, nz) = grid.GetCellGridPosition(next);
                if ((nx - x) * dx + (nz - z) * dz != 0) continue;
                foreach (var outside in Walkable(grid, next))
                {
                    if (!approach.ContainsKey(outside) || grid.GetCellGridPosition(outside) != (nx - dx, nz - dz)) continue;
                    entrances.Enqueue((next, dx, dz));
                    break;
                }
            }
        }

        // 整排同时起步，按实际可走的最短步数向后渐隐。
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            foreach (var next in Walkable(grid, cell))
                if (steps.TryAdd(next, steps[cell] + 1)) queue.Enqueue(next);
        }
        return steps;
    }

    internal static IEnumerable<CellManager> Neighbors(GridManager grid, CellManager cell)
    {
        var (x,z) = grid.GetCellGridPosition(cell);
        foreach (var d in directions)
        {
            if (!grid.IsValidGridPosition(x+d.x,z+d.y)) continue;
            foreach (var next in grid.GetCellManagersInColumn(x+d.x,z+d.y))
                if (next && next.isActiveAndEnabled && !next.IsWall && !next.IsHardLocked &&
                    RangeSystem.CanConnectAcrossLayers(grid, cell, next))
                    yield return next;
        }
    }

    private void Release(CellManager cell)
    {
        if (!markers.TryGetValue(cell, out var marker) || !marker.Weights.Remove(this)) return;
        if (marker.Weights.Count > 0) { marker.Apply(); return; }
        markers.Remove(cell);
        if (marker.Icon)
        {
            if (Application.isPlaying) Object.Destroy(marker.Icon);
            else Object.DestroyImmediate(marker.Icon);
        }
        RefreshHover(cell);
    }

    private static void RefreshHover(CellManager cell)
    {
        var hover = GridHoverController.Instance;
        if (cell && hover && hover.CurrentHoverCell == cell) hover.RefreshDefaultHover();
    }

    private sealed class Marker
    {
        internal readonly GameObject Icon;
        internal readonly Dictionary<WarningArea, float> Weights = new();
        private readonly SpriteRenderer[] sprites;
        private readonly float[] originalAlpha;

        internal Marker(GameObject icon)
        {
            Icon = icon;
            sprites = icon.GetComponentsInChildren<SpriteRenderer>(true);
            originalAlpha = System.Array.ConvertAll(sprites, s => s.color.a);
        }

        internal void Apply()
        {
            float weight = 0;
            foreach (var pair in Weights) weight = Mathf.Max(weight, pair.Value * pair.Key.opacity);
            for (int i = 0; i < sprites.Length; i++)
            {
                if (!sprites[i]) continue;
                Color color = sprites[i].color;
                color.a = originalAlpha[i] * weight;
                sprites[i].color = color;
            }
        }
    }
}
