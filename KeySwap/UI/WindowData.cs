using System;
using System.Collections.Generic;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>What the header and pages show, read again on a timer and after every operation.</summary>
internal sealed class WindowData
{
    public const int BackupsShown = 20;
    private const long RefreshMs = 1500;

    private readonly KeySwapService service;
    private long nextRefresh;
    private volatile bool stale = true;

    public WindowData(KeySwapService service) => this.service = service;

    public IReadOnlyList<PresetInfo> Presets { get; private set; } = Array.Empty<PresetInfo>();

    public IReadOnlyList<BackupInfo> Backups { get; private set; } = Array.Empty<BackupInfo>();

    public MovementType? Movement { get; private set; }

    public bool CanUndo { get; private set; }

    public int? HudSlot { get; private set; }

    /// <summary>Read everything again on the next frame.</summary>
    public void Invalidate() => stale = true;

    public void Refresh()
    {
        var now = Environment.TickCount64;
        var changed = stale;
        if (!changed && now < nextRefresh) return;
        stale = false;
        nextRefresh = now + RefreshMs;

        // Presets are compared on a timer, since binds can change in the game's own window.
        Presets = service.DescribePresets();
        Movement = service.CurrentMovement;
        CanUndo = service.CanUndoLoad;
        HudSlot = service.CurrentHudSlot;
        if (changed)
            Backups = service.DescribeBackups(BackupsShown);
    }
}
