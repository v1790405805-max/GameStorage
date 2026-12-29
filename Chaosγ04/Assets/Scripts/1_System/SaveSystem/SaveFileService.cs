using System;
using System.IO;
using UnityEngine;

internal sealed class SaveFileService
{
    // Keep editor saves in the repository, outside Unity's imported Assets.
    static string Folder => Application.isEditor
        ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "SaveData", "Development"))
        : Path.Combine(Application.persistentDataPath, "SaveData", "Release");
    internal const int SlotCount = 3;
    internal int Slot { get; }
    readonly string primary, backup;
    internal bool Exists => File.Exists(primary) || File.Exists(backup);
    internal bool Recovered { get; private set; }

    internal SaveFileService(int slot)
    {
        if (slot < 1 || slot > SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
        Slot = slot;
        // Slot 1 keeps the original single-save file names, including its fallback.
        string name = slot == 1 ? "RunSave" : $"RunSave{slot}";
        primary = Path.Combine(Folder, name + ".json");
        backup = Path.Combine(Folder, name + ".backup.json");
    }

    internal void Write(SaveData data, bool newRun = false)
    {
        Directory.CreateDirectory(Folder);
        string temp = primary + ".tmp";
        File.WriteAllText(temp, JsonUtility.ToJson(data, true));
        // An abandoned slot must never fall back to a playable checkpoint.
        if (data.abandoned) File.Delete(backup);
        // Commit the first checkpoint before retiring the overwritten journey's fallback.
        if (File.Exists(primary)) File.Replace(temp, primary, Recovered || newRun || data.abandoned ? null : backup);
        else File.Move(temp, primary);
        if (newRun && File.Exists(backup)) File.Delete(backup);
        Recovered = false;
    }

    internal SaveData Read(Action<SaveData> validate)
    {
        Recovered = false;
        foreach (string path in new[] { primary, backup })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data == null || data.endMarker != "complete")
                    throw new InvalidDataException("Incomplete save");
                // Version gate. Add explicit migrations here when the format changes.
                if (data.saveVersion != SaveData.Version)
                {
                    Debug.LogError("Unsupported save version: " + data.saveVersion);
                    return null;
                }
                validate(data);
                Recovered = path == backup;
                if (Recovered) Debug.LogWarning("Restoring previous checkpoint: " + path);
                return data;
            }
            catch (Exception e) { Debug.LogWarning(path + ": " + e.Message); }
        }
        return null;
    }

    internal void Clear()
    {
        if (!Directory.Exists(Folder)) return;
        File.Delete(backup);
        File.Delete(primary);
        Recovered = false;
    }
}
