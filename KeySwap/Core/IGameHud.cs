using System;

namespace KeySwap.Core;

/// <summary>Everything HUD Layout Overwrite needs from the running game. Slots count from 0.</summary>
public interface IGameHud
{
    /// <summary>Null when HUD layouts can be read and written, otherwise why not.</summary>
    string? Unavailable { get; }

    bool IsEditorOpen { get; }

    /// <summary>Where the game keeps this character's ADDON.DAT, if it can be worked out.</summary>
    string? FilePath { get; }

    /// <summary>The layout on screen.</summary>
    int CurrentSlot { get; }

    byte[] ReadSlot(int slot);
    void WriteSlot(int slot, byte[] data);

    /// <summary>Redraws the layout on screen from its slot.</summary>
    void Reload();

    void SwitchTo(int slot);

    /// <summary>As <see cref="IGameKeybinds.TrySave"/>, for ADDON.DAT.</summary>
    bool TrySave(out Func<bool>? written, out string detail);
}
