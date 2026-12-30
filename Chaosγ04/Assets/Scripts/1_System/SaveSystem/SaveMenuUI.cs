using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class SaveMenuUI : MonoBehaviour
{
    [Serializable]
    sealed class Slot
    {
        public Button select, delete;
        public GameObject occupied, empty, plusStroke;
        public Image portrait;
        public TextMeshProUGUI title, detail, stats, timestamp;
        [NonSerialized] public SaveFileService file;
    }

    [Serializable]
    sealed class Dialog
    {
        public RectTransform window;
        public TextMeshProUGUI question, warning;
        public Button cancel, confirm;
    }

    [SerializeField] private RectTransform panel;
    [SerializeField] private TextMeshProUGUI heading, hint;
    [SerializeField] private Slot[] slots;
    [SerializeField] private Button back;
    [SerializeField] private Dialog overwrite, delete;

    GameObject menu;
    Slot target;
    Dialog prompt;
    bool creating;
    GameObject previousFocus;

    internal void Initialize(GameObject menuContainer)
    {
        menu = menuContainer;
        menu.SetActive(true);
        gameObject.SetActive(false);
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            slot.file = new SaveFileService(i + 1);
            slot.select.onClick.AddListener(() => Choose(slot));
            slot.delete.onClick.AddListener(() => Ask(slot, delete));
        }
        back.onClick.AddListener(Back);
        foreach (var dialog in new[] { overwrite, delete })
        {
            dialog.cancel.onClick.AddListener(Back);
            dialog.confirm.onClick.AddListener(Confirm);
        }
    }

    internal void Open(bool newGame)
    {
        if (gameObject.activeSelf || SaveManager.Active) return;
        creating = newGame;
        previousFocus = EventSystem.current?.currentSelectedGameObject;

        // 焦点切换和悬停不改变返回按钮的底色，仅保留按下反馈。
        var colors = back.colors;
        colors.highlightedColor = colors.selectedColor = colors.normalColor;
        back.colors = colors;

        menu.SetActive(false);
        overwrite.window.gameObject.SetActive(false);
        delete.window.gameObject.SetActive(false);
        panel.gameObject.SetActive(true);
        gameObject.SetActive(true);
        heading.text = newGame ? "选择存档位置" : "继续游戏";
        Refresh();
        Focus(back);
    }

    void Update()
    {
        if (LoadingManager.IsLoading) return;
#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            Back();
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape)) Back();
#endif
    }

    void Refresh()
    {
        bool playable = false;
        foreach (var slot in slots)
        {
            var data = SaveManager.ReadSlot(slot.file);
            bool exists = slot.file.Exists;
            bool abandoned = data?.abandoned == true;
            playable |= data != null && !abandoned;
            slot.delete.gameObject.SetActive(exists);
            slot.select.interactable = !abandoned && (creating || data != null);
            slot.occupied.SetActive(exists);
            slot.empty.SetActive(!exists);
            slot.portrait.gameObject.SetActive(data != null && !abandoned);
            slot.plusStroke.SetActive(creating);
            slot.title.text = abandoned ? "已放弃" : data != null ? Location(data) : exists ? "存档无法读取" : "空存档位";
            slot.detail.text = abandoned ? "本次游戏已结束" : data != null ? Stage(data) :
                exists ? "文件损坏或版本不兼容" : creating ? "点击开始新游戏" : "暂无游戏进度";
            slot.stats.text = data != null && !abandoned ? Stats(data) : "";
            slot.timestamp.text = data != null ? Timestamp(data, slot.file.Recovered) : "";
        }
        hint.text = creating ? "选择一个存档位开始新游戏" : playable ? "选择要继续的存档" : "暂无可继续的存档";
    }

    static string Stage(SaveData d) => d.stage switch
    {
        SaveStage.Battle => $"战斗 · 第 {d.battle.roundCount} 回合",
        SaveStage.Shop => "商店",
        SaveStage.Event => "事件",
        SaveStage.Reward => "选择奖励",
        SaveStage.Map => "大地图",
        _ => d.run.hasMap ? "进入关卡" : "教学关"
    };

    static string Location(SaveData d)
    {
        int floor = d.run.floor + (d.stage == SaveStage.Map ? 1 : 2);
        string level = floor > 0 ? $" · 第 {floor} 层" : "";
        return $"第 {d.run.chapter + 1} 章{level}";
    }

    static string Stats(SaveData d)
    {
        int hp = d.stage == SaveStage.Battle ? d.battle.hp : d.run.hp;
        return $"生命 {hp}/{d.run.maxHP}    货币 {d.run.currency}";
    }

    static string Timestamp(SaveData d, bool backup)
    {
        string time = DateTimeOffset.TryParse(d.savedUtc, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var utc) ? utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "";
        return time + (backup ? "    备份" : "");
    }

    void Choose(Slot slot)
    {
        if (!slot.select.interactable || prompt != null || SaveManager.Active) return;
        if (creating && slot.file.Exists) Ask(slot, overwrite);
        else Enter(slot, false);
    }

    void Enter(Slot slot, bool overwrite)
    {
        if (creating ? SaveManager.Begin(slot.file, overwrite) : SaveManager.Continue(slot.file)) return;
        Refresh();
        hint.text = creating ? "无法写入存档，请重试" : "无法读取存档，请重新选择";
    }

    void Ask(Slot slot, Dialog dialog)
    {
        if (prompt != null || SaveManager.Active) return;
        prompt = dialog;
        target = slot;
        string verb = dialog == delete ? "删除" : "覆盖";
        dialog.question.text = $"是否{verb}存档 {slot.file.Slot:00}？";
        dialog.warning.text = slot.title.text + "   " + slot.detail.text + "\n" + (dialog == delete
            ? "该位置的进度和备份将永久删除。" : "开始新游戏后，该位置的原有进度将被替换。");
        panel.gameObject.SetActive(false);
        dialog.window.gameObject.SetActive(true);
        Focus(dialog.cancel);
    }

    void Confirm()
    {
        if (target == null || SaveManager.Active) return;
        var slot = target;
        bool deleting = prompt == delete;
        Back();
        if (!deleting)
        {
            Enter(slot, true);
            return;
        }

        bool deleted = SaveManager.Delete(slot.file);
        Refresh();
        hint.text = deleted ? $"存档位 {slot.file.Slot:00} 已清空" : "删除失败，请重试";
        Focus(back);
    }

    void Back()
    {
        if (prompt != null)
        {
            var origin = prompt == delete ? target.delete : target.select;
            prompt.window.gameObject.SetActive(false);
            target = null;
            prompt = null;
            panel.gameObject.SetActive(true);
            Focus(origin);
            return;
        }
        gameObject.SetActive(false);
        menu.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(previousFocus);
    }

    static void Focus(Button button) => EventSystem.current?.SetSelectedGameObject(button.gameObject);
}
