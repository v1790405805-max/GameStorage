using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections.Generic;
using Options = GameSettingsManager.Options;

public class SettingsUIManager : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public GameObject panel;
    public Button extraEntry;
    public bool alwaysShowEntry;
    public Button[] tabs;
    public GameObject[] pages;
    public Toggle confirmEndTurn;
    public TMP_Dropdown language, mode, display, resolution;
    public Slider[] volumes;
    public TMP_Text[] percentages;
    public Button close, cancel, apply, reset;
    public TMP_Text status;
    Options draft;
    int page;
    float previousScale;
    bool showing;
    GameSettingsManager Manager => GameSettingsManager.Instance;
    VideoSettingsManager Video => Manager.Video;

    [Header("键位设置")]
    public Button[] bindingButtons;
    public TMP_Text[] bindingLabels;
    public TMP_Text bindingHint;
    public ScrollRect bindingScroll;
    [Header("当前场景快捷入口")]
    public Button drawButton, discardButton, endTurnButton;
    public static bool ViewerOpen =>
        (CardPileViewerUI.Instance && CardPileViewerUI.Instance.IsOpen) ||
        (GlobalDeckViewerUI.Instance && GlobalDeckViewerUI.Instance.IsOpen);
    public static bool Recording { get; private set; }
    int recordingIndex=-1;

    void RefreshKeys()
    {
        for(int i=0;i<bindingLabels.Length;i++)
        {
            bindingLabels[i].text=i==recordingIndex ? "请按键…" : KeyBindingManager.Display(draft.bindings[i]);
            bindingButtons[i].image.color=i==recordingIndex ? new Color(.04f,.49f,.54f) : new Color(.08f,.22f,.27f);
        }
    }

    void Record(int index)
    {
        recordingIndex=index;
        Recording=index>=0;
        bindingHint.text=Recording ? "按下新键，Esc 取消" : "";
        EventSystem.current?.SetSelectedGameObject(null);
        RefreshKeys();
    }

    void ReadBinding()
    {
        var keyboard=Keyboard.current;
        if(keyboard?.escapeKey.wasPressedThisFrame==true) { Record(-1); return; }
        int code=0;
        if(Mouse.current?.middleButton.wasPressedThisFrame==true) code=-1;
        else if(keyboard!=null)
            foreach(var key in keyboard.allKeys)
                if(key.wasPressedThisFrame) { code=(int)key.keyCode; break; }
        if(code==0) return;
        if(code==(int)Key.Space) { bindingHint.text="空格键已用于切换战斗视角"; return; }
        int owner=System.Array.IndexOf(draft.bindings,code);
        if(owner>=0 && owner!=recordingIndex)
        {
            bindingHint.text="该按键已用于「"+KeyBindingManager.Labels[owner]+"」";
            return;
        }
        draft.bindings[recordingIndex]=code;
        Record(-1);
    }

    static void Click(Button button)
    {
        if(button && button.isActiveAndEnabled && button.IsInteractable())
            button.onClick.Invoke();
    }

    void HandleShortcuts()
    {
        if(GameSettingsManager.InputBlocked || KeyBindingManager.EditingText || Time.timeScale<=0) return;
        var deck=GlobalDeckViewerUI.Instance;
        var pile=CardPileViewerUI.Instance;
        if(deck && deck.IsOpen)
        {
            if(KeyBindingManager.Pressed(GameAction.Deck)) deck.CloseViewer();
            return;
        }
        if(pile && pile.IsOpen)
        {
            if(KeyBindingManager.Pressed(pile.ShowingDrawPile ? GameAction.DrawPile : GameAction.DiscardPile))
                pile.HidePile();
            return;
        }
        if(KeyBindingManager.BattleEnded) return;
        if(KeyBindingManager.Pressed(GameAction.DrawPile)) Click(drawButton);
        else if(KeyBindingManager.Pressed(GameAction.DiscardPile)) Click(discardButton);
        else if(KeyBindingManager.Pressed(GameAction.Deck) && deck) Click(deck.OpenButton);
        else if(KeyBindingManager.Pressed(GameAction.EndTurn)) Click(endTurnButton);
        // ViewMap is reserved until the in-game route preview is available.
    }

    void Awake()
    {
        for(int i=0;i<bindingButtons.Length;i++)
        {
            int index=i;
            bindingButtons[i].onClick.AddListener(()=>Record(index));
        }
        panel.SetActive(false);
        extraEntry.onClick.AddListener(Open);
        extraEntry.gameObject.SetActive(alwaysShowEntry);
        for (int i=0; i<pages.Length; i++)
        {
            int index=i;
            tabs[i].onClick.AddListener(()=>SelectPage(index));
        }
        for (int i=0; i<volumes.Length; i++)
        {
            int index=i;
            volumes[i].onValueChanged.AddListener(v=>percentages[index].text=$"{v:0}%");
        }
        confirmEndTurn.onValueChanged.AddListener(v=>draft.confirmEndTurn=v);
        mode.onValueChanged.AddListener(i=>{ draft.mode=Video.Modes[i]; RefreshVideo(); });
        display.onValueChanged.AddListener(i=>{ draft.displayIndex=i; RefreshVideo(); });
        resolution.onValueChanged.AddListener(i=>{ draft.width=Video.Sizes[i].x; draft.height=Video.Sizes[i].y; });
        cancel.onClick.AddListener(Close);
        close.onClick.AddListener(Close);
        apply.onClick.AddListener(Apply);
        reset.onClick.AddListener(ResetPage);
    }

    public void Open()
    {
        if (GameSettingsManager.InputBlocked || Manager == null) return;
        draft=Manager.Current.Copy();
        previousScale=Time.timeScale;
        Time.timeScale=0;
        showing=IsOpen=true;
        panel.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(null);
        status.text="";
        confirmEndTurn.SetIsOnWithoutNotify(draft.confirmEndTurn);
        RefreshVideo();
        RefreshAudio(draft);
        SelectPage(0);
        bindingScroll.StopMovement();
        bindingScroll.verticalNormalizedPosition=1f;
    }

    void SelectPage(int index)
    {
        if(Recording) Record(-1);
        page=index;
        if(index==3)
        {
            RefreshKeys();
            bindingHint.text="";
        }
        for(int i=0;i<pages.Length;i++)
        {
            pages[i].SetActive(i==index);
            tabs[i].image.color=i==index ? new Color(.04f,.49f,.54f) : new Color(.06f,.15f,.19f);
        }
    }

    static void Fill(TMP_Dropdown control,List<string> items,int value)
    {
        control.ClearOptions();
        control.AddOptions(items);
        control.SetValueWithoutNotify(value);
        control.RefreshShownValue();
        control.interactable=items.Count>0;
    }

    void RefreshVideo()
    {
        Video.Normalize(draft);
        Fill(mode,Video.Modes.ConvertAll(m=>m==FullScreenMode.Windowed?"窗口模式":
            m==FullScreenMode.FullScreenWindow?"无边框全屏":"独占全屏"),Video.Modes.IndexOf(draft.mode));
        var labels=new List<string>();
        for(int i=0;i<Video.Displays.Count;i++)
        {
            var d=Video.Displays[i];
            labels.Add($"显示器 {i+1}    {d.width} × {d.height}");
        }
        if(labels.Count==0) labels.Add("主显示器");
        Fill(display,labels,draft.displayIndex);
        Fill(resolution,Video.Sizes.ConvertAll(s=>$"{s.x} × {s.y}"),Video.Sizes.IndexOf(new Vector2Int(draft.width,draft.height)));
    }

    void RefreshAudio(Options value)
    {
        int[] values={value.master,value.music,value.effects};
        for(int i=0;i<values.Length;i++)
        {
            volumes[i].SetValueWithoutNotify(values[i]);
            percentages[i].text=values[i]+"%";
        }
    }

    void ResetPage()
    {
        var defaults=Manager.Defaults;
        if(page==0) confirmEndTurn.isOn=defaults.confirmEndTurn;
        if(page==1)
        {
            draft.mode=defaults.mode; draft.displayIndex=defaults.displayIndex;
            draft.width=defaults.width; draft.height=defaults.height;
            RefreshVideo();
        }
        if(page==2) RefreshAudio(defaults);
        if(page==3)
        {
            draft.bindings=defaults.bindings;
            Record(-1);
        }
    }

    void Apply()
    {
        if(!showing || Video.Applying) return;
        draft.master=(int)volumes[0].value;
        draft.music=(int)volumes[1].value;
        draft.effects=(int)volumes[2].value;
        if(Manager.Apply(draft)) Close();
        else status.text="无法保存，请检查文件权限";
    }

    public void Close()
    {
        if(!showing) return;
        if(Recording) Record(-1);
        showing=IsOpen=false;
        GameSettingsManager.ConsumeClose();
        Time.timeScale=previousScale;
        panel.SetActive(false);
    }

    void Update()
    {
        bool visible = !showing && !EndTurnConfirmUI.IsOpen && (alwaysShowEntry || Time.timeScale == 0);
        if (extraEntry.gameObject.activeSelf != visible) extraEntry.gameObject.SetActive(visible);
        if(!showing) { HandleShortcuts(); return; }
        if(Recording) { ReadBinding(); return; }
        apply.interactable=!Video.Applying;
        if(Keyboard.current?.escapeKey.wasPressedThisFrame==true &&
            !language.IsExpanded && !mode.IsExpanded && !display.IsExpanded && !resolution.IsExpanded) Close();
    }

    void OnDisable()
    {
        Close();
    }
}
