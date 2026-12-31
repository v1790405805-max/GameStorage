using UnityEngine;

/// <summary>
/// 统一管理 Player_WhenMove 预览实例，供手动移动和 Movement 卡牌共用。
/// 预览优先使用 PlayerOrientationController 的逻辑朝向，H/V 仅作为 2D 表现。
/// </summary>
public class PlayerMovementPreviewer : MonoBehaviour
{
    private const float PreviewHeightOffset = 0.653f;

    private static readonly int HorizontalHash = Animator.StringToHash("Horizontal");
    private static readonly int VerticalHash = Animator.StringToHash("Vertical");

    [SerializeField] private GameObject previewPrefab;
    [SerializeField] private bool rotatePreviewVisualRoot3D = false;
    [SerializeField] private Transform previewVisualRoot3D;
    [SerializeField] private float previewModelForwardOffsetYaw = 0f;

    private GameObject previewInstance;
    private Animator previewAnimator;
    private bool previewAnimatorSupportsOrientation;
    private CellManager previewCell;
    private object activeOwner;

    private bool hasOrientationOverride = false;
    private Vector2Int orientationOverride;

    public bool IsVisible => previewInstance != null && previewInstance.activeSelf;
    public CellManager PreviewCell => IsVisible ? previewCell : null;

    public void Initialize(GameObject prefab)
    {
        previewPrefab = prefab;
        if (IsVisible)
            SyncPreview();
    }

    public void Show(CellManager targetCell, object owner)
    {
        if (targetCell == null)
        {
            Hide(owner);
            return;
        }

        if (activeOwner != null && !ReferenceEquals(activeOwner, owner))
            HideAll();

        if (previewPrefab == null)
            return;

        EnsurePreviewInstance();
        if (previewInstance == null)
            return;

        activeOwner = owner;

        if (previewCell == targetCell && previewInstance.activeSelf)
        {
            SyncPreview();
            return;
        }

        previewCell = targetCell;

        Vector3 previewPosition = targetCell.transform.position;
        previewPosition.y = targetCell.transform.position.y + PreviewHeightOffset;
        previewInstance.transform.position = previewPosition;
        previewInstance.SetActive(true);

        SyncPreview();
    }

    public void Hide(object owner)
    {
        if (activeOwner != null && !ReferenceEquals(activeOwner, owner))
            return;

        HideAll();
    }

    public void HideAll()
    {
        activeOwner = null;
        previewCell = null;
        hasOrientationOverride = false;

        if (previewInstance != null)
            previewInstance.SetActive(false);
    }

    public void PreviewOrientation(Vector2Int orientation, object owner)
    {
        if (!ReferenceEquals(activeOwner, owner) ||
            !IsVisible ||
            !OrientationCore.TryNormalize(orientation, out _))
        {
            return;
        }

        hasOrientationOverride = true;
        orientationOverride = orientation;
        ApplyOrientation(orientation);
    }

    public void RestoreDirection(object owner)
    {
        if (!ReferenceEquals(activeOwner, owner) || !hasOrientationOverride)
            return;

        hasOrientationOverride = false;
        SyncPreview();
    }

    private void LateUpdate()
    {
        if (activeOwner != null)
            SyncPreview();
    }

    private void OnDestroy()
    {
        if (previewInstance != null)
            Destroy(previewInstance);
    }

    private void EnsurePreviewInstance()
    {
        if (previewInstance != null)
            return;

        previewInstance = Instantiate(previewPrefab);
        previewInstance.name = $"{previewPrefab.name} (Runtime Preview)";
        previewAnimator = previewInstance.GetComponentInChildren<Animator>(true);
        previewAnimatorSupportsOrientation =
            previewAnimator != null &&
            OrientationCore.HasFloatParameter(previewAnimator, "Horizontal") &&
            OrientationCore.HasFloatParameter(previewAnimator, "Vertical");
        if (rotatePreviewVisualRoot3D && previewVisualRoot3D == null)
            previewVisualRoot3D = previewInstance.transform;
        previewInstance.SetActive(false);
    }

    private void SyncPreview()
    {
        if (!IsVisible)
            return;

        if (hasOrientationOverride)
        {
            ApplyOrientation(orientationOverride);
            return;
        }

        Vector2Int orientation = ResolvePlayerOrientation();
        if (OrientationCore.TryNormalize(orientation, out _))
            ApplyOrientation(orientation);
    }

    private void ApplyOrientation(Vector2Int orientation)
    {
        if (previewAnimator != null && previewAnimatorSupportsOrientation)
        {
            OrientationCore.ToAnimator(
                orientation,
                out float horizontal,
                out float vertical);
            previewAnimator.SetFloat(HorizontalHash, horizontal);
            previewAnimator.SetFloat(VerticalHash, vertical);
            previewAnimator.Update(0f);
        }

        if (previewVisualRoot3D != null &&
            OrientationCore.TryNormalize(orientation, out _))
        {
            float yaw = OrientationCore.ToWorldYaw(
                orientation,
                previewModelForwardOffsetYaw);
            previewVisualRoot3D.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    private Vector2Int ResolvePlayerOrientation()
    {
        PlayerOrientationController orientationController =
            PlayerOrientationController.Instance;
        if (orientationController != null &&
            OrientationCore.TryNormalize(
                orientationController.Orientation,
                out Vector2Int orientation))
        {
            return orientation;
        }

        CombatStatsManager stats = CombatStatsManager.Instance;
        return stats != null &&
               OrientationCore.TryNormalize(
                   stats.Orientation,
                   out Vector2Int statsOrientation)
            ? statsOrientation
            : Vector2Int.zero;
    }
}
