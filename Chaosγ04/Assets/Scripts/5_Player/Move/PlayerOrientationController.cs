using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// 选定目标格或长按原地后，移出该格预选方向，再单击确认。
/// </summary>
public class PlayerOrientationController : MonoBehaviour
{
    private enum OrientationMode
    {
        ManualAdjustment,
        MoveFacing
    }

    [Header("视觉管理器引用")]
    [Tooltip("用于读取格子尺寸和设置朝向高亮。留空时自动查找场景中的网格视觉管理器。")]
    [SerializeField] private GridVisualManager visualManager;

    [Header("角色移动控制器引用")]
    [Tooltip("负责更新移动虚影、执行移动和取消待确认的移动。留空时自动查找。")]
    [SerializeField] private PlayerMoveController playerMoveController;

    [Header("角色动画控制器引用")]
    [Tooltip("用于更新角色的水平和垂直朝向参数。留空时优先在玩家移动控制器的子节点中查找。")]
    [SerializeField] private Animator characterAnimator;

    [Header("3D 朝向视觉节点（2D 模型留空）")]
    [Tooltip("独立于玩家逻辑根节点的模型父节点，仅在此节点上应用 Y 轴旋转")]
    [SerializeField] private Transform visualRoot3D;

    [Tooltip("模型原生 forward 不是 +Z 时使用的 Y 轴角度补偿")]
    [SerializeField] private float modelForwardOffsetYaw = 0f;

    [Header("初始逻辑朝向")]
    [Tooltip("新战斗开始时使用的唯一朝向数据；模型表现会据此同步")]
    [SerializeField] private Vector2Int initialOrientation = new Vector2Int(1, 0);

    [Header("朝向箭头（运行时默认隐藏）")]
    [Tooltip("绑定前方箭头的按钮组件，对应世界坐标 X 轴正方向。")]
    [SerializeField] private Button buttonFront;
    [Tooltip("绑定后方箭头的按钮组件，对应世界坐标 X 轴负方向。")]
    [SerializeField] private Button buttonBack;
    [Tooltip("绑定左侧箭头的按钮组件，对应世界坐标 Z 轴正方向。")]
    [SerializeField] private Button buttonLeft;
    [Tooltip("绑定右侧箭头的按钮组件，对应世界坐标 Z 轴负方向。")]
    [SerializeField] private Button buttonRight;
    [Tooltip("四个方向按钮的共同父节点；留空时自动取第一个按钮的父节点")]
    [SerializeField] private Transform orientationButtonsRoot;

    [Header("玩家朝向样式")]
    [Tooltip("原地转向时高亮玩家所在格，移动选向时高亮目标格。留空时不应用专属高亮。")]
    [SerializeField] private GridStyleData playerOrientationStyle;

    [Header("长按用时参数")]
    [Tooltip("按住玩家角色达到该时长（秒）后显示操作按钮")]
    [Min(0.1f)]
    [SerializeField] private float longPressDuration = 0.5f;

    [Header("原地转向确认反馈")]
    [Tooltip("确认原地转向后，箭头保持显示且不再响应输入的时间（秒）。移动选向确认后立即隐藏。")]
    [Min(0f)]
    [SerializeField] private float hideButtonDelay = 1f;

    [Header("位移后转向")]
    [Tooltip("到达目标格后，延迟该时长再应用位移所选朝向（秒）")]
    [Min(0f)]
    [SerializeField] private float postMoveFacingDelay = 0.2f;

    [Header("点击射线检测")]
    [Tooltip("点击射线 LayerMask，默认自动使用 GridManager.cellLayer（格子层）")]
    [SerializeField] private LayerMask clickLayerMask = 0;

    private bool buttonsVisible = false;
    private float pressStartTime = -1f;
    private bool directionButtonInputLocked = false;
    private OrientationMode activeMode = OrientationMode.ManualAdjustment;
    private CellManager pendingMoveStartCell;
    private CellManager pendingMoveEndCell;
    private bool moveInProgress = false;
    private int moveFacingModeEnteredFrame = -1;
    private Vector3 buttonsRootLocalPosition;
    private Quaternion buttonsRootLocalRotation;
    private Vector3 buttonsRootLocalScale;
    private bool hasCapturedButtonsRootPose = false;
    private Coroutine hideButtonsRoutine;
    private Coroutine postMoveFacingRoutine;

    [Header("朝向预选")]
    [Tooltip("鼠标越过方向分界线后，需继续偏转的角度（度）。数值越大，越不容易在两个方向间反复切换。设为 0 可关闭防抖。")]
    [SerializeField, Range(0f, 15f)] private float switchMarginDegrees = 6f;

    [System.Serializable]
    private struct ArrowStyle
    {
        [Header("箭头外观")]
        [InspectorName("颜色与透明度")]
        [Tooltip("箭头主体颜色，A 通道控制整个箭头的透明度，包括流光。")]
        public Color color;
        [InspectorName("大小倍率"), Min(0f)]
        [Tooltip("相对场景中箭头原始大小的倍数。1 保持原大小，1.2 放大到 120%。")]
        public float size;
        [InspectorName("径向偏移"), Range(-1f, 2f)]
        [Tooltip("相对箭头原始中心距离的偏移比例。0 保持原位，0.1 向外移动 10%，负值向内移动。")]
        public float offset;

        [Header("循环流光")]
        [InspectorName("流光强度"), Min(0f)]
        [Tooltip("0 关闭流光，1 让光带中心显示设定的流光颜色。大于 1 时提高亮度，过亮可能导致颜色偏白。")]
        public float intensity;
        [InspectorName("流光周期（秒）"), Min(0.05f)]
        [Tooltip("统一流动时长为 0 时生效。光带完成一次循环所需的秒数，越小越快。")]
        public float period;

        public static ArrowStyle Lerp(ArrowStyle from, ArrowStyle to, float t)
        {
            return new ArrowStyle
            {
                color = Color.Lerp(from.color, to.color, t),
                size = Mathf.Lerp(from.size, to.size, t),
                offset = Mathf.Lerp(from.offset, to.offset, t),
                intensity = Mathf.Lerp(from.intensity, to.intensity, t),
                period = Mathf.Lerp(from.period, to.period, t)
            };
        }
    }

    [Header("箭头状态")]
    [InspectorName("基础状态")]
    [Tooltip("鼠标首次移出目标格之前，四个箭头共同使用的外观。")]
    [SerializeField] private ArrowStyle idleStyle = new ArrowStyle
    {
        color = new Color(0.3f, 0.88f, 0.46f, 0.8f), size = 1f, offset = 0f,
        intensity = 1f, period = 0.8f
    };
    [InspectorName("选中状态")]
    [Tooltip("预选方向对应的箭头外观。鼠标回到目标格后继续保留。")]
    [SerializeField] private ArrowStyle selectedStyle = new ArrowStyle
    {
        color = new Color(0.55f, 1f, 0.52f, 1f), size = 1.15f, offset = 0.08f,
        intensity = 1.6f, period = 0.55f
    };
    [InspectorName("未选中状态")]
    [Tooltip("已有预选方向时，其余三个箭头使用的外观。")]
    [SerializeField] private ArrowStyle dimmedStyle = new ArrowStyle
    {
        color = new Color(0.3f, 0.88f, 0.46f, 0.3f), size = 0.95f, offset = 0f,
        intensity = 0.35f, period = 1.2f
    };
    [InspectorName("切换时长（秒）")]
    [Tooltip("颜色、大小、位置和流光在状态间过渡的时间。设为 0 立即切换。")]
    [SerializeField, Min(0f)] private float transitionDuration = 0.1f;

    [Header("箭头流光（所有状态）")]
    [InspectorName("流光颜色")]
    [Tooltip("光带中心的颜色，向两侧渐变为箭头底色。使用高动态范围曝光可提高亮度。")]
    [SerializeField, ColorUsage(false, true)] private Color flowColor = Color.white;
    [InspectorName("流光宽度（半宽比例）")]
    [Tooltip("从光带中心到单侧边缘的距离，占箭头长度的比例。例如 0.2 表示整条光带覆盖箭头长度的 40%，包含两侧渐隐区域。")]
    [SerializeField, Range(0.01f, 1f)] private float flowWidth = 0.22f;
    [InspectorName("统一流动时长（秒）")]
    [Tooltip("大于 0 时统一控制三种状态完成一次流动的时间，最短 0.05 秒。数值越小越快。设为 0 时使用各状态的流光周期。")]
    [SerializeField, Min(0f)] private float flowDuration = 0f;

    [Header("箭头描边（所有状态）")]
    [InspectorName("描边颜色")]
    [Tooltip("箭头外轮廓和镂空边缘的颜色。A 通道控制描边透明度，整体随箭头淡化。")]
    [SerializeField] private Color outlineColor = new Color(0.025f, 0.09f, 0.12f, 0.95f);
    [InspectorName("描边宽度（屏幕像素）")]
    [Tooltip("从箭头边缘向外扩展的宽度，设为 0 关闭描边。镜头拉远时可调小，避免遮住底部留白。")]
    [SerializeField, Range(0f, 4f)] private float outlineWidth = 1.5f;

    private DirectionArrow[] arrows;
    private DirectionArrow selectedArrow;
    private CellManager selectionCell;
    private Vector2 entryPointer;

    private static readonly int HorizontalHash = Animator.StringToHash("Horizontal");
    private static readonly int VerticalHash = Animator.StringToHash("Vertical");

    /// <summary>供 PlayerMoveController 查询长按阈值与按钮显示状态</summary>
    public static PlayerOrientationController Instance { get; private set; }

    public bool ButtonsVisible => buttonsVisible;
    public Vector2Int Orientation { get; private set; }

    /// <summary>区分“短按点击”与“长按”的时长（秒）</summary>
    public float LongPressDuration => longPressDuration;

    private void Awake()
    {
        Instance = this;
        if (visualManager == null)
            visualManager = FindFirstObjectByType<GridVisualManager>();

        // 自动查找 PlayerMoveController
        if (playerMoveController == null)
            playerMoveController = FindFirstObjectByType<PlayerMoveController>();

        // 自动查找 Animator（若未手选，优先从移动控制器获取或全局查找）
        if (characterAnimator == null && playerMoveController != null)
            characterAnimator = playerMoveController.GetComponentInChildren<Animator>();
        if (characterAnimator == null)
            characterAnimator = FindFirstObjectByType<Animator>();

        if (clickLayerMask.value == 0 && visualManager != null && visualManager.GridManager != null)
            clickLayerMask = 1 << visualManager.GridManager.cellLayer;

        ResolveOrientationButtonsRoot();
        CaptureOrientationButtonsRootPose();
        arrows = new[]
        {
            new DirectionArrow(buttonFront, OrientationCore.Front),
            new DirectionArrow(buttonRight, OrientationCore.Right),
            new DirectionArrow(buttonBack, OrientationCore.Back),
            new DirectionArrow(buttonLeft, OrientationCore.Left)
        };
    }

    private sealed class DirectionArrow
    {
        private static readonly int Flow = Shader.PropertyToID("_ArrowFlow");
        private static readonly int Glow = Shader.PropertyToID("_ArrowGlow");
        private static readonly int BoundsY = Shader.PropertyToID("_ArrowBoundsY");
        private static readonly int OutlineColor = Shader.PropertyToID("_ArrowOutlineColor");
        private static readonly int OutlineWidth = Shader.PropertyToID("_ArrowOutlineWidth");
        public readonly Vector2Int Direction;
        public readonly Button Button;
        private readonly Image image;
        private readonly Material originalMaterial;
        private readonly Material material;
        private readonly Vector2 position;
        private readonly Vector3 scale;
        private ArrowStyle current;
        private ArrowStyle previous;
        private DirectionArrow lastSelection;
        private float transitionTime;
        private float phase;

        public DirectionArrow(Button button, Vector2Int direction)
        {
            Button = button;
            Direction = direction;
            if (button == null) return;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            image = button.image;
            if (image == null) return;
            image.raycastTarget = false;
            position = image.rectTransform.anchoredPosition;
            scale = image.rectTransform.localScale;
            // Map001 已在 Image 上绑定流光材质。每个箭头单独复制，避免互相覆盖参数。
            originalMaterial = image.material;
            if (originalMaterial.HasProperty(Flow))
                material = new Material(originalMaterial);
            else
            {
                // 兼容仍绑定普通 UI 材质的旧场景。
                Shader shader = Shader.Find("UI/OrientationArrowFlow");
                if (shader == null)
                {
                    Debug.LogError("请在箭头 Image 上绑定 UI_OrientationArrowFlow 材质。", image);
                    return;
                }
                material = new Material(shader);
            }
            image.material = material;
            Vector4 uv = image.sprite != null
                ? UnityEngine.Sprites.DataUtility.GetOuterUV(image.sprite)
                : new Vector4(0, 0, 1, 1);
            material.SetVector(BoundsY, new Vector4(uv.y, 1f / Mathf.Max(0.0001f, uv.w - uv.y), 0, 0));
        }

        public void Render(PlayerOrientationController owner, float dt, bool reset = false)
        {
            if (image == null) return;
            DirectionArrow selected = owner.selectedArrow;
            ArrowStyle target = selected == null ? owner.idleStyle :
                selected == this ? owner.selectedStyle : owner.dimmedStyle;
            if (reset || lastSelection != selected)
            {
                lastSelection = selected;
                previous = reset ? target : current;
                transitionTime = reset ? owner.transitionDuration : 0f;
            }

            transitionTime += dt;
            current = transitionTime >= owner.transitionDuration ? target :
                ArrowStyle.Lerp(previous, target, transitionTime / owner.transitionDuration);
            image.rectTransform.localScale = scale * current.size;
            image.rectTransform.anchoredPosition = position * (1f + current.offset);
            image.color = current.color;
            if (material == null) return;

            float period = owner.flowDuration > 0f ? owner.flowDuration : current.period;
            phase = Mathf.Repeat(phase + dt / Mathf.Max(0.05f, period), 1f);
            material.SetColor(Glow, owner.flowColor);
            material.SetColor(OutlineColor, owner.outlineColor);
            material.SetFloat(OutlineWidth, owner.outlineWidth);
            material.SetVector(Flow, new Vector4(phase, owner.flowWidth, current.intensity, 0f));
        }

        public void Dispose()
        {
            if (material == null) return;
            if (image != null && image.material == material)
                image.material = originalMaterial;
            Object.Destroy(material);
        }
    }

    private void UpdateSelection(Mouse mouse)
    {
        if (directionButtonInputLocked) return;
        if (mouse.rightButton.wasPressedThisFrame)
        {
            // 位移时由 PlayerMoveController 恢复可达范围。
            if (activeMode == OrientationMode.ManualAdjustment) HideButtons();
            return;
        }
        if (selectionCell == null || playerMoveController == null)
        {
            HideButtons();
            return;
        }

        Camera cam = MainCameraAppoint.Current;
        Vector2 pointer = mouse.position.ReadValue();
        if (cam == null || !cam.pixelRect.Contains(pointer) || playerMoveController.IsPointerOverBlockingUI())
            return;

        // 刚进入时即使点在边缘也不能自动选中。回到中心保留上一次有效选择。
        if (selectedArrow == null && pointer == entryPointer) return;
        Vector3 center = selectionCell.transform.position;
        Ray ray = cam.ScreenPointToRay(pointer);
        GridManager grid = visualManager.GridManager;
        bool inside = false;
        if (new Plane(Vector3.up, center).Raycast(ray, out float distance))
        {
            Vector3 offset = ray.GetPoint(distance) - center;
            inside = Mathf.Abs(offset.x) <= grid.cellWidth * 0.5f &&
                     Mathf.Abs(offset.z) <= grid.cellLength * 0.5f;
        }
        if (!inside) PreviewDirection(cam, center, pointer);

        if (mouse.leftButton.wasPressedThisFrame && selectedArrow != null &&
            selectedArrow.Button != null && selectedArrow.Button.IsInteractable())
            ConfirmDirection(selectedArrow.Direction);
    }

    private void PreviewDirection(Camera cam, Vector3 center, Vector2 pointer)
    {
        Vector2 origin = cam.WorldToScreenPoint(center);
        Vector2 input = pointer - origin;
        DirectionArrow best = null;
        float bestAngle = float.PositiveInfinity;
        foreach (DirectionArrow arrow in arrows)
        {
            // 逻辑 +Z 对应世界 -Z，投影不依赖相邻格是否存在。
            Vector3 axis = new Vector3(arrow.Direction.x, 0f, -arrow.Direction.y);
            Vector2 projected = (Vector2)cam.WorldToScreenPoint(center + axis) - origin;
            if (projected.sqrMagnitude < 0.001f) continue;
            float angle = Vector2.Angle(input, projected);
            // 越过分界线时两个夹角一增一减，差值为偏转角的两倍。
            if (arrow == selectedArrow) angle -= 2f * switchMarginDegrees;
            if (angle >= bestAngle) continue;
            bestAngle = angle;
            best = arrow;
        }

        if (best == null || best == selectedArrow) return;
        selectedArrow = best;
        if (activeMode == OrientationMode.MoveFacing)
            playerMoveController.PreviewMoveOrientation(best.Direction);
        else
            ApplyOrientationToView(best.Direction);
    }

    private void ConfirmDirection(Vector2Int orientation)
    {
        if (directionButtonInputLocked) return;

        directionButtonInputLocked = true;

        if (activeMode == OrientationMode.MoveFacing)
        {
            ConfirmMoveFacing(orientation);
            return;
        }

        playerMoveController.SuppressCameraFocusUntilRelease();
        SetOrientation(orientation);
        if (hideButtonsRoutine != null)
            StopCoroutine(hideButtonsRoutine);
        hideButtonsRoutine = StartCoroutine(HideButtonsAfterDelay());
    }

    private void ConfirmMoveFacing(Vector2Int orientation)
    {
        if (moveInProgress ||
            playerMoveController == null ||
            pendingMoveStartCell == null ||
            pendingMoveEndCell == null)
        {
            HideButtons();
            return;
        }

        CellManager startCell = pendingMoveStartCell;
        CellManager endCell = pendingMoveEndCell;
        moveInProgress = true;

        HideButtons();
        playerMoveController.MovePlayerAlongPathAfterOrientation(startCell, endCell, success =>
        {
            moveInProgress = false;
            if (success)
            {
                if (postMoveFacingRoutine != null)
                    StopCoroutine(postMoveFacingRoutine);
                postMoveFacingRoutine =
                    StartCoroutine(ApplyMoveFacingAfterDelay(orientation));
            }
        });
    }

    private IEnumerator ApplyMoveFacingAfterDelay(Vector2Int orientation)
    {
        if (postMoveFacingDelay > 0f)
            yield return new WaitForSeconds(postMoveFacingDelay);

        postMoveFacingRoutine = null;
        SetOrientation(orientation);
    }

    private IEnumerator HideButtonsAfterDelay()
    {
        yield return new WaitForSeconds(hideButtonDelay);
        hideButtonsRoutine = null;
        HideButtons();
    }

    public void SetOrientation(Vector2Int orientation)
    {
        if (orientation == Vector2Int.zero)
        {
            Orientation = Vector2Int.zero;
            CombatStatsManager.Instance?.SetPlayerOrientation(Vector2Int.zero);
            ApplyOrientationToView(Vector2Int.zero);
            return;
        }

        if (!OrientationCore.TryNormalize(
                orientation,
                out Vector2Int normalized))
        {
            return;
        }

        Orientation = normalized;
        CombatStatsManager.Instance?.SetPlayerOrientation(normalized);
        ApplyOrientationToView(normalized);
    }

    public void ApplyOrientationToView(Vector2Int orientation)
    {
        if (characterAnimator != null &&
            OrientationCore.HasFloatParameter(characterAnimator, "Horizontal") &&
            OrientationCore.HasFloatParameter(characterAnimator, "Vertical"))
        {
            OrientationCore.ToAnimator(
                orientation,
                out float horizontal,
                out float vertical);
            characterAnimator.SetFloat(HorizontalHash, horizontal);
            characterAnimator.SetFloat(VerticalHash, vertical);
        }

        if (visualRoot3D != null)
        {
            float yaw = OrientationCore.ToWorldYaw(
                orientation,
                modelForwardOffsetYaw);
            visualRoot3D.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (arrows != null)
            foreach (DirectionArrow arrow in arrows) arrow.Dispose();
    }

    private void Start()
    {
        // 常态隐藏：运行时统一收起 4 个按钮，保证进入战斗时不会残留显示
        HideButtons();
        StartCoroutine(InitializeOrientationRoutine());
    }

    private IEnumerator InitializeOrientationRoutine()
    {
        yield return null;

        CombatStatsManager stats = CombatStatsManager.Instance;
        if (stats != null &&
            OrientationCore.TryNormalize(stats.Orientation, out _))
        {
            SetOrientation(stats.Orientation);
            yield break;
        }

        if (OrientationCore.TryNormalize(
                initialOrientation,
                out Vector2Int normalized))
        {
            SetOrientation(normalized);
            yield break;
        }

        SetOrientation(OrientationCore.Front);
    }

    private void Update()
    {
        if (GameSettingsManager.InputBlocked) return;
        // 非玩家回合：与 PlayerMoveController 行为一致，直接收起按钮
        if (TurnManager.Instance != null && TurnManager.Instance.CurrentTurn != TurnState.Player)
        {
            HideButtons();
            pressStartTime = -1f;
            return;
        }

        if (playerMoveController != null && playerMoveController.IsMoving)
        {
            HideButtons();
            pressStartTime = -1f;
            return;
        }

        // 进入位移朝向模式的那次点击与 PlayerMoveController 共用同一帧输入，避免被误判为“点击了其他位置”。
        if (moveFacingModeEnteredFrame == Time.frameCount)
        {
            pressStartTime = -1f;
            return;
        }

        if (Mouse.current == null || visualManager == null || visualManager.GridManager == null)
            return;

        if (buttonsVisible)
        {
            UpdateSelection(Mouse.current);
            return;
        }

        if (!Mouse.current.leftButton.isPressed || playerMoveController == null ||
            playerMoveController.IsUsingCard || playerMoveController.IsPointerOverBlockingUI())
        {
            pressStartTime = -1f;
            return;
        }

        Camera interactionCamera = MainCameraAppoint.Current;
        if (interactionCamera == null)
            return;

        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Ray ray = interactionCamera.ScreenPointToRay(mousePosition);
        bool hasHit = Physics.Raycast(ray, out RaycastHit hit, 1000f, clickLayerMask.value);
        CellManager cellUnderMouse = hasHit && hit.collider != null
            ? hit.collider.GetComponentInParent<CellManager>()
            : null;

        if (!playerMoveController.IsPlayerGridCell(cellUnderMouse))
        {
            pressStartTime = -1f;
            return;
        }

        if (Mouse.current.leftButton.wasPressedThisFrame)
            pressStartTime = Time.time;
        if (pressStartTime >= 0f && Time.time - pressStartTime >= longPressDuration)
            ShowButtons();
    }

    public void ShowButtons()
    {
        activeMode = OrientationMode.ManualAdjustment;
        moveFacingModeEnteredFrame = -1;
        ClearPendingMove();
        StopPostMoveFacingRoutine();
        if (hideButtonsRoutine != null)
        {
            StopCoroutine(hideButtonsRoutine);
            hideButtonsRoutine = null;
        }
        if (playerMoveController != null)
            playerMoveController.CancelPendingMoveFacing();
        RestoreOrientationButtonsRootPose();
        ShowButtonsInternal();
    }

    /// <summary>
    /// 玩家确认移动目标格后进入位移朝向状态，选择方向前不发生位移。
    /// </summary>
    public void EnterMoveFacingMode(CellManager startCell, CellManager endCell)
    {
        if (moveInProgress || startCell == null || endCell == null)
            return;

        activeMode = OrientationMode.MoveFacing;
        pendingMoveStartCell = startCell;
        pendingMoveEndCell = endCell;
        moveFacingModeEnteredFrame = Time.frameCount;
        StopPostMoveFacingRoutine();
        if (hideButtonsRoutine != null)
        {
            StopCoroutine(hideButtonsRoutine);
            hideButtonsRoutine = null;
        }
        ShowButtonsInternal();
    }

    private void ShowButtonsInternal()
    {
        if (playerMoveController != null)
        {
            if (activeMode == OrientationMode.MoveFacing)
                playerMoveController.PrepareMoveFacingPreview(pendingMoveEndCell);
            else
                playerMoveController.ClearClickedGrid();
        }

        if (activeMode == OrientationMode.MoveFacing && pendingMoveEndCell != null)
            PositionOrientationButtonsAt(pendingMoveEndCell.transform.position);
        else
            RestoreOrientationButtonsRootPose();

        // 同步 Inspector 中 GridVisualManager 的“当前激活样式”只读显示
        if (visualManager != null && playerOrientationStyle != null)
            visualManager.ApplyStyle(playerOrientationStyle);

        // 朝向状态下渲染专属格子样式（玩家朝向样式，点状只涂玩家格）
        ApplyOrientationStyle();

        selectionCell = activeMode == OrientationMode.MoveFacing ? pendingMoveEndCell : GetPlayerCell();
        selectedArrow = null;
        entryPointer = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        pressStartTime = -1f;
        SetButtonsActive(true);
        foreach (DirectionArrow arrow in arrows) arrow.Render(this, 0f, reset: true);
        buttonsVisible = true;
    }

    public void HideButtons()
    {
        HideButtonsInternal(cancelPendingMove: true);
    }

    /// <summary>
    /// 右键取消方向选择时，只收起按钮，由 PlayerMoveController 恢复目标格选择状态。
    /// </summary>
    public void CloseMoveFacingSelection()
    {
        HideButtonsInternal(cancelPendingMove: false);
    }

    private void HideButtonsInternal(bool cancelPendingMove)
    {
        bool wasVisible = buttonsVisible;
        bool wasMoveFacing = activeMode == OrientationMode.MoveFacing && !moveInProgress;
        if (wasVisible && activeMode == OrientationMode.ManualAdjustment && selectedArrow != null)
            ApplyOrientationToView(Orientation);
        selectedArrow = null;
        selectionCell = null;
        SetButtonsActive(false);
        buttonsVisible = false;
        directionButtonInputLocked = false;
        activeMode = OrientationMode.ManualAdjustment;
        moveFacingModeEnteredFrame = -1;
        ClearPendingMove();
        StopPostMoveFacingRoutine();
        RestoreOrientationButtonsRootPose();

        if (cancelPendingMove && wasMoveFacing && playerMoveController != null)
            playerMoveController.CancelPendingMoveFacing();

        // 确实从显示状态退出时才还原格子样式（避免非玩家回合每帧调用导致无谓重置）
        if (wasVisible && visualManager != null)
            visualManager.ResetAllCellsVisuals();
    }

    private void ClearPendingMove()
    {
        pendingMoveStartCell = null;
        pendingMoveEndCell = null;
    }

    private void StopPostMoveFacingRoutine()
    {
        if (postMoveFacingRoutine == null)
            return;

        StopCoroutine(postMoveFacingRoutine);
        postMoveFacingRoutine = null;
    }

    private void ResolveOrientationButtonsRoot()
    {
        if (orientationButtonsRoot != null)
            return;

        if (buttonFront != null)
            orientationButtonsRoot = buttonFront.transform.parent;
        else if (buttonBack != null)
            orientationButtonsRoot = buttonBack.transform.parent;
        else if (buttonLeft != null)
            orientationButtonsRoot = buttonLeft.transform.parent;
        else if (buttonRight != null)
            orientationButtonsRoot = buttonRight.transform.parent;
    }

    private void CaptureOrientationButtonsRootPose()
    {
        if (orientationButtonsRoot == null)
            return;

        buttonsRootLocalPosition = orientationButtonsRoot.localPosition;
        buttonsRootLocalRotation = orientationButtonsRoot.localRotation;
        buttonsRootLocalScale = orientationButtonsRoot.localScale;
        hasCapturedButtonsRootPose = true;
    }

    private void RestoreOrientationButtonsRootPose()
    {
        if (orientationButtonsRoot == null || !hasCapturedButtonsRootPose)
            return;

        orientationButtonsRoot.localPosition = buttonsRootLocalPosition;
        orientationButtonsRoot.localRotation = buttonsRootLocalRotation;
        orientationButtonsRoot.localScale = buttonsRootLocalScale;
    }

    private void PositionOrientationButtonsAt(Vector3 worldPosition)
    {
        ResolveOrientationButtonsRoot();
        if (orientationButtonsRoot != null)
            orientationButtonsRoot.position = worldPosition;
    }

    private void SetButtonsActive(bool active)
    {
        if (buttonFront != null) buttonFront.gameObject.SetActive(active);
        if (buttonBack != null) buttonBack.gameObject.SetActive(active);
        if (buttonLeft != null) buttonLeft.gameObject.SetActive(active);
        if (buttonRight != null) buttonRight.gameObject.SetActive(active);
    }

    private void LateUpdate()
    {
        // 朝向状态激活期间，每帧末尾补涂玩家格样式：
        // GridHoverController 无交互上下文时，会用通用悬停色覆盖悬停格，并在鼠标移开后还原为普通色；
        // 这里在每帧 LateUpdate 重新涂色，保证朝向样式不被悬停逻辑覆盖消失（全部 Update 先于 LateUpdate 执行）。
        if (buttonsVisible)
        {
            ApplyOrientationStyle();
            foreach (DirectionArrow arrow in arrows)
                arrow.Render(this, Time.unscaledDeltaTime);
        }
    }

    /// <summary>
    /// 用“玩家朝向样式”点状高亮玩家自身所在格（参考卡牌 RangeType=Point 的逻辑）：
    /// 仅玩家格使用样式资产中的玩家格颜色/边线色，不填充范围、不画外边框。
    /// </summary>
    private void ApplyOrientationStyle()
    {
        if (playerOrientationStyle == null || visualManager == null || visualManager.GridManager == null)
            return;

        CellManager styleCell = activeMode == OrientationMode.MoveFacing && pendingMoveEndCell != null
            ? pendingMoveEndCell
            : GetPlayerCell();
        if (styleCell == null) return;

        // 点状渲染：只涂角色格本身（Point 类型下非角色格不参与高亮）。
        styleCell.SetCellColor(playerOrientationStyle.characterCellColor, Application.isPlaying);
        styleCell.SetLineColor(playerOrientationStyle.characterLineColor);
    }

    private CellManager GetPlayerCell()
    {
        if (playerMoveController == null || visualManager == null || visualManager.GridManager == null)
            return null;

        if (playerMoveController.PlayerOccupiedCell != null)
            return playerMoveController.PlayerOccupiedCell;
        Vector2Int pos = playerMoveController.PlayerGridPos;
        if (!visualManager.GridManager.IsValidGridPosition(pos.x, pos.y))
            return null;

        return visualManager.GridManager.GetCellManagerAt(pos.x, pos.y);
    }
}
