using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace KeySwap.Core;

/// <summary>The game's "Movement Settings" choice. Values match the game's MoveMode option.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MovementType
{
    Standard = 0,
    Legacy = 1,
}

/// <summary>One action's binding. <see cref="Data"/> is the game's raw record as hex.</summary>
public sealed record KeybindEntry(int Id, string? Name, string Data);

/// <summary>A snapshot of the keybinds, used for both presets and backups.</summary>
public sealed class KeybindSet
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;
    public DateTime CreatedUtc { get; set; }
    public string GameVersion { get; set; } = string.Empty;

    /// <summary>Set on backups only, so presets carry no character id.</summary>
    public ulong CharacterId { get; set; }

    /// <summary>
    /// On a preset: the movement type to apply with it, or null to leave the setting alone.
    /// On a backup: the type to put back, recorded only when the load was about to change it.
    /// </summary>
    public MovementType? Movement { get; set; }

    /// <summary>
    /// On a preset: HUD Layout Overwrite, null when it is off. On a backup: the layouts to put back,
    /// recorded only when the load was about to change them.
    /// </summary>
    public HudSettings? Hud { get; set; }

    /// <summary>Set on a game-start restore point: which run of the game it was taken in.</summary>
    public string? GameRun { get; set; }

    public List<KeybindEntry> Binds { get; set; } = new();
}
