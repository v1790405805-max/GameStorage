using System;
using UnityEngine;

/// <summary>
/// 兼容旧效果脚本的命中回调登记入口。实际命中时机由 CardActionManager 时间轴决定。
/// </summary>
public class PlayerCombatReceiver : MonoBehaviour
{
    public static PlayerCombatReceiver Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 旧效果通过此入口登记命中回调，统一结算器在 AttackHit 步骤中触发。
    /// </summary>
    public static void ExecuteOnHit(Action action)
    {
        if (action == null) return;

        if (CardActionManager.Instance != null &&
            CardActionManager.Instance.ActiveContext != null)
        {
            CardActionManager.Instance.RegisterLegacyHitCallback(action);
        }
        else
        {
            action.Invoke();
        }
    }

    public void RegisterPendingAction(Action action)
    {
        ExecuteOnHit(action);
    }

    /// <summary>
    /// 保留旧动画事件方法，避免已有 Clip 的 OnHit Event 报错。
    /// </summary>
    public void OnHit()
    {
        // Settlement timing is owned by CardActionManager's explicit timeline.
    }
}
