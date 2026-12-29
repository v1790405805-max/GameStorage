using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 地图节点的类型枚举
/// </summary>
[System.Serializable]
public enum MapNodeType
{
    [InspectorName("普通战斗")] MinorEnemy,  // 普通小怪
    [InspectorName("精英战斗")] EliteEnemy,  // 精英怪
    [InspectorName("商店")] Shop,        // 商店
    [InspectorName("事件")] Event,       // 随机事件
    Boss         // 关底 Boss
}

/// <summary>
/// 纯数据类：描述地图上的一个节点（图纸上的一个点）
/// </summary>
[System.Serializable]
public class MapNodeData
{
    public int floor;
    public int index;
    public string targetSceneName;
    public string Id => $"Node_F{floor}_I{index}";
    public MapNodeType nodeType;
    public List<Vector2Int> outgoingPaths;

    public MapNodeData(int f, int i)
    {
        floor = f;
        index = i;
        outgoingPaths = new List<Vector2Int>();
        nodeType = MapNodeType.MinorEnemy;
    }
}

/// <summary>
/// 单层的节点列表。
/// </summary>
[System.Serializable]
public class MapFloorData
{
    public List<MapNodeData> nodesInFloor = new List<MapNodeData>();
}

/// <summary>
/// 本局生成的节点和连线，由 RunDataManager 跨场景保存。
/// </summary>
[System.Serializable]
public class GeneratedMap
{
    public string chapterName;
    public bool isFinalChapter;
    public List<MapFloorData> floors = new();
}

/// <summary>
/// 地图生成器核心引擎
/// </summary>
public class MapGenerator : MonoBehaviour
{
    // The menu enters this scene before the map scene exists.
    public const string TutorialScene = "2_Battle_Scene_Map001";

    [System.Serializable]
    public class Chapter
    {
        [System.Serializable]
        public class FixedFloor
        {
            [Min(1), InspectorName("层数（从 1 开始）")] public int floor = 1;
            [InspectorName("节点类型")] public MapNodeType type = MapNodeType.Event;
            [Tooltip("留空从对应池抽取。指定场景为整局独占，不能再加入场景池。")]
            [InspectorName("专属场景")] public string sceneName;
        }

        [InspectorName("章节名")] public string chapterName;
        [Min(2), InspectorName("总层数（含尾层 Boss）")] public int totalFloors = 6;
        [Min(1), InspectorName("随机层最少节点")] public int minNodes = 2;
        [Min(1), InspectorName("随机层最多节点")] public int maxNodes = 3;
        [InspectorName("固定单节点层")] public List<FixedFloor> fixedFloors = new() { new FixedFloor() };

        [Header("随机场景池（缺少场景的类型不参与随机）")]
        [InspectorName("普通战斗")] public List<string> minorEnemyScenes = new();
        [InspectorName("精英战斗")] public List<string> eliteEnemyScenes = new();
        [InspectorName("商店")] public List<string> shopScenes = new();
        [InspectorName("事件")] public List<string> eventScenes = new();
        [InspectorName("Boss")] public List<string> bossScenes = new();

        public List<string> Pool(MapNodeType type) => type switch
        {
            MapNodeType.MinorEnemy => minorEnemyScenes,
            MapNodeType.EliteEnemy => eliteEnemyScenes,
            MapNodeType.Shop => shopScenes,
            MapNodeType.Event => eventScenes,
            MapNodeType.Boss => bossScenes,
            _ => throw new System.ArgumentOutOfRangeException(nameof(type))
        };
    }

    [Header("章节列表（按顺序生成，尾层自动生成 Boss）")]
    [SerializeField] private List<Chapter> chapters = new();

#if UNITY_EDITOR
    [Header("单独运行地图时的预览设置")]
    [SerializeField, Min(1), Tooltip("从 1 开始，正常流程忽略此设置")]
    private int previewChapter = 1;
    [SerializeField, Tooltip("仅第一章有效，模拟已完成教学关")]
    private bool previewFirstFloorComplete;
#endif

    public GeneratedMap currentMapData { get; private set; }

    public void EnsureMap()
    {
        var run = RunDataManager.Instance;
        if (run == null) return;
        if (run.savedMapData?.floors?.Count > 0)
        {
            currentMapData = run.savedMapData;
            return;
        }

        if (chapters == null || chapters.Count == 0)
        {
            Debug.LogError("[MapGenerator] 未配置章节", this);
            return;
        }

        int index = run.ChapterIndex;
        bool completeTutorial = run.TutorialCompleted;
#if UNITY_EDITOR
        // A chapter transition also has an empty cache. Never override its index.
        if (!SaveManager.Active && index == 0 && !completeTutorial)
        {
            index = Mathf.Clamp(previewChapter, 1, chapters.Count) - 1;
            completeTutorial = index == 0 && previewFirstFloorComplete;
        }
#endif
        if (index >= chapters.Count)
        {
            Debug.LogError($"[MapGenerator] 缺少第 {index + 1} 章", this);
            return;
        }
        var chapter = chapters[index];
        string error = ValidateChapter(chapter, index);
        if (error != null)
        {
            Debug.LogError($"[MapGenerator] {error}", this);
            return;
        }

        currentMapData = Generate(chapter, BuildPools(chapter));
        currentMapData.isFinalChapter = index == chapters.Count - 1;
        run.SetChapterMap(index, currentMapData, completeTutorial);
    }

    private static string ValidateChapter(Chapter chapter, int index)
    {
        if (chapter == null) return $"第 {index + 1} 章为空";
        if (chapter.totalFloors < 2 || chapter.minNodes < 1 || chapter.maxNodes < chapter.minNodes)
            return $"{chapter.chapterName} 层数或节点范围无效";

        var floors = new HashSet<int>();
        var scenes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var rule in chapter.fixedFloors)
        {
            if (rule.floor < 1 || rule.floor >= chapter.totalFloors || !floors.Add(rule.floor)
                || rule.type == MapNodeType.Boss)
                return $"{chapter.chapterName} 第 {rule.floor} 层配置重复或无效，Boss 仅在尾层自动生成";
            if (!string.IsNullOrWhiteSpace(rule.sceneName) && !scenes.Add(rule.sceneName.Trim()))
                return $"{chapter.chapterName} 重复使用了专属场景 {rule.sceneName}";
        }
        if (index == 0 && !chapter.fixedFloors.Exists(rule => rule.floor == 1 &&
            rule.type == MapNodeType.MinorEnemy && rule.sceneName?.Trim() == TutorialScene))
            return $"第一章首层必须是教学战斗 {TutorialScene}";
        return null;
    }

    // Filter a runtime copy. Inspector entries must survive previews and build-list changes.
    private Dictionary<MapNodeType, List<string>> BuildPools(Chapter chapter)
    {
        var exclusive = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { TutorialScene };
        foreach (var item in chapters)
        {
            if (item?.fixedFloors == null) continue;
            foreach (var rule in item.fixedFloors)
                if (!string.IsNullOrWhiteSpace(rule?.sceneName)) exclusive.Add(rule.sceneName.Trim());
        }

        var pools = new Dictionary<MapNodeType, List<string>>();
        var warned = new HashSet<string>();
        foreach (MapNodeType type in System.Enum.GetValues(typeof(MapNodeType)))
        {
            var pool = pools[type] = new List<string>();
            foreach (var entry in chapter.Pool(type))
            {
                if (string.IsNullOrWhiteSpace(entry)) continue;
                string scene = entry.Trim();
                if (exclusive.Contains(scene))
                {
                    Debug.LogWarning($"[MapGenerator] {chapter.chapterName} {type} 池已排除专属场景 {scene}", this);
                    continue;
                }
                if (Application.CanStreamedLevelBeLoaded(scene)) pool.Add(scene);
                else if (warned.Add(scene))
                    Debug.LogWarning($"[MapGenerator] {scene} 无法加载，已跳过。请检查场景名称及构建列表。", this);
            }
        }

        foreach (var rule in chapter.fixedFloors)
        {
            bool missing = string.IsNullOrWhiteSpace(rule.sceneName)
                ? pools[rule.type].Count == 0
                : !Application.CanStreamedLevelBeLoaded(rule.sceneName.Trim());
            if (missing)
                Debug.LogWarning($"[MapGenerator] {chapter.chapterName} 第 {rule.floor} 层没有可加载的场景 {rule.sceneName}，仅供预览。", this);
        }
        if (pools[MapNodeType.Boss].Count == 0)
            Debug.LogWarning($"[MapGenerator] {chapter.chapterName} Boss 池没有可加载的场景，尾层仅供预览。", this);
        return pools;
    }

    private static GeneratedMap Generate(Chapter chapter, Dictionary<MapNodeType, List<string>> pools)
    {
        var map = new GeneratedMap { chapterName = chapter.chapterName };
        bool hasRandom = pools[MapNodeType.MinorEnemy].Count + pools[MapNodeType.EliteEnemy].Count
            + pools[MapNodeType.Event].Count + pools[MapNodeType.Shop].Count > 0;
        if (!hasRandom && chapter.fixedFloors.Count < chapter.totalFloors - 1)
            Debug.LogWarning($"[MapGenerator] {chapter.chapterName} 没有可用的随机场景，随机层仅显示占位节点。");
        for (int f = 0; f < chapter.totalFloors; f++)
        {
            var floor = new MapFloorData();
            var rule = chapter.fixedFloors.Find(r => r.floor == f + 1);
            bool boss = f == chapter.totalFloors - 1;
            int count = boss || rule != null ? 1 : Random.Range(chapter.minNodes, chapter.maxNodes + 1);
            for (int i = 0; i < count; i++)
            {
                var type = boss ? MapNodeType.Boss : rule?.type ?? (hasRandom ? RandomType(pools) : MapNodeType.MinorEnemy);
                string scene = rule?.sceneName?.Trim();
                if (string.IsNullOrWhiteSpace(scene))
                {
                    var pool = pools[type];
                    scene = pool.Count == 0 ? null : pool[Random.Range(0, pool.Count)];
                }
                floor.nodesInFloor.Add(new MapNodeData(f, i) { nodeType = type, targetSceneName = scene });
            }
            map.floors.Add(floor);
        }
        GeneratePaths(map);
        return map;
    }

    private static void GeneratePaths(GeneratedMap currentMapData)
    {
        for (int f = 0; f < currentMapData.floors.Count - 1; f++)
        {
            List<MapNodeData> currentFloor = currentMapData.floors[f].nodesInFloor;
            List<MapNodeData> nextFloor = currentMapData.floors[f + 1].nodesInFloor;

            for (int nextIndex = 0; nextIndex < nextFloor.Count; nextIndex++)
            {
                int closestCurrentIndex = Mathf.Clamp(nextIndex, 0, currentFloor.Count - 1);
                currentFloor[closestCurrentIndex].outgoingPaths.Add(new Vector2Int(f + 1, nextIndex));
            }

            for (int currIndex = 0; currIndex < currentFloor.Count; currIndex++)
            {
                if (currentFloor[currIndex].outgoingPaths.Count == 0)
                {
                    int targetNextIndex = Mathf.Clamp(currIndex, 0, nextFloor.Count - 1);
                    currentFloor[currIndex].outgoingPaths.Add(new Vector2Int(f + 1, targetNextIndex));
                }
            }
        }
    }

    private static MapNodeType RandomType(Dictionary<MapNodeType, List<string>> pools)
    {
        int minor = pools[MapNodeType.MinorEnemy].Count > 0 ? 45 : 0;
        int events = pools[MapNodeType.Event].Count > 0 ? 20 : 0;
        int elite = pools[MapNodeType.EliteEnemy].Count > 0 ? 15 : 0;
        int shop = pools[MapNodeType.Shop].Count > 0 ? 20 : 0;
        int roll = Random.Range(0, minor + events + elite + shop);
        if (roll < minor) return MapNodeType.MinorEnemy;
        if (roll < minor + events) return MapNodeType.Event;
        if (roll < minor + events + elite) return MapNodeType.EliteEnemy;
        return MapNodeType.Shop;
    }
}
