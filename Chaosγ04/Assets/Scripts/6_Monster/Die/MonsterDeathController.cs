using System.Collections;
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

    [Header("消失等待时间")]
    [Tooltip("Die 动画开始后，等待多少秒再隐藏整个怪物对象。")]
    [SerializeField, Min(0f)] private float disappearDelay = 2f;

    private MonsterStats monsterStats;
    private bool isHandlingDeath;

    public bool IsHandlingDeath => isHandlingDeath;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        isHandlingDeath = false;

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
        ReleaseGridOccupancy();
        HideInfoCanvasImmediately();
        StopCombatBehaviour();
        PlayDeathAnimation();
        StartCoroutine(HideAfterDelayRoutine());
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
            actionManager.StopSequence();
            actionManager.enabled = false;
        }

        MonsterIdentityManager identity =
            GetComponent<MonsterIdentityManager>();
        if (identity != null)
        {
            identity.enabled = false;
        }

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
        {
            collider.enabled = false;
        }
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

    private IEnumerator HideAfterDelayRoutine()
    {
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
