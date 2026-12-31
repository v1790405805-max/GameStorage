using System.Collections.Generic;
using UnityEngine;

/// <summary>只编排进格演出。警戒判定、行动点与移动路径仍由原系统负责。</summary>
[DefaultExecutionOrder(150), DisallowMultipleComponent]
public sealed class MonsterWarnDirector : MonoBehaviour
{
    [Header("警戒演出")]
    [Tooltip("关闭后仍会正常惊动怪物，地格按照警戒组件的延迟设置淡出。")]
    [SerializeField] private bool enableWarningCinematic = true;
    [Tooltip("场景中的战斗镜头控制器。留空时使用场景单例。")]
    [SerializeField] private BattleCameraController battleCamera;
    [Tooltip("仅读取玩家的移动状态、位置和单格耗时。")]
    [SerializeField] private PlayerMoveController player;
    [Tooltip("挂在怪物血条左边的警戒图标，根节点应包含 CanvasGroup。")]
    [SerializeField] private CanvasGroup indicatorPrefab;

    [Header("慢动作设置")]
    [Tooltip("惊动时的世界时间倍率。演出较长时自动降低，为回到玩家后留出最后半步。")]
    [SerializeField, Range(.001f, 1f)] private float slowMotionScale = .02f;
    [Tooltip("跨入地格后先在玩家身上停留的真实秒数。")]
    [SerializeField, Min(0)] private float slowMotionHoldDuration = .36f;
    [Tooltip("镜头回到玩家后，平滑恢复原速度的真实秒数。")]
    [SerializeField, Min(0)] private float speedRecoveryDuration = .52f;

    [Header("连续特写")]
    [Tooltip("相对于当前正交镜头的放大倍数。1 表示仅平移。")]
    [SerializeField, Min(1)] private float focusZoomMultiplier = 1.62f;
    [Tooltip("从玩家推近第一台机器人的秒数。")]
    [SerializeField, Min(0)] private float firstFocusDuration = .68f;
    [Tooltip("后续机器人之间移镜的秒数。")]
    [SerializeField, Min(0)] private float nextFocusDuration = .60f;
    [Tooltip("每台机器人对焦后停留的秒数，至少播放完图标出现动画。")]
    [SerializeField, Min(0)] private float monsterHoldDuration = .44f;
    [Tooltip("最后一台机器人展示完毕后回到玩家的秒数。")]
    [SerializeField, Min(0)] private float returnDuration = .80f;

    [Header("血条侧边感叹号")]
    [Tooltip("图标从左侧滑入并回弹的秒数。")]
    [SerializeField, Min(0)] private float iconAppearDuration = .30f;
    [Tooltip("图标出现时的最大放大倍数。")]
    [SerializeField, Min(1)] private float iconPopScale = 1.16f;
    [Tooltip("图标入场时水平滑动的画布距离。")]
    [SerializeField, Min(0)] private float iconSlideDistance = 12f;

    private enum Phase { Idle, Entry, Focus, Hold, Return, Landing, Fade }
    private Phase phase;
    private BattleTimeController clock;
    private CellManager triggerCell;
    private readonly List<MonsterWarnAction> pending = new();
    private readonly List<WarningArea> areas = new();
    private readonly List<CanvasGroup> icons = new();
    private MonsterWarnAction first, current;
    private MonsterInfoUI info;
    private CanvasGroup icon;
    private Vector3 iconPosition, lastFocus;
    private float elapsed, shotDuration, fadeDuration, scale, pitch, remaining, lastDistance;
    private float HoldTime => Mathf.Max(monsterHoldDuration, iconAppearDuration);
    private Transform Actor => player.PlayerTransform;
    private Vector3 PlayerFocus => Actor.position + Vector3.up * .85f;
    private float Distance
    {
        get
        {
            Vector3 d = Actor.position - triggerCell.transform.position;
            return new Vector2(d.x, d.z).magnitude;
        }
    }

    private void OnEnable()
    {
        if (!player) player = FindFirstObjectByType<PlayerMoveController>();
        MonsterWarnAction.PlayerDiscovered += OnDiscovery;
    }

    private void OnDisable()
    {
        MonsterWarnAction.PlayerDiscovered -= OnDiscovery;
        Finish(true);
    }

    private void OnDiscovery(MonsterWarnAction source, CellManager cell)
    {
        if (!enableWarningCinematic || !indicatorPrefab || !player || !player.isActiveAndEnabled || !player.IsMoving ||
            !Actor || player.gameObject.scene != cell.gameObject.scene || !source.Grid ||
            LoadingManager.IsLoading || Time.timeScale <= 0f || KeyBindingManager.BattleEnded ||
            (TurnManager.Instance && TurnManager.Instance.IsEnemyTurn)) return;
        if (phase == Phase.Fade) Finish(false);
        if (phase == Phase.Idle)
        {
            clock = BattleTimeController.Instance;
            if (!battleCamera) battleCamera = BattleCameraController.Instance;
            if (!clock || !battleCamera || !battleCamera.BeginCinematicControl()) return;
            phase = Phase.Entry;
            elapsed = 0;
            triggerCell = cell;
            pitch = Mathf.Max(.001f, Mathf.Min(source.Grid.cellWidth, source.Grid.cellLength) + source.Grid.cellGap);
            fadeDuration = 0;
            first = null;
        }
        // 同一格可能同时惊动多个群组，只接管一次镜头。
        if (phase != Phase.Entry || triggerCell != cell || source.Area.IsHeld) return;
        if (source.Group)
        {
            foreach (var member in source.Group.Members)
                if (member && member.Group == source.Group) AddMember(member);
        }
        else AddMember(source);

        areas.Add(source.Area);
        source.Area.Hold();
        fadeDuration = Mathf.Max(fadeDuration, source.FadeDuration);
        remaining = slowMotionHoldDuration + firstFocusDuration + pending.Count * HoldTime +
                    (pending.Count - 1) * nextFocusDuration + returnDuration;
        scale = Mathf.Min(slowMotionScale, clock.ScaleWithout(this));
        LimitSpeed();
    }

    private void AddMember(MonsterWarnAction member)
    {
        if (!member.IsAlive || !member.IsRestricting || pending.Contains(member)) return;
        pending.Add(member);
        if (!member.DetectsPlayer(triggerCell)) return;
        Vector3 pos = triggerCell.transform.position;
        if (!first || (member.transform.position - pos).sqrMagnitude <
                      (first.transform.position - pos).sqrMagnitude) first = member;
    }

    // 只读取剩余路程，不修改移动协程。控制世界时间消耗，最多用掉剩余步程的一半。
    private void LimitSpeed()
    {
        float distance = Distance;
        if (distance > .001f && remaining > 0f)
            scale = Mathf.Min(scale, Mathf.Max(.0001f, distance / pitch * player.timePerCell * .5f / remaining));
        clock.Request(this, scale, 10);
    }

    private void LateUpdate()
    {
        if (phase == Phase.Idle) return;
        if (!enableWarningCinematic || !clock || !clock.isActiveAndEnabled || !battleCamera ||
            !battleCamera.IsCinematic || !player || !player.isActiveAndEnabled || !Actor ||
            !Actor.gameObject.activeInHierarchy || !triggerCell || LoadingManager.IsLoading ||
            KeyBindingManager.BattleEnded || (TurnManager.Instance && TurnManager.Instance.IsEnemyTurn) ||
            (CounterTimeManager.Instance && CounterTimeManager.Instance.IsCounterStageActive) ||
            areas.Exists(area => !area.IsHeld))
        {
            Finish(true);
            return;
        }
        // 分镜走真实时间，暂停菜单仍可以暂停整段演出。
        if (clock.IsPaused) return;
        Advance(Time.unscaledDeltaTime);
    }

    private void Advance(float dt)
    {
        elapsed += dt;
        if (phase < Phase.Landing)
        {
            remaining -= dt;
            LimitSpeed();
        }
        switch (phase)
        {
            case Phase.Entry:
                if (elapsed >= slowMotionHoldDuration) NextShot();
                break;
            case Phase.Focus:
                if (!current || !current.IsAlive) { NextShot(); break; }
                lastFocus = info ? Vector3.Lerp(current.transform.position, info.transform.TransformPoint(info.HealthBarLeft), .5f)
                                 : current.transform.position + Vector3.up * .8f;
                battleCamera.FrameShot(lastFocus, focusZoomMultiplier, Ease(shotDuration));
                if (elapsed < shotDuration) break;
                phase = Phase.Hold;
                elapsed = 0;
                ShowIcon();
                break;
            case Phase.Hold:
                if (!current || !current.IsAlive) { NextShot(); break; }
                if (icon)
                {
                    float t = Ease(iconAppearDuration);
                    icon.alpha = Mathf.Min(1, t * 3);
                    icon.transform.localPosition = iconPosition + Vector3.left * (iconSlideDistance * (1 - t));
                    float pop = t < .6f ? Mathf.Lerp(.76f, iconPopScale, t / .6f)
                                        : Mathf.Lerp(iconPopScale, 1f, (t - .6f) / .4f);
                    icon.transform.localScale = Vector3.one * pop;
                }
                // 先让感叹号弹出，随后在本次停留结束前淡入行动意图。与镜头共用暂停时钟。
                float revealStart = iconAppearDuration * .5f;
                if (elapsed >= revealStart)
                {
                    current.RevealIntent();
                    float t = elapsed >= HoldTime ? 1f : Mathf.InverseLerp(revealStart, HoldTime, elapsed);
                    if (info) info.SetIntentReveal(Mathf.SmoothStep(0f, 1f, t));
                }
                if (elapsed >= HoldTime) NextShot();
                break;
            case Phase.Return:
                battleCamera.FrameShot(PlayerFocus, Mathf.Min(1.35f, focusZoomMultiplier), Ease(returnDuration));
                if (elapsed < returnDuration) break;
                phase = Phase.Landing;
                elapsed = 0;
                lastDistance = Distance;
                battleCamera.BeginShot();
                break;
            case Phase.Landing:
                float recovery = Ease(speedRecoveryDuration);
                clock.Request(this, Mathf.Lerp(scale, clock.ScaleWithout(this), recovery), 10);
                battleCamera.FrameShot(PlayerFocus, Mathf.Min(1.25f, focusZoomMultiplier), recovery);
                // 观察触发格本身。卡牌移动可能直到整段路径结束才提交占用格。
                float distance = Distance;
                if (player.IsMoving && distance > .001f && distance <= lastDistance + .001f &&
                    elapsed < speedRecoveryDuration + player.timePerCell * 2f + 1f)
                {
                    lastDistance = distance;
                    break;
                }
                clock.Release(this);
                phase = Phase.Fade;
                elapsed = 0;
                battleCamera.BeginShot();
                if (fadeDuration <= 0) Finish(false);
                break;
            case Phase.Fade:
                float fade = Ease(fadeDuration);
                battleCamera.FrameShot(PlayerFocus, 1f, fade);
                foreach (var area in areas) area.SetOpacity(1f - fade);
                foreach (var badge in icons) if (badge) badge.alpha = 1f - fade;
                if (elapsed >= fadeDuration) Finish(false);
                break;
        }
    }

    private float Ease(float duration) => duration <= 0 ? 1f : Mathf.SmoothStep(0, 1, elapsed / duration);

    private void NextShot()
    {
        if (info) info.SetIntentReveal(1f);
        pending.RemoveAll(member => !member || !member.IsAlive);
        bool initial = phase == Phase.Entry;
        elapsed = 0;
        battleCamera.BeginShot();
        if (pending.Count == 0) { phase = Phase.Return; return; }
        current = initial && first && first.IsAlive ? first : pending[0];
        if (!initial)
        {
            // 正交镜头下，投影到镜头平面即为屏幕上的相对距离。
            var forward = MainCameraAppoint.Current.transform.forward;
            float best = float.PositiveInfinity;
            foreach (var member in pending)
            {
                float d = Vector3.ProjectOnPlane(member.transform.position - lastFocus, forward).sqrMagnitude;
                if (d >= best) continue;
                current = member;
                best = d;
            }
        }
        pending.Remove(current);
        info = current.GetComponentInChildren<MonsterInfoUI>();
        shotDuration = initial ? firstFocusDuration : nextFocusDuration;
        phase = Phase.Focus;
    }

    private void ShowIcon()
    {
        icon = null;
        if (!info || !indicatorPrefab) return;
        icon = Instantiate(indicatorPrefab, info.transform, false);
        icons.Add(icon);
        var rect = (RectTransform)icon.transform;
        iconPosition = info.HealthBarLeft + rect.localPosition + Vector3.left * (rect.rect.width * .5f);
        icon.alpha = 0;
    }

    private void Finish(bool cancelled)
    {
        if (phase == Phase.Idle) return;
        phase = Phase.Idle;
        if (clock) clock.Release(this);
        if (battleCamera) battleCamera.EndCinematicControl(cancelled);
        // 演出可中断，已进入战斗的成员不能一直等一个不会再播放的特写。
        if (current) current.RevealIntent();
        if (info) info.SetIntentReveal(1f);
        foreach (var member in pending) if (member) member.RevealIntent();
        foreach (var area in areas) if (area.IsHeld) area.Clear();
        foreach (var badge in icons) if (badge) Destroy(badge.gameObject);
        icons.Clear();
        areas.Clear();
        pending.Clear();
        first = current = null;
        icon = null;
        info = null;
        triggerCell = null;
    }
}
