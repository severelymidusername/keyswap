using System.Collections.Generic;
using Dalamud.Configuration;
using KeySwap.Core;

namespace KeySwap;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Set once the user accepts that loading overwrites KEYBIND.DAT.</summary>
    public bool OverwriteAccepted { get; set; }

    public bool ShowCraftersAndGatherers { get; set; }

    public bool DeleteOldBackups { get; set; } = true;

    public int BackupsToKeep { get; set; } = 5;

    /// <summary>Leaves the Load button usable on a preset that is already active.</summary>
    public bool AlwaysAllowLoad { get; set; }

    public bool HideUndoButton { get; set; }

    public bool HideChatMessages { get; set; }

    /// <summary>Loads change the game's memory only; KEYBIND.DAT is left as it is.</summary>
    public bool NeverOverwriteGameFiles { get; set; }

    /// <summary>Character id to the preset that character last used.</summary>
    public Dictionary<ulong, string> CurrentPresets { get; set; } = new();

    /// <summary>Job id to the preset loaded when the player switches to that job.</summary>
    public Dictionary<uint, string> JobPresets { get; set; } = new();

    /// <summary>Job id to the command run after that job's preset has loaded.</summary>
    public Dictionary<uint, JobCommand> JobCommands { get; set; } = new();

    /// <summary>Lets job commands run back to back, without the wait that stops a loop.</summary>
    public bool DisableJobCommandCooldown { get; set; }
}
