using System.Collections.Generic;
using UnityEngine;

/// <summary>仅在本场战斗内仲裁时间。每个来源拥有一个请求，重复申请只更新原请求。</summary>
[DefaultExecutionOrder(-950), DisallowMultipleComponent]
public sealed class BattleTimeController : MonoBehaviour
{
    public static BattleTimeController Instance { get; private set; }

    [Header("基础时间设置")]
    [Tooltip("没有时间请求时的世界时间倍率。1 为正常速度，暂停请通过请求设置为 0。")]
    [SerializeField, Range(.01f, 4f)] private float defaultTimeScale = 1f;

    private readonly Dictionary<Object, (float scale, int priority)> requests = new();
    private readonly List<Object> expired = new();
    private float previousScale;

    public float CurrentTimeScale => Time.timeScale;
    public bool IsPaused => CurrentTimeScale <= 0f;
    public int ActiveRequestCount => requests.Count;

    private void OnEnable()
    {
        if (Instance && Instance != this)
        {
            Debug.LogWarning("战斗中已有时间控制器，已禁用重复组件。", this);
            enabled = false;
            return;
        }
        Instance = this;
        previousScale = Time.timeScale;
        Apply();
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        requests.Clear();
        Time.timeScale = previousScale;
        Instance = null;
    }

    /// <summary>暂停优先于变速。其他请求先比较优先级，同级取较慢的倍率。</summary>
    public void Request(Object owner, float scale, int priority = 0)
    {
        if (Instance != this || !owner || !float.IsFinite(scale)) return;
        scale = Mathf.Clamp(scale, 0f, 100f);
        if (requests.TryGetValue(owner, out var old) && old.scale == scale && old.priority == priority)
            return;
        requests[owner] = (scale, priority);
        Apply();
    }

    public void Release(Object owner)
    {
        if (Instance == this && !ReferenceEquals(owner, null) && requests.Remove(owner)) Apply();
    }

    public float ScaleWithout(Object owner)
    {
        float result = defaultTimeScale;
        int priority = int.MinValue;
        foreach (var pair in requests)
        {
            if (pair.Key == owner) continue;
            var request = pair.Value;
            if (request.scale == 0f) return 0f;
            if (request.priority < priority) continue;
            result = request.priority == priority ? Mathf.Min(result, request.scale) : request.scale;
            priority = request.priority;
        }
        return result;
    }

    private void Apply() => Time.timeScale = ScaleWithout(null);

    private void Update()
    {
        // 即使游戏暂停，失活或销毁的来源也不能把下一帧锁死。
        if (requests.Count == 0) return;
        foreach (var owner in requests.Keys)
            if (!owner || owner is Behaviour b && !b.isActiveAndEnabled ||
                owner is GameObject go && !go.activeInHierarchy) expired.Add(owner);
        if (expired.Count == 0) return;
        foreach (var owner in expired) requests.Remove(owner);
        expired.Clear();
        Apply();
    }

#if UNITY_EDITOR
    [UnityEditor.CustomEditor(typeof(BattleTimeController))]
    private sealed class Inspector : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            var clock = (BattleTimeController)target;
            if (DrawDefaultInspector() && Application.isPlaying && clock == Instance) clock.Apply();
            if (!Application.isPlaying) return;
            UnityEditor.EditorGUILayout.Space();
            UnityEditor.EditorGUILayout.LabelField("实时运行状态（只读）", UnityEditor.EditorStyles.boldLabel);
            UnityEditor.EditorGUILayout.LabelField("当前时间倍率", clock.CurrentTimeScale.ToString("0.####"));
            UnityEditor.EditorGUILayout.LabelField("是否暂停", clock.IsPaused ? "是" : "否");
            UnityEditor.EditorGUILayout.LabelField("当前请求数量", clock.ActiveRequestCount.ToString());
            foreach (var pair in clock.requests)
            {
                if (!pair.Key) continue;
                using (new UnityEditor.EditorGUI.DisabledScope(true))
                    UnityEditor.EditorGUILayout.ObjectField("请求来源", pair.Key, typeof(Object), true);
                UnityEditor.EditorGUILayout.LabelField("倍率 / 优先级", $"{pair.Value.scale:0.####} / {pair.Value.priority}");
            }
        }
    }
#endif
}
