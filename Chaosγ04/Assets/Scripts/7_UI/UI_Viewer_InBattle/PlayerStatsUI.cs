using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

public class PlayerStatsUI : MonoBehaviour
{
    [Header("--- 血量 (HP) ---")]
    public Slider hpSlider;
    public TextMeshProUGUI hpText;
    public string hpFormat = "{0} / {1}";

    [Header("--- 血量动效：扣血闪红（无论是否有盾） ---")]
    [Tooltip("扣血时闪红的遮罩（建议放纯红 Image + CanvasGroup，默认 alpha 为 0）")]
    public CanvasGroup hpFlashOverlay;
    [Range(0f, 1f)]
    public float hpFlashPeakAlpha = 0.72f;
    public float hpFlashFadeDuration = 0.2f;

    [Header("--- 护盾 / 护甲 (Armor - 框 / UI / 数字) ---")]
    public GameObject[] armorObjects;
    public TextMeshProUGUI armorText;
    public string armorFormat = "{0}";

    [Header("--- 护盾动效：从无到有渐入 ---")]
    [Tooltip("护盾整体/部件所在的 CanvasGroup（从无到有出现时平滑渐入；若留空会自动在 armorObjects 上查找或添加）")]
    public CanvasGroup armorGroupCanvasGroup;
    [Tooltip("护盾从无到有渐入的时长（秒）")]
    public float armorFadeInDuration = 0.18f;

    [Header("--- 护盾动效：获得护盾（向外放大、逐渐透明、多层扩散） ---")]
    [Tooltip("用于向外扩散放大的盾牌/护盾框节点（建议单独复制一份扩散层，Pivot 设为 (0.5, 0.5)）")]
    public RectTransform armorPulseTarget;
    [Tooltip("扩散层对应的 CanvasGroup（若留空会自动在 armorPulseTarget 上查找/添加）")]
    public CanvasGroup armorPulseCanvasGroup;
    [Tooltip("向外放大的目标倍率（例如 1.35 表示放大到 1.35 倍）")]
    public float armorExpandScale = 1.35f;
    [Tooltip("扩散起始透明度（0 ~ 1）")]
    [Range(0f, 1f)]
    public float armorPulseStartAlpha = 0.85f;
    [Tooltip("单层向外放大并渐隐的时长（秒）")]
    public float armorPulseDuration = 0.26f;
    [Tooltip("连续多层之间的发散间隔（秒）")]
    public float armorPulseLayerInterval = 0.08f;
    [Tooltip("每次获得护盾触发的扩散层数（例如 3 表示连续向外扩出 3 层）")]
    [Min(1)]
    public int armorPulseLayerCount = 3;

    [Header("--- 护盾动效：掉盾闪白 ---")]
    [Tooltip("有盾时护盾降低的闪白遮罩（建议放纯白 Image + CanvasGroup，默认 alpha 为 0）")]
    public CanvasGroup armorFlashOverlay;
    [Range(0f, 1f)]
    public float armorFlashPeakAlpha = 0.78f;
    public float armorFlashFadeDuration = 0.18f;

    [Header("--- 能量 (Energy - 仅数字) ---")]
    public TextMeshProUGUI energyText;
    public string energyFormat = "{0}";

    [Header("--- 行动点 (Action Point - 仅数字) ---")]
    public TextMeshProUGUI actionPointText;
    public string actionPointFormat = "{0}";

    private bool isSubscribed;
    private bool hasInitializedStats;
    private int lastHP;
    private int lastArmor;
    private Vector3 pulseDefaultScale = Vector3.one;
    [Header("Armor Decay")]
    [Min(0f)] public float armorDecayDuration = 0.55f;
    public float armorDecayExpandScale = 1.08f;
    public float armorDecayShrinkScale = 0.88f;
    public RectTransform armorDecayTarget;
    public Color armorDecayColor = new Color(0.72f, 0.85f, 1f);
    private Sequence armorDecaySeq;
    private Sequence armorPulseSeq;
    private Tween armorFadeInTween;
    private Tween armorFlashTween;
    private Tween hpFlashTween;

    private void Awake()
    {
        InitArmorGroupCanvas();
        InitPulseTarget();
        InitOverlay(armorFlashOverlay);
        InitOverlay(hpFlashOverlay);
    }

    private void OnEnable()
    {
        TrySubscribe();
        RefreshAllUI(playFeedback: false);
    }

    private void Start()
    {
        TrySubscribe();
        RefreshAllUI(playFeedback: false);
    }

    private void OnDisable()
    {
        StopAllTweens(resetVisuals: true);
        Unsubscribe();
    }

    private void OnDestroy()
    {
        StopAllTweens(resetVisuals: true);
        Unsubscribe();
    }

    private void InitArmorGroupCanvas()
    {
        if (armorGroupCanvasGroup == null && armorObjects != null)
        {
            for (int i = 0; i < armorObjects.Length; i++)
            {
                if (armorObjects[i] != null)
                {
                    armorGroupCanvasGroup = armorObjects[i].GetComponent<CanvasGroup>();
                    if (armorGroupCanvasGroup == null && armorObjects[i].transform.parent != null)
                    {
                        armorGroupCanvasGroup = armorObjects[i].transform.parent.GetComponent<CanvasGroup>();
                    }
                    if (armorGroupCanvasGroup != null) break;
                }
            }
        }

        if (armorGroupCanvasGroup != null)
        {
            armorGroupCanvasGroup.blocksRaycasts = false;
            armorGroupCanvasGroup.interactable = false;
        }
    }

    private void InitPulseTarget()
    {
        if (armorPulseTarget == null) return;

        pulseDefaultScale = armorPulseTarget.localScale;

        if (armorPulseCanvasGroup == null)
        {
            armorPulseCanvasGroup = armorPulseTarget.GetComponent<CanvasGroup>();
            if (armorPulseCanvasGroup == null)
            {
                armorPulseCanvasGroup = armorPulseTarget.gameObject.AddComponent<CanvasGroup>();
            }
        }

        armorPulseCanvasGroup.alpha = 0f;
        armorPulseCanvasGroup.blocksRaycasts = false;
        armorPulseCanvasGroup.interactable = false;
    }

    private void InitOverlay(CanvasGroup overlay)
    {
        if (overlay == null) return;
        overlay.alpha = 0f;
        overlay.blocksRaycasts = false;
        overlay.interactable = false;
    }

    private void TrySubscribe()
    {
        if (isSubscribed || CombatStatsManager.Instance == null) return;

        CombatStatsManager.Instance.OnStatsChanged += HandleStatsChanged;
        CombatStatsManager.Instance.OnArmorDecayed += PlayArmorDecay;
        isSubscribed = true;
    }

    private void Unsubscribe()
    {
        if (!isSubscribed) return;

        if (CombatStatsManager.Instance != null)
        {
            CombatStatsManager.Instance.OnStatsChanged -= HandleStatsChanged;
            CombatStatsManager.Instance.OnArmorDecayed -= PlayArmorDecay;
        }
        isSubscribed = false;
    }

    private void HandleStatsChanged()
    {
        RefreshAllUI(playFeedback: true);
    }

    private void RefreshAllUI(bool playFeedback)
    {
        if (CombatStatsManager.Instance == null) return;

        var stats = CombatStatsManager.Instance;
        int currentHP = stats.currentHP;
        int currentArmor = stats.currentArmor;

        bool hadArmor = lastArmor > 0;
        bool hasArmor = currentArmor > 0;
        bool armorAppearedFromNone = hasInitializedStats && playFeedback && !hadArmor && hasArmor;

        bool hpDecreased = hasInitializedStats && playFeedback && currentHP < lastHP;
        bool armorGained = hasInitializedStats && playFeedback && currentArmor > lastArmor;
        bool armorDecreased = hasInitializedStats && playFeedback && currentArmor < lastArmor;

        // 1. 血量 (HP)
        if (hpSlider != null)
        {
            hpSlider.value = stats.maxHP > 0
                ? Mathf.Clamp01((float)currentHP / stats.maxHP)
                : 0f;
        }
        if (hpText != null)
        {
            hpText.text = FormatSafe(hpFormat, currentHP, stats.maxHP);
        }

        // 无论有没有盾，只要扣血就闪红
        if (hpDecreased)
        {
            PlayFlash(hpFlashOverlay, ref hpFlashTween, hpFlashPeakAlpha, hpFlashFadeDuration);
        }

        // 2. 护盾 (Armor)：有盾显示，无盾隐藏
        if (armorDecaySeq != null && currentArmor != lastArmor)
            armorDecaySeq.Kill();

        if (armorDecaySeq == null)
            RefreshArmor(currentArmor, armorAppearedFromNone, armorGained, armorDecreased);

        // 3. 能量 (Energy - 仅数字)
        if (energyText != null)
        {
            energyText.text = FormatSafe(energyFormat, stats.currentEnergy, stats.maxEnergy);
        }

        // 4. 行动点 (Action Point - 仅数字)
        if (actionPointText != null)
        {
            actionPointText.text = FormatSafe(actionPointFormat, stats.currentActionPoint, stats.maxActionPoint);
        }

        lastHP = currentHP;
        lastArmor = currentArmor;
        hasInitializedStats = true;
    }

    /// <summary>
    /// 护盾部件从无到有时的平滑渐入
    /// </summary>
    private void RefreshArmor(int currentArmor, bool armorAppearedFromNone, bool armorGained, bool armorDecreased)
    {
        bool hasArmor = currentArmor > 0;
        if (!hasArmor)
        {
            StopArmorPulseTween(resetVisuals: true);
            armorFadeInTween?.Kill();
            armorFadeInTween = null;
        }

        SetArmorObjectsActive(hasArmor);

        if (armorText != null)
        {
            armorText.text = hasArmor ? FormatSafe(armorFormat, currentArmor) : string.Empty;
        }

        // 从无到有出现时渐入；已有护盾时确保保持不透明
        if (hasArmor)
        {
            if (armorAppearedFromNone)
            {
                PlayArmorFadeIn();
            }
            else if (armorFadeInTween == null || !armorFadeInTween.IsActive())
            {
                if (armorGroupCanvasGroup != null)
                {
                    armorGroupCanvasGroup.alpha = 1f;
                }
            }
        }

        // 每次获得护盾都播放多层向外放大、逐渐透明的扩散动画
        if (armorGained && hasArmor)
        {
            PlayMultiLayerExpandFade();
        }

        // 护盾值降低时闪白
        if (armorDecreased)
        {
            PlayFlash(armorFlashOverlay, ref armorFlashTween, armorFlashPeakAlpha, armorFlashFadeDuration);
        }
    }

    private void PlayArmorDecay(int previous, int remaining)
    {
        armorDecaySeq?.Kill();
        lastArmor = remaining;
        if (!hasInitializedStats || armorDecayDuration <= 0f) return;

        StopArmorPulseTween(resetVisuals: true);
        armorFadeInTween?.Kill();
        armorFlashTween?.Kill();
        if (armorFlashOverlay != null) armorFlashOverlay.alpha = 0f;
        SetArmorObjectsActive(true);
        if (armorGroupCanvasGroup != null) armorGroupCanvasGroup.alpha = 1f;

        var target = armorDecayTarget;
        if (target == null && armorGroupCanvasGroup != null)
            target = armorGroupCanvasGroup.transform as RectTransform;
        if (target == null && armorText != null) target = armorText.rectTransform;

        Vector3 scale = target != null ? target.localScale : Vector3.one;
        Color color = armorText != null ? armorText.color : Color.white;
        float intro = armorDecayDuration * 0.18f;
        float drain = armorDecayDuration * 0.55f;
        float settle = armorDecayDuration - intro - drain;
        var seq = armorDecaySeq = DOTween.Sequence().SetUpdate(true);
        seq.AppendInterval(armorDecayDuration);
        if (target != null)
        {
            seq.Insert(0f, target.DOScale(scale * armorDecayExpandScale, intro));
            seq.Insert(intro, target.DOScale(scale * armorDecayShrinkScale, drain).SetEase(Ease.InOutQuad));
            seq.Insert(intro + drain, target.DOScale(remaining > 0 ? scale : scale * 0.6f, settle)
                .SetEase(remaining > 0 ? Ease.OutBack : Ease.InQuad));
        }

        if (armorText != null)
        {
            int displayed = previous;
            armorText.text = FormatSafe(armorFormat, previous);
            seq.Insert(0f, armorText.DOColor(armorDecayColor, intro));
            seq.Insert(intro, DOTween.To(() => displayed, value =>
            {
                displayed = value;
                armorText.text = FormatSafe(armorFormat, value);
            }, remaining, drain).SetEase(Ease.InOutQuad));
            seq.Insert(intro + drain, armorText.DOColor(color, settle));
        }

        if (armorPulseTarget != null && armorPulseCanvasGroup != null)
        {
            armorPulseTarget.gameObject.SetActive(true);
            armorPulseTarget.localScale = pulseDefaultScale * armorExpandScale;
            seq.Insert(0f, armorPulseCanvasGroup.DOFade(armorPulseStartAlpha, intro));
            seq.Insert(intro, armorPulseTarget.DOScale(pulseDefaultScale * armorDecayShrinkScale, drain));
            seq.Insert(intro, armorPulseCanvasGroup.DOFade(0f, drain));
        }
        if (remaining == 0 && armorGroupCanvasGroup != null)
            seq.Insert(intro + drain, armorGroupCanvasGroup.DOFade(0f, settle));

        seq.OnKill(() =>
        {
            armorDecaySeq = null;
            if (target != null) target.localScale = scale;
            if (armorText != null) armorText.color = color;
            if (armorGroupCanvasGroup != null) armorGroupCanvasGroup.alpha = 1f;
            ResetPulseVisuals();
        });
        seq.OnComplete(() => RefreshArmor(remaining, false, false, false));
    }

    private void PlayArmorFadeIn()
    {
        if (armorGroupCanvasGroup == null) return;

        armorFadeInTween?.Kill();
        armorGroupCanvasGroup.alpha = 0f;

        armorFadeInTween = armorGroupCanvasGroup
            .DOFade(1f, armorFadeInDuration)
            .SetEase(Ease.OutQuad)
            .SetUpdate(true);
    }

    /// <summary>
    /// 多层向外放大并逐渐透明（波纹扩散感）
    /// </summary>
    private void PlayMultiLayerExpandFade()
    {
        if (armorPulseTarget == null) return;
        if (armorPulseCanvasGroup == null)
        {
            InitPulseTarget();
            if (armorPulseCanvasGroup == null) return;
        }

        StopArmorPulseTween(resetVisuals: false);
        armorPulseSeq = DOTween.Sequence();

        for (int layer = 0; layer < armorPulseLayerCount; layer++)
        {
            float startTime = layer * armorPulseLayerInterval;
            Vector3 targetScale = pulseDefaultScale * armorExpandScale;

            armorPulseSeq.InsertCallback(startTime, () =>
            {
                if (armorPulseTarget == null || armorPulseCanvasGroup == null) return;
                if (!armorPulseTarget.gameObject.activeSelf)
                {
                    armorPulseTarget.gameObject.SetActive(true);
                }
                armorPulseTarget.localScale = pulseDefaultScale;
                armorPulseCanvasGroup.alpha = armorPulseStartAlpha;
            });

            armorPulseSeq.Insert(
                startTime,
                armorPulseTarget.DOScale(targetScale, armorPulseDuration)
                    .SetEase(Ease.OutCubic)
            );

            armorPulseSeq.Insert(
                startTime,
                armorPulseCanvasGroup.DOFade(0f, armorPulseDuration)
                    .SetEase(Ease.OutQuad)
            );
        }

        armorPulseSeq.SetUpdate(true);
        armorPulseSeq.OnComplete(() => ResetPulseVisuals());
    }

    private void ResetPulseVisuals()
    {
        if (armorPulseTarget != null)
        {
            armorPulseTarget.localScale = pulseDefaultScale;
        }
        if (armorPulseCanvasGroup != null)
        {
            armorPulseCanvasGroup.alpha = 0f;
        }
    }

    private void StopArmorPulseTween(bool resetVisuals)
    {
        if (armorPulseSeq != null)
        {
            armorPulseSeq.Kill();
            armorPulseSeq = null;
        }

        if (armorPulseTarget != null)
        {
            armorPulseTarget.DOKill();
        }
        if (armorPulseCanvasGroup != null)
        {
            armorPulseCanvasGroup.DOKill();
        }

        if (resetVisuals)
        {
            ResetPulseVisuals();
        }
    }

    /// <summary>
    /// 通用闪烁反馈（闪白 / 闪红）
    /// </summary>
    private void PlayFlash(CanvasGroup overlay, ref Tween activeTween, float peakAlpha, float fadeDuration)
    {
        if (overlay == null) return;

        activeTween?.Kill();
        overlay.alpha = peakAlpha;

        activeTween = overlay
            .DOFade(0f, fadeDuration)
            .SetEase(Ease.OutQuad)
            .SetUpdate(true);
    }

    private void StopAllTweens(bool resetVisuals)
    {
        armorDecaySeq?.Kill();
        StopArmorPulseTween(resetVisuals);

        armorFadeInTween?.Kill();
        armorFadeInTween = null;

        armorFlashTween?.Kill();
        armorFlashTween = null;

        hpFlashTween?.Kill();
        hpFlashTween = null;

        if (resetVisuals)
        {
            if (armorGroupCanvasGroup != null)
            {
                armorGroupCanvasGroup.alpha = 1f;
            }
            if (armorFlashOverlay != null)
            {
                armorFlashOverlay.alpha = 0f;
            }
            if (hpFlashOverlay != null)
            {
                hpFlashOverlay.alpha = 0f;
            }
        }
    }

    private void SetArmorObjectsActive(bool active)
    {
        if (armorObjects == null) return;

        for (int i = 0; i < armorObjects.Length; i++)
        {
            GameObject obj = armorObjects[i];
            if (obj != null && obj.activeSelf != active)
            {
                obj.SetActive(active);
            }
        }
    }

    private string FormatSafe(string format, params object[] args)
    {
        if (string.IsNullOrEmpty(format))
        {
            return args != null && args.Length > 0 ? string.Join(" / ", args) : string.Empty;
        }

        try
        {
            return string.Format(format, args);
        }
        catch (System.FormatException)
        {
            return string.Join(" / ", args);
        }
    }
}