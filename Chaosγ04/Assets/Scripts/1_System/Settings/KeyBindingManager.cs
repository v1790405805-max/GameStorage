using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// Serialized order. Append new configurable actions before the fixed actions.
public enum GameAction
{
    CameraDrag, CameraUp, CameraLeft, CameraDown, CameraRight,
    ViewMap, DrawPile, DiscardPile, Deck, Equipment, EndTurn,
    ToggleOverview, Interact, Cancel
}

[DefaultExecutionOrder(-300)]
public class KeyBindingManager : MonoBehaviour
{
    public const int Count = (int)GameAction.ToggleOverview;
    public static readonly string[] Labels = {
        "拖动视角","视角向上移动","视角向左移动","视角向下移动","视角向右移动",
        "查看大地图","查看抽牌堆","查看弃牌堆","查看牌组","查看装备","结束回合",
        "切换战斗视角","常规交互","取消选择"
    };

    [Header("默认键位（None 表示鼠标中键）")]
    public Key cameraDrag = Key.None;
    public Key cameraUp = Key.W, cameraLeft = Key.A, cameraDown = Key.S, cameraRight = Key.D;
    public Key viewMap = Key.M, drawPile = Key.Q, discardPile = Key.E, deck = Key.R;
    public Key equipment = Key.T, endTurn = Key.Enter;
    static readonly Key[] fallback = {Key.None,Key.W,Key.A,Key.S,Key.D,Key.M,Key.Q,Key.E,Key.R,Key.T,Key.Enter};

    public int[] Defaults()
    {
        Key[] configured = {cameraDrag,cameraUp,cameraLeft,cameraDown,cameraRight,viewMap,
            drawPile,discardPile,deck,equipment,endTurn};
        return Normalize(Array.ConvertAll(configured,Encode),Array.ConvertAll(fallback,Encode));
    }

    // Zero is reserved for missing entries in older saves.
    public static int Encode(Key k) => k==Key.None ? -1 : (int)k;
    public static int[] Normalize(int[] saved,int[] defaults)
    {
        var result = new int[Count];
        var used = new HashSet<int>();
        for(int i=0;i<Count && i<(saved?.Length ?? 0);i++)
        {
            int code=saved[i];
            if(code != -1 && (code<=0 || code==(int)Key.Space || code==(int)Key.Escape ||
                !Enum.IsDefined(typeof(Key),code) || (code>(int)Key.OEM5 && code<(int)Key.F13))) continue;
            if(used.Add(code)) result[i]=code;
        }
        for(int i=0;i<Count;i++)
            if(result[i]==0 && used.Add(defaults[i])) result[i]=defaults[i];
        for(int i=0;i<Count;i++)
            if(result[i]==0) result[i]=Array.Find(defaults,code=>used.Add(code));
        return result;
    }

    public static string Display(int code)
    {
        if(code==-1) return "鼠标中键";
        var key=(Key)code;
        if(key>=Key.Digit1 && key<=Key.Digit0) return key.ToString().Substring(5);
        return key.ToString();
    }

    static ButtonControl Control(GameAction action)
    {
        if(action==GameAction.Interact) return Mouse.current?.leftButton;
        if(action==GameAction.Cancel) return Mouse.current?.rightButton;
        if(action==GameAction.ToggleOverview) return Keyboard.current?.spaceKey;
        var keys=GameSettingsManager.Instance?.Current?.bindings;
        int code=keys==null ? Encode(fallback[(int)action]) : keys[(int)action];
        if(code==-1) return Mouse.current?.middleButton;
        return Keyboard.current?[(Key)code];
    }

    public static bool Pressed(GameAction a) => Control(a)?.wasPressedThisFrame==true;
    public static bool Held(GameAction a) => Control(a)?.isPressed==true;
    public static bool Released(GameAction a) => Control(a)?.wasReleasedThisFrame==true;

    public static bool Blocked => GameSettingsManager.InputBlocked || Time.timeScale<=0 ||
        SettingsUIManager.ViewerOpen || EditingText || BattleEnded;

    public static bool BattleEnded => BattleConditionManager.Instance?.HasWon==true ||
        (CombatStatsManager.Instance && CombatStatsManager.Instance.currentHP<=0);

    public static bool EditingText
    {
        get
        {
            var selected=EventSystem.current?.currentSelectedGameObject;
            return selected && (selected.GetComponent<TMPro.TMP_InputField>() ||
                selected.GetComponent<UnityEngine.UI.InputField>());
        }
    }

    // Keep the EventSystem from also submitting a focused button on the same frame.
    EventSystem suppressed;
    void Update()
    {
        var events=EventSystem.current;
        var keyboard=Keyboard.current;
        if(!events || !events.sendNavigationEvents || keyboard==null || EditingText) return;
        bool capture=SettingsUIManager.Recording;
        if(!capture && (GameSettingsManager.InputBlocked || Time.timeScale<=0)) return;
        if(capture || keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
            keyboard.spaceKey.wasPressedThisFrame || keyboard.wKey.isPressed || keyboard.aKey.isPressed ||
            keyboard.sKey.isPressed || keyboard.dKey.isPressed || keyboard.upArrowKey.isPressed ||
            keyboard.downArrowKey.isPressed || keyboard.leftArrowKey.isPressed || keyboard.rightArrowKey.isPressed)
        {
            suppressed=events;
            events.sendNavigationEvents=false;
        }
    }

    void LateUpdate()
    {
        if(suppressed) suppressed.sendNavigationEvents=true;
        suppressed=null;
    }
    void OnDisable() => LateUpdate();
}
