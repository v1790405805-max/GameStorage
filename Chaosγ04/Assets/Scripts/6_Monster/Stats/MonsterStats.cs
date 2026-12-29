using System;
using UnityEngine;
using UnityEngine.Serialization;

public class MonsterStats : MonoBehaviour, IDamageable
{
    public struct DamageResult
    {
        public bool hasValue;
        public int requestedDamage;
        public int armorLost;
        public int hpLost;
        public int overkill;
        public bool killed;
    }

    [Header("生命数值")]
    [Tooltip("怪物的最大生命值。")]
    public int maxHp = 20;
    [Tooltip("怪物当前生命值。")]
    public int currentHp;
    [Tooltip("怪物当前护甲值。")]
    [FormerlySerializedAs("currentBlock")]
    public int currentArmor = 0;

    [Header("战斗属性")]
    [Tooltip("怪物一回合最多可以移动的格子数。")]
    public int mobility = 3;

    [Header("攻击Buff")]
    [Tooltip("作用于该怪物所有攻击动作的伤害补正。可为负数；最终攻击伤害不会低于 0。")]
    [SerializeField] private int attackBuff;

    public int AttackBuff => attackBuff;

    public void AddAttackBuff(int amount)
    {
        // Keep the stored value unbounded so debuffs can push it below zero.
        attackBuff += amount;
    }

    public void SetAttackBuff(int amount)
    {
        // Snapshot restoration must preserve negative values.
        attackBuff = amount;
    }

    public void RestoreAliveState()
    {
        if (currentHp > 0)
        {
            isDead = false;
        }
    }

    public int ResolveAttackDamage(int baseDamage)
    {
        return Mathf.Max(0, baseDamage + attackBuff);
    }

    public bool IsDead => isDead;

    // 怪物死亡事件（供战斗结算器监听）
    public event Action<MonsterStats> Died;
    public static event Action OnAnyMonsterDied;
    public static event Action<MonsterStats> OnAnyMonsterDiedWithStats;
    public static event Action<MonsterIdentityManager> PlayerAttackedMonster;

    private MonsterHateSystem hateSystem;
    private UniversalHitFlash hitFlash;
    private MonsterDeathController deathController;
    private bool isDead;

    internal void RestoreHealth(int hp)
    {
        currentHp = hp;
        isDead = hp <= 0;
    }

    private void Awake()
    {
        // 游戏一开始，立即给当前血量赋最大值
        currentHp = maxHp;
        isDead = false;

        // 自动获取挂在怪物身上的受击闪红组件
        hitFlash = GetComponent<UniversalHitFlash>();

        deathController = GetComponent<MonsterDeathController>();
        if (deathController == null)
        {
            deathController = gameObject.AddComponent<MonsterDeathController>();
        }
    }

    private void OnEnable()
    {
        if (currentHp > 0)
        {
            isDead = false;
        }

        WhenDogLairDestroyed.EnsureOn(gameObject);
    }

    private void Start()
    {
        // 在 Start 里刷新一次头顶 UI 显示
        GetComponentInChildren<MonsterInfoUI>()?.UpdateHpDisplay(currentHp, maxHp);
    }

    public void TakeDamage(int damageAmount)
    {
        ApplyDamage(damageAmount, null, playerAttributed: true);
    }

    /// <summary>
    /// 怪物之间攻击时传入攻击者，便于仇恨系统记录“受到攻击”。
    /// 玩家攻击继续使用旧入口，攻击者按 Player 处理。
    /// </summary>
    public void TakeDamage(int damageAmount, MonsterIdentityManager attacker)
    {
        ApplyDamage(damageAmount, attacker, playerAttributed: attacker == null);
    }

    public DamageResult TakeDamageDetailed(
        int damageAmount,
        bool playerAttributed = true,
        MonsterIdentityManager attacker = null)
    {
        return ApplyDamage(damageAmount, attacker, playerAttributed);
    }

    /// <summary>
    /// 直接损失生命值，不经过护甲，也不计入玩家造成的伤害。
    /// 用于持续型生命代价、自伤等效果。
    /// </summary>
    public void TakeSelfDamage(int damageAmount)
    {
        if (damageAmount <= 0 || currentHp <= 0)
        {
            return;
        }

        currentHp = Mathf.Max(0, currentHp - damageAmount);
        Debug.Log($"[{gameObject.name}] 生命代价扣除 {damageAmount} 点生命值，剩余HP: {currentHp}");

        if (currentHp > 0)
        {
            hitFlash?.TriggerFlash();
        }

        GetComponentInChildren<MonsterInfoUI>()?.UpdateHpDisplay(currentHp, maxHp);

        if (currentHp <= 0)
        {
            Die(playerAttributed: false);
        }
    }

    /// <summary>
    /// 无视护甲与剩余生命值，直接判定该怪物死亡。
    /// 用于推击落入致死地形（落点不存在 / 硬锁格 / 未注册可通过的水面）等效果。
    /// </summary>
    public void KillInstantly()
    {
        if (isDead)
        {
            return;
        }

        currentHp = 0;
        GetComponentInChildren<MonsterInfoUI>()?.UpdateHpDisplay(currentHp, maxHp);
        Die(playerAttributed: true);
        CardActionManager.Instance?.RecordDamage(this, new DamageResult
        {
            hasValue = true,
            requestedDamage = 0,
            hpLost = 0,
            overkill = 0,
            killed = true
        });
    }

    private DamageResult ApplyDamage(
        int damageAmount,
        MonsterIdentityManager attacker,
        bool playerAttributed)
    {
        DamageResult result = new DamageResult
        {
            hasValue = true,
            requestedDamage = Mathf.Max(0, damageAmount)
        };
        int remainingDamage = damageAmount;

        // 1. 先扣护甲
        if (currentArmor > 0)
        {
            int armorBefore = currentArmor;
            if (currentArmor >= remainingDamage)
            {
                currentArmor -= remainingDamage;
                remainingDamage = 0;
            }
            else
            {
                remainingDamage -= currentArmor;
                currentArmor = 0;
            }
            result.armorLost = armorBefore - currentArmor;
        }

        // 2. 再扣血量
        if (remainingDamage > 0)
        {
                int hpBefore = currentHp;
            currentHp = Mathf.Max(0, currentHp - remainingDamage);
                result.hpLost = Mathf.Min(hpBefore, remainingDamage);
                result.overkill = Mathf.Max(0, remainingDamage - hpBefore);
            Debug.Log($"[{gameObject.name}] 受到了 {remainingDamage} 点伤害，剩余HP: {currentHp}");

            // 【修改点】：只有生命值大于 0（还活着）才执行闪红，致死一击直接交给 Die() 处理
            if (currentHp > 0)
            {
                hitFlash?.TriggerFlash();
            }

            if (playerAttributed && RunDataManager.Instance != null)
            {
                RunDataManager.Instance.totalDamageDealt += remainingDamage;
            }

            GetComponentInChildren<MonsterInfoUI>()?.UpdateHpDisplay(currentHp, maxHp);
        }

        RegisterHitHate(attacker);

        if (playerAttributed)
        {
            MonsterIdentityManager identity = GetComponent<MonsterIdentityManager>();
            if (identity != null)
            {
                PlayerAttackedMonster?.Invoke(identity);
            }
        }

        // 3. 死亡判定
        if (currentHp <= 0)
        {
            Die(playerAttributed);
            result.killed = true;
        }

        CardActionManager.Instance?.RecordDamage(this, result);
        return result;
    }

    private void RegisterHitHate(MonsterIdentityManager attacker)
    {
        MonsterIdentityManager identity = GetComponent<MonsterIdentityManager>();
        if (identity == null)
        {
            return;
        }

        if (hateSystem == null)
        {
            hateSystem = MonsterHateSystem.EnsureOn(identity);
        }

        hateSystem?.RegisterHit(attacker);
    }

    private void Die(bool playerAttributed)
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        Debug.Log($"[{gameObject.name}] 死亡！");

        WhenDogLairDestroyed.MarkDestroyed(gameObject);

        // 只有玩家造成的击杀才计入玩家 RunData
        if (playerAttributed && RunDataManager.Instance != null)
        {
            RunDataManager.Instance.totalKills += 1;
        }

        // 触发实例死亡表现事件
        Died?.Invoke(this);

        // 触发全局死亡事件
        OnAnyMonsterDied?.Invoke();
        OnAnyMonsterDiedWithStats?.Invoke(this);

        // 没有死亡表现控制器时保留旧的立即隐藏行为。
        if (deathController == null || !deathController.IsHandlingDeath)
        {
            gameObject.SetActive(false);
        }
    }
}
