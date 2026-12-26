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

    /// <summary>A load that found nothing to change.</summary>
    public bool Unchanged { get; init; }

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
    private readonly IGameKeybinds game;
    private readonly PresetStore store;
    private readonly Func<DateTime> clock;
    private readonly Func<bool> overwriteAccepted;
    private readonly Func<int?> backupLimit;
    private readonly CurrentPreset current;
    private readonly Func<bool> neverSave;
    private readonly IGameHud? hud;
    private readonly string gameRun;

    // How long after taking a restore point the HUD layouts may still be added to it. Kept short, so that
    // edits made later in the session are not taken for the game-start state.
    private static readonly TimeSpan HudWindow = TimeSpan.FromSeconds(30);

    // Characters whose restore point for this run of the game is in place.
    private readonly HashSet<ulong> started = new();

    // Character id to the backup file holding the binds from before that character's last preset load,
    // and the HUD layouts that load replaced.
    private readonly Dictionary<ulong, (string File, int[] Slots)> undo = new();

    public KeySwapService(IGameKeybinds game, PresetStore store, Func<DateTime>? clock = null,
                          Func<bool>? overwriteAccepted = null, Func<int?>? backupLimit = null,
                          CurrentPreset? current = null, Func<bool>? neverSave = null,
                          IGameHud? hud = null, string? gameRun = null)
    {
        this.game = game;
        this.store = store;
        this.clock = clock ?? (() => DateTime.UtcNow);
        this.overwriteAccepted = overwriteAccepted ?? (() => true);
        this.backupLimit = backupLimit ?? (() => null);
        this.current = current ?? new CurrentPreset();
        this.neverSave = neverSave ?? (() => false);
        this.hud = hud;
        this.gameRun = gameRun ?? Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Takes the current character's restore point, once for each run of the game. Reloading or updating
    /// the plugin keeps the one already taken.
    /// </summary>
    /// <returns>False if it, or its HUD layouts, are still to be taken: call again.</returns>
    public bool EnsureStartPoint()
    {
        try
        {
            if (game.Unavailable != null) return false;
            var character = game.CharacterId;
            if (started.Contains(character)) return true;

            if (!store.HasStartPoint(character, gameRun))
            {
                var set = KeybindApplier.Capture(game, clock(), character);
                set.GameRun = gameRun;
                set.Movement = game.Movement;
                if (hud is { Unavailable: null })
                    set.Hud = Hud.Snapshot(hud, game.GameVersion, restoreLayouts: true);
                store.SaveStartPoint(set, game.KeybindFilePath, hud?.FilePath);
            }

            if (!CompleteStartPoint(character)) return false;
            started.Add(character);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Adds the HUD layouts to a restore point taken before the game's HUD data was ready.</summary>
    /// <returns>False while it is worth trying again.</returns>
    private bool CompleteStartPoint(ulong character)
    {
        if (hud == null) return true;
        var set = store.LoadBackup(PresetStore.StartPointFile(character));
        if (set.Hud != null || clock() - set.CreatedUtc > HudWindow) return true;
        if (hud.Unavailable != null) return false;

        set.Hud = Hud.Snapshot(hud, game.GameVersion, restoreLayouts: true);
        store.AddStartPointHud(set, hud.FilePath);
        return true;
    }

    /// <summary>True when a load would not be refused for the state the game is in.</summary>
    public bool CanLoadNow => game.Unavailable == null && !game.IsKeybindWindowOpen && hud?.IsEditorOpen != true;

    public MovementType? CurrentMovement => game.Unavailable == null ? game.Movement : null;

    /// <summary>The HUD layout on screen, counting from 0; null when it cannot be read.</summary>
    public int? CurrentHudSlot => game.Unavailable == null && hud is { Unavailable: null } ? hud.CurrentSlot : null;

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
        {
            var old = store.LoadPreset(name);
            set.Movement = old.Movement;
            set.Hud = old.Hud;
        }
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

    /// <summary>Turns a preset's HUD Layout Overwrite on or off. Its stored layouts are kept either way.</summary>
    public Outcome SetHudEnabled(string name, bool enabled) => EditHud(name, false, settings =>
    {
        settings.Enabled = enabled;
        return new Outcome(true, $"Updated preset \"{name}\".", true);
    });

    /// <summary>
    /// Ticking a layout for the first time stores what it holds now. Unticking keeps that copy, and ticking
    /// again uses it as it was; only <see cref="StoreHud"/> replaces it.
    /// </summary>
    public Outcome SetHudSlot(string name, int slot, bool include) => EditHud(name, include, settings =>
    {
        var at = settings.Layouts.FindIndex(l => l.Slot == slot);
        if (at >= 0)
            settings.Layouts[at] = settings.Layouts[at] with { Excluded = !include };
        else if (include)
            settings.Layouts.Add(Hud.Capture(hud!, slot, game.GameVersion));
        settings.Layouts.Sort((a, b) => a.Slot - b.Slot);
        return new Outcome(true, $"Updated preset \"{name}\".", true);
    });

    /// <summary>Replaces the stored copy of every ticked layout with what the game holds now.</summary>
    public Outcome StoreHud(string name) => EditHud(name, true, settings =>
    {
        if (settings.Layouts.All(l => l.Excluded)) return new Outcome(false, "Tick a HUD layout first.");
        settings.Layouts = settings.Layouts
            .Select(l => l.Excluded ? l : Hud.Capture(hud!, l.Slot, game.GameVersion))
            .ToList();
        return new Outcome(true, $"Stored the current HUD layouts in \"{name}\".");
    });

    /// <summary>Sets the layout a preset switches to; null means leave the screen as it is.</summary>
    public Outcome SetHudSwitch(string name, int? slot) => EditHud(name, false, settings =>
    {
        settings.SwitchTo = slot;
        return new Outcome(true, $"Updated preset \"{name}\".", true);
    });

    /// <param name="reads">Whether the edit copies layouts out of the game.</param>
    private Outcome EditHud(string name, bool reads, Func<HudSettings, Outcome> edit) => Guard(() =>
    {
        if (reads)
        {
            if (game.Unavailable is { } why) return new Outcome(false, why);
            if (hud == null) return new Outcome(false, "HUD layouts are not available.");
            if (hud.Unavailable is { } unavailable) return new Outcome(false, unavailable);
            if (hud.IsEditorOpen) return new Outcome(false, "Close the game's HUD Layout editor first.");
        }

        var set = store.LoadPreset(name);
        var settings = set.Hud ?? new HudSettings();
        var outcome = edit(settings);
        if (!outcome.Ok) return outcome;
        set.Hud = settings.IsEmpty ? null : settings;
        store.SavePreset(name, set, true);
        return outcome;
    });

    /// <param name="automatic">Stay silent if the preset is already active.</param>
    public Outcome LoadPreset(string name, bool automatic = false) => Guard(() =>
    {
        var outcome = Apply(store.LoadPreset(name), $"preset \"{name}\"", name);
        return automatic && outcome.Unchanged
            ? outcome with { Quiet = true }
            : outcome;
    });

    public Outcome RestoreBackup(string fileName)
        => Guard(() => Apply(store.LoadBackup(fileName), "backup", null, restoring: fileName));

    /// <summary>
    /// True when a preset was loaded this session and putting back what was there before would
    /// go through and change something.
    /// </summary>
    public bool CanUndoLoad
    {
        get
        {
            if (!overwriteAccepted() || !CanLoadNow || !undo.TryGetValue(game.CharacterId, out var last))
                return false;

            try
            {
                var set = LoadForUndo(last.File, last.Slots);
                return KeybindApplier.CountDifferences(KeybindApplier.Resolve(set, game, out _), game) > 0
                    || (set.Movement != null && set.Movement != game.Movement)
                    || (!neverSave() && PlanHud(set.Hud)?.Changes == true);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public int BackupsBeyond(int keep) => store.CountBeyond(keep);

    /// <summary>What <see cref="UndoLoad"/> would change, or null if there is nothing to undo.</summary>
    public RestorePreview? PreviewUndo()
        => undo.TryGetValue(game.CharacterId, out var last)
            ? Preview(() => LoadForUndo(last.File, last.Slots))
            : null;

    /// <returns>Null if the backup cannot be read, or nothing can be compared right now.</returns>
    public RestorePreview? PreviewRestore(string fileName) => Preview(() => store.LoadBackup(fileName));

    private RestorePreview? Preview(Func<KeybindSet> load)
    {
        try
        {
            if (game.Unavailable != null) return null;
            var set = load();
            var binds = KeybindApplier.CountDifferences(KeybindApplier.Resolve(set, game, out _), game);
            MovementType? movement = set.Movement != null && set.Movement != game.Movement ? set.Movement : null;
            var skipped = neverSave() && set.Hud is { Applies: true };
            var plan = skipped ? null : PlanHud(set.Hud);
            var layouts = plan?.Writes
                              .Select(w => (w.Slot, Hud.DifferingElements(w.Data, hud!.ReadSlot(w.Slot))))
                              .ToList()
                          ?? new List<(int, int)>();
            return new RestorePreview(binds, movement, layouts, plan?.SwitchTo, skipped);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Puts back what the last load changed: of the HUD, only the layouts it replaced.</summary>
    public Outcome UndoLoad() => undo.TryGetValue(game.CharacterId, out var last)
        ? Guard(() => Apply(LoadForUndo(last.File, last.Slots), "backup", null, restoring: last.File))
        : new Outcome(false, "There is no load to undo.");

    // The backup holds all four layouts; the others may have been edited since the load.
    private KeybindSet LoadForUndo(string file, int[] slots)
    {
        var set = store.LoadBackup(file);
        set.Hud?.Layouts.RemoveAll(l => !slots.Contains(l.Slot));
        return set;
    }

    /// <summary>Restores the newest backup taken on the current character.</summary>
    public Outcome RestoreLatest() => Guard(() =>
    {
        if (game.Unavailable is { } why) return new Outcome(false, why);
        foreach (var file in store.ListBackups())
        {
            var set = store.LoadBackup(file);
            if (set.CharacterId != game.CharacterId) continue;
            // Straight after a load this is the same as undoing it.
            if (undo.TryGetValue(game.CharacterId, out var last) && last.File == file)
                return UndoLoad();
            return Apply(set, "backup", null, restoring: file);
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
            if (file.File == fileName)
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
                // While HUD changes are not applied, they do not count against a preset being in use.
                var plan = PlanHud(set.Hud);
                result.Add(new PresetInfo(name, set.CreatedUtc, differences, true, set.Movement, movementDiffers)
                {
                    Hud = set.Hud,
                    HudDiffers = !neverSave() && plan?.Changes == true,
                    HudStale = set.Hud?.Layouts.Any(l => !l.Excluded && l.GameVersion != game.GameVersion) == true,
                });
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
        var files = store.ListBackups().Take(limit).ToList();
        // The current character's restore point comes first, whatever its age.
        var start = game.Unavailable == null ? PresetStore.StartPointFile(game.CharacterId) : null;
        if (start != null && store.StartPointExists(game.CharacterId))
            files.Insert(0, start);

        foreach (var file in files)
        {
            try
            {
                var set = store.LoadBackup(file);
                result.Add(new BackupInfo(file, set.CreatedUtc, set.CharacterId == game.CharacterId, true, set.Movement,
                                          set.Hud != null, file == start));
            }
            catch (Exception)
            {
                result.Add(new BackupInfo(file, null, false, false, GameStart: file == start));
            }
        }

        return result;
    }

    private Outcome Apply(KeybindSet set, string what, string? preset, string? restoring = null)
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

        // HUD changes are worked out up front, so that the backup below holds what they will replace.
        var hudPlan = default(HudPlan);
        var hudNote = string.Empty;
        if (set.Hud is { Applies: true })
        {
            if (neverSave())
                hudNote = " The HUD was left alone: \"Never overwrite game files\" is on.";
            else if (hud == null || hud.Unavailable != null)
                hudNote = $" The HUD was left alone. {hud?.Unavailable}";
            else if (hud.IsEditorOpen)
                return new Outcome(false, "Close the game's HUD Layout editor first.");
            else
            {
                hudPlan = PlanHud(set.Hud)!;
                if (hudPlan.Stale > 0)
                    hudNote = " HUD layouts stored before a game patch were skipped. Store them again.";
                if (!hudPlan.Changes)
                    hudPlan = null;
            }
        }

        if (changes == 0 && movement == null && hudPlan == null)
        {
            current.Set(game.CharacterId, preset);
            return new Outcome(true, $"The {what} is already active.{hudNote}") { Unchanged = true };
        }

        // Normally taken at login; make sure of it before the first change.
        EnsureStartPoint();

        // Back up before touching anything. An exception here aborts the load.
        var before = KeybindApplier.Capture(game, clock(), game.CharacterId);
        if (movement != null)
            before.Movement = previousMovement;
        if (hudPlan != null)
            before.Hud = Hud.Snapshot(hud!, game.GameVersion, restoreLayouts: hudPlan.Writes.Count > 0);
        var backupFile = Path.GetFileName(store.SaveBackup(before, game.KeybindFilePath, hud?.FilePath)) + ".json";
        Prune(before.CharacterId, restoring);

        try
        {
            var failed = KeybindApplier.Apply(target, game);
            if (failed.Count > 0)
                return RollBack(before, $"{failed.Count} binds did not take (first id {failed.Min()}).");
            if (hudPlan != null && !Hud.Apply(hudPlan, hud!))
                return RollBack(before, "A HUD layout did not take.");
        }
        catch (Exception ex)
        {
            return RollBack(before, ex.Message);
        }

        // The new binds are in place. A restored backup is not a preset, so it clears the marker.
        current.Set(game.CharacterId, preset);
        if (preset != null)
            undo[game.CharacterId] = (backupFile, hudPlan?.Writes.Select(w => w.Slot).ToArray() ?? Array.Empty<int>());
        else
            undo.Remove(game.CharacterId);

        var note = (skipped > 0 ? $" {skipped} unknown actions were skipped." : string.Empty) + hudNote;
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

        var hudSaved = true;
        if (hudPlan != null)
        {
            Func<bool>? hudWritten = null;
            string hudDetail;
            try
            {
                hudSaved = hud!.TrySave(out hudWritten, out hudDetail);
            }
            catch (Exception ex)
            {
                hudSaved = false;
                hudDetail = ex.Message;
            }

            if (!hudSaved)
                note += $" The HUD change was NOT saved to disk: {hudDetail}";
            if (hudWritten != null)
            {
                var keybindsWritten = written;
                written = keybindsWritten == null ? hudWritten : () => keybindsWritten() && hudWritten();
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

        var hudPart = hudPlan == null ? string.Empty
            : hudPlan.Writes.Count > 0 ? ", HUD layout changes"
            : $", switched to HUD layout {hudPlan.SwitchTo + 1}";
        var loaded = $"Loaded {what} ({changes} bind changes{hudPart})";
        if (!saved)
            return new Outcome(false, $"{loaded} for now, but it was NOT saved to disk: {detail}{note}");

        var kept = changes == 0 && hudPlan == null ? string.Empty
            : sessionOnly ? " until the game closes"
            : hudSaved ? " and saved" : string.Empty;
        var files = hudPlan == null ? "KEYBIND.DAT was" : changes == 0 ? "ADDON.DAT was" : "KEYBIND.DAT and ADDON.DAT were";
        return new Outcome(!movementFailed && hudSaved, $"{loaded}{kept}.{note}")
        {
            Written = written,
            IfNotWritten = written == null ? null : new Outcome(false,
                $"{loaded}, but {files} not seen to change, so it may not survive a restart.{note}"),
        };
    }

    private void Prune(ulong characterId, string? spare)
    {
        if (backupLimit() is not { } keep) return;
        try
        {
            store.PruneBackups(characterId, keep, spare);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Tidying up must never stop a load; it is tried again next time.
        }
    }

    private HudPlan? PlanHud(HudSettings? settings)
        => settings is { Applies: true } && hud is { Unavailable: null } && game.Unavailable == null
            ? Hud.Plan(settings, hud, game.GameVersion)
            : null;

    /// <summary>
    /// Puts back what a failed load changed. The HUD and the keybinds are restored separately, so that an
    /// error in one does not stop the other, and nothing is thrown.
    /// </summary>
    private Outcome RollBack(KeybindSet before, string reason)
    {
        if (before.Hud != null)
        {
            var restored = false;
            try
            {
                restored = Hud.Apply(Hud.Plan(before.Hud, hud!, game.GameVersion), hud!);
            }
            catch (Exception)
            {
                // Reported below.
            }

            if (!restored)
                reason += " The HUD layouts could not be put back; the backup has a copy of ADDON.DAT.";
        }

        try
        {
            var left = KeybindApplier.Apply(KeybindApplier.Resolve(before, game, out _), game);
            if (left.Count == 0)
                return new Outcome(false, $"Load failed, your previous binds are back. {reason}");
            return new Outcome(false,
                $"Load failed and {left.Count} binds could not be put back. Nothing was saved to disk, so restarting the game restores them. {reason}");
        }
        catch (Exception ex)
        {
            return new Outcome(false,
                $"Load failed and the binds could not be put back ({ex.Message}). Nothing was saved to disk, so restarting the game restores them. {reason}");
        }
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
