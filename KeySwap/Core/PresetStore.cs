using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace KeySwap.Core;

/// <summary>
/// Preset and backup files. Overwritten and deleted presets are moved into the backup folder;
/// only backups are ever destroyed, by pruning or when the player deletes one.
/// </summary>
public sealed class PresetStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static readonly string[] ReservedNames =
    {
        "save", "load", "restore",
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    private const string DatSuffix = ".KEYBIND.DAT";
    private const string AddonSuffix = ".ADDON.DAT";
    private const int DuplicateSearchDepth = 30;

    private readonly string presetDir;
    private readonly string oldPresetDir;
    private readonly string startDir;

    public string BackupDir { get; }

    public PresetStore(string root)
    {
        presetDir = Path.Combine(root, "presets");
        BackupDir = Path.Combine(root, "backups");
        oldPresetDir = Path.Combine(BackupDir, "presets");
        Directory.CreateDirectory(presetDir);
        Directory.CreateDirectory(oldPresetDir);
        startDir = Path.Combine(BackupDir, "game-start");
        Directory.CreateDirectory(startDir);
    }

    /// <summary>Null if the name can be used, otherwise why not.</summary>
    public static string? CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Enter a preset name.";
        if (name != name.Trim() || name.EndsWith('.')) return "A name cannot start or end with a space, or end with a dot.";
        if (name.Length > 64) return "Names are limited to 64 characters.";
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "The name contains characters not allowed in file names.";
        var stem = name.Split('.')[0];
        if (ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase)) return $"\"{name}\" is a reserved name.";
        return null;
    }

    public IReadOnlyList<string> ListPresets()
        => Directory.GetFiles(presetDir, "*.json")
                    .Select(p => Path.GetFileNameWithoutExtension(p))
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();

    public bool Exists(string name) => CheckName(name) == null && File.Exists(PresetPath(name));

    public void SavePreset(string name, KeybindSet set, bool overwrite)
    {
        if (CheckName(name) is { } problem) throw new ArgumentException(problem);
        var path = PresetPath(name);
        if (File.Exists(path))
        {
            if (!overwrite) throw new IOException($"Preset \"{name}\" already exists.");
            File.Copy(path, Unique(oldPresetDir, $"{name}-{Stamp(set.CreatedUtc)}", ".json"));
        }

        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(set, Json));
        File.Move(temp, path, true);
    }

    public KeybindSet LoadPreset(string name)
    {
        if (!Exists(name)) throw new FileNotFoundException($"There is no preset named \"{name}\".");
        return Read(PresetPath(name));
    }

    public void DeletePreset(string name, DateTime nowUtc)
    {
        if (!Exists(name)) return;
        File.Move(PresetPath(name), Unique(oldPresetDir, $"{name}-{Stamp(nowUtc)}", ".json"));
    }

    /// <summary>
    /// Makes the newest backup hold this state, with a copy of <paramref name="datPath"/> if that file
    /// exists, and of <paramref name="addonPath"/> when the state includes HUD layouts. A recent backup of the very same state is renamed rather than duplicated, so switching
    /// back and forth does not pile up files. Returns the backup's path without the extension.
    /// </summary>
    public string SaveBackup(KeybindSet set, string? datPath = null, string? addonPath = null)
    {
        var addon = set.Hud != null && addonPath != null && File.Exists(addonPath)
            ? File.ReadAllBytes(addonPath)
            : null;
        var dat = datPath != null && File.Exists(datPath) ? File.ReadAllBytes(datPath) : null;
        var path = Unique(BackupDir, $"backup-{Stamp(set.CreatedUtc)}", ".json");
        var stem = path[..^".json".Length];

        if (FindSame(set, dat) is { } old)
        {
            var oldStem = old[..^".json".Length];
            File.Move(old, path);
            if (dat != null)
                File.Move(oldStem + DatSuffix, stem + DatSuffix);
            // ADDON.DAT changes with every window move, so the newest copy replaces the old one.
            if (addon != null || !File.Exists(oldStem + AddonSuffix))
                File.Delete(oldStem + AddonSuffix);
            else
                File.Move(oldStem + AddonSuffix, stem + AddonSuffix);
        }
        else if (dat != null)
        {
            File.WriteAllBytes(stem + DatSuffix, dat);
        }

        if (addon != null)
            File.WriteAllBytes(stem + AddonSuffix, addon);

        File.WriteAllText(path, JsonSerializer.Serialize(set, Json));
        // Read it back: a backup that cannot be loaded is no backup.
        if (Read(path).Binds.Count != set.Binds.Count)
            throw new IOException("The backup could not be verified.");
        return stem;
    }

    /// <summary>
    /// A character's restore point from game start. It has its own folder and is not named like a backup, so it
    /// is never listed by <see cref="ListBackups"/>, pruned, reused or deleted by hand; only the next one
    /// replaces it.
    /// </summary>
    public static string StartPointFile(ulong characterId) => $"start-{characterId}.json";

    public bool StartPointExists(ulong characterId) => File.Exists(BackupPath(StartPointFile(characterId)));

    public bool HasStartPoint(ulong characterId, string gameRun)
    {
        var path = BackupPath(StartPointFile(characterId));
        try
        {
            return File.Exists(path) && Read(path).GameRun == gameRun;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Replaces the character's restore point, with copies of the game's files as a backup has.</summary>
    public void SaveStartPoint(KeybindSet set, string? datPath = null, string? addonPath = null)
    {
        var path = BackupPath(StartPointFile(set.CharacterId));
        var stem = path[..^".json".Length];
        CopyOrRemove(datPath, stem + DatSuffix);
        CopyOrRemove(set.Hud == null ? null : addonPath, stem + AddonSuffix);
        WriteStartPoint(set, path);
    }

    /// <summary>Adds HUD layouts to a restore point, leaving its keybinds and KEYBIND.DAT copy as they are.</summary>
    public void AddStartPointHud(KeybindSet set, string? addonPath = null)
    {
        var path = BackupPath(StartPointFile(set.CharacterId));
        CopyOrRemove(addonPath, path[..^".json".Length] + AddonSuffix);
        WriteStartPoint(set, path);
    }

    private static void WriteStartPoint(KeybindSet set, string path)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(set, Json));
        // Read it back before it replaces the old one.
        if (Read(temp).Binds.Count != set.Binds.Count)
            throw new IOException("The restore point could not be verified.");
        File.Move(temp, path, true);
    }

    private static void CopyOrRemove(string? source, string target)
    {
        if (source != null && File.Exists(source))
            File.WriteAllBytes(target, File.ReadAllBytes(source));
        else
            File.Delete(target);
    }

    private string? FindSame(KeybindSet set, byte[]? dat)
    {
        foreach (var file in ListBackups().Take(DuplicateSearchDepth))
        {
            var path = Path.Combine(BackupDir, file);
            var datFile = path[..^".json".Length] + DatSuffix;
            if (dat == null ? File.Exists(datFile) : !File.Exists(datFile) || !File.ReadAllBytes(datFile).SequenceEqual(dat))
                continue;

            try
            {
                var other = Read(path);
                if (other.CharacterId == set.CharacterId && other.Movement == set.Movement
                    && other.GameVersion == set.GameVersion && other.Binds.SequenceEqual(set.Binds)
                    && (set.Hud == null ? other.Hud == null : set.Hud.Same(other.Hud)))
                    return path;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                // A damaged backup is left where it is.
            }
        }

        return null;
    }

    /// <summary>
    /// Permanently deletes all but the newest <paramref name="keep"/> backups of one character, with their
    /// KEYBIND.DAT and ADDON.DAT copies. Other characters' backups, old preset copies and unreadable files are left alone,
    /// as is <paramref name="spare"/>, the backup being restored.
    /// </summary>
    public void PruneBackups(ulong characterId, int keep, string? spare = null)
    {
        if (keep < 1) return;
        var kept = 0;
        foreach (var file in ListBackups())
        {
            var path = Path.Combine(BackupDir, file);
            try
            {
                if (Read(path).CharacterId != characterId || ++kept <= keep) continue;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                continue;
            }

            if (file != spare)
                Delete(path);
        }
    }

    /// <summary>How many existing backups <see cref="PruneBackups"/> would delete at this limit, over all characters.</summary>
    public int CountBeyond(int keep)
    {
        var counts = new Dictionary<ulong, int>();
        foreach (var file in ListBackups())
        {
            try
            {
                var id = Read(Path.Combine(BackupDir, file)).CharacterId;
                counts[id] = counts.GetValueOrDefault(id) + 1;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                // Unreadable backups are never pruned.
            }
        }

        return counts.Values.Sum(n => Math.Max(0, n - keep));
    }

    /// <summary>Permanently deletes one backup and its copies of the game's files.</summary>
    public void DeleteBackup(string fileName)
    {
        var name = Path.GetFileName(fileName);
        if (!name.StartsWith("backup-", StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal))
            throw new ArgumentException($"\"{fileName}\" is not a backup.");

        Delete(Path.Combine(BackupDir, name));
    }

    private static void Delete(string path)
    {
        var stem = path[..^".json".Length];
        File.Delete(stem + DatSuffix);
        File.Delete(stem + AddonSuffix);
        File.Delete(path);
    }

    /// <summary>Backup file names, newest first.</summary>
    public IReadOnlyList<string> ListBackups()
        => Directory.GetFiles(BackupDir, "backup-*.json")
                    .Select(p => Path.GetFileName(p))
                    .OrderByDescending(n => n[..^".json".Length], StringComparer.Ordinal)
                    .ToList();

    public KeybindSet LoadBackup(string fileName) => Read(BackupPath(fileName));

    private string BackupPath(string fileName)
    {
        var name = Path.GetFileName(fileName);
        return Path.Combine(name.StartsWith("start-", StringComparison.Ordinal) ? startDir : BackupDir, name);
    }

    private string PresetPath(string name) => Path.Combine(presetDir, name + ".json");

    private static string Stamp(DateTime utc) => utc.ToString("yyyyMMdd-HHmmss-fff");

    private static string Unique(string dir, string stem, string extension)
    {
        var path = Path.Combine(dir, stem + extension);
        for (var n = 2; File.Exists(path); n++)
            path = Path.Combine(dir, $"{stem}-{n}{extension}");
        return path;
    }

    private static KeybindSet Read(string path)
        => JsonSerializer.Deserialize<KeybindSet>(File.ReadAllText(path)) is { Binds.Count: > 0 } set
            ? set
            : throw new InvalidDataException($"{Path.GetFileName(path)} holds no keybinds.");
}
