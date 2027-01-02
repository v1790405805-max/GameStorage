using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum GridHoverInteractionMode
{
    Normal,
    CardTargeting
}

/// <summary>
/// 统一管理 Grid 格子悬停高亮的控制器。
/// </summary>
[DefaultExecutionOrder(-100)]
public class GridHoverController : MonoBehaviour
{
    private enum DirectionalRangeMode
    {
        None,
        QuarterCircle,
        HalfRange
    }

    public static GridHoverController Instance { get; private set; }

    /// <summary>
    /// 当前悬停解析出的格子。优先返回射线命中的具体层，无法取得具体层时回退到该列顶层。
    /// </summary>
    public CellManager CurrentHoverCell
    {
        get
        {
            if (currentHoverGrid.x < 0 || currentHoverGrid.y < 0)
            {
                return null;
            }

            return ResolveHoverCell(currentHoverGrid);
        }
    }

    /// <summary>
    /// 当前悬停格是否同时属于当前交互上下文的可用目标格。
    /// </summary>
    public bool IsCurrentHoverValidTarget =>
        TryGetCurrentValidTargetCell(out _);

    /// <summary>
    /// 获取当前悬停的具体层格子，并确认它属于可用目标格。
    /// </summary>
    public bool TryGetCurrentValidTargetCell(out CellManager cell)
    {
        cell = currentHoverCell;
        return hasContext &&
               cell != null &&
               validTargetSet.Contains(cell) &&
               validEntityTargetSet.Contains(cell) &&
               !cell.SuppressesHoverHighlight;
    }

    /// <summary>
    /// 获取用于遮挡虚化的当前悬停格。
    /// 有交互上下文时使用严格的有效目标集合；普通悬停时使用格子的可落点状态。
    /// </summary>
    public bool TryGetCurrentOcclusionTargetCell(out CellManager cell)
    {
        if (hasContext)
        {
            return TryGetCurrentValidTargetCell(out cell);
        }

        cell = currentHoverCell;
        return cell != null &&
               !cell.SuppressesHoverHighlight &&
               !cell.BlocksPlayer &&
               !cell.HasMonsterInside &&
               AbilityCore.CanLandOnCell(cell);
    }

    [Header("依赖引用（留空则自动查找）")]
    [SerializeField] private GridManager gridManager;
    [SerializeField] private GridVisualManager visualManager;

    // ------------------------------------------------------------------
    // 当前交互上下文
    // ------------------------------------------------------------------
    private HashSet<CellManager> activeRangeSet = new HashSet<CellManager>();
    /// <summary>
    /// 当前上下文中的有效目标格集合（悬停时才能显示 Target 色的格子）。
    /// 未显式指定时默认等于 activeRangeSet；EdgeOnly 模式仅为边沿格。
    /// </summary>
    private HashSet<CellManager> validTargetSet = new HashSet<CellManager>();
    /// <summary>
    /// 实体合法目标格集合（按 effectFlags 优先级判定，见 CardDragController.IsValidTargetCell）。
    /// 未显式指定时默认等于 activeRangeSet（全部合法，移动模式等场景不受影响）。
    /// </summary>
    private HashSet<CellManager> validEntityTargetSet = new HashSet<CellManager>();
    private readonly HashSet<CellManager> characterCellSet = new HashSet<CellManager>();
    private CellManager centerCell;
    private GridStyleData activeConfig;
    private object contextOwner;
    private bool hasContext = false;
    private bool isPointType = false; // 标识是否为 Point 模式
    private bool isAoeMode = false;   // 标识是否为 AOE 模式（悬停范围内任意格 → 整片范围联动 Target 高亮）
    private bool aoeRangeHighlightActive = false; // AOE 整片 Target 高亮当前是否激活
    private DirectionalRangeMode directionalRangeMode = DirectionalRangeMode.None;
    private bool directionalRangeHighlightActive = false;
    private HashSet<CellManager> activeDirectionalTargetSet = new HashSet<CellManager>();
    private GridHoverInteractionMode interactionMode = GridHoverInteractionMode.Normal;
    private readonly HashSet<CellManager> hoverLockedCells = new HashSet<CellManager>();

    // ------------------------------------------------------------------
    // 内部悬停状态
    // ------------------------------------------------------------------
    private Vector2Int currentHoverGrid = new Vector2Int(-1, -1);
    /// <summary>射线实际命中的格子（跨层精确：命中哪个 collider 就是哪个格子）。</summary>
    private CellManager currentHoverCell;
    private int gateRevision;

    // ===================================================================
    // Unity 生命周期
    // ===================================================================

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (gridManager == null) gridManager = FindFirstObjectByType<GridManager>();
        if (visualManager == null) visualManager = FindFirstObjectByType<GridVisualManager>();
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        if (gridManager == null || visualManager == null) return;
        if (Mouse.current == null) return;

        Camera hoverCamera = MainCameraAppoint.Current;
        if (hoverCamera == null) return;

        HandleHover(hoverCamera);
    }

    // ===================================================================
    // 公开 API
    // ===================================================================

    /// <summary>
    /// 注册交互上下文，包含 Point 模式支持。
    /// </summary>
    /// <param name="validTargets">
    /// 有效目标格集合（悬停显示 Target 色的格子），必须是 rangeSet 的子集。
    /// 传 null 时默认等于 rangeSet（整片范围都是有效目标）。
    /// </param>
    /// <param name="aoeMode">
    /// AOE 模式：悬停范围内任意一格时，整片范围联动显示 Target 色（而非单格高亮）。
    /// </param>
    /// <param name="validEntityTargets">
    /// 实体合法目标格集合（悬停显示 Target 色的格子），必须是 rangeSet 的子集。
    /// 范围内但不在此集合的格子悬停时显示 Error 色；传 null 默认全部合法。
    /// </param>
    public void SetContext(
        HashSet<CellManager> rangeSet,
        CellManager center,
        GridStyleData style,
        bool isPoint = false,
        HashSet<CellManager> validTargets = null,
        bool aoeMode = false,
        HashSet<CellManager> validEntityTargets = null,
        bool quarterCircleMode = false,
        bool halfRangeMode = false,
        GridHoverInteractionMode hoverMode = GridHoverInteractionMode.Normal,
        HashSet<CellManager> characterCells = null,
        object owner = null)
    {
        ClearHoverHighlight();

        activeRangeSet = rangeSet ?? new HashSet<CellManager>();
        validTargetSet = validTargets ?? activeRangeSet;
        validEntityTargetSet = validEntityTargets ?? activeRangeSet;
        centerCell = center;
        activeConfig = style;
        contextOwner = owner;
        characterCellSet.Clear();
        if (characterCells != null)
        {
            characterCellSet.UnionWith(characterCells);
        }
        if (center != null)
        {
            characterCellSet.Add(center);
        }
        isPointType = isPoint;
        isAoeMode = aoeMode;
        aoeRangeHighlightActive = false; // 新上下文从无高亮状态开始
        directionalRangeMode = halfRangeMode
            ? DirectionalRangeMode.HalfRange
            : quarterCircleMode
                ? DirectionalRangeMode.QuarterCircle
                : DirectionalRangeMode.None;
        directionalRangeHighlightActive = false;
        activeDirectionalTargetSet.Clear();
        interactionMode = hoverMode;
        hasContext = true;
    }

    /// <summary>重载，提供向前兼容性。</summary>
    public void SetContext(HashSet<CellManager> rangeSet, CellManager center, GridStyleData style)
    {
        SetContext(rangeSet, center, style, false);
    }

    /// <summary>
    /// 清除上下文，悬停逻辑停止响应，当前悬停格自动还原颜色。
    /// </summary>
    public void ClearContext(object owner = null)
    {
        if (owner != null && contextOwner != owner)
        {
            return;
        }

        ClearHoverHighlight();
        activeRangeSet = new HashSet<CellManager>();
        validTargetSet = new HashSet<CellManager>();
        validEntityTargetSet = new HashSet<CellManager>();
        centerCell = null;
        activeConfig = null;
        contextOwner = null;
        characterCellSet.Clear();
        isPointType = false;
        isAoeMode = false;
        aoeRangeHighlightActive = false;
        directionalRangeMode = DirectionalRangeMode.None;
        directionalRangeHighlightActive = false;
        activeDirectionalTargetSet.Clear();
        interactionMode = GridHoverInteractionMode.Normal;
        hasContext = false;
    }

    /// <summary>
    /// 强制还原当前悬停格颜色，但保留上下文。
    /// </summary>
    public void ForceRestoreHover()
    {
        ClearHoverHighlight();
    }

    /// <summary>
    /// 锁定指定格子的悬停视觉，锁定期间这些格子的颜色不会被悬停逻辑覆盖或还原。
    /// </summary>
    public void SetHoverLockedCells(IEnumerable<CellManager> cells)
    {
        hoverLockedCells.Clear();
        if (cells == null)
            return;

        foreach (CellManager cell in cells)
        {
            if (cell != null)
                hoverLockedCells.Add(cell);
        }
    }

    public void ClearHoverLockedCells()
    {
        hoverLockedCells.Clear();
    }

    // ===================================================================
    // 内部悬停处理
    // ===================================================================

    private void HandleHover(Camera hoverCamera)
    {
        Vector2 mousePos = Mouse.current.position.ReadValue();
        Ray ray = hoverCamera.ScreenPointToRay(mousePos);
        int layerMask = 1 << gridManager.cellLayer;

        CellManager hitCell = null;
        int hoverX = -1, hoverZ = -1;
        if (Physics.Raycast(ray, out RaycastHit hit, 1000f, layerMask))
        {
            // 命中哪个 collider 就记录哪个格子（跨层精确）
            hitCell = hit.collider != null ? hit.collider.GetComponentInParent<CellManager>() : null;
            Vector3 logicPosition = hit.point - gridManager.cellOffset;
            gridManager.EnsureGridSystemInitialized();
            (hoverX, hoverZ) = gridManager.GetGridPosition(logicPosition);
        }

        bool isValid = gridManager.IsValidGridPosition(hoverX, hoverZ);
        Vector2Int newHover = isValid ? new Vector2Int(hoverX, hoverZ) : new Vector2Int(-1, -1);

        // 坐标或实际命中格子都没变化则不处理（同一列跨层切换时 hitCell 不同，会触发更新）
        if (newHover == currentHoverGrid && hitCell == currentHoverCell && gateRevision == QuestDroneGate.Revision) return;
        gateRevision = QuestDroneGate.Revision;

        // 卡牌使用大类：AnyCell、EdgeOnly、Aoe、AQuarterCircle、HalfRange 统一走此分支。
        if (hasContext && interactionMode == GridHoverInteractionMode.CardTargeting)
        {
            CellManager oldHoverCell = currentHoverCell;
            currentHoverCell = hitCell;
            HandleCardTargetingHoverTransition(newHover, oldHoverCell);
            currentHoverGrid = newHover;
            return;
        }

        // 还原旧悬停格（此时 currentHoverCell 仍是旧值，跨层切换也能正确还原旧层）
        if (currentHoverGrid.x >= 0)
        {
            if (hasContext)
                RestoreCell(currentHoverGrid);
            else
                RestoreCellDefault(currentHoverGrid);
        }

        currentHoverGrid = newHover;
        currentHoverCell = hitCell;

        // 高亮新悬停格
        if (currentHoverGrid.x >= 0)
        {
            if (hasContext)
                HighlightCell(currentHoverGrid);
            else
                HighlightCellDefault(currentHoverGrid);
        }
    }

    // ------------------------------------------------------------------
    // 常态悬停（无上下文时）
    // ------------------------------------------------------------------

    /// <summary>
    /// 取悬停目标格子：若该格就是当前射线命中的格子则直接返回（跨层精确），
    /// 否则回退到该列顶层（用于范围遍历等非悬停场景）。
    /// </summary>
    private CellManager ResolveHoverCell(Vector2Int grid)
    {
        if (currentHoverCell != null && grid == currentHoverGrid)
            return currentHoverCell;
        return gridManager.GetCellManagerAt(grid.x, grid.y);
    }

    private void HighlightCellDefault(Vector2Int grid)
    {
        if (!gridManager.IsValidGridPosition(grid.x, grid.y)) return;
        CellManager cell = ResolveHoverCell(grid);
        if (cell == null) return;
        if (cell.SuppressesHoverHighlight || hoverLockedCells.Contains(cell)) return;
        if (interactionMode == GridHoverInteractionMode.Normal && QuestDroneGate.Restricted(cell))
        {
            cell.SetCellColor(new Color(1f, .025f, .015f, .62f), isRuntime: true, ignoreAccessState: true);
            cell.SetLineColor(new Color(1f, .04f, .02f, 1f), ignoreAccessState: true);
            return;
        }

        if (MonsterWarnAction.IsMarked(cell))
        {
            cell.SetCellColor(new Color(0f, 0f, 0f, 0.08f), isRuntime: true);
            cell.SetLineColor(gridManager.lineNormalColor);
            return;
        }

        cell.SetCellColor(
            visualManager.cellSelectedColor,
            isRuntime: true,
            ignoreAccessState: true);
        cell.SetLineColor(
            visualManager.lineSelectedColor,
            ignoreAccessState: true);
    }

    internal void RefreshDefaultHover()
    {
        if (gridManager == null || visualManager == null || currentHoverGrid.x < 0)
            return;
        if (hasContext && (interactionMode == GridHoverInteractionMode.CardTargeting ||
            activeRangeSet.Contains(CurrentHoverCell) || validTargetSet.Contains(CurrentHoverCell)))
            return;
        HighlightCellDefault(currentHoverGrid);
    }

    private void RestoreCellDefault(Vector2Int grid)
    {
        if (!gridManager.IsValidGridPosition(grid.x, grid.y)) return;
        CellManager cell = ResolveHoverCell(grid);
        if (cell == null) return;
        if (hoverLockedCells.Contains(cell)) return;

        cell.SetCellColor(gridManager.cellNormalColor, isRuntime: true);
        cell.SetLineColor(gridManager.lineNormalColor);
    }

    // ------------------------------------------------------------------
    // 高亮 / 还原单个格子
    // ------------------------------------------------------------------

    private void HighlightCell(Vector2Int grid)
    {
        if (!gridManager.IsValidGridPosition(grid.x, grid.y)) return;

        CellManager cell = ResolveHoverCell(grid);
        if (cell == null) return;
        if (cell.SuppressesHoverHighlight || hoverLockedCells.Contains(cell)) return;
        if (interactionMode == GridHoverInteractionMode.Normal && QuestDroneGate.Restricted(cell))
        {
            cell.SetCellColor(new Color(1f, .025f, .015f, .62f), isRuntime: true, ignoreAccessState: true);
            cell.SetLineColor(new Color(1f, .04f, .02f, 1f), ignoreAccessState: true);
            return;
        }

        // 非 Point 模式时，角色所在格不响应悬停；Point 模式下允许响应角色格悬停。
        if (!isPointType && IsCharacterCell(cell)) return;

        bool isValidTarget = validTargetSet.Contains(cell);
        bool isInsideRange = activeRangeSet.Contains(cell);
        bool isEntityValid = validEntityTargetSet.Contains(cell);

        if (isValidTarget && activeConfig != null)
        {
            if (isEntityValid)
            {
                // 合法目标格（模式目标 + 实体合法）：变成 Target 目标悬停颜色
                cell.SetCellColor(
                    activeConfig.targetCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.targetLineColor,
                    ignoreAccessState: true);
            }
            else
            {
                // 模式目标但实体非法（例如 Movement 卡悬停在有怪物的格子上）：变成 Error 颜色
                cell.SetCellColor(
                    visualManager.errorCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    visualManager.errorLineColor,
                    ignoreAccessState: true);
            }
        }
        else if (isInsideRange && activeConfig != null)
        {
            // 范围内但不是有效目标格：不响应悬停，保持拖拽后的范围颜色不变
            return;
        }
        else
        {
            // 范围外格：使用默认悬停色
            HighlightCellDefault(grid);
        }
    }

    private void RestoreCell(Vector2Int grid)
    {
        if (!gridManager.IsValidGridPosition(grid.x, grid.y)) return;

        CellManager cell = ResolveHoverCell(grid);
        if (cell == null) return;
        if (hoverLockedCells.Contains(cell)) return;

        if (!isPointType && IsCharacterCell(cell)) return;

        bool isInsideRange = activeRangeSet.Contains(cell);

        if (isInsideRange && activeConfig != null)
        {
            if (isPointType && IsCharacterCell(cell))
            {
                // Point 类型下，角色格离开悬停后还原为 Character 样式，不显示范围点击框。
                cell.SetCellColor(
                    activeConfig.characterCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.characterLineColor,
                    ignoreAccessState: true);
            }
            else
            {
                // 普通范围内格子离开悬停，还原为范围色
                cell.SetCellColor(
                    activeConfig.cellClickedColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                RestoreCellBorder(grid);
            }
        }
        else
        {
            // 范围外格，还原为普通常态色
            cell.SetCellColor(gridManager.cellNormalColor, isRuntime: true);
            cell.SetLineColor(gridManager.lineNormalColor);
        }
    }

    private void RestoreCellBorder(Vector2Int grid)
    {
        if (activeConfig == null) return;

        CellManager cell = ResolveHoverCell(grid);
        if (cell == null) return;

        bool upOuter = !RangeContainsConnectableCell(cell, grid.x, grid.y - 1);
        bool downOuter = !RangeContainsConnectableCell(cell, grid.x, grid.y + 1);
        bool leftOuter = !RangeContainsConnectableCell(cell, grid.x - 1, grid.y);
        bool rightOuter = !RangeContainsConnectableCell(cell, grid.x + 1, grid.y);

        cell.SetIndividualLinesColor(
            defaultColor: activeConfig.lineClickedColor,
            outerColor: activeConfig.outerLineClickedColor,
            upOuter: upOuter,
            downOuter: downOuter,
            leftOuter: leftOuter,
            rightOuter: rightOuter,
            ignoreAccessState: true
        );
    }

    /// <summary>当前范围集合中是否存在位于指定列 (x, z) 的格子（任意层）。</summary>
    private bool RangeContainsColumn(int x, int z)
    {
        if (activeRangeSet == null || activeRangeSet.Count == 0) return false;

        foreach (CellManager cell in activeRangeSet)
        {
            if (cell == null) continue;
            var (cx, cz) = gridManager.GetCellGridPosition(cell);
            if (cx == x && cz == z) return true;
        }
        return false;
    }

    /// <summary>
    /// 当前范围集合的指定相邻列中，是否存在能与 sourceCell 跨层连接的格子。
    /// </summary>
    private bool RangeContainsConnectableCell(CellManager sourceCell, int x, int z)
    {
        if (activeRangeSet == null || activeRangeSet.Count == 0 || sourceCell == null)
            return false;

        foreach (CellManager cell in activeRangeSet)
        {
            if (cell == null) continue;
            var (cx, cz) = gridManager.GetCellGridPosition(cell);
            if (cx == x && cz == z &&
                RangeSystem.CanConnectAcrossLayers(gridManager, sourceCell, cell))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 卡牌使用阶段的统一悬停分发。
    /// 普通目标模式只维持范围原色，AOE/方向半区模式才追加联动高亮。
    /// </summary>
    private void HandleCardTargetingHoverTransition(Vector2Int newHover, CellManager oldHoverCell)
    {
        if (directionalRangeMode != DirectionalRangeMode.None)
        {
            HandleDirectionalRangeHoverTransition(newHover, oldHoverCell);
            return;
        }

        if (isAoeMode)
        {
            HandleAoeHoverTransition(newHover, oldHoverCell);
            return;
        }

        // AnyCell / EdgeOnly：不显示单格释放目标悬停效果，只恢复实际格外观。
        if (currentHoverGrid.x >= 0 && oldHoverCell != null)
            RestoreCardTargetingCell(oldHoverCell);

        if (newHover.x >= 0 && currentHoverCell != null)
            HighlightCardTargetingCell(currentHoverCell);
    }

    private void HighlightCardTargetingCell(CellManager cell)
    {
        if (cell == null || activeConfig == null) return;

        if (!activeRangeSet.Contains(cell))
        {
            RestoreCardTargetingCell(cell);
            return;
        }

        if (!isPointType && IsCharacterCell(cell))
            return;

        if (validTargetSet.Contains(cell))
        {
            if (validEntityTargetSet.Contains(cell))
            {
                cell.SetCellColor(
                    activeConfig.targetCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.targetLineColor,
                    ignoreAccessState: true);
            }
            else
            {
                cell.SetCellColor(
                    visualManager.errorCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    visualManager.errorLineColor,
                    ignoreAccessState: true);
            }
            return;
        }

        RestoreCardTargetingCell(cell);
    }

    private void RestoreCardTargetingCell(CellManager cell)
    {
        if (cell == null || activeConfig == null) return;

        if (activeRangeSet.Contains(cell))
        {
            if (isPointType && IsCharacterCell(cell))
            {
                cell.SetCellColor(
                    activeConfig.characterCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.characterLineColor,
                    ignoreAccessState: true);
                return;
            }

            if (!isPointType && IsCharacterCell(cell))
                return;

            cell.SetCellColor(
                activeConfig.cellClickedColor,
                isRuntime: true,
                ignoreAccessState: true);
            var (cellX, cellZ) = gridManager.GetCellGridPosition(cell);
            RestoreCellBorderForCell(cell, cellX, cellZ);
            return;
        }

        cell.SetCellColor(gridManager.cellNormalColor, isRuntime: true);
        cell.SetLineColor(gridManager.lineNormalColor);
    }

    /// <summary>
    /// 方向半区模式：悬停格确定主方向后，仅联动高亮该方向对应的四分之一圆或半平面。
    /// </summary>
    private void HandleDirectionalRangeHoverTransition(Vector2Int newHover, CellManager oldHoverCell)
    {
        bool newInRange = newHover.x >= 0 && RangeContainsColumn(newHover.x, newHover.y);

        if (!newInRange)
        {
            RestoreDirectionalTargets();

            if (currentHoverGrid.x >= 0 && oldHoverCell != null && !activeRangeSet.Contains(oldHoverCell))
                RestoreCellDefault(currentHoverGrid);

            if (newHover.x >= 0)
                RestoreCellDefault(newHover);
            return;
        }

        // 中心格不产生方向，保持角色格样式。
        if (centerCell == null || IsCharacterGrid(newHover))
        {
            RestoreDirectionalTargets();
            return;
        }

        var (originX, originZ) = gridManager.GetCellGridPosition(centerCell);
        Vector2Int origin = new Vector2Int(originX, originZ);
        HashSet<CellManager> nextTargets = directionalRangeMode == DirectionalRangeMode.HalfRange
            ? RangeSystem.GetHalfRangeTargetCells(activeRangeSet, origin, newHover, gridManager)
            : RangeSystem.GetQuarterCircleTargetCells(activeRangeSet, origin, newHover, gridManager);

        if (nextTargets.Count == 0)
        {
            RestoreDirectionalTargets();
            return;
        }

        if (directionalRangeHighlightActive && nextTargets.SetEquals(activeDirectionalTargetSet))
            return;

        RestoreDirectionalTargets();
        activeDirectionalTargetSet = nextTargets;
        HighlightDirectionalTargets();
        directionalRangeHighlightActive = true;
    }

    private void HighlightDirectionalTargets()
    {
        if (activeConfig == null) return;

        foreach (CellManager cell in activeDirectionalTargetSet)
        {
            if (cell == null) continue;

            var (cellX, cellZ) = gridManager.GetCellGridPosition(cell);
            if (IsCharacterGrid(new Vector2Int(cellX, cellZ)))
            {
                ApplyCharacterCellStyle(cell);
                continue;
            }

            if (validEntityTargetSet.Contains(cell))
            {
                cell.SetCellColor(
                    activeConfig.targetCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.targetLineColor,
                    ignoreAccessState: true);
            }
            else
            {
                cell.SetCellColor(
                    visualManager.errorCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    visualManager.errorLineColor,
                    ignoreAccessState: true);
            }
        }
    }

    private void RestoreDirectionalTargets()
    {
        if (!directionalRangeHighlightActive || activeConfig == null)
            return;

        foreach (CellManager cell in activeDirectionalTargetSet)
        {
            if (cell == null) continue;

            var (cellX, cellZ) = gridManager.GetCellGridPosition(cell);
            if (IsCharacterGrid(new Vector2Int(cellX, cellZ)))
            {
                ApplyCharacterCellStyle(cell);
                continue;
            }

            cell.SetCellColor(
                activeConfig.cellClickedColor,
                isRuntime: true,
                ignoreAccessState: true);
            RestoreCellBorderForCell(cell, cellX, cellZ);
        }

        activeDirectionalTargetSet.Clear();
        directionalRangeHighlightActive = false;
    }

    private void RestoreCellBorderForCell(CellManager cell, int x, int z)
    {
        if (activeConfig == null || cell == null) return;

        bool upOuter = !RangeContainsConnectableCell(cell, x, z - 1);
        bool downOuter = !RangeContainsConnectableCell(cell, x, z + 1);
        bool leftOuter = !RangeContainsConnectableCell(cell, x - 1, z);
        bool rightOuter = !RangeContainsConnectableCell(cell, x + 1, z);

        cell.SetIndividualLinesColor(
            defaultColor: activeConfig.lineClickedColor,
            outerColor: activeConfig.outerLineClickedColor,
            upOuter: upOuter,
            downOuter: downOuter,
            leftOuter: leftOuter,
            rightOuter: rightOuter,
            ignoreAccessState: true);
    }

    /// <summary>
    /// AOE 模式的悬停迁移：悬停格进入/离开范围时，整片范围联动切换 Target 高亮。
    /// 关键：鼠标跨格时会经过格子间的无碰撞体缝隙（射线无命中），
    /// 此时必须保持当前高亮状态不变，否则整片范围会反复翻转造成闪烁。
    /// </summary>
    private void HandleAoeHoverTransition(Vector2Int newHover, CellManager oldHoverCell)
    {
        bool newInRange = newHover.x >= 0 && RangeContainsColumn(newHover.x, newHover.y);
        bool oldInRange = currentHoverGrid.x >= 0 && RangeContainsColumn(currentHoverGrid.x, currentHoverGrid.y);

        // 无命中（格子缝隙/棋盘外）：保持当前高亮状态，只还原范围外旧格的悬停色
        if (newHover.x < 0)
        {
            if (currentHoverGrid.x >= 0 && !oldInRange)
                RestoreCellDefault(currentHoverGrid);
            return;
        }

        if (newInRange)
        {
            if (!aoeRangeHighlightActive)
            {
                // 进入范围：整片范围变为 Target 色（范围内移动时保持，不重刷）
                if (currentHoverGrid.x >= 0 && !oldInRange)
                    RestoreCellDefault(currentHoverGrid);
                HighlightWholeRangeAsTarget();
                aoeRangeHighlightActive = true;
            }
            return;
        }

        // 明确悬停在范围外格子：整片范围还原为范围色
        if (aoeRangeHighlightActive)
        {
            RestoreWholeRange();
            aoeRangeHighlightActive = false;
        }
        if (currentHoverGrid.x >= 0 && !oldInRange)
            RestoreCellDefault(currentHoverGrid);
        RestoreCellDefault(newHover);
    }

    /// <summary>AOE：范围内全部格子联动高亮——实体合法格显示 Target 色，非法格显示 Error 色（角色格保持 Character 样式）。</summary>
    private void HighlightWholeRangeAsTarget()
    {
        if (activeConfig == null || activeRangeSet.Count == 0) return;

        foreach (CellManager cell in activeRangeSet)
        {
            if (cell == null) continue;
            var (cellX, cellZ) = gridManager.GetCellGridPosition(cell);
            if (!isPointType && IsCharacterGrid(new Vector2Int(cellX, cellZ)))
            {
                ApplyCharacterCellStyle(cell);
                continue;
            }

            if (validEntityTargetSet.Contains(cell))
            {
                cell.SetCellColor(
                    activeConfig.targetCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.targetLineColor,
                    ignoreAccessState: true);
            }
            else
            {
                cell.SetCellColor(
                    visualManager.errorCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    visualManager.errorLineColor,
                    ignoreAccessState: true);
            }
        }
    }

    /// <summary>AOE：范围内全部格子还原为拖拽后的范围色（角色格保持 Character 样式）。</summary>
    private void RestoreWholeRange()
    {
        if (activeConfig == null || activeRangeSet.Count == 0) return;

        foreach (CellManager cell in activeRangeSet)
        {
            if (cell == null) continue;

            // 非 Point 模式下角色格不属于范围高亮，保持 Character 样式不参与还原。
            var (cx, cz) = gridManager.GetCellGridPosition(cell);
            if (!isPointType && IsCharacterGrid(new Vector2Int(cx, cz)))
            {
                ApplyCharacterCellStyle(cell);
                continue;
            }

            if (isPointType && IsCharacterGrid(new Vector2Int(cx, cz)))
            {
                // Point 类型下角色格还原为 Character 样式，与单格还原逻辑一致。
                cell.SetCellColor(
                    activeConfig.characterCellColor,
                    isRuntime: true,
                    ignoreAccessState: true);
                cell.SetLineColor(
                    activeConfig.characterLineColor,
                    ignoreAccessState: true);
                continue;
            }

            cell.SetCellColor(
                activeConfig.cellClickedColor,
                isRuntime: true,
                ignoreAccessState: true);
            RestoreCellBorderForCell(cell, cx, cz);
        }
    }

    private bool IsCharacterGrid(Vector2Int grid)
    {
        if (characterCellSet.Count == 0) return false;

        foreach (CellManager characterCell in characterCellSet)
        {
            if (characterCell == null) continue;

            var (characterX, characterZ) = gridManager.GetCellGridPosition(characterCell);
            if (grid.x == characterX && grid.y == characterZ) return true;
        }

        return false;
    }

    private bool IsCharacterCell(CellManager cell)
    {
        return cell != null && characterCellSet.Contains(cell);
    }

    private void ApplyCharacterCellStyle(CellManager cell)
    {
        if (cell == null || activeConfig == null) return;

        cell.SetCellColor(
            activeConfig.characterCellColor,
            isRuntime: true,
            ignoreAccessState: true);
        cell.SetLineColor(
            activeConfig.characterLineColor,
            ignoreAccessState: true);
    }

    private void ClearHoverHighlight()
    {
        if (currentHoverGrid.x >= 0)
        {
            if (directionalRangeMode != DirectionalRangeMode.None)
            {
                if (directionalRangeHighlightActive)
                    RestoreDirectionalTargets();
                else if (hasContext && currentHoverCell != null && activeRangeSet.Contains(currentHoverCell))
                    RestoreCell(currentHoverGrid);
                else
                    RestoreCellDefault(currentHoverGrid);
            }
            else if (isAoeMode)
            {
                // AOE：整片高亮激活则联动还原，否则按常态还原悬停格
                if (aoeRangeHighlightActive)
                {
                    RestoreWholeRange();
                    aoeRangeHighlightActive = false;
                }
                else if (currentHoverGrid.x >= 0)
                    RestoreCellDefault(currentHoverGrid);
            }
            else if (hasContext)
            {
                if (interactionMode == GridHoverInteractionMode.CardTargeting && currentHoverCell != null)
                    RestoreCardTargetingCell(currentHoverCell);
                else
                    RestoreCell(currentHoverGrid);
            }
            else
            {
                RestoreCellDefault(currentHoverGrid);
            }

            currentHoverGrid = new Vector2Int(-1, -1);
            currentHoverCell = null;
        }
    }
}
