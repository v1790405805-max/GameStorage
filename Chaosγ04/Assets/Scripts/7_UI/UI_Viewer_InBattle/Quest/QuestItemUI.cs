using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

public class QuestItemUI : MonoBehaviour
{
    [Header("基础组件")]
    public CanvasGroup canvasGroup;
    public TextMeshProUGUI questText;
    [Tooltip("左侧方框/多边形框内部的填充高亮图标")]
    public Image checkmarkIcon;
    [Tooltip("任务更新时的流光闪烁图（可选）")]
    public Image highlightFlashBar;

    [Header("完成动效配置")]
    public Color normalColor = Color.white;
    public Color completedColor = new Color(0.6f, 0.9f, 0.6f, 1f); // 完成后文字整体变色
    [Tooltip("任务完成时追加在文字末尾的富文本后缀")]
    public string completedSuffix = "  <b><color=#33FFCC>√</color></b>";

    [Header("方形粒子配置")]
    public int particleCount = 8;
    public Color particleColor = new Color(1f, 0.85f, 0.3f, 1f);

    public bool IsCompleted { get; private set; }
    private string rawDescription;

    public void Setup(string description, bool playAppearFlash = true)
    {
        IsCompleted = false;
        rawDescription = description;

        if (questText != null)
        {
            questText.text = rawDescription;
            questText.color = normalColor;
        }

        // 未完成时隐藏左框内部的填充图
        if (checkmarkIcon != null)
        {
            checkmarkIcon.gameObject.SetActive(false);
            checkmarkIcon.transform.localScale = Vector3.zero;
        }

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.DOFade(1f, 0.25f);
        }

        if (playAppearFlash)
        {
            PlayUpdateFlash();
        }
    }

    /// <summary>
    /// 任务更新时的短暂高亮流光闪烁
    /// </summary>
    public void PlayUpdateFlash()
    {
        if (highlightFlashBar == null) return;

        highlightFlashBar.gameObject.SetActive(true);
        highlightFlashBar.DOKill();
        highlightFlashBar.color = new Color(1f, 0.95f, 0.6f, 0f);

        Sequence seq = DOTween.Sequence();
        seq.Append(highlightFlashBar.DOFade(0.55f, 0.15f).SetEase(Ease.OutQuad));
        seq.Append(highlightFlashBar.DOFade(0f, 0.35f).SetEase(Ease.InQuad));
        seq.OnComplete(() => highlightFlashBar.gameObject.SetActive(false));
    }

    /// <summary>
    /// 任务完成动画：左框填充点亮 + 文字变色 + 末尾追加勾勾 + 方形粒子消散
    /// </summary>
    public void PlayCompleteAnimation(Action onAnimFinished = null)
    {
        if (IsCompleted) return;
        IsCompleted = true;

        // 1. 左框内部填充点亮
        if (checkmarkIcon != null)
        {
            checkmarkIcon.gameObject.SetActive(true);
            checkmarkIcon.transform.localScale = Vector3.zero;
            checkmarkIcon.transform.DOScale(Vector3.one, 0.3f).SetEase(Ease.OutBack);
        }

        // 2. 文字变色 + 末尾追加 √
        if (questText != null)
        {
            questText.text = rawDescription + completedSuffix;
            questText.DOColor(completedColor, 0.25f);
            questText.transform.DOPunchScale(Vector3.one * 0.08f, 0.25f, 1, 0.5f);
        }

        // 3. 喷发方形粒子
        SpawnSquareParticles();

        DOVirtual.DelayedCall(0.8f, () => onAnimFinished?.Invoke());
    }

    /// <summary>
    /// 渐隐并销毁（用于切换下一个阶段任务前）
    /// </summary>
    public void FadeOutAndDestroy(Action onFadeDone = null)
    {
        if (canvasGroup != null)
        {
            canvasGroup.DOFade(0f, 0.3f).OnComplete(() =>
            {
                onFadeDone?.Invoke();
                Destroy(gameObject);
            });
        }
        else
        {
            onFadeDone?.Invoke();
            Destroy(gameObject);
        }
    }

    private void SpawnSquareParticles()
    {
        RectTransform rect = GetComponent<RectTransform>();
        float width = rect != null ? rect.rect.width : 200f;

        for (int i = 0; i < particleCount; i++)
        {
            GameObject pObj = new GameObject("QuestParticle", typeof(RectTransform), typeof(Image));
            pObj.transform.SetParent(transform, false);

            Image img = pObj.GetComponent<Image>();
            img.color = particleColor;
            img.raycastTarget = false;

            RectTransform pRect = pObj.GetComponent<RectTransform>();
            float size = UnityEngine.Random.Range(6f, 12f);
            pRect.sizeDelta = new Vector2(size, size);
            pRect.anchoredPosition = new Vector2(UnityEngine.Random.Range(-width * 0.35f, width * 0.35f), UnityEngine.Random.Range(-10f, 10f));

            Vector2 targetPos = pRect.anchoredPosition + new Vector2(UnityEngine.Random.Range(-60f, 60f), UnityEngine.Random.Range(15f, 55f));
            pRect.DOAnchorPos(targetPos, 0.55f).SetEase(Ease.OutCubic);
            pRect.DORotate(new Vector3(0, 0, UnityEngine.Random.Range(-180f, 180f)), 0.55f, RotateMode.FastBeyond360);
            img.DOFade(0f, 0.55f).SetEase(Ease.InQuad).OnComplete(() => Destroy(pObj));
        }
    }
}