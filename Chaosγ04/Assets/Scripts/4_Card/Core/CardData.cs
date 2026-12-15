using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>卡牌类型</summary>
public enum CardType
{
    Special,    // 特殊卡
    Attack,     // 攻击
    Skill,      // 技能
    Ability,    // 能力
    Movement    // 位移
}

/// <summary>卡牌范围形状</summary>
public enum RangeType
{
    Point,      // 点状（以施法者自身为施法目标）
    Straight,   // 直线
    Diamond,    // 菱形
    Square      // 方形区域（切比雪夫半径，区域内部按四方向连通）
}

/// <summary>
/// 目标选择模式：决定玩家在高亮范围内如何指定最终落点。
/// 与 RangeType 正交，可自由组合。
/// </summary>
public enum TargetSelectMode
{
    AnyCell,
    EdgeOnly,
    Aoe,
    AQuarterCircle,
    HalfRange,
}

/// <summary>
/// 卡牌效果类型（位标志），支持在 Inspector 中多选叠加。
/// </summary>
[Flags]
public enum CardEffectType
{
    None = 0,
    Movement = 1 << 0,   // 位移
    Attack = 1 << 1,   // 攻击
    Defense = 1 << 2,   // 防御
    Health = 1 << 3,   // 血量（治疗/自损）
    Energy = 1 << 4,   // 能量（增减）
    ActionPoint = 1 << 5,   // 行动点（增减）
    DrawCard = 1 << 6,   // 摸牌
    DiscardCard = 1 << 7,   // 弃牌
    Sturdy = 1 << 8,   // 坚固（提高之后获得的护甲值）
    Combo = 1 << 9,    // 连击（本回合已打出卡牌数达到要求）
    AttackBuff = 1 << 10 // 玩家攻击增益
}

[Serializable]
public struct ExtraCardEffect
{
    [Tooltip("从 Project 窗口直接拖拽效果脚本（.cs）到此槽位，如 TeleportEffect")]
    public UnityEngine.Object effectScript;

    [HideInInspector]
    public string effectTypeName;
}

[Serializable]
public struct CardPresentationEffectReference
{
    [Tooltip("从 Project 窗口直接拖拽动画或特效脚本（.cs）到此槽位")]
    public UnityEngine.Object effectScript;

    [HideInInspector]
    public string effectTypeName;
}

[Serializable]
public sealed class CardResolutionStep
{
    [Tooltip("从卡牌行动开始到该命中帧的等待时间")]
    [Min(0f)] public float delay;
    [Tooltip("到达该命中帧时执行的效果类型，只能选择卡牌已启用的数值效果")]
    public CardEffectType effectType = CardEffectType.Attack;
}

/// <summary>
/// 卡牌数据资产（ScriptableObject）。
/// </summary>
[CreateAssetMenu(fileName = "New Card Data", menuName = "Card Basic/Card Data")]
public class CardData : ScriptableObject
{
    public const int VariableCostValue = -1;

    public string cardID;
    public string cardName;

    [Header("卡牌插图与视觉")]
    [Tooltip("卡牌的主卡面插图/立绘 Sprite")]
    public Sprite cardArtwork;

    public CardType type;
    [Tooltip("是否为反击卡；反击时间中只能使用此类卡牌")]
    [FormerlySerializedAs("isDefense")]
    public bool isCounterCard;
    [Tooltip("固定费用输入整数；变量费用输入 X（序列化值为 -1）")]
    public int cost;

    public bool IsVariableCost => cost == VariableCostValue;

    public CardEffectType effectFlags;

    [Tooltip("位移距离/格数")]
    public int moveDistance;
    [Tooltip("攻击伤害值")]
    public int damage;
    [FormerlySerializedAs("block")]
    [FormerlySerializedAs("defense")]
    [Tooltip("Defense 效果对应的护甲值（正数添加，负数移除）")]
    public int armor;
    [Tooltip("血量变化值（正数恢复，负数自损/扣血）")]
    public int healthChange;
    [Tooltip("能量变化值（正数增加，负数消耗）")]
    public int energyChange;
    [Tooltip("行动点变化值（正数增加，负数消耗）")]
    public int actionPointChange;
    [Tooltip("摸牌数量")]
    public int drawAmount;
    [Tooltip("弃牌数量")]
    public int discardAmount;
    [Tooltip("坚固值（正数增加之后获得的护甲值）")]
    public int sturdy;
    [Tooltip("玩家攻击增益变化值（正数增加，负数减少）")]
    public int attackBuffChange;
    [Tooltip("连击需求：本回合第几张及之后可以满足该连击条件")]
    public int combo;

    public RangeType rangeType = RangeType.Point;
    public int rangeDistance;

    public TargetSelectMode targetSelectMode = TargetSelectMode.AnyCell;

    [Tooltip("额外效果（非数值类），按需拖拽效果脚本（.cs）挂载，可挂多个")]
    public List<ExtraCardEffect> extraEffects = new List<ExtraCardEffect>();

    [Header("卡牌动画效果")]
    [Tooltip("按顺序拖拽 CardAnimationCore 子类脚本（.cs）挂载此卡牌的动画表现")]
    public List<CardPresentationEffectReference> animationEffects = new List<CardPresentationEffectReference>();

    [Header("卡牌特效")]
    [Tooltip("按顺序拖拽 CardVFXCore 子类脚本（.cs）挂载此卡牌的特效表现")]
    public List<CardPresentationEffectReference> vfxEffects = new List<CardPresentationEffectReference>();

    [Tooltip("留空时等待 Animation Duration 后结算一次 CardData.damage；配置后按每个命中帧结算")]
    public List<CardResolutionStep> resolutionSteps = new List<CardResolutionStep>();
    [FormerlySerializedAs("presentationDuration")]
    [Tooltip("完成这张卡牌动画所需的播放时间")]
    [Min(0f)] public float animationDuration = 0.9f;
    [Tooltip("所有轨道完成后的额外收尾等待")]
    [Min(0f)] public float actionTailDelay = 0.05f;

    [Header("命中受击表现 (按招式差异化定制)")]
    [Tooltip("卡牌命中目标时在目标身上生成的受击爆点预制体（如刺击切痕、爆炸等）")]
    public GameObject hitVFXPrefab;

    [Tooltip("受击特效在目标身上的局部高度偏移，通常 Y 设为 0.5 左右（对齐怪物胸口）")]
    public Vector3 hitVFXOffset = new Vector3(0f, 0.5f, 0f);


    [Header("范围显示样式")]
    [Tooltip("拖拽此卡牌时使用的 Grid 高亮样式资产（GridStyleData）。\n留空则不显示范围高亮。")]
    public GridStyleData gridStyle;

    [Tooltip("反击阶段拖拽反击卡时使用的独立 Grid 高亮样式资产。\n留空则回退到普通 Grid Style。")]
    public GridStyleData counterGridStyle;

    [Header("卡牌效果描述")]
    [TextArea(2, 4)]
    public string description;

    public int GetEffectiveCost()
    {
        if (IsVariableCost) return 1;

        int effectiveCost = cost;
        if (extraEffects == null) return Mathf.Max(0, effectiveCost);

        foreach (ExtraCardEffect extra in extraEffects)
        {
            if (string.IsNullOrEmpty(extra.effectTypeName)) continue;
            Type effectType = Type.GetType(extra.effectTypeName);
            if (effectType == null || !typeof(CardEffectCore).IsAssignableFrom(effectType)) continue;

            CardEffectCore instance = CreateInstance(effectType) as CardEffectCore;
            if (instance == null) continue;
            effectiveCost += instance.GetCostModifier(this);
            Destroy(instance);
        }

        return Mathf.Max(0, effectiveCost);
    }

    public string GetCostDisplayText() => IsVariableCost ? "X" : GetEffectiveCost().ToString();

    public int GetEffectiveMoveDistance() => Mathf.Max(0, moveDistance + GetTotalMoveDistanceModifier());

    public const CardEffectType InstantEffectMask =
        CardEffectType.Defense |
        CardEffectType.Health |
        CardEffectType.Energy |
        CardEffectType.ActionPoint |
        CardEffectType.DrawCard |
        CardEffectType.DiscardCard |
        CardEffectType.Sturdy |
        CardEffectType.AttackBuff;

    public int GetEffectValue(CardEffectType effectType)
    {
        if (effectType.HasFlag(CardEffectType.Attack)) return damage;
        if (effectType.HasFlag(CardEffectType.Defense)) return armor;
        if (effectType.HasFlag(CardEffectType.Health)) return healthChange;
        if (effectType.HasFlag(CardEffectType.Energy)) return energyChange;
        if (effectType.HasFlag(CardEffectType.ActionPoint)) return actionPointChange;
        if (effectType.HasFlag(CardEffectType.DrawCard)) return drawAmount;
        if (effectType.HasFlag(CardEffectType.DiscardCard)) return discardAmount;
        if (effectType.HasFlag(CardEffectType.Sturdy)) return sturdy;
        if (effectType.HasFlag(CardEffectType.AttackBuff)) return attackBuffChange;
        return 0;
    }

    public int GetEffectiveRangeDistance()
    {
        int rangeModifier = GetTotalMoveDistanceModifier();
        if (effectFlags.HasFlag(CardEffectType.Movement))
        {
            rangeModifier += MovementRangeEnlargeEffect.GetRangeDistanceBonus(this);
        }
        return Mathf.Max(0, rangeDistance + rangeModifier);
    }

    public RangeType GetEffectiveRangeType()
    {
        RangeType effectiveRangeType = rangeType;
        if (extraEffects == null) return effectiveRangeType;

        foreach (ExtraCardEffect extra in extraEffects)
        {
            if (string.IsNullOrEmpty(extra.effectTypeName)) continue;
            Type effectType = Type.GetType(extra.effectTypeName);
            if (effectType == null || !typeof(CardEffectCore).IsAssignableFrom(effectType)) continue;

            CardEffectCore instance = CreateInstance(effectType) as CardEffectCore;
            if (instance == null) continue;

            if (instance.TryGetRangeTypeOverride(this, out RangeType overrideRangeType))
            {
                effectiveRangeType = overrideRangeType;
            }
            Destroy(instance);
        }

        return effectiveRangeType;
    }

    public GridStyleData GetGridStyle(bool useCounterStyle)
    {
        if (useCounterStyle && isCounterCard && counterGridStyle != null)
        {
            return counterGridStyle;
        }

        return gridStyle;
    }

    private int GetTotalMoveDistanceModifier()
    {
        int modifier = 0;
        if (extraEffects == null) return modifier;

        foreach (ExtraCardEffect extra in extraEffects)
        {
            if (string.IsNullOrEmpty(extra.effectTypeName)) continue;
            Type effectType = Type.GetType(extra.effectTypeName);
            if (effectType == null || !typeof(CardEffectCore).IsAssignableFrom(effectType)) continue;

            CardEffectCore instance = CreateInstance(effectType) as CardEffectCore;
            if (instance == null) continue;
            modifier += instance.GetMoveDistanceModifier(this);
            Destroy(instance);
        }

        return modifier;
    }

    public CardData Clone()
    {
        CardData clone = CreateInstance<CardData>();
        clone.name = string.IsNullOrEmpty(cardName) ? name : cardName;
        clone.cardID = cardID;
        clone.cardName = cardName;
        clone.cardArtwork = cardArtwork; // 深拷贝卡面插图引用
        clone.type = type;
        clone.isCounterCard = isCounterCard;
        clone.cost = cost;
        clone.effectFlags = effectFlags;
        clone.extraEffects = extraEffects == null ? null : new List<ExtraCardEffect>(extraEffects);
        clone.animationEffects = animationEffects == null ? null : new List<CardPresentationEffectReference>(animationEffects);
        clone.vfxEffects = vfxEffects == null ? null : new List<CardPresentationEffectReference>(vfxEffects);
        clone.moveDistance = moveDistance;
        clone.damage = damage;
        clone.armor = armor;
        clone.healthChange = healthChange;
        clone.energyChange = energyChange;
        clone.actionPointChange = actionPointChange;
        clone.drawAmount = drawAmount;
        clone.discardAmount = discardAmount;
        clone.sturdy = sturdy;
        clone.attackBuffChange = attackBuffChange;
        clone.combo = combo;
        clone.rangeType = rangeType;
        clone.rangeDistance = rangeDistance;
        clone.targetSelectMode = targetSelectMode;
        clone.gridStyle = gridStyle;
        clone.counterGridStyle = counterGridStyle;
        clone.description = description;
        clone.resolutionSteps = resolutionSteps == null
            ? new List<CardResolutionStep>()
            : resolutionSteps.ConvertAll(step => step == null ? null : new CardResolutionStep
            {
                delay = step.delay,
                effectType = step.effectType
            });
        clone.animationDuration = animationDuration;
        clone.actionTailDelay = actionTailDelay;

        // 深拷贝受击特效引用与偏移量
        clone.hitVFXPrefab = hitVFXPrefab;
        clone.hitVFXOffset = hitVFXOffset;

        return clone;
    }
}
