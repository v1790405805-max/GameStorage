using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using DG.Tweening; // 引入 DOTween 命名空间

/// <summary>
/// 基于 DOTween 的 UI 悬浮滑动组件：
/// 鼠标悬浮时向左平滑滑出，移出时平滑归位。
/// </summary>
public class UIHoverSlide : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("滑动目标与偏移")]
    [Tooltip("实际执行位移的 RectTransform。留空则默认作用于自身")]
    [SerializeField] private RectTransform targetRect;

    [Tooltip("向左拉出的偏移距离（负数向左，例如 X = -80）")]
    [SerializeField] private Vector2 slideOffset = new Vector2(-80f, 0f);

    [Header("DOTween 动画参数")]
    [Tooltip("拉出/收回的耗时（秒）")]
    [SerializeField] private float duration = 0.2f;

    [Tooltip("滑出时的曲线（推荐 OutCubic 迅捷利落，或 OutBack 带轻微机械回弹）")]
    [SerializeField] private Ease enterEase = Ease.OutCubic;

    [Tooltip("收回时的曲线（推荐 InCubic 或 InQuad）")]
    [SerializeField] private Ease exitEase = Ease.InCubic;

    [Tooltip("是否忽略时间缩放（游戏暂停时依然保持响应）")]
    [SerializeField] private bool ignoreTimeScale = true;

    private Vector2 defaultAnchoredPos;

    [Header("交互权限")]
    [Tooltip("关联的交互控件，留空时自动查找。")]
    [SerializeField] private Selectable targetSelectable;

    private bool CanInteract() => !targetSelectable ||
        (targetSelectable.isActiveAndEnabled && targetSelectable.IsInteractable());

    private void Awake()
    {
        if (!targetSelectable) targetSelectable = GetComponent<Selectable>();
        if (targetRect == null)
            targetRect = GetComponent<RectTransform>();

        if (targetRect != null)
            defaultAnchoredPos = targetRect.anchoredPosition;
    }

    private Tween slideTween;
    private bool isHovered;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!targetRect || !CanInteract()) return;
        isHovered = true;
        SlideTo(defaultAnchoredPos + slideOffset, enterEase);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!isHovered) return;
        if (!CanInteract()) { ResetSlideState(); return; }
        isHovered = false;
        SlideTo(defaultAnchoredPos, exitEase);
    }

    private void SlideTo(Vector2 position, Ease ease)
    {
        slideTween?.Kill();
        slideTween = targetRect.DOAnchorPos(position, duration)
            .SetEase(ease).SetUpdate(ignoreTimeScale).OnKill(() => slideTween = null);
    }

    private void LateUpdate()
    {
        if ((isHovered || slideTween != null) && !CanInteract()) ResetSlideState();
    }

    private void ResetSlideState()
    {
        if (!isHovered && slideTween == null) return;
        isHovered = false;
        slideTween?.Kill();
        if (targetRect) targetRect.anchoredPosition = defaultAnchoredPos;
    }

    private void OnDisable() => ResetSlideState();
}
