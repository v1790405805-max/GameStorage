using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class GuideCircleCutout : MonoBehaviour
{
    private static readonly int HoleCenterId =
        Shader.PropertyToID("_HoleCenter");
    private static readonly int HoleSizeId =
        Shader.PropertyToID("_HoleSize");
    private static readonly int FeatherId =
        Shader.PropertyToID("_Feather");

    [Header("Target")]
    [SerializeField] private RectTransform targetMarker;
    [SerializeField] private string targetMarkerName = "目标标注";

    [Header("Hole")]
    [Tooltip("空心圆内部尺寸 relative to the target marker size.")]
    [SerializeField] private bool syncHoleSize = true;
    [SerializeField] private Vector2 innerSizeRatio = new Vector2(0.61f, 0.78f);
    [SerializeField, Min(0f)] private float feather = 2f;

    [Header("Editor")]
    [SerializeField] private bool updateInEditMode = true;

    private Image maskImage;
    private RectTransform maskRect;
    private Material sourceMaterial;
    private Material runtimeMaterial;

    private void OnEnable()
    {
        CacheReferences();
        ResolveTargetMarker();
        PrepareMaterial();
        ApplyCutout();
    }

    public void Prewarm()
    {
        CacheReferences();
        ResolveTargetMarker();
        PrepareMaterial();
        ApplyCutout();
    }

    private void OnValidate()
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        CacheReferences();
        ResolveTargetMarker();
        PrepareMaterial();
        ApplyCutout();
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying && !updateInEditMode)
        {
            return;
        }

        if (targetMarker == null)
        {
            ResolveTargetMarker();
        }

        ApplyCutout();
    }

    private void OnDisable()
    {
        RestoreSourceMaterial();
    }

    private void OnDestroy()
    {
        RestoreSourceMaterial();
    }

    private void CacheReferences()
    {
        if (maskImage == null)
        {
            maskImage = GetComponent<Image>();
        }

        if (maskRect == null)
        {
            maskRect = transform as RectTransform;
        }
    }

    private void ResolveTargetMarker()
    {
        if (targetMarker != null || string.IsNullOrWhiteSpace(targetMarkerName))
        {
            return;
        }

        Transform target = transform.Find(targetMarkerName);
        if (target is RectTransform childRect)
        {
            targetMarker = childRect;
            return;
        }

        if (transform.parent == null)
        {
            return;
        }

        target = transform.parent.Find(targetMarkerName);
        if (target is RectTransform siblingRect)
        {
            targetMarker = siblingRect;
        }
    }

    private void PrepareMaterial()
    {
        if (maskImage == null || maskImage.material == null)
        {
            return;
        }

        if (!Application.isPlaying)
        {
            runtimeMaterial = null;
            sourceMaterial = maskImage.material;
            return;
        }

        if (runtimeMaterial != null)
        {
            return;
        }

        sourceMaterial = maskImage.material;
        runtimeMaterial = new Material(sourceMaterial)
        {
            name = sourceMaterial.name + " (Guide Runtime)"
        };
        maskImage.material = runtimeMaterial;
    }

    private void ApplyCutout()
    {
        if (maskImage == null ||
            maskRect == null ||
            targetMarker == null)
        {
            return;
        }

        Material cutoutMaterial = runtimeMaterial != null
            ? runtimeMaterial
            : maskImage.material;
        if (cutoutMaterial == null ||
            !cutoutMaterial.HasProperty(HoleCenterId) ||
            !cutoutMaterial.HasProperty(HoleSizeId))
        {
            return;
        }

        Vector3 targetWorldCenter =
            targetMarker.TransformPoint(targetMarker.rect.center);
        Vector3 targetLocalCenter =
            maskRect.InverseTransformPoint(targetWorldCenter);

        Vector4 holeCenter = new Vector4(
            targetLocalCenter.x,
            targetLocalCenter.y,
            0f,
            0f);
        cutoutMaterial.SetVector(HoleCenterId, holeCenter);

        if (syncHoleSize)
        {
            Vector3 targetWorldMin =
                targetMarker.TransformPoint(targetMarker.rect.min);
            Vector3 targetWorldMax =
                targetMarker.TransformPoint(targetMarker.rect.max);
            Vector3 targetLocalMin =
                maskRect.InverseTransformPoint(targetWorldMin);
            Vector3 targetLocalMax =
                maskRect.InverseTransformPoint(targetWorldMax);

            Vector2 targetSize = new Vector2(
                Mathf.Abs(targetLocalMax.x - targetLocalMin.x),
                Mathf.Abs(targetLocalMax.y - targetLocalMin.y));
            Vector2 holeSize = Vector2.Scale(targetSize, innerSizeRatio);
            cutoutMaterial.SetVector(
                HoleSizeId,
                new Vector4(
                    Mathf.Max(holeSize.x, 0.0001f),
                    Mathf.Max(holeSize.y, 0.0001f),
                    0f,
                    0f));
        }

        cutoutMaterial.SetFloat(FeatherId, Mathf.Max(0f, feather));
    }

    private void RestoreSourceMaterial()
    {
        if (runtimeMaterial == null)
        {
            return;
        }

        if (maskImage != null && sourceMaterial != null)
        {
            maskImage.material = sourceMaterial;
        }

        if (Application.isPlaying)
        {
            Destroy(runtimeMaterial);
        }
        else
        {
            DestroyImmediate(runtimeMaterial);
        }

        runtimeMaterial = null;
    }
}
