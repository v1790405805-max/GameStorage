using UnityEngine;

/// <summary>
/// Shared conversion between the four logical grid orientations and their
/// presentation forms: Animator Horizontal/Vertical and world-space Y rotation.
/// </summary>
public static class OrientationCore
{
    // The project's logical +Z corresponds to Unity world -Z.
    private const float LogicalToWorldZSign = -1f;

    public static readonly Vector2Int Front = new Vector2Int(1, 0);
    public static readonly Vector2Int Right = new Vector2Int(0, 1);
    public static readonly Vector2Int Back = new Vector2Int(-1, 0);
    public static readonly Vector2Int Left = new Vector2Int(0, -1);

    public static bool IsCardinal(Vector2Int orientation)
    {
        return Mathf.Abs(orientation.x) + Mathf.Abs(orientation.y) == 1;
    }

    public static bool TryNormalize(Vector2Int value, out Vector2Int orientation)
    {
        if (IsCardinal(value))
        {
            orientation = value;
            return true;
        }

        orientation = Vector2Int.zero;
        return false;
    }

    /// <summary>
    /// Snaps an arbitrary grid delta to one of the four cardinal orientations.
    /// The X axis wins ties to preserve the existing attack-animation behavior.
    /// </summary>
    public static Vector2Int ToCardinal(Vector2Int value)
    {
        if (TryNormalize(value, out Vector2Int orientation))
        {
            return orientation;
        }

        int x = Mathf.Abs(value.x);
        int z = Mathf.Abs(value.y);
        if (x == 0 && z == 0)
        {
            return Vector2Int.zero;
        }

        if (x >= z)
        {
            return new Vector2Int(value.x > 0 ? 1 : -1, 0);
        }

        return new Vector2Int(0, value.y > 0 ? 1 : -1);
    }

    public static void ToAnimator(
        Vector2Int orientation,
        out float horizontal,
        out float vertical)
    {
        horizontal = 0f;
        vertical = 0f;

        if (!TryNormalize(orientation, out Vector2Int normalized))
        {
            return;
        }

        if (normalized == Front)
        {
            horizontal = 1f;
            vertical = 1f;
        }
        else if (normalized == Right)
        {
            horizontal = 1f;
            vertical = -1f;
        }
        else if (normalized == Back)
        {
            horizontal = -1f;
            vertical = -1f;
        }
        else if (normalized == Left)
        {
            horizontal = -1f;
            vertical = 1f;
        }
    }

    /// <summary>
    /// Converts a logical XZ-grid orientation to a Y-axis rotation.
    /// The offset lets models whose native forward is not +Z share the same logic.
    /// </summary>
    public static float ToWorldYaw(
        Vector2Int orientation,
        float modelForwardOffsetYaw)
    {
        if (!TryNormalize(orientation, out Vector2Int normalized))
        {
            return modelForwardOffsetYaw;
        }

        return Mathf.Atan2(
                   normalized.x,
                   normalized.y * LogicalToWorldZSign) *
               Mathf.Rad2Deg +
               modelForwardOffsetYaw;
    }

    public static bool HasFloatParameter(Animator animator, string parameterName)
    {
        return HasParameter(
            animator,
            parameterName,
            AnimatorControllerParameterType.Float);
    }

    public static bool HasBoolParameter(Animator animator, string parameterName)
    {
        return HasParameter(
            animator,
            parameterName,
            AnimatorControllerParameterType.Bool);
    }

    private static bool HasParameter(
        Animator animator,
        string parameterName,
        AnimatorControllerParameterType parameterType)
    {
        if (animator == null ||
            animator.runtimeAnimatorController == null ||
            string.IsNullOrEmpty(parameterName))
        {
            return false;
        }

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.type == parameterType &&
                parameter.name == parameterName)
            {
                return true;
            }
        }

        return false;
    }
}
