using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;
using DG.Tweening;

public class EndTurnConfirmUI : MonoBehaviour
{
    [Header("回合结束确认")]
    public bool enableConfirmation = true;
    [Min(0)] public int exemptRounds;
    public CanvasGroup panel;
    public RectTransform window;
    public TMP_Text actionPoints, energy;
    public Button cancel, confirm;
    [Min(0)] public float openDuration = .16f, closeDuration = .1f;
    public static bool IsOpen { get; private set; }
    bool showing, closing;
    int round;

    void Awake()
    {
        panel.gameObject.SetActive(false);
        cancel.onClick.AddListener(Cancel);
        confirm.onClick.AddListener(Confirm);
    }

    bool Allowed()
    {
        var turn = TurnManager.Instance;
        var stats = CombatStatsManager.Instance;
        var player = FindFirstObjectByType<PlayerMoveController>();
        return turn != null && turn.IsPlayerActionPhase && stats != null && stats.currentHP > 0 &&
            Time.timeScale > 0 && (player == null || !player.IsMoving) &&
            (BattleConditionManager.Instance == null || !BattleConditionManager.Instance.HasWon) &&
            (CardManager.Instance == null || !CardManager.Instance.IsCardActionInProgress);
    }

    public void OnEndTurnRequested()
    {
        if (GameSettingsManager.InputBlocked || !Allowed()) return;
        var turn = TurnManager.Instance;
        var stats = CombatStatsManager.Instance;
        round = turn.currentRoundCount;
        if (!enableConfirmation || (exemptRounds > 0 && round <= exemptRounds) ||
            GameSettingsManager.Instance?.Current.confirmEndTurn == false ||
            (stats.currentEnergy <= 0 && stats.currentActionPoint <= 0))
        {
            turn.OnEndRoundButtonPressed();
            return;
        }

        actionPoints.gameObject.SetActive(stats.currentActionPoint > 0);
        energy.gameObject.SetActive(stats.currentEnergy > 0);
        actionPoints.text = $"行动点   {stats.currentActionPoint}";
        energy.text = $"能量   {stats.currentEnergy}";
        showing = IsOpen = true;
        panel.gameObject.SetActive(true);
        panel.interactable = panel.blocksRaycasts = true;
        panel.alpha = 0;
        panel.DOFade(1,openDuration).SetUpdate(true);
        window.localScale = Vector3.one * .94f;
        window.DOScale(1,openDuration).SetEase(Ease.OutCubic).SetUpdate(true);
        EventSystem.current?.SetSelectedGameObject(cancel.gameObject);
    }

    void Update()
    {
        if (!showing || closing) return;
        if (TurnManager.Instance == null || !TurnManager.Instance.IsPlayerActionPhase ||
            TurnManager.Instance.currentRoundCount != round || BattleConditionManager.Instance?.HasWon == true ||
            CombatStatsManager.Instance?.currentHP <= 0 || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            Cancel();
    }

    public void Cancel() => Close(false);
    public void Confirm() => Close(true);

    void Close(bool endTurn)
    {
        if (!showing || closing) return;
        closing = true;
        panel.interactable = false;
        panel.DOKill();
        panel.DOFade(0,closeDuration).SetUpdate(true).OnComplete(() =>
        {
            bool commit = endTurn && Allowed() && TurnManager.Instance.currentRoundCount == round;
            Hide();
            if (commit) TurnManager.Instance.OnEndRoundButtonPressed();
        });
    }

    void Hide()
    {
        showing = closing = IsOpen = false;
        GameSettingsManager.ConsumeClose();
        window.DOKill();
        panel.gameObject.SetActive(false);
    }

    void OnDisable()
    {
        if (!showing) return;
        panel.DOKill();
        Hide();
    }
}
