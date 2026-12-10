using UnityEngine;

/// <summary>播放玩家攻击动画。</summary>
public class PlayerAttackAnimation : CardAnimationCore
{
    private static readonly int AttackHash = Animator.StringToHash("Attack");

    public override bool Execute(CardData card, Vector2Int targetGrid)
    {
        Animator animator = GetPlayerAnimator();
        if (animator == null) return false;

        UpdateAttackOrientation(animator, targetGrid);
        PlayOneShotTrigger(animator, AttackHash);
        return true;
    }

    private static void UpdateAttackOrientation(
        Animator animator,
        Vector2Int targetGrid)
    {
        PlayerMoveController moveController = UnityEngine.Object.FindFirstObjectByType<PlayerMoveController>();
        if (moveController == null) return;

        Vector2Int playerGrid = moveController.PlayerGridPos;
        Vector2Int orientation = OrientationCore.ToCardinal(
            targetGrid - playerGrid);
        if (!OrientationCore.IsCardinal(orientation))
        {
            return;
        }

        if (PlayerOrientationController.Instance != null)
        {
            PlayerOrientationController.Instance.SetOrientation(orientation);
            return;
        }

        if (CombatStatsManager.Instance != null)
        {
            CombatStatsManager.Instance.SetPlayerOrientation(orientation);
            return;
        }

        if (!OrientationCore.HasFloatParameter(animator, "Horizontal") ||
            !OrientationCore.HasFloatParameter(animator, "Vertical"))
        {
            return;
        }

        OrientationCore.ToAnimator(
            orientation,
            out float horizontal,
            out float vertical);
        animator.SetFloat("Horizontal", horizontal);
        animator.SetFloat("Vertical", vertical);
    }
}
