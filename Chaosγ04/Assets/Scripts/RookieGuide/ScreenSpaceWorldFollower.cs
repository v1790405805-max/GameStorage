using UnityEngine;

/// <summary>
/// Projects a world-space target into a Canvas and keeps a UI element aligned with it.
/// </summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class ScreenSpaceWorldFollower : MonoBehaviour
{
    [Header("UI")]
    [Tooltip("要保持位置的 UI 元素。留空时使用当前 RectTransform。")]
    [SerializeField] private RectTransform uiElement;

    [Header("World Target")]
    [Tooltip("UI 要跟随的世界空间物体。")]
    [SerializeField] private Transform worldTarget;
    [Tooltip("用于将世界物体投影到屏幕的摄像机。留空时使用 Camera.main。")]
    [SerializeField] private Camera worldCamera;
    [Tooltip("目标局部空间中的偏移，可用于对准角色头顶而不是脚底。")]
    [SerializeField] private Vector3 worldLocalOffset;
    [Tooltip("最终屏幕坐标偏移，单位为像素。")]
    [SerializeField] private Vector2 screenOffset;
    [Tooltip("勾选后会把 UI 限制在屏幕范围内。")]
    [SerializeField] private bool clampToScreen;

    private Canvas canvas;
    private RectTransform canvasRect;

    public Transform WorldTarget
    {
        get => worldTarget;
        set => worldTarget = value;
    }

    public Camera ProjectionCamera => worldCamera;
    public Vector3 WorldLocalOffset => worldLocalOffset;
    public Vector2 ScreenOffset => screenOffset;

    private void Awake()
    {
        if (uiElement == null)
        {
            uiElement = GetComponent<RectTransform>();
        }

        ResolveCanvas();
    }

    private void OnEnable()
    {
        SyncPosition();
    }

    private void LateUpdate()
    {
        SyncPosition();
    }

    public void SetWorldTarget(Transform target)
    {
        worldTarget = target;
        SyncPosition();
    }

    private void SyncPosition()
    {
        if (uiElement == null || worldTarget == null)
        {
            return;
        }

        if (canvas == null || canvasRect == null)
        {
            ResolveCanvas();
        }

        Camera projectionCamera = worldCamera != null
            ? worldCamera
            : Camera.main;
        if (projectionCamera == null || canvasRect == null)
        {
            return;
        }

        Vector3 worldPosition = worldTarget.TransformPoint(worldLocalOffset);
        Vector3 screenPoint = projectionCamera.WorldToScreenPoint(worldPosition);
        if (screenPoint.z <= 0f)
        {
            return;
        }

        screenPoint.x += screenOffset.x;
        screenPoint.y += screenOffset.y;

        if (clampToScreen)
        {
            screenPoint.x = Mathf.Clamp(screenPoint.x, 0f, Screen.width);
            screenPoint.y = Mathf.Clamp(screenPoint.y, 0f, Screen.height);
        }

        Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(
                canvasRect,
                screenPoint,
                uiCamera,
                out Vector3 uiWorldPosition))
        {
            return;
        }

        uiElement.position = uiWorldPosition;
    }

    private void ResolveCanvas()
    {
        canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return;
        }

        Canvas rootCanvas = canvas.rootCanvas;
        canvas = rootCanvas;
        canvasRect = rootCanvas.transform as RectTransform;
    }
}
