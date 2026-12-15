using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 在两个 UI 连接点之间绘制一条带固定箭头的引导线。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasRenderer))]
public sealed class GuidePointerLine : MaskableGraphic
{
    [Header("连接点")]
    [Tooltip("线条起点。")]
    [SerializeField] private RectTransform startAnchor;
    [Tooltip("线条终点，箭头尖端会对准该位置。")]
    [SerializeField] private RectTransform endAnchor;

    [Header("线条样式")]
    [Tooltip("线条起点宽度。")]
    [SerializeField, Min(0f)] private float tailThickness = 1f;
    [Tooltip("线条靠近箭头处的最大宽度。")]
    [SerializeField, Min(1f)] private float lineThickness = 6f;
    [Tooltip("箭头长度。线条较短时会按比例缩短，避免箭头反向覆盖起点。")]
    [SerializeField, Min(1f)] private float arrowLength = 30f;
    [Tooltip("箭头宽度。正常长度下保持固定值。")]
    [SerializeField, Min(1f)] private float arrowWidth = 28f;
    [Tooltip("开口箭头单侧箭翼的厚度。")]
    [SerializeField, Min(1f)] private float arrowHeadThickness = 9f;
    [Tooltip("线身末端收束成尖端三角形的长度。")]
    [SerializeField, Min(1f)] private float lineTipLength = 30f;
    [Tooltip("线身末端与箭头内凹缺口之间的留白。")]
    [SerializeField, Min(0f)] private float arrowGap = 9f;

    [Header("延伸动画")]
    [Tooltip("启用后，每次该 UI 被激活时都从起点重新延伸。")]
    [SerializeField] private bool playOnEnable = true;
    [Tooltip("开始延伸前的等待时间，单位为秒。")]
    [SerializeField, Min(0f)] private float startDelay = 0.12f;
    [Tooltip("从起点延伸到终点所需时间，单位为秒。为 0 时立即显示完整线条。")]
    [SerializeField, Min(0f)] private float extendDuration = 0.45f;
    [Tooltip("勾选后使用不受 Time.timeScale 影响的动画时间。")]
    [SerializeField] private bool useUnscaledTime = true;

    private float elapsedTime;

    public override Texture mainTexture => Texture2D.whiteTexture;

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        raycastTarget = false;
        elapsedTime = 0f;
        RefreshGeometry();
    }

    private void LateUpdate()
    {
        elapsedTime += useUnscaledTime
            ? Time.unscaledDeltaTime
            : Time.deltaTime;
        RefreshGeometry();
    }

    public void Replay()
    {
        elapsedTime = 0f;
        RefreshGeometry();
    }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();

        float visibleLength = rectTransform.rect.width;
        if (visibleLength <= 0.5f)
        {
            return;
        }

        float headScale = Mathf.Clamp01(visibleLength / Mathf.Max(1f, arrowLength));
        float currentHeadLength = arrowLength * headScale;
        float currentHeadWidth = arrowWidth * headScale;
        float halfHeadWidth = Mathf.Max(0.5f, currentHeadWidth * 0.5f);
        float currentHeadThickness = Mathf.Clamp(
            arrowHeadThickness * headScale,
            0.5f,
            halfHeadWidth * 0.9f);
        float notchInset =
            currentHeadLength * (currentHeadThickness / halfHeadWidth);
        float currentArrowGap = arrowGap * headScale;
        float bodyEnd = Mathf.Max(
            0f,
            visibleLength - notchInset - currentArrowGap);

        if (bodyEnd > 0.01f)
        {
            float currentLineTipLength = Mathf.Min(
                lineTipLength * headScale,
                bodyEnd);
            AddLineBody(vertexHelper, bodyEnd, currentLineTipLength);
        }

        if (currentHeadLength > 0.01f && currentHeadWidth > 0.01f)
        {
            AddOpenArrowHead(
                vertexHelper,
                visibleLength - currentHeadLength,
                visibleLength,
                halfHeadWidth,
                currentHeadThickness);
        }
    }

    private void RefreshGeometry()
    {
        if (startAnchor == null || endAnchor == null)
        {
            SetVerticesDirty();
            return;
        }

        Vector3 startPosition = startAnchor.position;
        Vector3 worldDelta = endAnchor.position - startPosition;
        if (worldDelta.sqrMagnitude <= 0.0001f)
        {
            rectTransform.sizeDelta = new Vector2(0f, Mathf.Max(1f, lineThickness));
            SetVerticesDirty();
            return;
        }

        float worldAngle =
            Mathf.Atan2(worldDelta.y, worldDelta.x) * Mathf.Rad2Deg;
        rectTransform.position = startPosition;
        rectTransform.rotation = Quaternion.Euler(0f, 0f, worldAngle);

        Transform lineParent = rectTransform.parent;
        Vector3 localDelta = lineParent != null
            ? lineParent.InverseTransformVector(worldDelta)
            : worldDelta;
        float fullLength = localDelta.magnitude;
        float visibleLength = fullLength * GetAnimationProgress();

        rectTransform.sizeDelta = new Vector2(
            visibleLength,
            Mathf.Max(1f, lineThickness));
        SetVerticesDirty();
    }

    private float GetAnimationProgress()
    {
        if (!playOnEnable)
        {
            return 1f;
        }

        if (extendDuration <= 0f)
        {
            return elapsedTime >= startDelay ? 1f : 0f;
        }

        return Mathf.Clamp01(
            (elapsedTime - startDelay) / extendDuration);
    }

    private void AddLineBody(
        VertexHelper vertexHelper,
        float bodyTip,
        float lineTipLength)
    {
        float startHalfThickness = Mathf.Max(0.5f, tailThickness * 0.5f);
        float endHalfThickness = Mathf.Max(
            startHalfThickness,
            lineThickness * 0.5f);
        float shoulder = Mathf.Max(0f, bodyTip - lineTipLength);
        int startIndex = vertexHelper.currentVertCount;

        vertexHelper.AddVert(
            new Vector3(0f, -startHalfThickness),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(shoulder, -endHalfThickness),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(bodyTip, 0f),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(shoulder, endHalfThickness),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(0f, startHalfThickness),
            color,
            Vector2.zero);

        vertexHelper.AddTriangle(startIndex, startIndex + 1, startIndex + 2);
        vertexHelper.AddTriangle(startIndex, startIndex + 2, startIndex + 3);
        vertexHelper.AddTriangle(startIndex, startIndex + 3, startIndex + 4);
    }

    private void AddOpenArrowHead(
        VertexHelper vertexHelper,
        float headStart,
        float tip,
        float halfWidth,
        float headThickness)
    {
        float innerHalfWidth = Mathf.Max(0f, halfWidth - headThickness);
        float notchInset = (tip - headStart) * (headThickness / halfWidth);
        float notch = Mathf.Max(headStart, tip - notchInset);
        int startIndex = vertexHelper.currentVertCount;

        vertexHelper.AddVert(
            new Vector3(headStart, halfWidth),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(tip, 0f),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(headStart, -halfWidth),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(headStart, -innerHalfWidth),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(notch, 0f),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(headStart, innerHalfWidth),
            color,
            Vector2.zero);

        vertexHelper.AddTriangle(startIndex, startIndex + 1, startIndex + 4);
        vertexHelper.AddTriangle(startIndex, startIndex + 4, startIndex + 5);
        vertexHelper.AddTriangle(startIndex + 1, startIndex + 2, startIndex + 3);
        vertexHelper.AddTriangle(startIndex + 1, startIndex + 3, startIndex + 4);
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        tailThickness = Mathf.Max(0f, tailThickness);
        lineThickness = Mathf.Max(1f, lineThickness);
        arrowLength = Mathf.Max(1f, arrowLength);
        arrowWidth = Mathf.Max(1f, arrowWidth);
        arrowHeadThickness = Mathf.Max(1f, arrowHeadThickness);
        lineTipLength = Mathf.Max(1f, lineTipLength);
        arrowGap = Mathf.Max(0f, arrowGap);
        startDelay = Mathf.Max(0f, startDelay);
        extendDuration = Mathf.Max(0f, extendDuration);
        SetVerticesDirty();
    }
#endif
}
