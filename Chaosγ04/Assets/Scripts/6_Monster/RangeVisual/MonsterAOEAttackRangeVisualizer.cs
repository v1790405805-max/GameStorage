using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>只绘制本怪物当前意图中的 AOE，不改写地格颜色或鼠标交互状态。</summary>
[DisallowMultipleComponent]
public sealed class MonsterAOEAttackRangeVisualizer : MonoBehaviour
{
    [Tooltip("移动预览失效后，恢复实际攻击朝向的等待时间（秒）")]
    [SerializeField, Min(0f)] private float previewRestoreDelay = 0.2f;

    private MonsterActionManager manager;
    private MonsterCombatCycleAction cycle;
    private MonsterIdentityManager identity;
    private MonsterStats stats;
    private MonsterWarnAction warning;
    private MonsterCombatAction[] actions;
    private PlayerMoveController player;
    private PlayerMovementPreviewer movement;
    private CellManager lastOccupied, lastPreview;
    private bool previewFromManualSelection;
    private HashSet<CellManager> previewCardRange;
    private float? restorePreviewAt;
    private int lastRound = -1, lastIndex = -1;
    private bool dirty = true;
    private MonsterCombatAction committed;

    // 复用常驻网格。移动和卡牌高亮可以独立清理，不影响预警。
    private Mesh overlay;
    private MeshRenderer overlayRenderer;
    private Material material;
    private Texture2D hatch;
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<int> triangles = new List<int>();

    private void Start()
    {
        manager = GetComponent<MonsterActionManager>();
        cycle = GetComponent<MonsterCombatCycleAction>();
        identity = GetComponent<MonsterIdentityManager>();
        stats = GetComponent<MonsterStats>();
        warning = GetComponent<MonsterWarnAction>();
        actions = GetComponents<MonsterCombatAction>();
        player = FindFirstObjectByType<PlayerMoveController>();
        movement = player ? player.MovementPreviewer : FindFirstObjectByType<PlayerMovementPreviewer>();
    }

    private void OnEnable()
    {
        dirty = true;
        CellManager.PlayerEntered += PlayerEntered;
        CellManager.MonsterEntered += MonsterEntered;
        MonsterStats.PlayerAttackedMonster += HateChanged;
        MonsterStats.OnAnyMonsterDied += Invalidate;
    }

    private void OnDisable()
    {
        CellManager.PlayerEntered -= PlayerEntered;
        CellManager.MonsterEntered -= MonsterEntered;
        MonsterStats.PlayerAttackedMonster -= HateChanged;
        MonsterStats.OnAnyMonsterDied -= Invalidate;
        HideOverlay();
    }

    private void OnDestroy()
    {
        if (overlayRenderer) Destroy(overlayRenderer.gameObject);
        if (overlay) Destroy(overlay);
        if (material) Destroy(material);
        if (hatch) Destroy(hatch);
    }

    private void Invalidate() => dirty = true;
    private void PlayerEntered(CellManager cell)
    {
        if (!player || !player.PlayerOccupiedCell) Invalidate();
    }
    private void MonsterEntered(CellManager cell, MonsterIdentityManager monster) => Invalidate();
    private void HateChanged(MonsterIdentityManager monster) => Invalidate();

    private void LateUpdate()
    {
        var turn = TurnManager.Instance;
        if (!turn || !manager || !manager.isActiveAndEnabled || !identity ||
            (stats && stats.IsDead) || (warning && warning.IsRestricting))
        {
            HideOverlay();
            return;
        }

        if (turn.IsPlayerActionPhase)
        {
            // 跨格时两个触发器可能同时命中，以移动控制器正式提交的地格为准。
            var occupied = player ? player.PlayerOccupiedCell : null;
            var preview = ResolvePreviewCell(occupied, turn.currentRoundCount);
            int index = cycle ? cycle.CurrentIndex : -1;
            if (dirty || lastOccupied != occupied || lastPreview != preview ||
                lastRound != turn.currentRoundCount || lastIndex != index)
            {
                lastOccupied = occupied;
                if (preview) lastPreview = preview;
                else ClearPreview();
                lastRound = turn.currentRoundCount;
                lastIndex = index;
                dirty = false;
                committed = null;
                BeginOverlay();
                foreach (var intent in manager.PresentationIntentActions)
                {
                    if (intent is not MonsterCombatAction action || !action.CanPreviewArea) continue;
                    var grid = action.gridManager;
                    var origin = MonsterGridNavigation.FindMonsterCell(grid, identity);
                    if (!origin) { dirty = true; continue; }
                    var affected = action.GetAreaPreview(origin, occupied, preview);
                    AddArea(action, affected);
                }
                FinishOverlay();
            }
        }
        else
        {
            dirty = true;
            ClearPreview();
            // 出手提示由动作本身负责。进入反击后只显示已经确定的伤害格，忽略位移虚影。
            MonsterCombatAction active = null;
            foreach (var action in actions)
                if (action && action.ShowsAreaPreview && action.CommittedArea is { Count: > 0 })
                {
                    active = action;
                    break;
                }
            if (!active) { HideOverlay(); return; }
            if (committed != active)
            {
                committed = active;
                BeginOverlay();
                AddArea(active, new HashSet<CellManager>(active.CommittedArea));
                FinishOverlay();
            }
        }
    }

    private CellManager ResolvePreviewCell(CellManager occupied, int round)
    {
        var current = movement ? movement.PreviewCell : null;
        var drag = CardDragController.Instance;
        bool dragging = drag && drag.IsDragging;
        if (current)
        {
            restorePreviewAt = null;
            previewCardRange = dragging ? drag.CurrentHighlightedGrids : null;
            previewFromManualSelection = !dragging && player && player.HasActiveMovementSelection;
            return current;
        }

        if (!lastPreview || !player || lastRound != round) return null;
        // 确认后虚影先消失。移动途中保持终点预警，直到玩家正式落格。
        if (player.IsMoving) return lastPreview;
        if (occupied != lastOccupied) return null;

        if (previewCardRange != null)
        {
            if (!dragging)
                return CardActionManager.Instance && CardActionManager.Instance.IsBusy ? lastPreview : null;
            // 每次拖牌都会生成新的范围集合，不能继承上一次拖牌的落点。
            if (drag.CurrentHighlightedGrids != previewCardRange) return null;
        }
        else if (!previewFromManualSelection || dragging || !player.HasActiveMovementSelection)
            return null;

        var hover = GridHoverController.Instance;
        var cell = hover ? hover.CurrentHoverCell : null;
        if (cell && (cell.HasMonsterInside || cell.BlocksPlayer) &&
            (dragging ? previewCardRange.Contains(cell) : IsInsideMoveRange(occupied, cell)))
        {
            restorePreviewAt = null;
            return lastPreview;
        }

        // 仅在连续离开范围时计时，不推迟下一次有效预览，也不改变虚影或可选格。
        restorePreviewAt ??= Time.unscaledTime + previewRestoreDelay;
        return Time.unscaledTime < restorePreviewAt.Value ? lastPreview : null;
    }

    private bool IsInsideMoveRange(CellManager occupied, CellManager cell)
    {
        // 手动移动的可落脚集合排除了障碍和怪物，这里只判断行动点覆盖的菱形范围。
        if (!occupied || !occupied.HasGridCoord || !cell.HasGridCoord) return false;
        var from = occupied.Coord;
        var to = cell.Coord;
        int distance = Mathf.Abs(from.X - to.X) + Mathf.Abs(from.Z - to.Z);
        return distance > 0 && distance <= player.CurrentActionPoint && Mathf.Abs(from.Layer - to.Layer) <= distance;
    }

    private void ClearPreview()
    {
        lastPreview = null;
        previewFromManualSelection = false;
        previewCardRange = null;
        restorePreviewAt = null;
    }

    private void HideOverlay()
    {
        dirty = true;
        committed = null;
        ClearPreview();
        if (overlayRenderer) overlayRenderer.enabled = false;
    }

    private void BeginOverlay()
    {
        vertices.Clear();
        colors.Clear();
        uvs.Clear();
        triangles.Clear();
    }

    private void FinishOverlay()
    {
        if (vertices.Count == 0)
        {
            if (overlayRenderer) overlayRenderer.enabled = false;
            return;
        }
        overlay.Clear();
        overlay.SetVertices(vertices);
        overlay.SetColors(colors);
        overlay.SetUVs(0, uvs);
        overlay.SetTriangles(triangles, 0);
        overlayRenderer.enabled = true;
    }

    private void CreateOverlay(GridManager grid)
    {
        // 一维透明度纹理沿格子局部坐标重复，缩远时使用 mipmap，斜线不会随屏幕滑动。
        hatch = new Texture2D(32, 1, TextureFormat.RGBA32, true, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear
        };
        for (int i = 0; i < hatch.width; i++)
            hatch.SetPixel(i, 0, new Color(1f, 1f, 1f, Mathf.Clamp01(4.5f - Mathf.Abs(i - 15.5f))));
        hatch.Apply(true, true);
        material = new Material(Shader.Find("Sprites/Default")) { mainTexture = hatch, renderQueue = 3005 };
        overlay = new Mesh { name = "AOE " + name };
        var go = new GameObject(overlay.name) { layer = grid.cellLayer, hideFlags = HideFlags.DontSave };
        go.transform.SetParent(grid.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = overlay;
        overlayRenderer = go.AddComponent<MeshRenderer>();
        overlayRenderer.sharedMaterial = material;
        overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
        overlayRenderer.receiveShadows = false;
        overlayRenderer.renderingLayerMask |= CounterTimeRangeMaskRegistry.RangeRenderingLayerMask;
    }

    private void AddArea(MonsterCombatAction action, HashSet<CellManager> cells)
    {
        GridStyleData style = action.CombatGridStyle;
        if (!style || cells == null || cells.Count == 0) return;
        var grid = action.gridManager;
        if (!overlayRenderer) CreateOverlay(grid);
        Color stripe = style.outerLineClickedColor;
        stripe.a *= 0.45f;

        foreach (var cell in cells)
        {
            if (!cell) continue;
            var (x, z) = grid.GetCellGridPosition(cell);
            Color Edge(int dx, int dz)
            {
                foreach (var neighbor in grid.GetCellManagersInColumn(x + dx, z + dz))
                    if (cells.Contains(neighbor) && RangeSystem.CanConnectAcrossLayers(grid, cell, neighbor))
                        return style.lineClickedColor;
                return style.outerLineClickedColor;
            }

            var local = grid.transform.worldToLocalMatrix * cell.transform.localToWorldMatrix;
            AddQuad(local, -0.5f, -0.5f, 0.5f, 0.5f, style.cellClickedColor);
            AddQuad(local, -0.5f, -0.5f, 0.5f, 0.5f, stripe, true);
            AddQuad(local, -0.5f, -0.5f, -0.46f, 0.5f, Edge(-1, 0));
            AddQuad(local, 0.46f, -0.5f, 0.5f, 0.5f, Edge(1, 0));
            AddQuad(local, -0.46f, 0.46f, 0.46f, 0.5f, Edge(0, -1));
            AddQuad(local, -0.46f, -0.5f, 0.46f, -0.46f, Edge(0, 1));
        }
    }

    private void AddQuad(Matrix4x4 local, float left, float bottom, float right, float top,
        Color color, bool striped = false)
    {
        int start = vertices.Count;
        // Cell 是绕 X 轴旋转 90° 的单位 Quad，局部 -Z 指向地格上方。
        vertices.Add(local.MultiplyPoint3x4(new Vector3(left, bottom, -0.012f)));
        vertices.Add(local.MultiplyPoint3x4(new Vector3(left, top, -0.012f)));
        vertices.Add(local.MultiplyPoint3x4(new Vector3(right, top, -0.012f)));
        vertices.Add(local.MultiplyPoint3x4(new Vector3(right, bottom, -0.012f)));
        if (striped)
        {
            uvs.Add(new Vector2(0, 0.5f));
            uvs.Add(new Vector2(1, 0.5f));
            uvs.Add(new Vector2(4, 0.5f));
            uvs.Add(new Vector2(3, 0.5f));
        }
        else
        {
            for (int i = 0; i < 4; i++) uvs.Add(new Vector2(0.5f, 0.5f));
        }
        if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
        for (int i = 0; i < 4; i++) colors.Add(color);
        triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
    }
}
