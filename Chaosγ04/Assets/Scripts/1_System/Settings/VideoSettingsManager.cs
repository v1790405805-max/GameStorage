using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Options = GameSettingsManager.Options;

public class VideoSettingsManager : MonoBehaviour
{
    public readonly List<DisplayInfo> Displays = new();
    public readonly List<FullScreenMode> Modes = new() { FullScreenMode.Windowed, FullScreenMode.FullScreenWindow };
    public readonly List<Vector2Int> Sizes = new();
    public bool Applying { get; private set; }

    public void Refresh()
    {
        Displays.Clear();
        Screen.GetDisplayLayout(Displays);
        if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
            if (!Modes.Contains(FullScreenMode.ExclusiveFullScreen)) Modes.Add(FullScreenMode.ExclusiveFullScreen);
    }

    public void Normalize(Options o)
    {
        Refresh();
        if (!Modes.Contains(o.mode)) o.mode = FullScreenMode.FullScreenWindow;
        if (o.displayIndex < 0 || o.displayIndex >= Displays.Count) o.displayIndex = 0;
        var desktop = Displays.Count > 0 ? new Vector2Int(Displays[o.displayIndex].width,Displays[o.displayIndex].height)
            : new Vector2Int(Screen.currentResolution.width,Screen.currentResolution.height);
        if (desktop.x <= 0 || desktop.y <= 0) desktop = new Vector2Int(1920,1080);
        Sizes.Clear();
        void Add(Vector2Int size)
        {
            if (size.x <= desktop.x && size.y <= desktop.y && size.x >= 800 && size.y >= 540 && !Sizes.Contains(size))
                Sizes.Add(size);
        }
        foreach (var r in Screen.resolutions) Add(new Vector2Int(r.width,r.height));
        if (o.mode != FullScreenMode.ExclusiveFullScreen)
        {
            Add(new Vector2Int(1280,720)); Add(new Vector2Int(1600,900)); Add(new Vector2Int(1920,1080));
        }
        if (!Sizes.Contains(desktop)) Sizes.Add(desktop);
        Sizes.Sort((a,b)=> a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        if (!Sizes.Contains(new Vector2Int(o.width,o.height)))
        { o.width = desktop.x; o.height = desktop.y; }
    }

    public void Apply(Options o)
    {
        Normalize(o);
#if UNITY_STANDALONE && !UNITY_EDITOR
        StartCoroutine(SwitchWindow(o.Copy()));
#endif
    }

#if UNITY_STANDALONE && !UNITY_EDITOR
    IEnumerator SwitchWindow(Options o)
    {
        Applying = true;
        try
        {
            if (Displays.Count > 0 && !Screen.mainWindowDisplayInfo.Equals(Displays[o.displayIndex]))
            {
                if (Screen.fullScreenMode != FullScreenMode.Windowed)
                {
                    Screen.fullScreenMode = FullScreenMode.Windowed;
                    yield return null;
                }
                Refresh();
                if (o.displayIndex >= Displays.Count) o.displayIndex = 0;
                if (Displays.Count > 0)
                {
                    var display = Displays[o.displayIndex];
                    yield return Screen.MoveMainWindowTo(display, Vector2Int.zero);
                }
            }
            Normalize(o);
            Screen.SetResolution(o.width,o.height,o.mode);
            yield return null;
        }
        finally { Applying = false; }
    }
#endif
}
