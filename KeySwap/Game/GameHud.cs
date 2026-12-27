using System;
using System.IO;
using System.Runtime.InteropServices;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using KeySwap.Core;

namespace KeySwap.Game;

/// <summary>
/// HUD layouts, through the structures FFXIVClientStructs maps. The active data set holds the four
/// layouts one after another, 112 elements each; see docs/how-it-works.md.
/// </summary>
internal sealed unsafe class GameHud : IGameHud
{
    private readonly IPlayerState player;
    private readonly IPluginLog log;

    public GameHud(IPlayerState player, IPluginLog log)
    {
        this.player = player;
        this.log = log;
    }

    public string? Unavailable
    {
        get
        {
            if (!player.IsLoaded || player.ContentId == 0) return "Log in to a character first.";
            var config = AddonConfig.Instance();
            if (config == null || !config->IsLoaded || config->ActiveDataSet == null)
                return "The game's HUD data is not ready.";
            var data = config->ActiveDataSet;
            if (sizeof(AddonConfigEntry) != Hud.ElementSize
                || data->HudLayoutConfigEntries.Length != Hud.Slots * Hud.Elements
                || data->CurrentHudLayout is < 0 or >= Hud.Slots)
                return "The game's HUD data looks different than expected. KeySwap needs an update.";
            return null;
        }
    }

    public bool IsEditorOpen
    {
        get
        {
            var agent = AgentHUDLayout.Instance();
            return agent != null && agent->AgentInterface.IsAgentActive();
        }
    }

    public string? FilePath
    {
        get
        {
            var framework = Framework.Instance();
            if (framework == null || player.ContentId == 0) return null;
            var userPath = framework->UserPathString;
            return string.IsNullOrEmpty(userPath)
                ? null
                : Path.Combine(userPath, $"FFXIV_CHR{player.ContentId:X16}", "ADDON.DAT");
        }
    }

    public int CurrentSlot => AddonConfig.Instance()->ActiveDataSet->CurrentHudLayout;

    public byte[] ReadSlot(int slot) => Bytes(slot).ToArray();

    public void WriteSlot(int slot, byte[] data)
    {
        if (data.Length != Hud.SlotSize)
            throw new ArgumentException($"Refusing to write HUD layout {slot + 1}: wrong size.");
        data.CopyTo(Bytes(slot));
    }

    public void Reload() => AddonConfig.Instance()->ApplyHudLayout();

    // The same arguments the game's /hudlayout command passes.
    public void SwitchTo(int slot) => AddonConfig.Instance()->ChangeHudLayout((uint)slot, false, true);

    public bool TrySave(out Func<bool>? written, out string detail)
    {
        var path = FilePath;
        var writtenBefore = path != null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : (DateTime?)null;

        var config = AddonConfig.Instance();
        config->HasChanges = true;
        config->SaveFile(true);
        log.Information("Asked the game to save HUD layouts.");

        written = writtenBefore == null ? null : () => File.GetLastWriteTimeUtc(path!) != writtenBefore;
        detail = string.Empty;
        return true;
    }

    private static Span<byte> Bytes(int slot)
    {
        if (slot is < 0 or >= Hud.Slots)
            throw new ArgumentOutOfRangeException(nameof(slot), $"There is no HUD layout {slot}.");
        var entries = AddonConfig.Instance()->ActiveDataSet->HudLayoutConfigEntries;
        return MemoryMarshal.AsBytes(entries.Slice(slot * Hud.Elements, Hud.Elements));
    }
}
