using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class VoiceWaveformUI : MonoBehaviour
{
    [Header("--- 基础设置 ---")]
    [Tooltip("生成多少根竖条（建议 25 ~ 40 根）")]
    public int barCount = 32;
    [Tooltip("单根竖条的宽度")]
    public float barWidth = 4f;
    [Tooltip("竖条最小高度（圆点状态）")]
    public float minHeight = 4f;
    [Tooltip("说话时的最大高度")]
    public float maxHeight = 45f;
    [Tooltip("竖条颜色")]
    public Color barColor = new Color(0.25f, 0.9f, 1f, 1f);

    [Header("--- 动态控制 ---")]
    [Tooltip("是否正在说话（关闭时会变成微弱的待机呼吸波纹）")]
    public bool isSpeaking = true;
    [Tooltip("波纹跳动速度")]
    public float waveSpeed = 8f;
    [Tooltip("波形细腻度（越大波峰越碎）")]
    public float waveFrequency = 0.25f;

    private readonly List<RectTransform> bars = new List<RectTransform>();
    private float timeOffset;

    private void Start()
    {
        GenerateBars();
    }

    private void GenerateBars()
    {
        // 清理旧的子物体
        foreach (Transform child in transform)
        {
            Destroy(child.gameObject);
        }
        bars.Clear();

        for (int i = 0; i < barCount; i++)
        {
            GameObject barObj = new GameObject($"WaveBar_{i}", typeof(RectTransform), typeof(Image));
            barObj.transform.SetParent(transform, false);

            Image img = barObj.GetComponent<Image>();
            img.color = barColor;
            img.raycastTarget = false;

            RectTransform rect = barObj.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(barWidth, minHeight);
            bars.Add(rect);
        }
    }

    private void Update()
    {
        if (bars.Count == 0) return;

        timeOffset += Time.deltaTime * (isSpeaking ? waveSpeed : waveSpeed * 0.25f);
        float currentMax = isSpeaking ? maxHeight : minHeight * 2.2f;

        for (int i = 0; i < bars.Count; i++)
        {
            // 计算归一化位置 (0 ~ 1)，用正弦包络让中间高、两边低
            float normalizedPos = (float)i / (bars.Count - 1);
            float envelope = Mathf.Sin(normalizedPos * Mathf.PI);

            // 柏林噪声产生自然起伏
            float noise = Mathf.PerlinNoise(i * waveFrequency, timeOffset);

            // 叠加一点说话时的随机节奏感
            float targetHeight = Mathf.Lerp(minHeight, currentMax, noise * envelope);

            // 平滑过渡高度
            Vector2 size = bars[i].sizeDelta;
            size.y = Mathf.Lerp(size.y, targetHeight, Time.deltaTime * 15f);
            bars[i].sizeDelta = size;
        }
    }

    /// <summary>
    /// 外部调用：切换说话状态
    /// </summary>
    public void SetSpeaking(bool speaking)
    {
        isSpeaking = speaking;
    }
}