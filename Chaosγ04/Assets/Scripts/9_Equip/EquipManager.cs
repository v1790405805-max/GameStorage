using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>装备查看入口。当前仅显示空状态，后续在内容区接入装备列表。</summary>
[RequireComponent(typeof(Button))]
public sealed class EquipManager : MonoBehaviour
{
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Button closeButton;
    [SerializeField] private TMPro.TMP_Text equipCountText;
    [SerializeField] private Transform equipmentContent;
    [SerializeField] private GameObject emptyState;
    private int displayedCount = -1;
    private Button openButton;
    private static EquipManager active;
    public static bool IsOpen => active && active.panelRoot && active.panelRoot.activeInHierarchy;

    private void Awake()
    {
        openButton = GetComponent<Button>();
        panelRoot.SetActive(false);
        openButton.onClick.AddListener(Open);
        closeButton.onClick.AddListener(Close);
    }

    private void Update()
    {
        // 当前没有装备数据模型，使用装备列表的实际条目数。
        int count = equipmentContent ? equipmentContent.childCount : 0;
        if (displayedCount != count)
        {
            displayedCount = count;
            if (equipCountText) equipCountText.text = $"{count} EQUIPS";
            if (emptyState) emptyState.SetActive(count == 0);
        }

        bool toggle = KeyBindingManager.Pressed(GameAction.Equipment);
        if (active == this)
        {
            if (toggle || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                Close();
        }
        else if (toggle) Open();
    }

    public void Open()
    {
        if (KeyBindingManager.Blocked || !openButton.isActiveAndEnabled || !openButton.IsInteractable()) return;
        active = this;
        panelRoot.transform.SetAsLastSibling();
        panelRoot.SetActive(true);
    }

    public void Close()
    {
        if (active != this) return;
        active = null;
        if (panelRoot) panelRoot.SetActive(false);
        GameSettingsManager.ConsumeClose();
    }

    private void OnDisable() => Close();

    private void OnDestroy()
    {
        if (openButton) openButton.onClick.RemoveListener(Open);
        if (closeButton) closeButton.onClick.RemoveListener(Close);
    }
}
