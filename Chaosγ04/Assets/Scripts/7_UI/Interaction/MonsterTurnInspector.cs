using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 怪物回合相机导演。
/// 怪物回合期间聚焦到正在执行 Action 的怪物；玩家回合开始时由 BattleCameraController 聚焦玩家所在地格。
/// </summary>
[DisallowMultipleComponent]
public class MonsterTurnInspector : MonoBehaviour
{
    [Header("怪物回合相机")]
    [Tooltip("相机持续跟随怪物时的平滑时间（秒）。数值越小，相机越紧跟怪物。")]
    [SerializeField, Min(0.01f)] private float followSmoothTime = 0.15f;

    // 当前怪物回合中已订阅的 ActionManager，防止重复添加事件。
    private readonly List<MonsterActionManager> subscribedManagers =
        new List<MonsterActionManager>();

    // 记录上一次扫描时处于激活状态的怪物，用于识别本回合中新生成或重新激活的怪物。
    private readonly HashSet<MonsterActionManager> knownActiveManagers =
        new HashSet<MonsterActionManager>();
    private readonly HashSet<MonsterActionManager> activeManagersThisScan =
        new HashSet<MonsterActionManager>();

    // 当前怪物回合使用的相机与跟随状态。
    private Camera mainCamera;
    private Vector3 focusOffset;
    private Vector3 followVelocity;
    private Transform currentFocusTarget;
    private bool isTrackingMonsterTurn;

    private void Start()
    {
        mainCamera = MainCameraAppoint.Current;
        if (mainCamera == null)
        {
            Debug.LogError("[MonsterTurnInspector] 未找到主相机（场景中名为 \"Main Camera\" 的相机），无法执行怪物 Action 聚焦。");
        }

        if (TurnManager.Instance == null)
        {
            Debug.LogError("[MonsterTurnInspector] 未找到 TurnManager，无法监听怪物回合。");
            return;
        }

        // 提前订阅全场怪物，避免 TurnManager 已经启动第一个 Action 后才开始监听。
        SyncMonsterRoster(false);
    }

    private void OnDestroy()
    {
        ClearMonsterSubscriptions();
        knownActiveManagers.Clear();
        activeManagersThisScan.Clear();
    }

    private void Update()
    {
        TurnManager turnManager = TurnManager.Instance;
        if (turnManager == null)
        {
            return;
        }

        bool isMonsterCameraPhase = IsMonsterCameraPhase(turnManager);

        if (!isTrackingMonsterTurn &&
            isMonsterCameraPhase)
        {
            BeginMonsterTurn();
        }
        else if (isTrackingMonsterTurn &&
                 !isMonsterCameraPhase)
        {
            EndMonsterTurn();
        }

        if (isTrackingMonsterTurn)
        {
            // 每帧检查新生成的怪物；部署中的增援仍会记录，但不会抢占镜头。
            SyncMonsterRoster(true);
        }
    }

    private void BeginMonsterTurn()
    {
        if (isTrackingMonsterTurn)
        {
            return;
        }

        if (mainCamera == null)
        {
            mainCamera = MainCameraAppoint.Current;
        }

        if (mainCamera == null)
        {
            Debug.LogError("[MonsterTurnInspector] 没有可用的主相机，怪物回合聚焦已跳过。");
            return;
        }

        focusOffset = CalculateFocusOffset(mainCamera);
        followVelocity = Vector3.zero;
        currentFocusTarget = null;
        isTrackingMonsterTurn = true;

        // 先记录怪物回合开始时的已有怪物，避免把它们的首次扫描误判为新生成。
        SyncMonsterRoster(false);
    }

    private void EndMonsterTurn()
    {
        if (!isTrackingMonsterTurn)
        {
            return;
        }

        currentFocusTarget = null;
        followVelocity = Vector3.zero;

        isTrackingMonsterTurn = false;
        BattleCameraController.Instance?.FocusOnPlayerCell();
    }

    private void HandleActionStarted(MonsterActionBase action)
    {
        // 警戒检测也要聚焦。后续巡逻或攻击仍跟随同一目标，不重复切镜。
        if (action == null || IsCounterCameraLocked())
        {
            return;
        }

        // 兼容第一个 Action 在 Update 察觉敌方回合之前启动的情况。
        if (!isTrackingMonsterTurn &&
            TurnManager.Instance != null &&
            IsMonsterCameraPhase(TurnManager.Instance))
        {
            BeginMonsterTurn();
        }

        if (!isTrackingMonsterTurn || mainCamera == null)
        {
            return;
        }

        Transform focusTarget = ResolveFocusTarget(action);
        if (focusTarget == null)
        {
            return;
        }

        // Action 开始后立即切换到对应怪物。
        SwitchFocusTarget(focusTarget);

        SyncMonsterRoster(false);
    }

    private void HandleActionFinished(MonsterActionBase action)
    {
        // 怪物可能在 Action 执行期间被召唤出来，结束时刷新一次即可纳入后续行动。
        SyncMonsterRoster(false);
    }

    private void LateUpdate()
    {
        if (!isTrackingMonsterTurn)
        {
            return;
        }

        if (!IsMonsterCameraPhase(TurnManager.Instance))
        {
            EndMonsterTurn();
            return;
        }

        if (mainCamera == null)
        {
            return;
        }

        if (IsCounterCameraLocked())
        {
            followVelocity = Vector3.zero;
            return;
        }

        FollowCurrentTarget();
    }

    private void SwitchFocusTarget(Transform focusTarget)
    {
        if (focusTarget == currentFocusTarget)
        {
            return;
        }

        currentFocusTarget = focusTarget;
        followVelocity = Vector3.zero;
    }

    private void FollowCurrentTarget()
    {
        if (currentFocusTarget == null)
        {
            return;
        }

        Vector3 targetCameraPosition =
            ResolveFocusPoint(currentFocusTarget) + focusOffset;

        mainCamera.transform.position = Vector3.SmoothDamp(
            mainCamera.transform.position,
            targetCameraPosition,
            ref followVelocity,
            followSmoothTime);
    }

    private static Vector3 ResolveFocusPoint(Transform focusTarget)
    {
        // 与 BattleCameraController 的聚焦规则保持一致：优先使用目标及其子物体上的第一个 Collider。
        Collider targetCollider = focusTarget.GetComponentInChildren<Collider>();

        return targetCollider != null
            ? targetCollider.bounds.center
            : focusTarget.position;
    }

    private Transform ResolveFocusTarget(MonsterActionBase action)
    {
        MonsterActionManager actionManager = action.GetComponentInParent<MonsterActionManager>();
        Transform managerFocusTarget = ResolveFocusTarget(actionManager);
        if (managerFocusTarget != null)
        {
            return managerFocusTarget;
        }

        MonsterIdentityManager actionIdentity =
            action.GetComponentInParent<MonsterIdentityManager>();

        return actionIdentity != null ? actionIdentity.transform : action.transform;
    }

    private static Transform ResolveFocusTarget(MonsterActionManager actionManager)
    {
        if (actionManager == null)
        {
            return null;
        }

        MonsterIdentityManager identity =
            actionManager.GetComponentInParent<MonsterIdentityManager>();

        return identity != null ? identity.transform : actionManager.transform;
    }

    private void SyncMonsterRoster(bool focusNewMonsters)
    {
        MonsterActionManager[] managers = FindObjectsByType<MonsterActionManager>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        activeManagersThisScan.Clear();

        foreach (MonsterActionManager manager in managers)
        {
            if (manager == null)
            {
                continue;
            }

            if (!subscribedManagers.Contains(manager))
            {
                manager.OnActionStarted += HandleActionStarted;
                manager.OnActionFinished += HandleActionFinished;
                subscribedManagers.Add(manager);
            }

            if (!manager.isActiveAndEnabled)
            {
                continue;
            }

            activeManagersThisScan.Add(manager);

            if (focusNewMonsters &&
                isTrackingMonsterTurn &&
                !knownActiveManagers.Contains(manager))
            {
                FocusNewlySpawnedMonster(manager);
            }
        }

        knownActiveManagers.Clear();
        knownActiveManagers.UnionWith(activeManagersThisScan);
    }

    private void FocusNewlySpawnedMonster(MonsterActionManager actionManager)
    {
        if (actionManager == null ||
            actionManager.IsEnemyBehaviourRegistrationDeferred ||
            IsCounterCameraLocked() ||
            !isTrackingMonsterTurn ||
            mainCamera == null)
        {
            return;
        }

        Transform focusTarget = ResolveFocusTarget(actionManager);
        if (focusTarget == null)
        {
            return;
        }

        // 已完成部署的新怪物会立即聚焦；批量部署中的对象由上方条件跳过。
        SwitchFocusTarget(focusTarget);
    }

    private void ClearMonsterSubscriptions()
    {
        foreach (MonsterActionManager manager in subscribedManagers)
        {
            if (manager == null)
            {
                continue;
            }

            manager.OnActionStarted -= HandleActionStarted;
            manager.OnActionFinished -= HandleActionFinished;
        }

        subscribedManagers.Clear();
    }

    private static Vector3 CalculateFocusOffset(Camera camera)
    {
        // 沿用 BattleCameraController 的屏幕中心偏移方式，保证聚焦点在画面中心。
        Ray centerRay = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

        if (groundPlane.Raycast(centerRay, out float enter))
        {
            Vector3 screenCenterGroundPosition = centerRay.GetPoint(enter);
            return camera.transform.position - screenCenterGroundPosition;
        }

        return -camera.transform.forward * Mathf.Max(10f, camera.nearClipPlane + 1f);
    }

    private static bool IsCounterCameraLocked()
    {
        CounterTimeManager counterTimeManager = CounterTimeManager.Instance;
        return counterTimeManager != null && counterTimeManager.IsCounterStageActive;
    }

    private static bool IsMonsterCameraPhase(TurnManager turnManager)
    {
        return turnManager != null &&
               turnManager.IsEnemyTurn &&
               (turnManager.CurrentPhase == TurnPhase.EnemyAction ||
                turnManager.CurrentPhase == TurnPhase.Counter);
    }

}
