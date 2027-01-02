using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

[RequireComponent(typeof(LineRenderer))]
public class PlayerMoveController : MonoBehaviour, ITurnStateListener
{
    [Header("视觉管理器引用")]
    [SerializeField] private GridVisualManager visualManager;

    [Header("玩家移动样式")]
    [Tooltip("点击玩家角色显示移动范围时，使用的 Grid 高亮样式资产（GridStyleData）")]
    [SerializeField] private GridStyleData playerMoveStyle;

    [Header("角色与动画")]
    [SerializeField] private Transform playerTransform;
    [SerializeField] private Animator playerAnimator;
    [Tooltip("每移动一格所需的时间（秒）")]
    [Min(0.01f)] public float timePerCell = 0.5f;

    [Header("路径 LineRenderer 渲染参数")]
    [SerializeField] private LineRenderer pathLineRenderer;
    [Tooltip("路径线段距离格子中心的高度偏移，防止 Z-Fighting")]
    public float pathHeightOffset = 0.01f;
    public float pathWidth = 0.06f;

    [Header("移动悬停预览")]
    [Tooltip("鼠标悬停在可移动格上时显示的玩家预览预制体")]
    [SerializeField] private GameObject movePreviewPrefab;
    [SerializeField] private PlayerMovementPreviewer movementPreviewer;

    private bool isMoving = false;
    public bool IsMoving => isMoving;
    public event Action<CellManager> MovementCompleted;
    private bool isManualMoveInProgress = false;
    public bool IsManualMoveInProgress => isManualMoveInProgress;
    public Transform PlayerTransform => playerTransform;
    public CellManager PlayerOccupiedCell => playerOccupiedCell;
    public bool HasActiveMovementSelection => currentClickedCell != null;
    private bool IsChoosingOrientation => PlayerOrientationController.Instance != null &&
        PlayerOrientationController.Instance.ButtonsVisible;
    public bool IsMovementFlowActive =>
        IsChoosingOrientation ||
        currentClickedCell != null ||
        hasPendingMoveFacing ||
        isMoving ||
        isManualMoveInProgress;

    private Vector2Int currentClickedGrid = new Vector2Int(-1, -1);
    private CellManager currentClickedCell;
    private int movementModeEnteredFrame = -1;
    private Vector2Int playerGridPos = new Vector2Int(-1, -1);
    private CellManager playerOccupiedCell;
    private HashSet<CellManager> reachableGridSet = new HashSet<CellManager>();
    private HashSet<CellManager> pendingMoveAllowedCells;
    private List<CellManager> pendingMovePath;
    private HashSet<CellManager> pendingMovePathCells;
    private bool hasPendingMoveFacing = false;

    private CellManager pendingPressCell;
    private float pressStartTime = -1f;
    private bool suppressCameraFocusUntilRelease = false;

    public bool IsUsingCard { get; set; } = false;

    private PointerEventData cachedPointerEventData;
    private readonly List<RaycastResult> uiRaycastResults = new List<RaycastResult>();

    public int CurrentActionPoint
    {
        get
        {
            if (Application.isPlaying && CombatStatsManager.Instance != null)
                return CombatStatsManager.Instance.currentActionPoint;
            return 3;
        }
    }

    private float ClickHoldThreshold
    {
        get
        {
            if (PlayerOrientationController.Instance != null)
                return PlayerOrientationController.Instance.LongPressDuration;
            return 0.5f;
        }
    }

    private void Awake()
    {
        if (visualManager == null)
            visualManager = GetComponent<GridVisualManager>() ?? FindFirstObjectByType<GridVisualManager>();
        if (pathLineRenderer == null)
            pathLineRenderer = GetComponent<LineRenderer>();

        EnsureMovementPreviewer();
        ConfigureLineRenderer();
    }

    private void Start()
    {
        if (visualManager == null || visualManager.GridManager == null)
        {
            Debug.LogError("[PlayerMoveController] 未能正确找到 VisualManager 或 GridManager。");
            return;
        }

        if (Application.isPlaying && playerTransform != null)
        {
            visualManager.GridManager.EnsureGridSystemInitialized();
            Vector3 logicPos = playerTransform.position - visualManager.GridManager.cellOffset;
            var (px, pz) = visualManager.GridManager.GetGridPosition(logicPos);
            playerGridPos = new Vector2Int(px, pz);
            SetPlayerOccupiedCell(FindClosestCellAt(px, pz));
        }

        if (TurnManager.Instance != null)
            TurnManager.Instance.RegisterPlayerBehaviour(this);
    }

    private void Update()
    {
        if (GameSettingsManager.InputBlocked) return;
        bool isDealingCards =
            CardManager.Instance != null &&
            (CardManager.Instance.IsDealingCards ||
             CardManager.Instance.IsCardActionInProgress);
        bool isOutsidePlayerActionPhase =
            TurnManager.Instance != null &&
            !TurnManager.Instance.IsPlayerActionPhase;

        if (isOutsidePlayerActionPhase || isDealingCards)
        {
            pendingPressCell = null;
            pressStartTime = -1f;
            HideMovePreview();
            ClearActionPointPreview();
            if (currentClickedCell != null)
                ClearClickedGrid();
            return;
        }

        if (Application.isPlaying && visualManager != null && visualManager.GridManager != null)
            HandleGridInteraction();
    }

    public void OnTurnActivated() { }

    public void OnTurnDeactivated()
    {
        pendingPressCell = null;
        pressStartTime = -1f;
        CancelPendingMoveFacing();
        HideMovePreview();
        ClearActionPointPreview();
        if (currentClickedCell != null)
            ClearClickedGrid();
        ClearPath();
    }

    public void ForceClearHoverState()
    {
        pendingPressCell = null;
        pressStartTime = -1f;

        ClearPendingMoveFacing();
        HideAllMovementPreviews();
        ClearPath();
        ClearActionPointPreview();

        if (PlayerOrientationController.Instance != null)
        {
            PlayerOrientationController.Instance.CloseMoveFacingSelection();
        }

        ClearClickedGrid();
    }

    public void SyncGridPosition(Vector2Int gridPos)
    {
        playerGridPos = gridPos;
        SetPlayerOccupiedCell(FindClosestCellAt(gridPos.x, gridPos.y));
    }

    public void SyncCellPosition(CellManager cell)
    {
        if (cell == null) return;

        GridCoord coord = cell.Coord;
        playerGridPos = new Vector2Int(coord.X, coord.Z);
        SetPlayerOccupiedCell(cell);
    }

    public Vector2Int SyncPlayerGridPositionFromTransform()
    {
        if (visualManager == null || visualManager.GridManager == null || playerTransform == null)
            return playerGridPos;

        Vector3 logicPos = playerTransform.position - visualManager.GridManager.cellOffset;
        var (px, pz) = visualManager.GridManager.GetGridPosition(logicPos);
        playerGridPos = new Vector2Int(px, pz);
        SetPlayerOccupiedCell(FindClosestCellAt(px, pz));
        return playerGridPos;
    }

    private CellManager FindClosestCellAt(int x, int z)
    {
        if (visualManager == null || visualManager.GridManager == null || playerTransform == null)
            return null;

        CellManager bestCell = null;
        float bestDistance = float.MaxValue;

        foreach (CellManager cell in visualManager.GridManager.GetCellManagersInColumn(x, z))
        {
            if (cell == null)
                continue;

            float distance = Mathf.Abs(cell.transform.position.y - playerTransform.position.y);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestCell = cell;
            }
        }

        return bestCell;
    }

    private void SetPlayerOccupiedCell(CellManager nextCell)
    {
        if (playerOccupiedCell == nextCell)
            return;

        if (playerOccupiedCell != null)
            playerOccupiedCell.SetPlayerInside(false);

        playerOccupiedCell = nextCell;
        if (playerOccupiedCell != null)
            playerOccupiedCell.SetPlayerInside(true);
    }

    public Vector2Int PlayerGridPos => playerGridPos;

    public bool IsPlayerGridCell(CellManager cell)
    {
        if (cell == null || visualManager == null || visualManager.GridManager == null)
            return false;

        var (x, z) = visualManager.GridManager.GetCellGridPosition(cell);
        return x == playerGridPos.x && z == playerGridPos.y;
    }

    public bool ShouldAllowCameraFocus
    {
        get
        {
            if (isMoving || hasPendingMoveFacing || IsChoosingOrientation)
                return false;

            return currentClickedCell == null || movementModeEnteredFrame == Time.frameCount;
        }
    }

    internal void SuppressCameraFocusUntilRelease()
    {
        suppressCameraFocusUntilRelease = true;
    }

    /// <summary>
    /// 由 BattleCameraController 在左键松开时消费，确保取消目标选择的点击不会再触发视聚焦。
    /// </summary>
    public bool ConsumeCameraFocusSuppression()
    {
        if (!suppressCameraFocusUntilRelease)
            return false;

        suppressCameraFocusUntilRelease = false;
        return true;
    }

    public PlayerMovementPreviewer MovementPreviewer
    {
        get
        {
            EnsureMovementPreviewer();
            return movementPreviewer;
        }
    }

    private void EnsureMovementPreviewer()
    {
        if (movementPreviewer == null)
            movementPreviewer = GetComponent<PlayerMovementPreviewer>();
        if (movementPreviewer == null)
            movementPreviewer = gameObject.AddComponent<PlayerMovementPreviewer>();

        movementPreviewer.Initialize(movePreviewPrefab);
    }

    public void MoveToTargetGridByCard(Vector2Int targetGrid)
    {
        if (visualManager == null || visualManager.GridManager == null) return;

        CellManager targetCell =
            visualManager.GridManager.GetCellManagerAt(targetGrid.x, targetGrid.y);
        MoveToTargetCellByCard(targetCell);
    }

    public void MoveToTargetCellByCard(CellManager targetCell)
    {
        if (visualManager == null || visualManager.GridManager == null) return;

        CellManager startCell = playerOccupiedCell;
        if (startCell == null)
        {
            startCell = visualManager.GridManager.GetClosestCellAt(playerTransform.position);
        }

        if (startCell != null && targetCell != null)
        {
            HideAllMovementPreviews();
            ClearActionPointPreview();
            StartCoroutine(MovePlayerByCardRoutine(
                startCell,
                targetCell,
                deferFinalCommit: false));
        }
        else
        {
            Debug.LogWarning(
                $"[PlayerMoveController] 无法找到起始格 [{playerGridPos}] 或目标格 [{targetCell?.Coord}]");
        }
    }

    public IEnumerator MoveCardToTargetCellRoutine(
        CellManager targetCell,
        Action<bool> onFinished = null)
    {
        if (visualManager == null || visualManager.GridManager == null)
        {
            onFinished?.Invoke(false);
            yield break;
        }

        CellManager startCell = playerOccupiedCell;
        if (startCell == null)
        {
            startCell = visualManager.GridManager.GetClosestCellAt(
                playerTransform.position);
        }

        if (startCell == null || targetCell == null)
        {
            Debug.LogWarning(
                $"[PlayerMoveController] 无法找到卡牌移动的起始格或目标格 " +
                $"[{targetCell?.Coord}]。");
            onFinished?.Invoke(false);
            yield break;
        }

        HideAllMovementPreviews();
        ClearActionPointPreview();
        yield return MovePlayerByCardRoutine(
            startCell,
            targetCell,
            deferFinalCommit: true);
        onFinished?.Invoke(
            playerOccupiedCell == targetCell &&
            !isMoving);
    }

    private IEnumerator MovePlayerByCardRoutine(
        CellManager startCell,
        CellManager endCell,
        bool deferFinalCommit)
    {
        if (playerTransform == null) yield break;

        List<CellManager> path = MoveSystem.FindPathAStarCells(startCell, endCell, null, visualManager.GridManager);
        if (path == null || path.Count <= 1)
        {
            Debug.LogWarning("[PlayerMoveController] 卡牌移动寻路失败，未找到有效路径！");
            yield break;
        }

        if (playerAnimator == null)
            playerAnimator = playerTransform.GetComponentInChildren<Animator>();

        ClearPath();
        ClearClickedGrid();
        ClearActionPointPreview();
        isMoving = true;

        if (playerAnimator != null) playerAnimator.SetBool("Move", true);

        for (int i = 1; i < path.Count; i++)
        {
            CellManager cur = path[i - 1];
            CellManager next = path[i];
            if (cur == null || next == null) continue;

            var (curX, curZ) = visualManager.GridManager.GetCellGridPosition(cur);
            var (nextX, nextZ) = visualManager.GridManager.GetCellGridPosition(next);
            ApplyPlayerOrientation(nextX - curX, nextZ - curZ);

            Vector3 targetPos = next.transform.position;
            Vector3 stepStartPos = playerTransform.position;
            float elapsed = 0f;

            while (elapsed < timePerCell)
            {
                elapsed += Time.deltaTime;
                playerTransform.position = Vector3.Lerp(stepStartPos, targetPos, Mathf.Clamp01(elapsed / timePerCell));
                yield return null;
            }

            playerTransform.position = targetPos;
            var (nx, nz) = visualManager.GridManager.GetCellGridPosition(next);
            if (!deferFinalCommit)
            {
                playerGridPos = new Vector2Int(nx, nz);
                SetPlayerOccupiedCell(next);
            }
        }

        if (deferFinalCommit)
        {
            var (endX, endZ) =
                visualManager.GridManager.GetCellGridPosition(endCell);
            playerGridPos = new Vector2Int(endX, endZ);
            SetPlayerOccupiedCell(endCell);
        }

        isMoving = false;
        if (playerAnimator != null) playerAnimator.SetBool("Move", false);
        NotifyMovementCompleted();
    }

    private void NotifyMovementCompleted()
    {
        if (playerOccupiedCell == null) return;
        MovementCompleted?.Invoke(playerOccupiedCell);
    }

    private void HandleGridInteraction()
    {
        if (IsUsingCard || isMoving)
        {
            HideMovePreview();
            ClearPath();
            ClearActionPointPreview();
            return;
        }

        if (Mouse.current == null) return;

        // 右键取消逻辑
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            if (hasPendingMoveFacing)
            {
                CancelMoveFacingSelectionToTargetSelection();
                return;
            }

            if (currentClickedCell != null)
            {
                ClearClickedGrid();
                return;
            }
        }

        if (hasPendingMoveFacing || IsChoosingOrientation)
            return;

        if (IsPointerOverBlockingUI())
        {
            HideMovePreview();
            ClearPath();
            ClearActionPointPreview();
            if (Mouse.current.leftButton.wasReleasedThisFrame)
            {
                pendingPressCell = null;
                pressStartTime = -1f;
            }
            return;
        }

        GridHoverController hoverController = GridHoverController.Instance;
        CellManager hoverCell = hoverController != null
            ? hoverController.CurrentHoverCell
            : null;
        bool isValidHover = hoverCell != null;

        if (!hasPendingMoveFacing &&
            currentClickedCell != null &&
            Mouse.current.leftButton.wasPressedThisFrame &&
            IsPlayerGridCell(hoverCell))
        {
            SuppressCameraFocusUntilRelease();
            ClearClickedGrid();
            return;
        }

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (isValidHover)
            {
                CellManager cellUnderMouse = hoverCell;

                if (IsPlayerGridCell(cellUnderMouse))
                {
                    pendingPressCell = cellUnderMouse;
                    pressStartTime = Time.time;
                }
                else if (cellUnderMouse != null && reachableGridSet.Contains(cellUnderMouse))
                {
                    if (cellUnderMouse.BlocksPlayer)
                        Debug.Log("[PlayerMoveController] 目标格为水面 / 墙面或已锁死，无法进入！");
                    else if (cellUnderMouse.HasMonsterInside)
                        Debug.Log("[PlayerMoveController] 目标格有怪物，无法进入！");
                    else
                    {
                        BeginMoveFacingSelection(currentClickedCell, cellUnderMouse);
                        return;
                    }
                }
                else if (cellUnderMouse != null && !cellUnderMouse.HasMonsterInside)
                {
                    // 移动流程中点击怪物格只应被忽略，不能切去查看怪物范围。
                    ClearClickedGrid();
                }
            }
            else
            {
                ClearClickedGrid();
            }
        }

        if (Mouse.current.leftButton.wasReleasedThisFrame && pendingPressCell != null)
        {
            bool isShortPress = Time.time - pressStartTime < ClickHoldThreshold;
            bool menuVisible = PlayerOrientationController.Instance != null
                && PlayerOrientationController.Instance.ButtonsVisible;

            CellManager releaseCell = hoverController != null
                ? hoverController.CurrentHoverCell
                : null;
            bool releasedOnPlayerCell = releaseCell != null
                && releaseCell == pendingPressCell
                && IsPlayerGridCell(releaseCell);

            if (isShortPress && !menuVisible && releasedOnPlayerCell)
            {
                var (px, pz) = visualManager.GridManager.GetCellGridPosition(pendingPressCell);
                if (currentClickedGrid.x != px || currentClickedGrid.y != pz || pendingPressCell != currentClickedCell)
                    SetClickedGrid(px, pz, pendingPressCell);
            }

            pendingPressCell = null;
            pressStartTime = -1f;
        }

        // 鼠标悬停逻辑：绘制路径与触发行动条预扣红格
        if (isValidHover)
        {
            bool inRange = reachableGridSet.Contains(hoverCell);
            if (inRange && hoverCell != currentClickedCell)
            {
                DrawPathToTarget(currentClickedCell, hoverCell);
                ShowMovePreview(hoverCell);
            }
            else
            {
                ClearPath();
                HideMovePreview();
                ClearActionPointPreview();
            }
        }
        else
        {
            ClearPath();
            HideMovePreview();
            ClearActionPointPreview();
        }
    }

    private void BeginMoveFacingSelection(CellManager startCell, CellManager endCell)
    {
        if (startCell == null || endCell == null)
            return;

        if (PlayerOrientationController.Instance != null)
        {
            List<CellManager> path = MoveSystem.FindPathAStarCells(
                startCell,
                endCell,
                reachableGridSet,
                visualManager.GridManager);
            if (path == null || path.Count <= 1)
                return;

            pendingMoveAllowedCells = new HashSet<CellManager>(reachableGridSet);
            pendingMovePath = path;
            pendingMovePathCells = new HashSet<CellManager>(path);
            hasPendingMoveFacing = true;

            // 保持红灯锁定状态
            TriggerActionPointPreview(path.Count - 1);

            PlayerOrientationController.Instance.EnterMoveFacingMode(startCell, endCell);
            return;
        }

        StartCoroutine(MovePlayerAlongPathRoutine(startCell, endCell, reachableGridSet));
    }

    internal bool IsPointerOverBlockingUI()
    {
        if (EventSystem.current == null || Mouse.current == null)
        {
            return false;
        }

        if (cachedPointerEventData == null)
        {
            cachedPointerEventData = new PointerEventData(EventSystem.current);
        }

        cachedPointerEventData.position = Mouse.current.position.ReadValue();
        uiRaycastResults.Clear();
        EventSystem.current.RaycastAll(cachedPointerEventData, uiRaycastResults);

        foreach (RaycastResult result in uiRaycastResults)
        {
            GameObject hitObject = result.gameObject;
            if (hitObject == null)
            {
                continue;
            }

            Canvas canvas = hitObject.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode == RenderMode.WorldSpace)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void SetClickedGrid(int x, int z, CellManager clickedCell)
    {
        bool wasMovementModeActive = currentClickedCell != null;
        HideMovePreview();
        ClearActionPointPreview();
        visualManager.ResetAllCellsVisuals();
        currentClickedGrid = new Vector2Int(x, z);
        currentClickedCell = clickedCell;

        if (!wasMovementModeActive)
        {
            movementModeEnteredFrame = Time.frameCount;
        }

        reachableGridSet = RangeSystem.CalculateReachableCells(
            clickedCell,
            CurrentActionPoint,
            visualManager.GridManager,
            useAbilityTraversal: true);
        reachableGridSet.RemoveWhere(QuestDroneGate.Restricted);

        if (GridHoverController.Instance != null)
            GridHoverController.Instance.SetContext(
                reachableGridSet, clickedCell, playerMoveStyle);

        visualManager.SetReachablePatternColors(reachableGridSet, clickedCell, playerMoveStyle, isRuntime: true);
    }

    public void ClearClickedGrid()
    {
        pendingPressCell = null;
        pressStartTime = -1f;
        HideMovePreview();

        // 仅在非待确认朝向阶段才清空行动点预览
        if (!hasPendingMoveFacing)
            ClearActionPointPreview();

        visualManager.ResetAllCellsVisuals();
        currentClickedGrid = new Vector2Int(-1, -1);
        currentClickedCell = null;
        movementModeEnteredFrame = -1;
        reachableGridSet.Clear();
        ClearPath();

        if (GridHoverController.Instance != null)
        {
            GridHoverController.Instance.ClearHoverLockedCells();
            GridHoverController.Instance.ClearContext();
        }
    }

    private void ConfigureLineRenderer()
    {
        if (pathLineRenderer == null) return;
        pathLineRenderer.startWidth = pathWidth;
        pathLineRenderer.endWidth = pathWidth;
        pathLineRenderer.positionCount = 0;
        pathLineRenderer.useWorldSpace = true;
        if (pathLineRenderer.sharedMaterial == null)
        {
            pathLineRenderer.sharedMaterial = new Material(Shader.Find("Unlit/Color"));
            pathLineRenderer.sharedMaterial.color = Color.green;
        }
    }

    private void ClearPath()
    {
        if (pathLineRenderer != null) pathLineRenderer.positionCount = 0;
    }

    private void TriggerActionPointPreview(int cost)
    {
        // 优先联动分段弧形条，其次兼容点状灯泡
        if (SegmentedActionPointBar.Instance != null)
            SegmentedActionPointBar.Instance.PreviewCost(cost);
        else if (ActionPointBarUI.Instance != null)
            ActionPointBarUI.Instance.PreviewCost(cost);
    }

    private void ClearActionPointPreview()
    {
        if (SegmentedActionPointBar.Instance != null)
            SegmentedActionPointBar.Instance.ClearPreview();
        else if (ActionPointBarUI.Instance != null)
            ActionPointBarUI.Instance.ClearPreview();
    }

    private void ShowMovePreview(CellManager targetCell)
    {
        MovementPreviewer.Show(targetCell, this);
    }

    public void PreviewMoveOrientation(Vector2Int orientation)
    {
        MovementPreviewer.PreviewOrientation(orientation, this);
    }

    public void RestoreMovePreviewDirection()
    {
        MovementPreviewer.RestoreDirection(this);
    }

    private void HideMovePreview()
    {
        MovementPreviewer.Hide(this);
    }

    public void ShowCardMovementPreview(CellManager targetCell, object owner)
    {
        if (isMoving)
            return;

        MovementPreviewer.Show(targetCell, owner);
    }

    public void HideCardMovementPreview(object owner)
    {
        MovementPreviewer.Hide(owner);
    }

    public void HideAllMovementPreviews()
    {
        MovementPreviewer.HideAll();
        ClearActionPointPreview();
    }

    private void DrawPathToTarget(CellManager startCell, CellManager endCell)
    {
        List<CellManager> path = MoveSystem.FindPathAStarCells(startCell, endCell, reachableGridSet, visualManager.GridManager);
        DrawPath(path);

        // 核心修复：悬停时根据路径步数触发变红预警
        if (path != null && path.Count > 1)
        {
            int stepCost = path.Count - 1;
            TriggerActionPointPreview(stepCost);
        }
        else
        {
            ClearActionPointPreview();
        }
    }

    private void DrawPath(List<CellManager> path)
    {
        if (pathLineRenderer == null) return;
        if (path == null || path.Count == 0) { ClearPath(); return; }

        pathLineRenderer.positionCount = path.Count;
        for (int i = 0; i < path.Count; i++)
        {
            CellManager cell = path[i];
            if (cell != null)
            {
                Vector3 worldPos = cell.transform.position;
                worldPos.y += pathHeightOffset;
                pathLineRenderer.SetPosition(i, worldPos);
            }
        }
    }

    private void ApplyPlayerOrientation(int deltaX, int deltaZ)
    {
        Vector2Int orientation = OrientationCore.ToCardinal(
            new Vector2Int(deltaX, deltaZ));
        if (!OrientationCore.IsCardinal(orientation))
        {
            return;
        }

        if (PlayerOrientationController.Instance != null)
        {
            PlayerOrientationController.Instance.SetOrientation(orientation);
            return;
        }

        if (CombatStatsManager.Instance != null)
        {
            CombatStatsManager.Instance.SetPlayerOrientation(orientation);
            return;
        }

        if (playerAnimator != null &&
            OrientationCore.HasFloatParameter(playerAnimator, "Horizontal") &&
            OrientationCore.HasFloatParameter(playerAnimator, "Vertical"))
        {
            OrientationCore.ToAnimator(
                orientation,
                out float horizontal,
                out float vertical);
            playerAnimator.SetFloat("Horizontal", horizontal);
            playerAnimator.SetFloat("Vertical", vertical);
        }
    }

    public void MovePlayerAlongPathAfterOrientation(
        CellManager startCell,
        CellManager endCell,
        Action<bool> onFinished)
    {
        if (!hasPendingMoveFacing)
        {
            onFinished?.Invoke(false);
            return;
        }

        HashSet<CellManager> allowedCells = pendingMoveAllowedCells;
        ClearPendingMoveFacing();
        StartCoroutine(MovePlayerAlongPathRoutine(startCell, endCell, allowedCells, onFinished));
    }

    public void CancelPendingMoveFacing()
    {
        bool hadPendingMove = hasPendingMoveFacing;
        ClearPendingMoveFacing();
        ClearActionPointPreview();
        if (hadPendingMove)
            ClearClickedGrid();
    }

    private void CancelMoveFacingSelectionToTargetSelection()
    {
        CellManager startCell = pendingMovePath != null && pendingMovePath.Count > 0
            ? pendingMovePath[0]
            : currentClickedCell;

        ClearPendingMoveFacing();
        ClearActionPointPreview();
        HideMovePreview();
        ClearPath();

        if (PlayerOrientationController.Instance != null)
            PlayerOrientationController.Instance.CloseMoveFacingSelection();

        if (startCell == null)
        {
            ClearClickedGrid();
            return;
        }

        var (startX, startZ) = visualManager.GridManager.GetCellGridPosition(startCell);
        SetClickedGrid(startX, startZ, startCell);
    }

    public void PrepareMoveFacingPreview(CellManager targetCell)
    {
        if (targetCell == null)
            return;

        ClearClickedGrid();
        DrawPath(pendingMovePath);

        // 核心修复：选择朝向阶段继续锁定显示预扣红灯
        if (pendingMovePath != null && pendingMovePath.Count > 1)
            TriggerActionPointPreview(pendingMovePath.Count - 1);

        if (pendingMovePathCells != null && pendingMovePathCells.Count > 0)
        {
            CellManager startCell = pendingMovePath != null && pendingMovePath.Count > 0
                ? pendingMovePath[0]
                : null;
            visualManager.SetReachablePatternColors(
                pendingMovePathCells,
                startCell,
                playerMoveStyle,
                isRuntime: true);

            if (GridHoverController.Instance != null)
                GridHoverController.Instance.SetHoverLockedCells(pendingMovePathCells);
        }

        ShowMovePreview(targetCell);
    }

    private void ClearPendingMoveFacing()
    {
        pendingMoveAllowedCells = null;
        pendingMovePath = null;
        pendingMovePathCells = null;
        hasPendingMoveFacing = false;

        if (GridHoverController.Instance != null)
            GridHoverController.Instance.ClearHoverLockedCells();
    }

    private IEnumerator MovePlayerAlongPathRoutine(
        CellManager startCell,
        CellManager endCell,
        HashSet<CellManager> allowedCells,
        Action<bool> onFinished = null)
    {
        if (playerTransform == null)
        {
            onFinished?.Invoke(false);
            yield break;
        }

        List<CellManager> path = MoveSystem.FindPathAStarCells(startCell, endCell, allowedCells, visualManager.GridManager);
        if (path == null || path.Count <= 1)
        {
            onFinished?.Invoke(false);
            yield break;
        }

        int stepCount = path.Count - 1;

        if (CombatStatsManager.Instance != null && !CombatStatsManager.Instance.HasEnoughActionPoint(stepCount))
        {
            Debug.LogWarning($"[PlayerMoveController] ActionPoint 不足！需要 {stepCount} 点，当前只有 {CombatStatsManager.Instance.currentActionPoint} 点！");
            ClearActionPointPreview();
            onFinished?.Invoke(false);
            yield break;
        }

        // 真实扣除行动点
        if (CombatStatsManager.Instance != null)
            CombatStatsManager.Instance.ConsumeActionPoint(stepCount);

        ClearActionPointPreview();

        if (playerAnimator == null)
            playerAnimator = playerTransform.GetComponentInChildren<Animator>();

        ClearPath();
        ClearClickedGrid();
        isManualMoveInProgress = true;
        isMoving = true;

        if (playerAnimator != null) playerAnimator.SetBool("Move", true);

        for (int i = 1; i < path.Count; i++)
        {
            CellManager cur = path[i - 1];
            CellManager next = path[i];
            if (cur == null || next == null) continue;

            var (curX, curZ) = visualManager.GridManager.GetCellGridPosition(cur);
            var (nextX, nextZ) = visualManager.GridManager.GetCellGridPosition(next);
            ApplyPlayerOrientation(nextX - curX, nextZ - curZ);

            Vector3 targetPos = next.transform.position;
            Vector3 stepStartPos = playerTransform.position;
            float elapsed = 0f;

            while (elapsed < timePerCell)
            {
                elapsed += Time.deltaTime;
                playerTransform.position = Vector3.Lerp(stepStartPos, targetPos, Mathf.Clamp01(elapsed / timePerCell));
                yield return null;
            }

            playerTransform.position = targetPos;
            var (nx, nz) = visualManager.GridManager.GetCellGridPosition(next);
            playerGridPos = new Vector2Int(nx, nz);
            SetPlayerOccupiedCell(next);
        }

        isManualMoveInProgress = false;
        isMoving = false;
        if (playerAnimator != null) playerAnimator.SetBool("Move", false);
        NotifyMovementCompleted();

        onFinished?.Invoke(true);
    }
}
