using System;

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

public sealed record BackupInfo(string File, DateTime? CreatedUtc, bool ThisCharacter, bool Readable, MovementType? Movement = null, bool Hud = false, bool GameStart = false);
