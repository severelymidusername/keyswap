using System;

namespace KeySwap.Core;

/// <summary>Everything the plugin needs from the running game.</summary>
public interface IGameKeybinds
{
    /// <summary>Null when keybinds can be read and written, otherwise why not.</summary>
    string? Unavailable { get; }

    bool IsKeybindWindowOpen { get; }
    ulong CharacterId { get; }
    string GameVersion { get; }

    /// <summary>Where the game keeps this character's KEYBIND.DAT, if it can be worked out.</summary>
    string? KeybindFilePath { get; }

    /// <summary>Null if the setting cannot be read.</summary>
    MovementType? Movement { get; }

    bool TrySetMovement(MovementType type);

    int Count { get; }
    string? NameOf(int id);
    byte[] Read(int id);
    void Write(int id, byte[] data);

    /// <summary>
    /// Asks the game to write the live keybinds to disk. The write happens later;
    /// <paramref name="written"/> reports when it has, or is null if that cannot be checked.
    /// </summary>
    bool TrySave(out Func<bool>? written, out string detail);
}
