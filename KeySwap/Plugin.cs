using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using KeySwap.Core;
using KeySwap.Game;
using KeySwap.UI;

namespace KeySwap;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/keyswap";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPlayerState Player { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("KeySwap");
    private readonly MainWindow window;
    private readonly Header header;
    private readonly KeySwapService service;
    private readonly Configuration config;
    private readonly WindowData data;
    private readonly JobAutomation automation;
    private ulong startPointCharacter;
    private long nextStartPointAttempt;
    private readonly JobCommandRunner jobCommands;

    public Plugin()
    {
        var store = new PresetStore(PluginInterface.GetPluginConfigDirectory());
        config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        service = new KeySwapService(new GameKeybinds(Player, GameConfig, Log), store,
                                     overwriteAccepted: () => config.OverwriteAccepted,
                                     backupLimit: () => config.DeleteOldBackups ? config.BackupsToKeep : null,
                                     current: new CurrentPreset(config.CurrentPresets, SaveConfig),
                                     neverSave: () => config.NeverOverwriteGameFiles,
                                     hud: new GameHud(Player, Log),
                                     // The game's start time, so that reloading the plugin is not a new run.
                                     gameRun: Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks.ToString());
        jobCommands = new JobCommandRunner(ChatCommands.Execute, noCooldown: () => config.DisableJobCommandCooldown);
        var widgets = new Widgets(PluginInterface.UiBuilder);
        data = new WindowData(service);
        header = new Header(PluginInterface.UiBuilder, widgets, data, service, Run);
        // Tabs appear in this order.
        IPage[] pages =
        {
            new PresetsPage(widgets, data, service, Run,
                            new HudSection(data, service, Run, () => config.NeverOverwriteGameFiles),
                            () => config.AlwaysAllowLoad),
            new AutomationPage(widgets, data, config, new Jobs(Data, Textures), SaveConfig),
            new BackupsPage(widgets, data, service, store, Run),
            new SettingsPage(config, SaveConfig, service.BackupsBeyond),
        };
        window = new MainWindow(widgets, data, header,
                                new Footer(widgets, data, service, Run, () => config.HideUndoButton), pages,
                                () => config.OverwriteAccepted, AcceptOverwrite);
        automation = new JobAutomation(config.JobPresets);
        windows.AddWindow(window);

        Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            // Dalamud prints "/keyswap → " before the first line; the others spell it out.
            HelpMessage = "Open the KeySwap window\n"
                        + "/keyswap <name> → Load a preset\n"
                        + "/keyswap load <name> → Load a preset\n"
                        + "/keyswap save <name> → Save your current binds as a preset\n"
                        + "/keyswap restore → Bring back the binds from before the last load",
        });
        PluginInterface.UiBuilder.Draw += windows.Draw;
        Framework.Update += OnUpdate;
        PluginInterface.UiBuilder.OpenMainUi += Open;
        PluginInterface.UiBuilder.OpenConfigUi += OpenSettings;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= Open;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenSettings;
        windows.RemoveAllWindows();
        header.Dispose();
        Commands.RemoveHandler(Command);
    }

    private void Open() => window.IsOpen = true;

    private void OpenSettings() => window.Open<SettingsPage>();

    private void AcceptOverwrite()
    {
        config.OverwriteAccepted = true;
        SaveConfig();
    }

    private void SaveConfig() => PluginInterface.SavePluginConfig(config);

    private void KeepStartPoint()
    {
        var character = Player.IsLoaded ? Player.ContentId : 0;
        if (character == startPointCharacter || Environment.TickCount64 < nextStartPointAttempt) return;
        if (character != 0 && !service.EnsureStartPoint())
        {
            nextStartPointAttempt = Environment.TickCount64 + 1000;
            return;
        }

        startPointCharacter = character;
        data.Invalidate();
    }

    private void OnUpdate(IFramework framework)
    {
        KeepStartPoint();
        var job = Player.IsLoaded ? Player.ClassJob.RowId : 0;
        if (automation.Tick(job, service.CanLoadNow) is { } preset)
            Run(() => service.LoadPreset(preset, true), outcome => RunJobCommand(job, outcome));
    }

    private void RunJobCommand(uint job, Outcome loaded)
    {
        // Not after a failed load, nor once the player has moved on to another job.
        if (!loaded.Ok || !Player.IsLoaded || Player.ClassJob.RowId != job) return;
        if (jobCommands.Run(config.JobCommands.GetValueOrDefault(job)) is { } problem)
            Announce(problem);
    }

    private void OnCommand(string command, string arguments)
    {
        var args = arguments.Trim();
        if (args.Length == 0)
        {
            window.Toggle();
            return;
        }

        // Loading is refused until the notice is accepted, so put it on screen.
        if (!config.OverwriteAccepted)
            Open();

        var parts = args.Split(' ', 2, StringSplitOptions.TrimEntries);
        var rest = parts.Length > 1 ? parts[1] : string.Empty;
        Run(parts[0].ToLowerInvariant() switch
        {
            "save" => () => service.SavePreset(rest, false),
            "load" => () => service.LoadPreset(rest),
            "restore" when rest.Length == 0 => service.RestoreLatest,
            _ => () => service.LoadPreset(args),
        });
    }

    /// <summary>Runs a game-touching operation on the framework thread and reports the result.</summary>
    private void Run(Func<Outcome> operation) => Run(operation, null);

    /// <param name="then">Called on the framework thread once the result has been reported.</param>
    private void Run(Func<Outcome> operation, Action<Outcome>? then) => Framework.RunOnFrameworkThread(() =>
    {
        var pending = operation();
        // Waiting for the game's file write must not block the game itself.
        Task.Run(async () =>
        {
            var outcome = await pending.Settle();
            await Framework.RunOnFrameworkThread(() =>
            {
                Announce(outcome);
                then?.Invoke(outcome);
            });
        });
    });

    private void Announce(Outcome outcome)
    {
        window.Report(outcome);
        if (outcome is { Ok: true, Quiet: true })
            return;
        if (outcome.Ok)
            Log.Information(outcome.Message);
        else
            Log.Warning(outcome.Message);

        // The window's message bar and the log still carry the result.
        if (config.HideChatMessages)
            return;
        if (outcome.Ok)
            Chat.Print(outcome.Message, "KeySwap");
        else
            Chat.PrintError(outcome.Message, "KeySwap");
    }
}
