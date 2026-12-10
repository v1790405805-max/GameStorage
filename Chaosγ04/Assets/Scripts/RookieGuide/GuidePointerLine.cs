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
    [Tooltip("线条粗细。")]
    [SerializeField, Min(1f)] private float lineThickness = 6f;
    [Tooltip("箭头长度。线条较短时会按比例缩短，避免箭头反向覆盖起点。")]
    [SerializeField, Min(1f)] private float arrowLength = 30f;
    [Tooltip("箭头宽度。正常长度下保持固定值。")]
    [SerializeField, Min(1f)] private float arrowWidth = 28f;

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
        float bodyEnd = Mathf.Max(0f, visibleLength - currentHeadLength);

        if (bodyEnd > 0.01f)
        {
            AddLineBody(vertexHelper, bodyEnd);
        }

        Vector2 arrowBase = new Vector2(bodyEnd, 0f);
        Vector2 arrowTip = new Vector2(visibleLength, 0f);
        float halfArrowWidth = currentHeadWidth * 0.5f;

        AddTriangle(
            vertexHelper,
            arrowBase + Vector2.up * halfArrowWidth,
            arrowBase + Vector2.down * halfArrowWidth,
            arrowTip);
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

    private void AddLineBody(VertexHelper vertexHelper, float bodyEnd)
    {
        float halfThickness = Mathf.Max(0.5f, lineThickness * 0.5f);
        int startIndex = vertexHelper.currentVertCount;

        vertexHelper.AddVert(
            new Vector3(0f, -halfThickness),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(bodyEnd, -halfThickness),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(bodyEnd, halfThickness),
            color,
            Vector2.zero);
        vertexHelper.AddVert(
            new Vector3(0f, halfThickness),
            color,
            Vector2.zero);

        vertexHelper.AddTriangle(startIndex, startIndex + 1, startIndex + 2);
        vertexHelper.AddTriangle(startIndex, startIndex + 2, startIndex + 3);
    }

    private void AddTriangle(
        VertexHelper vertexHelper,
        Vector2 first,
        Vector2 second,
        Vector2 third)
    {
        int startIndex = vertexHelper.currentVertCount;
        vertexHelper.AddVert(first, color, Vector2.zero);
        vertexHelper.AddVert(second, color, Vector2.zero);
        vertexHelper.AddVert(third, color, Vector2.zero);
        vertexHelper.AddTriangle(startIndex, startIndex + 1, startIndex + 2);
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        lineThickness = Mathf.Max(1f, lineThickness);
        arrowLength = Mathf.Max(1f, arrowLength);
        arrowWidth = Mathf.Max(1f, arrowWidth);
        startDelay = Mathf.Max(0f, startDelay);
        extendDuration = Mathf.Max(0f, extendDuration);
        SetVerticesDirty();
    }
#endif
}
