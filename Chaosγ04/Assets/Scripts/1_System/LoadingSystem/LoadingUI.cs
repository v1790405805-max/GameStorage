using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public sealed class LoadingUI : MonoBehaviour
{
    [Header("加载界面组件")]
    [SerializeField, InspectorName("进度百分比"), Tooltip("显示数字加载进度的 TMP 文本组件。")]
    TMP_Text percentage;
    [SerializeField, InspectorName("进度条填充图像"), Tooltip("加载进度条组件。")]
    Image progressFill;
    [SerializeField, InspectorName("旋转图标"), Tooltip("旋转加载UI。")]
    RectTransform spinner;

    [Header("动画时长（秒）")]
    [SerializeField, Min(0), InspectorName("淡入时长"), Tooltip("加载界面从透明到完全显示所需的秒数。设为 0 时立即显示。")]
    float fadeIn = .12f;
    [SerializeField, Min(0), InspectorName("满进度停留时长"), Tooltip("进度达到 100% 后，等待多久再开始淡出。")]
    float completionHold = 1f;
    [SerializeField, Min(0), InspectorName("淡出时长"), Tooltip("满进度停留结束后，加载界面逐渐消失所需的秒数。设为 0 时立即隐藏。")]
    float fadeOut = .5f;

    float displayed;
    float target;

    internal void ResetProgress()
    {
        target = .3f;
        SetProgress(0f);
    }

    internal void ReportLoad(float fraction)
    {
        target = Mathf.Lerp(.3f, .84f, fraction);
    }

    internal void BeginInitialization() => target = .99f;

    void SetProgress(float progress)
    {
        displayed = progress;
        if (progressFill) progressFill.fillAmount = progress;
        if (percentage) percentage.SetText("{0}%", Mathf.FloorToInt(progress * 100f));
    }

    void Update()
    {
        // Limit visual jumps on the first frame after scene activation.
        float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
        if (spinner) spinner.Rotate(0f, 0f, -120f * dt);
        if (displayed < target)
            SetProgress(Mathf.Lerp(displayed, target, 1f - Mathf.Exp(-2f * dt)));
    }

    internal IEnumerator Complete()
    {
        float start = displayed;
        target = start;
        float duration = Mathf.Lerp(.12f, .42f, 1f - start);
        for (float elapsed = 0; elapsed < duration;)
        {
            yield return null;
            elapsed += Mathf.Min(Time.unscaledDeltaTime, .05f);
            SetProgress(Mathf.SmoothStep(start, 1f, elapsed / duration));
        }
        SetProgress(1f);
        yield return new WaitForSecondsRealtime(completionHold);
    }

    internal IEnumerator Fade(bool entering)
    {
        var group = GetComponent<CanvasGroup>();
        float duration = entering ? fadeIn : fadeOut;
        for (float elapsed = 0; elapsed < duration; elapsed += Mathf.Min(Time.unscaledDeltaTime, .05f))
        {
            float t = elapsed / duration;
            group.alpha = entering ? t : 1f - t;
            yield return null;
        }
        group.alpha = entering ? 1f : 0f;
        // Render the opaque screen before scene work can block a frame.
        if (entering) yield return null;
    }
}
