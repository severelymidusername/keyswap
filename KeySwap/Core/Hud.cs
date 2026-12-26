using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace KeySwap.Core;

/// <summary>One stored HUD layout: the game's raw records as hex.</summary>
public sealed record HudSlot(int Slot, string Data, string GameVersion)
{
    /// <summary>Unticked: the stored copy is kept, but loading does not use it.</summary>
    public bool Excluded { get; init; }
}

/// <summary>
/// On a preset: the layouts to overwrite and the one to switch to. On a backup: all four as they
/// were and the one that was on screen.
/// </summary>
public sealed class HudSettings
{
    /// <summary>
    /// Whether loading overwrites layouts with the stored ones. Off keeps them without using them.
    /// <see cref="SwitchTo"/> applies either way.
    /// </summary>
    public bool Enabled { get; set; }

    public List<HudSlot> Layouts { get; set; } = new();

    public int? SwitchTo { get; set; }

    /// <summary>Whether loading has anything to do with the HUD at all.</summary>
    [JsonIgnore]
    public bool Applies => Enabled || SwitchTo != null;

    [JsonIgnore]
    public bool IsEmpty => !Enabled && Layouts.Count == 0 && SwitchTo == null;

    public bool Same(HudSettings? other)
        => other != null && Enabled == other.Enabled && SwitchTo == other.SwitchTo
           && Layouts.SequenceEqual(other.Layouts);
}

/// <summary>What applying some <see cref="HudSettings"/> would change right now.</summary>
public sealed record HudPlan(IReadOnlyList<(int Slot, byte[] Data)> Writes, int? SwitchTo, int Stale)
{
    public bool Changes => Writes.Count > 0 || SwitchTo != null;
}

public static class Hud
{
    public const int Slots = 4;
    public const int Elements = 112;
    public const int ElementSize = 36;
    public const int SlotSize = Elements * ElementSize;

    public static HudSlot Capture(IGameHud game, int slot, string gameVersion)
        => new(slot, Convert.ToHexString(game.ReadSlot(slot)), gameVersion);

    /// <summary>Every layout and which one is on screen, for a backup.</summary>
    /// <param name="restoreLayouts">
    /// False when only the layout on screen is about to change, so that restoring only switches back and
    /// leaves later HUD edits alone. The layouts are recorded either way.
    /// </param>
    public static HudSettings Snapshot(IGameHud game, string gameVersion, bool restoreLayouts) => new()
    {
        Enabled = restoreLayouts,
        Layouts = Enumerable.Range(0, Slots).Select(s => Capture(game, s, gameVersion)).ToList(),
        SwitchTo = game.CurrentSlot,
    };

    /// <summary>
    /// Layouts stored under another game version are not applied: a patch may have changed their format.
    /// </summary>
    public static HudPlan Plan(HudSettings settings, IGameHud game, string gameVersion)
    {
        var writes = new List<(int, byte[])>();
        var stale = 0;
        foreach (var layout in settings.Enabled ? settings.Layouts : new List<HudSlot>())
        {
            if (layout.Excluded || layout.Slot is < 0 or >= Slots) continue;
            if (layout.GameVersion != gameVersion)
            {
                stale++;
                continue;
            }

            var data = Convert.FromHexString(layout.Data);
            if (data.Length != SlotSize)
                throw new FormatException($"HUD layout {layout.Slot + 1} is stored in an unexpected format.");
            if (!Matches(data, game.ReadSlot(layout.Slot)))
                writes.Add((layout.Slot, data));
        }

        int? switchTo = settings.SwitchTo is { } to && to is >= 0 and < Slots && to != game.CurrentSlot ? to : null;
        return new HudPlan(writes, switchTo, stale);
    }

    /// <summary>Writes the planned layouts and shows the result. False if a write did not take.</summary>
    public static bool Apply(HudPlan plan, IGameHud game)
    {
        foreach (var (slot, data) in plan.Writes)
            game.WriteSlot(slot, data);
        if (plan.Writes.Any(w => !Matches(w.Data, game.ReadSlot(w.Slot))))
            return false;

        if (plan.SwitchTo is { } to)
        {
            game.SwitchTo(to);
            return game.CurrentSlot == to;
        }

        if (plan.Writes.Any(w => w.Slot == game.CurrentSlot))
            game.Reload();
        return true;
    }

    /// <summary>How many elements differ between two layouts, by the same rule as <see cref="Matches"/>.</summary>
    public static int DifferingElements(byte[] a, byte[] b)
        => Enumerable.Range(0, Math.Min(a.Length, b.Length) / ElementSize)
                     .Count(i => !Matches(a.AsSpan(i * ElementSize, ElementSize).ToArray(),
                                          b.AsSpan(i * ElementSize, ElementSize).ToArray()));

    /// <summary>
    /// Whether two layouts put the HUD in the same state. Padding and whether an element happens to be
    /// open right now are ignored.
    /// </summary>
    public static bool Matches(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            var offset = i % ElementSize;
            if ((offset < 28 || offset == 32) && a[i] != b[i]) return false;
        }

        return true;
    }
}
