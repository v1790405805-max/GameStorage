using System;
using System.IO;
using UnityEngine;

[DefaultExecutionOrder(-500)]
[RequireComponent(typeof(VideoSettingsManager),typeof(KeyBindingManager))]
public class GameSettingsManager : MonoBehaviour
{
    [Serializable]
    public class Options
    {
        public string language = "简体中文";
        public bool confirmEndTurn = true;
        public FullScreenMode mode = FullScreenMode.FullScreenWindow;
        public int displayIndex, width, height;
        [Range(0,100)] public int master = 100, music = 100, effects = 100;
        [HideInInspector] public int[] bindings;
        public Options Copy()
        {
            var copy=(Options)MemberwiseClone();
            copy.bindings=(int[])bindings?.Clone();
            return copy;
        }
        public void Normalize()
        {
            language = "简体中文";
            master = Mathf.Clamp(master,0,100);
            music = Mathf.Clamp(music,0,100);
            effects = Mathf.Clamp(effects,0,100);
        }
    }

    [Header("首次启动与恢复默认设置（宽高为 0 时跟随桌面）")]
    [SerializeField] private Options defaults = new();
    public Options Defaults
    {
        get
        {
            var value=defaults.Copy();
            value.bindings=GetComponent<KeyBindingManager>().Defaults();
            return value;
        }
    }
    public Options Current { get; private set; }
    public static GameSettingsManager Instance { get; private set; }
    public VideoSettingsManager Video { get; private set; }
    static string FilePath => Path.Combine(Application.persistentDataPath, "GameSettings.json");

    // Keep the closing click from leaking into gameplay later in the same frame.
    static int lastClose = -1;
    public static bool InputBlocked => LoadingManager.IsLoading || SettingsUIManager.IsOpen || EquipManager.IsOpen || EndTurnConfirmUI.IsOpen || lastClose == Time.frameCount;
    public static void ConsumeClose() => lastClose = Time.frameCount;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
        Video = GetComponent<VideoSettingsManager>();
        Current = Defaults;
        try
        {
            if (File.Exists(FilePath))
                JsonUtility.FromJsonOverwrite(File.ReadAllText(FilePath),Current);
        }
        catch (Exception e)
        {
            Current = Defaults;
            Debug.LogWarning("设置读取失败，使用默认设置。"+e.Message);
        }
        Current.bindings=KeyBindingManager.Normalize(Current.bindings,Defaults.bindings);
        Current.Normalize();
        Video.Apply(Current);
    }

    public bool Apply(Options draft)
    {
        var value = draft.Copy();
        value.bindings=KeyBindingManager.Normalize(value.bindings,Defaults.bindings);
        value.Normalize();
        Video.Normalize(value);
        try
        {
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp,JsonUtility.ToJson(value,true));
            if (File.Exists(FilePath)) File.Replace(temp,FilePath,null);
            else File.Move(temp,FilePath);
        }
        catch (Exception e)
        {
            Debug.LogError("保存游戏设置失败。"+e.Message);
            return false;
        }
        if (Current.mode != value.mode || Current.displayIndex != value.displayIndex ||
            Current.width != value.width || Current.height != value.height)
            Video.Apply(value);
        Current = value;
        return true;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }
}
