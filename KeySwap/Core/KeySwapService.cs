using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace KeySwap.Core;

/// <param name="Quiet">A successful small change that needs no message.</param>
public sealed record Outcome(bool Ok, string Message, bool Quiet = false)
{
    /// <summary>
    /// Set when the game was asked to save: true once the file has been written. The game
    /// writes it a moment after being asked, so the outcome is not final until then.
    /// </summary>
    public Func<bool>? Written { get; init; }

    /// <summary>What to report if the file is never written.</summary>
    public Outcome? IfNotWritten { get; init; }

    /// <summary>Waits for a pending save and returns the final outcome.</summary>
    public async Task<Outcome> Settle(int attempts = 50, int delayMs = 100)
    {
        if (Written == null) return this;
        for (var i = 0; i < attempts; i++)
        {
            try
            {
                if (Written()) return this with { Written = null, IfNotWritten = null };
            }
            catch (IOException)
            {
                // The game may still be holding the file.
            }

            await Task.Delay(delayMs).ConfigureAwait(false);
        }

        return IfNotWritten ?? this;
    }
}

/// <summary>The save, load and restore operations. Call from the game's framework thread.</summary>
public sealed class KeySwapService
{
    private const string AlreadyActive = " is already active.";

    private readonly IGameKeybinds game;
    private readonly PresetStore store;
    private readonly Func<DateTime> clock;
    private readonly Func<bool> overwriteAccepted;
    private readonly Func<int?> backupLimit;
    private readonly CurrentPreset current;
    private readonly Func<bool> neverSave;

    // Character id to the backup file holding the binds from before that character's last preset load.
    private readonly Dictionary<ulong, string> undo = new();

    public KeySwapService(IGameKeybinds game, PresetStore store, Func<DateTime>? clock = null,
                          Func<bool>? overwriteAccepted = null, Func<int?>? backupLimit = null,
                          CurrentPreset? current = null, Func<bool>? neverSave = null)
    {
        this.game = game;
        this.store = store;
        this.clock = clock ?? (() => DateTime.UtcNow);
        this.overwriteAccepted = overwriteAccepted ?? (() => true);
        this.backupLimit = backupLimit ?? (() => null);
        this.current = current ?? new CurrentPreset();
        this.neverSave = neverSave ?? (() => false);
    }

    /// <summary>True when a load would not be refused for the state the game is in.</summary>
    public bool CanLoadNow => game.Unavailable == null && !game.IsKeybindWindowOpen;

    public MovementType? CurrentMovement => game.Unavailable == null ? game.Movement : null;

    /// <summary>Switches between Standard and Legacy movement. Touches no keybinds or files.</summary>
    public Outcome SwapMovement() => Guard(() =>
    {
        if (game.Unavailable is { } why) return new Outcome(false, why);
        if (game.Movement is not { } current)
            return new Outcome(false, "The game's movement type setting cannot be read.");

        var next = current == MovementType.Legacy ? MovementType.Standard : MovementType.Legacy;
        return game.TrySetMovement(next)
            ? new Outcome(true, $"Movement type set to {next}.", true)
            : new Outcome(false, $"The movement type could not be changed to {next}.");
    });

    public Outcome SavePreset(string name, bool overwrite) => Guard(() =>
    {
        if (PresetStore.CheckName(name) is { } problem) return new Outcome(false, problem);
        if (game.Unavailable is { } why) return new Outcome(false, why);
        if (!overwrite && store.Exists(name))
            return new Outcome(false, $"Preset \"{name}\" already exists. Overwrite it from the window.");

        var set = KeybindApplier.Capture(game, clock());
        // Overwriting replaces the binds; the preset keeps its advanced settings.
        if (store.Exists(name))
            set.Movement = store.LoadPreset(name).Movement;
        store.SavePreset(name, set, overwrite);
        current.Set(game.CharacterId, name);
        return new Outcome(true, $"Saved preset \"{name}\".");
    });

    /// <summary>Sets which movement type a preset applies; null means leave the setting alone.</summary>
    public Outcome SetMovement(string name, MovementType? movement) => Guard(() =>
    {
        var set = store.LoadPreset(name);
        set.Movement = movement;
        store.SavePreset(name, set, true);
        return new Outcome(true, $"Updated preset \"{name}\".", true);
    });

    /// <param name="automatic">Stay silent if the preset is already active.</param>
    public Outcome LoadPreset(string name, bool automatic = false) => Guard(() =>
    {
        var outcome = Apply(store.LoadPreset(name), $"preset \"{name}\"", name);
        return automatic && outcome.Ok && outcome.Written == null && outcome.Message.EndsWith(AlreadyActive)
            ? outcome with { Quiet = true }
            : outcome;
    });

    public Outcome RestoreBackup(string fileName) => Guard(() => Apply(store.LoadBackup(fileName), "backup", null));

    /// <summary>
    /// True when a preset was loaded this session and putting back what was there before would
    /// go through and change something.
    /// </summary>
    public bool CanUndoLoad
    {
        get
        {
            if (!overwriteAccepted() || !CanLoadNow || !undo.TryGetValue(game.CharacterId, out var file))
                return false;

            try
            {
                var set = store.LoadBackup(file);
                return KeybindApplier.CountDifferences(KeybindApplier.Resolve(set, game, out _), game) > 0
                    || (set.Movement != null && set.Movement != game.Movement);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public Outcome UndoLoad() => undo.TryGetValue(game.CharacterId, out var file)
        ? RestoreBackup(file)
        : new Outcome(false, "There is no load to undo.");

    /// <summary>Restores the newest backup taken on the current character.</summary>
    public Outcome RestoreLatest() => Guard(() =>
    {
        if (game.Unavailable is { } why) return new Outcome(false, why);
        foreach (var file in store.ListBackups())
        {
            var set = store.LoadBackup(file);
            if (set.CharacterId == game.CharacterId) return Apply(set, "backup", null);
        }

        return new Outcome(false, "There is no backup for this character.");
    });

    public Outcome DeletePreset(string name) => Guard(() =>
    {
        store.DeletePreset(name, clock());
        if (current.Get(game.CharacterId) == name)
            current.Set(game.CharacterId, null);
        return new Outcome(true, $"Deleted preset \"{name}\". A copy is in the backup folder.");
    });

    public Outcome DeleteBackup(string fileName) => Guard(() =>
    {
        store.DeleteBackup(fileName);
        // A load whose backup is gone can no longer be undone.
        foreach (var (character, file) in undo.ToArray())
        {
            if (file == fileName)
                undo.Remove(character);
        }

        return new Outcome(true, "Deleted the backup.");
    });

    /// <summary>Read-only summary of every preset, compared against the live binds.</summary>
    public IReadOnlyList<PresetInfo> DescribePresets()
    {
        var result = new List<PresetInfo>();
        foreach (var name in store.ListPresets())
        {
            try
            {
                var set = store.LoadPreset(name);
                int? differences = game.Unavailable == null
                    ? KeybindApplier.CountDifferences(KeybindApplier.Resolve(set, game, out _), game)
                    : null;
                var movementDiffers = set.Movement != null && game.Unavailable == null && set.Movement != game.Movement;
                result.Add(new PresetInfo(name, set.CreatedUtc, differences, true, set.Movement, movementDiffers));
            }
            catch (Exception)
            {
                result.Add(new PresetInfo(name, null, null, false));
            }
        }

        if (game.Unavailable != null) return result;

        // Binds that match a preset make it the one in use, however they got that way.
        var inUse = current.Get(game.CharacterId);
        if (result.Any(p => p.Active))
        {
            if (!result.Any(p => p.Active && p.Name == inUse))
                current.Set(game.CharacterId, result.First(p => p.Active).Name);
            return result;
        }

        return result.Select(p => p.Readable && p.Name == inUse ? p with { Modified = true } : p).ToList();
    }

    public IReadOnlyList<BackupInfo> DescribeBackups(int limit)
    {
        var result = new List<BackupInfo>();
        foreach (var file in store.ListBackups().Take(limit))
        {
            try
            {
                var set = store.LoadBackup(file);
                result.Add(new BackupInfo(file, set.CreatedUtc, set.CharacterId == game.CharacterId, true, set.Movement));
            }
            catch (Exception)
            {
                result.Add(new BackupInfo(file, null, false, false));
            }
        }

        return result;
    }

    private Outcome Apply(KeybindSet set, string what, string? preset)
    {
        if (!overwriteAccepted())
            return new Outcome(false, "Open /keyswap and accept the overwrite notice first. Nothing was changed.");
        if (game.Unavailable is { } why) return new Outcome(false, why);
        if (game.IsKeybindWindowOpen)
            return new Outcome(false, "Close the game's Keybind window first.");

        var target = KeybindApplier.Resolve(set, game, out var skipped);
        if (target.Count == 0) return new Outcome(false, $"Nothing in this {what} matches the game's actions.");

        var changes = KeybindApplier.CountDifferences(target, game);
        MovementType? movement = null;
        MovementType? previousMovement = null;
        if (set.Movement is { } wanted)
        {
            previousMovement = game.Movement;
            if (previousMovement == null)
                return new Outcome(false, "The game's movement type setting cannot be read, so nothing was changed.");
            if (previousMovement != wanted)
                movement = wanted;
        }

        if (changes == 0 && movement == null)
        {
            current.Set(game.CharacterId, preset);
            return new Outcome(true, $"The {what}{AlreadyActive}");
        }

        // Back up before touching anything. An exception here aborts the load.
        var before = KeybindApplier.Capture(game, clock(), game.CharacterId);
        if (movement != null)
            before.Movement = previousMovement;
        var backupFile = Path.GetFileName(store.SaveBackup(before, game.KeybindFilePath)) + ".json";
        Prune(before.CharacterId);

        try
        {
            var failed = KeybindApplier.Apply(target, game);
            if (failed.Count > 0)
                return RollBack(before, $"{failed.Count} binds did not take (first id {failed.Min()}).");
        }
        catch (Exception ex)
        {
            return RollBack(before, ex.Message);
        }

        // The new binds are in place. A restored backup is not a preset, so it clears the marker.
        current.Set(game.CharacterId, preset);
        if (preset != null)
            undo[game.CharacterId] = backupFile;
        else
            undo.Remove(game.CharacterId);

        var note = skipped > 0 ? $" {skipped} unknown actions were skipped." : string.Empty;
        var saved = true;
        var detail = string.Empty;
        Func<bool>? written = null;
        var sessionOnly = neverSave();
        if (changes > 0 && !sessionOnly)
        {
            try
            {
                saved = game.TrySave(out written, out detail);
            }
            catch (Exception ex)
            {
                saved = false;
                detail = ex.Message;
            }
        }

        var movementFailed = false;
        if (movement is { } type)
        {
            try
            {
                movementFailed = !game.TrySetMovement(type);
            }
            catch (Exception)
            {
                movementFailed = true;
            }

            note += movementFailed
                ? $" The movement type could NOT be changed to {type}."
                : $" Movement type set to {type}.";
        }

        var loaded = $"Loaded {what} ({changes} bind changes)";
        if (!saved)
            return new Outcome(false, $"{loaded} for now, but it was NOT saved to disk: {detail}{note}");

        var kept = changes == 0 ? string.Empty : sessionOnly ? " until the game closes" : " and saved";
        return new Outcome(!movementFailed, $"{loaded}{kept}.{note}")
        {
            Written = written,
            IfNotWritten = written == null ? null : new Outcome(false,
                $"{loaded}, but KEYBIND.DAT was not seen to change, so it may not survive a restart.{note}"),
        };
    }

    private void Prune(ulong characterId)
    {
        if (backupLimit() is not { } keep) return;
        try
        {
            store.PruneBackups(characterId, keep);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Tidying up must never stop a load; it is tried again next time.
        }
    }

    private Outcome RollBack(KeybindSet before, string reason)
    {
        var left = KeybindApplier.Apply(KeybindApplier.Resolve(before, game, out _), game);
        return new Outcome(false, left.Count == 0
            ? $"Load failed, your previous binds are back. {reason}"
            : $"Load failed and {left.Count} binds could not be put back. Nothing was saved to disk, so restarting the game restores them. {reason}");
    }

    private static Outcome Guard(Func<Outcome> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex)
        {
            return new Outcome(false, ex.Message);
        }
    }
}
