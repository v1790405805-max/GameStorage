using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Only a journey started or continued through the menu owns the autosave.
public static class SaveManager
{
    public const string MapScene = "1_Map_Scene";
    static SaveFileService current;
    public static int ActiveSlot => current?.Slot ?? 0;
    public static bool Active => current != null;
    internal static SaveData Pending { get; private set; }
    internal static SaveCards Catalog { get; private set; }
    static List<string> rewards;
    static bool transitioning;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        current = null;
        transitioning = false;
        Pending = null;
        Catalog = null;
        rewards = null;
    }

    static void Validate(SaveData d, bool loading)
    {
        if (d.abandoned) return; // Summary only, independent of scene and card availability.
        if (!Application.CanStreamedLevelBeLoaded(d.scene) ||
            !Enum.IsDefined(typeof(SaveStage), d.stage) ||
            (d.stage == SaveStage.Map) != (d.scene == MapScene))
            throw new InvalidDataException("Invalid scene: " + d.scene);
        d.run.Validate(d.scene, d.stage);
        foreach (var id in d.run.deck) Catalog.Get(id);
        switch (d.stage)
        {
            case SaveStage.Battle:
                Catalog.Convert(d.battle, loading);
                Catalog.Convert(d.turnStart, loading);
                if (d.battle.roundCount != d.turnStart.roundCount)
                    throw new InvalidDataException("Mismatched turn");
                break;
            case SaveStage.Shop:
                if (d.offers == null || d.offers.Count == 0)
                    throw new InvalidDataException("Missing shop inventory");
                foreach (var o in d.offers)
                    if (!string.IsNullOrEmpty(o.id)) Catalog.Get(o.id);
                break;
            case SaveStage.Reward:
                if (d.rewards == null || d.rewards.Count == 0)
                    throw new InvalidDataException("Missing rewards");
                foreach (var id in d.rewards) Catalog.Get(id);
                break;
        }
    }

    internal static void OpenMenu()
    {
        Reset();
        Catalog = new SaveCards(RunDataManager.Instance.initialDeckConfig);
    }

    internal static SaveData ReadSlot(SaveFileService file) =>
        file.Read(d => Validate(d, true));

    internal static bool Continue(SaveFileService file)
    {
        if (Active) return false;
        var d = ReadSlot(file);
        if (d == null || d.abandoned) return false;
        RunDataManager.Instance.RestoreRunData(d, Catalog);
        current = file;
        transitioning = true;
        Pending = d.stage == SaveStage.EnterNode || d.stage == SaveStage.Map ? null : d;
        var stats = CombatStatsManager.Instance;
        stats.InitializeCombatStats();
        stats.hasSavedGame = d.stage == SaveStage.Battle || d.stage == SaveStage.Reward;
        SceneManager.LoadScene(d.scene);
        return true;
    }

    internal static bool Begin(SaveFileService file, bool overwrite)
    {
        if (Active || (file.Exists && (!overwrite || ReadSlot(file)?.abandoned == true))) return false;
        if (!Application.CanStreamedLevelBeLoaded(MapGenerator.TutorialScene))
        {
            Debug.LogError("Missing tutorial scene: " + MapGenerator.TutorialScene);
            return false;
        }
        var run = RunDataManager.Instance;
        run.ResetRunData();
        CombatStatsManager.Instance.InitializeCombatStats();
        run.currentNodeType = MapNodeType.MinorEnemy;
        current = file;
        transitioning = true;
        if (!Write(SaveStage.EnterNode, MapGenerator.TutorialScene, newRun: true))
        {
            current = null;
            transitioning = false;
            return false;
        }
        SceneManager.LoadScene(MapGenerator.TutorialScene);
        return true;
    }

    internal static bool Delete(SaveFileService file)
    {
        if (Active && current.Slot != file.Slot) return false;
        try { file.Clear(); return true; }
        catch (Exception e) { Debug.LogException(e); return false; }
    }

    internal static bool Abandon()
    {
        if (!Active) return true; // Standalone scene play has no slot.
        try
        {
            current.Write(new SaveData
            {
                saveVersion = SaveData.Version, savedUtc = DateTime.UtcNow.ToString("O"),
                gameVersion = Application.version, abandoned = true, endMarker = "complete"
            });
            Reset();
            return true;
        }
        catch (Exception error) { Debug.LogException(error); return false; }
    }

    public static void End()
    {
        if (Active) Delete(current);
        Reset();
    }

    public static void Travel(string destination)
    {
        if (!Active) return;
        rewards = null;
        transitioning = true;
        Write(destination == MapScene ? SaveStage.Map : SaveStage.EnterNode, destination);
    }

    internal static void Ready()
    {
        transitioning = false;
        Pending = null;
    }

    internal static void ShowRewards(List<CardData> cards)
    {
        rewards = SaveCards.Ids(cards);
        Ready();
        Checkpoint();
    }

    public static bool CanSave()
    {
        if (!Active || transitioning || Pending != null) return false;
        if (rewards != null) return true;
        var turns = TurnManager.Instance;
        if (!turns) return SceneManager.GetActiveScene().name == MapScene ||
            ShopManager.Instance || EventManager.Instance;
        var cards = CardManager.Instance;
        if (!turns.IsPlayerActionPhase || turns.IsDeployingEnemies ||
            !SLManager.Instance || !SLManager.Instance.HasSnapshot ||
            !cards || cards.IsDealingCards || cards.IsCardActionInProgress ||
            !BattleConditionManager.Instance || BattleConditionManager.Instance.IsSettling ||
            CombatStatsManager.Instance.currentHP <= 0) return false;
        var player = Object.FindFirstObjectByType<PlayerMoveController>();
        if (player && player.IsMovementFlowActive) return false;
        foreach (var enemy in Object.FindObjectsByType<MonsterMoveAction>(FindObjectsSortMode.None))
            if (enemy.MonsterIsMoving) return false;
        return !GuideManager.Instance || GuideManager.Instance.CanCheckpoint;
    }

    public static bool Checkpoint()
    {
        if (!CanSave()) return false;
        var stage = rewards != null ? SaveStage.Reward :
            TurnManager.Instance ? SaveStage.Battle :
            ShopManager.Instance ? SaveStage.Shop :
            EventManager.Instance ? SaveStage.Event : SaveStage.Map;
        return Write(stage, SceneManager.GetActiveScene().name);
    }

    static bool Write(SaveStage stage, string scene, bool newRun = false)
    {
        try
        {
            var d = new SaveData
            {
                saveVersion = SaveData.Version, savedUtc = DateTime.UtcNow.ToString("O"),
                gameVersion = Application.version, scene = scene, stage = stage,
                run = RunDataManager.Instance.CaptureRunData(), endMarker = "complete"
            };
            switch (stage)
            {
                case SaveStage.Battle:
                    var sl = SLManager.Instance;
                    d.turnStart = sl.ExportSnapshotData();
                    d.battle = sl.CaptureLive();
                    GuideManager.Instance?.CaptureGuide(d);
                    break;
                case SaveStage.Shop: ShopManager.Instance.CaptureShop(d); break;
                case SaveStage.Event: d.choice = EventManager.Instance.SelectedChoice; break;
                case SaveStage.Reward: d.rewards = rewards; break;
            }
            Validate(d, false);
            current.Write(d, newRun);
            return true;
        }
        catch (Exception error) { Debug.LogException(error); return false; }
    }

    public static bool SaveAndExit(string menu)
    {
        if (!Checkpoint())
        {
            Debug.LogWarning("Save unavailable or write failed. Staying in the current scene.");
            return false;
        }
        Reset();
        Time.timeScale = 1f;
        SceneManager.LoadScene(menu);
        return true;
    }

    internal static void AbortRestore(Exception failure)
    {
        Debug.LogException(failure);
        Reset(); // Preserve both files for diagnostics.
        CombatStatsManager.Instance.hasSavedGame = false;
        SceneManager.LoadScene("0_MainMenu_Scene");
    }
}
