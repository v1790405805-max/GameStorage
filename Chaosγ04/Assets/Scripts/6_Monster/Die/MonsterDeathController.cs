using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 监听 MonsterStats 的死亡事件，播放一次 Die 动画，并在延迟后隐藏怪物。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MonsterStats))]
public sealed class MonsterDeathController : MonoBehaviour
{
    [Header("死亡动画设置")]
    [Tooltip("播放死亡动画的 Animator；留空时自动从子对象查找。")]
    [SerializeField] private Animator monsterAnimator;
    [Tooltip("Animator 中死亡状态的名字。")]
    [SerializeField] private string dieStateName = "Die";

    [Header("怪物信息UI引用")]
    [Tooltip("引用 MonsterInfoCanvas；生命值归零时会立即隐藏该画布。")]
    [SerializeField] private GameObject infoCanvas;

    [Header("死亡表现时间")]
    [Tooltip("Die 动画开始后，卡牌结算需要等待的死亡表现时间。")]
    [SerializeField, Min(0f)] private float animationDelay = 1.2f;
    [Tooltip("死亡表现完成后，再等待多少秒隐藏怪物对象。")]
    [SerializeField, Min(0f)] private float disappearDelay = 0.8f;

    private MonsterStats monsterStats;
    private bool isHandlingDeath;
    private bool presentationCompleted;
    private readonly Dictionary<Collider, bool> colliderEnabledBeforeDeath =
        new Dictionary<Collider, bool>();
    private bool actionManagerWasEnabledBeforeDeath;
    private bool identityWasEnabledBeforeDeath;
    private bool hasCapturedCombatState;

    public bool IsHandlingDeath => isHandlingDeath;
    public bool IsPresentationCompleted => presentationCompleted;
    public event Action<MonsterDeathController> PresentationCompleted;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        isHandlingDeath = false;
        presentationCompleted = false;

        if (infoCanvas != null &&
            monsterStats != null &&
            monsterStats.currentHp > 0)
        {
            infoCanvas.SetActive(true);
        }

        if (monsterStats != null)
        {
            monsterStats.Died += HandleMonsterDied;
        }
    }

    private void OnDisable()
    {
        if (monsterStats != null)
        {
            monsterStats.Died -= HandleMonsterDied;
        }
    }

    private void HandleMonsterDied(MonsterStats _)
    {
        if (isHandlingDeath)
        {
            return;
        }

        isHandlingDeath = true;
        HideInfoCanvasImmediately();
        StopCombatBehaviour();
        PlayDeathAnimation();
        StartCoroutine(DeathSequenceRoutine());
    }

    private void ReleaseGridOccupancy()
    {
        MonsterIdentityManager identity =
            GetComponent<MonsterIdentityManager>();
        if (identity == null)
        {
            return;
        }

        GridManager gridManager = FindFirstObjectByType<GridManager>();
        if (gridManager == null)
        {
            return;
        }

        CellManager occupiedCell =
            MonsterGridNavigation.FindMonsterCell(gridManager, identity);
        occupiedCell?.RemoveMonsterInside(identity);
    }

    private void HideInfoCanvasImmediately()
    {
        if (infoCanvas != null)
        {
            infoCanvas.SetActive(false);
        }
    }

    private void StopCombatBehaviour()
    {
        MonsterActionManager actionManager =
            GetComponent<MonsterActionManager>();
        if (actionManager != null)
        {
            actionManagerWasEnabledBeforeDeath = actionManager.enabled;
            actionManager.StopSequence();
            actionManager.enabled = false;
        }

        MonsterIdentityManager identity =
            GetComponent<MonsterIdentityManager>();
        if (identity != null)
        {
            identityWasEnabledBeforeDeath = identity.enabled;
            identity.enabled = false;
        }

        colliderEnabledBeforeDeath.Clear();
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
        {
            colliderEnabledBeforeDeath[collider] = collider.enabled;
            collider.enabled = false;
        }

        hasCapturedCombatState = true;
    }

    /// <summary>
    /// 快照回滚后撤销死亡流程造成的组件禁用，并恢复格子和表现状态。
    /// </summary>
    public void RestoreAfterSnapshot()
    {
        ResolveReferences();
        StopAllCoroutines();

        isHandlingDeath = false;
        presentationCompleted = false;

        if (monsterStats != null && monsterStats.currentHp > 0)
        {
            monsterStats.RestoreAliveState();
        }

        RestoreCombatBehaviour();
        RestoreGridOccupancy();

        if (monsterAnimator != null &&
            monsterAnimator.runtimeAnimatorController != null)
        {
            monsterAnimator.Rebind();
            monsterAnimator.Update(0f);
        }

        if (infoCanvas != null && monsterStats != null)
        {
            infoCanvas.SetActive(monsterStats.currentHp > 0);
        }

        Physics.SyncTransforms();
    }

    private void RestoreCombatBehaviour()
    {
        MonsterActionManager actionManager =
            GetComponent<MonsterActionManager>();
        if (actionManager != null &&
            hasCapturedCombatState)
        {
            actionManager.enabled = actionManagerWasEnabledBeforeDeath;
        }

        MonsterIdentityManager identity =
            GetComponent<MonsterIdentityManager>();
        if (identity != null &&
            hasCapturedCombatState)
        {
            identity.enabled = identityWasEnabledBeforeDeath;
        }

        if (hasCapturedCombatState)
        {
            foreach (KeyValuePair<Collider, bool> entry in colliderEnabledBeforeDeath)
            {
                if (entry.Key != null)
                {
                    entry.Key.enabled = entry.Value;
                }
            }
        }

        colliderEnabledBeforeDeath.Clear();
        hasCapturedCombatState = false;
    }

    private void RestoreGridOccupancy()
    {
        MonsterIdentityManager identity =
            GetComponent<MonsterIdentityManager>();
        if (identity == null || !identity.enabled)
        {
            return;
        }

        GridManager gridManager = FindFirstObjectByType<GridManager>();
        if (gridManager == null)
        {
            return;
        }

        // 先清除死亡前后的残留占用，再按快照恢复后的坐标重新登记。
        for (int x = 0; x < gridManager.width; x++)
        {
            for (int z = 0; z < gridManager.height; z++)
            {
                foreach (CellManager cell in gridManager.GetCellManagersInColumn(x, z))
                {
                    cell?.RemoveMonsterInside(identity);
                }
            }
        }

        CellManager targetCell =
            gridManager.GetClosestCellAt(identity.transform.position);
        targetCell?.AddMonsterInside(identity);
    }

    private void PlayDeathAnimation()
    {
        if (monsterAnimator == null ||
            monsterAnimator.runtimeAnimatorController == null ||
            string.IsNullOrEmpty(dieStateName))
        {
            return;
        }

        int fullStateHash = Animator.StringToHash(
            $"Base Layer.{dieStateName}");
        int shortStateHash = Animator.StringToHash(dieStateName);

        if (monsterAnimator.HasState(0, fullStateHash))
        {
            monsterAnimator.Play(fullStateHash, 0, 0f);
        }
        else if (monsterAnimator.HasState(0, shortStateHash))
        {
            monsterAnimator.Play(shortStateHash, 0, 0f);
        }
        else
        {
            Debug.LogWarning(
                $"[MonsterDeathController] Animator 中找不到 Die 状态: {dieStateName}",
                this);
            return;
        }

        monsterAnimator.Update(0f);
    }

    public IEnumerator WaitForPresentationCompleted()
    {
        while (isHandlingDeath && !presentationCompleted)
        {
            yield return null;
        }
    }

    private IEnumerator DeathSequenceRoutine()
    {
        if (animationDelay > 0f)
        {
            yield return new WaitForSeconds(animationDelay);
        }
        else
        {
            yield return null;
        }

        ReleaseGridOccupancy();
        presentationCompleted = true;
        PresentationCompleted?.Invoke(this);

        if (disappearDelay > 0f)
        {
            yield return new WaitForSeconds(disappearDelay);
        }
        else
        {
            yield return null;
        }

        gameObject.SetActive(false);
    }

    private void ResolveReferences()
    {
        if (monsterStats == null)
        {
            monsterStats = GetComponent<MonsterStats>();
        }

        if (monsterAnimator == null)
        {
            monsterAnimator = GetComponentInChildren<Animator>(true);
        }

        if (infoCanvas == null)
        {
            MonsterInfoUI infoUI =
                GetComponentInChildren<MonsterInfoUI>(true);
            if (infoUI != null)
            {
                Canvas parentCanvas =
                    infoUI.GetComponentInParent<Canvas>(true);
                infoCanvas = parentCanvas != null
                    ? parentCanvas.gameObject
                    : infoUI.gameObject;
            }
        }
    }
}
