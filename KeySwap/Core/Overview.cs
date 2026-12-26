using System;

namespace KeySwap.Core;

/// <param name="Differences">Binds that loading would change; null when it cannot be compared.</param>
public sealed record PresetInfo(
    string Name, DateTime? CreatedUtc, int? Differences, bool Readable,
    MovementType? Movement = null, bool MovementDiffers = false)
{
    public bool Active => Differences == 0 && !MovementDiffers;

    /// <summary>The preset in use, changed since it was loaded or saved.</summary>
    public bool Modified { get; init; }
}

public sealed record BackupInfo(string File, DateTime? CreatedUtc, bool ThisCharacter, bool Readable, MovementType? Movement = null);
