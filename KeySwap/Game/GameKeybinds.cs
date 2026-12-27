using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dalamud.Game.Config;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using KeySwap.Core;

namespace KeySwap.Game;

internal sealed unsafe class GameKeybinds : IGameKeybinds
{
    // UIInputData embeds the KEYBIND.DAT UserFileEvent here. FFXIVClientStructs does not map it;
    // see docs/how-it-works.md. The file name is checked before every use in case a patch moves it.
    private const int SaveObjectOffset = 0x9D0;
    private const int FileNameOffset = 0x30;

    private readonly IPlayerState player;
    private readonly IPluginLog log;
    private readonly IGameConfig config;
    private readonly Dictionary<int, string?> names = new();

    public GameKeybinds(IPlayerState player, IGameConfig config, IPluginLog log)
    {
        this.player = player;
        this.log = log;
        this.config = config;
    }

    public string? Unavailable
    {
        get
        {
            if (!player.IsLoaded || player.ContentId == 0) return "Log in to a character first.";
            var input = UIInputData.Instance();
            if (input == null || input->Keybinds == null) return "The game's input data is not ready.";
            if (sizeof(Keybind) != KeybindApplier.RecordSize || input->NumKeybinds is <= 0 or > 4096)
                return "The game's keybind data looks different than expected. KeySwap needs an update.";
            return null;
        }
    }

    public bool IsKeybindWindowOpen
    {
        get
        {
            var agent = AgentConfigkey.Instance();
            return agent != null && agent->IsAgentActive();
        }
    }

    public ulong CharacterId => player.ContentId;

    public string GameVersion
    {
        get
        {
            var framework = Framework.Instance();
            return framework == null ? string.Empty : framework->GameVersionString;
        }
    }

    public string? KeybindFilePath
    {
        get
        {
            var framework = Framework.Instance();
            if (framework == null || player.ContentId == 0) return null;
            var userPath = framework->UserPathString;
            return string.IsNullOrEmpty(userPath)
                ? null
                : Path.Combine(userPath, $"FFXIV_CHR{player.ContentId:X16}", "KEYBIND.DAT");
        }
    }

    public MovementType? Movement
        => config.TryGet(UiControlOption.MoveMode, out uint value) && value <= 1 ? (MovementType)value : null;

    public bool TrySetMovement(MovementType type)
    {
        config.Set(UiControlOption.MoveMode, (uint)type);
        return Movement == type;
    }

    public int Count => UIInputData.Instance()->NumKeybinds;

    public string? NameOf(int id)
    {
        if (!names.TryGetValue(id, out var name))
            names[id] = name = Enum.GetName(typeof(InputId), Enum.ToObject(typeof(InputId), id));
        return name;
    }

    public byte[] Read(int id)
    {
        var binds = UIInputData.Instance()->GetKeybindSpan();
        fixed (Keybind* bind = &binds[id])
            return new ReadOnlySpan<byte>(bind, KeybindApplier.RecordSize).ToArray();
    }

    public void Write(int id, byte[] data)
    {
        if (data.Length != KeybindApplier.RecordSize || id < 0 || id >= Count)
            throw new ArgumentOutOfRangeException(nameof(id), $"Refusing to write keybind {id}.");
        fixed (byte* bytes = data)
            UIInputData.Instance()->SetKeybind((InputId)id, (Keybind*)bytes);
    }

    public bool TrySave(out Func<bool>? written, out string detail)
    {
        written = null;
        var address = (byte*)UIInputData.Instance() + SaveObjectOffset;
        if (!new ReadOnlySpan<byte>(address + FileNameOffset, 12).SequenceEqual(Encoding.ASCII.GetBytes("KEYBIND.DAT\0")))
        {
            detail = "the game's save routine was not where expected (probably changed by a patch).";
            return false;
        }

        var path = KeybindFilePath;
        var writtenBefore = path != null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : (DateTime?)null;

        var file = (UserFileManager.UserFileEvent*)address;
        file->HasChanges = true;
        file->SaveFile(true);
        log.Information("Asked the game to save keybinds. Pending: {Pending}, still dirty: {Dirty}",
                        file->IsSavePending, file->HasChanges);

        if (writtenBefore != null)
            written = () => File.GetLastWriteTimeUtc(path!) != writtenBefore;

        detail = string.Empty;
        return true;
    }
}
