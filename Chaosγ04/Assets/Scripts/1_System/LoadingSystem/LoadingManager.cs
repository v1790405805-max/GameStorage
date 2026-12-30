using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(LoadingUI))]
public sealed class LoadingManager : MonoBehaviour
{
    [System.Serializable]
    sealed class TargetRule
    {
        [HideInInspector] public string sceneName;
#if UNITY_EDITOR
        [InspectorName("目标场景"), Tooltip("拖入要前往的 .unity 场景文件。此规则仅对从本组出发场景进入该目标的路线生效。")]
        public UnityEditor.SceneAsset scene = null;
#endif
    }

    [System.Serializable]
    sealed class SceneRule
    {
        [HideInInspector] public string sceneName;
#if UNITY_EDITOR
        [InspectorName("出发场景"), Tooltip("拖入切换前玩家所在的 .unity 场景文件。留空时忽略整组规则。")]
        public UnityEditor.SceneAsset scene = null;
#endif
        [Tooltip("从本组出发场景进入列表中的目标时显示加载页。移除目标即可关闭该路线的加载页。")]
        public TargetRule[] targets = {};
    }

    [Header("Loading转场设置")]
    [Tooltip("仅配置需要显示加载页的单向路线。未配置的路线直接异步切换。")]
    [SerializeField] SceneRule[] rules = {};

#if UNITY_EDITOR
    // Player builds use the serialized names, without UnityEditor dependencies.
    void OnValidate()
    {
        foreach (var rule in rules)
        {
            rule.sceneName = rule.scene ? rule.scene.name : "";
            foreach (var target in rule.targets)
                target.sceneName = target.scene ? target.scene.name : "";
        }
    }
#endif

    bool ShouldShow(string from, string to)
    {
        foreach (var rule in rules)
        {
            if (string.IsNullOrEmpty(rule.sceneName) || rule.sceneName != from) continue;
            foreach (var target in rule.targets)
                if (target.sceneName == to) return true;
        }
        return false;
    }

    const string MainMenu = "0_MainMenu_Scene";
    static LoadingManager instance;
    LoadingUI view;
    bool returnToMenu;

    public static bool IsLoading => instance && instance.gameObject.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Prepare()
    {
        if (instance) return;
        var prefab = Resources.Load<GameObject>("UI/LoadingPanel");
        if (!prefab || !prefab.TryGetComponent<LoadingManager>(out var panel) || !prefab.GetComponent<LoadingUI>())
        {
            Debug.LogError("[Loading] 请检查 Resources/UI/LoadingPanel 预制体及其 LoadingManager、LoadingUI 组件。");
            return;
        }

        instance = Instantiate(panel);
        instance.name = prefab.name;
        instance.view = instance.GetComponent<LoadingUI>();
        instance.gameObject.SetActive(false);
        DontDestroyOnLoad(instance.gameObject);
    }

    public static bool CanLoad(string sceneName)
    {
        if (IsLoading) return false;
        if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"[Loading] 场景不可用，请检查构建列表：{sceneName}");
            return false;
        }
        if (!instance) Prepare();
        return instance != null;
    }

    public static bool Load(string sceneName)
    {
        if (!CanLoad(sceneName)) return false;
        bool show = instance.ShouldShow(SceneManager.GetActiveScene().name, sceneName);
        // Keep the transparent raycast blocker and coroutine alive on silent transitions.
        instance.GetComponent<CanvasGroup>().alpha = 0f;
        instance.view.enabled = show;
        instance.gameObject.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(null);
        instance.StartCoroutine(instance.Transition(sceneName, show));
        return true;
    }

    // A destination can reject a save in Start, before the original load finishes.
    internal static void AbortRestore()
    {
        if (IsLoading) instance.returnToMenu = true;
        else Load(MainMenu);
    }

    static AsyncOperation BeginLoad(string sceneName)
    {
        try
        {
            return SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            return null;
        }
    }

    IEnumerator Transition(string sceneName, bool show)
    {
        if (show)
        {
            view.ResetProgress();
            yield return view.Fade(true);
        }

        do
        {
            returnToMenu = false;
            var operation = BeginLoad(sceneName);
            if (operation == null)
            {
                Debug.LogError($"[Loading] 场景加载失败：{sceneName}");
                if (show) yield return view.Fade(false);
                gameObject.SetActive(false);
                yield break;
            }

            while (!operation.isDone)
            {
                if (show) view.ReportLoad(operation.progress / .9f);
                yield return null;
            }

            if (show) view.BeginInitialization();
            // Let Start, map centering and the first frame of battle restoration run.
            yield return null;
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!returnToMenu && TurnManager.Instance && !TurnManager.Instance.IsPlayerActionPhase &&
                   !(BattleConditionManager.Instance && BattleConditionManager.Instance.HasWon))
            {
                if (Time.realtimeSinceStartup >= deadline)
                {
                    Debug.LogWarning($"[Loading] 等待战斗初始化超时：{sceneName}");
                    break;
                }
                yield return null;
            }

            if (returnToMenu)
            {
                sceneName = MainMenu;
                if (show) view.ResetProgress();
            }
        } while (returnToMenu);

        if (show)
        {
            yield return view.Complete();
            yield return view.Fade(false);
        }
        gameObject.SetActive(false);
    }
}
