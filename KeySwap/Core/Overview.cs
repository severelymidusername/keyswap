using System;
using System.Collections.Generic;

namespace KeySwap.Core;

/// <param name="Differences">Binds that loading would change; null when it cannot be compared.</param>
public sealed record PresetInfo(
    string Name, DateTime? CreatedUtc, int? Differences, bool Readable,
    MovementType? Movement = null, bool MovementDiffers = false)
{
    public bool Active => Differences == 0 && !MovementDiffers && !HudDiffers;

    /// <summary>Null when the preset leaves the HUD alone.</summary>
    public HudSettings? Hud { get; init; }

    public bool HudDiffers { get; init; }

    /// <summary>Some layouts were stored before a game patch and will not be applied.</summary>
    public bool HudStale { get; init; }

    /// <summary>The preset in use, changed since it was loaded or saved.</summary>
    public bool Modified { get; init; }
}

/// <summary>What restoring a backup would change right now.</summary>
/// <param name="Movement">The movement type it would go back to, or null if that stays.</param>
/// <param name="Layouts">HUD layouts it would overwrite, counting from 0, with how many elements differ in each.</param>
/// <param name="SwitchTo">The HUD layout it would switch to, or null.</param>
/// <param name="HudSkipped">The backup holds HUD changes that "Never overwrite game files" leaves out.</param>
public sealed record RestorePreview(
    int Binds, MovementType? Movement, IReadOnlyList<(int Slot, int Elements)> Layouts, int? SwitchTo, bool HudSkipped)
{
    /// <summary>One line for each thing that would change.</summary>
    public IReadOnlyList<string> Lines()
    {
        var lines = new List<string>();
        if (Binds > 0) lines.Add(Count(Binds, "keybind"));
        if (Movement is { } type) lines.Add($"Movement type, back to {type}");
        foreach (var (slot, elements) in Layouts)
            lines.Add($"HUD layout {slot + 1}: {Count(elements, "element")}");
        if (SwitchTo is { } to) lines.Add($"Switches to HUD layout {to + 1}");
        if (lines.Count == 0) lines.Add("Nothing differs from what you have now.");
        if (HudSkipped) lines.Add("The HUD is left alone: never overwrite is on.");
        return lines;
    }

    private static string Count(int n, string what) => n == 1 ? $"1 {what}" : $"{n} {what}s";
}

public sealed record BackupInfo(string File, DateTime? CreatedUtc, bool ThisCharacter, bool Readable, MovementType? Movement = null, bool Hud = false, bool GameStart = false);
