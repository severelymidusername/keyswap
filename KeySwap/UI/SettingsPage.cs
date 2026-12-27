using System;
using Dalamud.Bindings.ImGui;

namespace KeySwap.UI;

internal sealed class SettingsPage : IPage
{
    private readonly Configuration config;
    private readonly Action save;
    private readonly Func<int, int> backupsBeyond;

    // A change that would delete backups, shown with a warning until it is confirmed.
    private (bool Prune, int Keep)? pending;
    private int pendingDeletes;

    public SettingsPage(Configuration config, Action save, Func<int, int> backupsBeyond)
    {
        this.backupsBeyond = backupsBeyond;
        this.config = config;
        this.save = save;
    }

    public string Title => "Settings";

    public void Draw()
    {
        Widgets.Heading("Game files");
        var never = config.NeverOverwriteGameFiles;
        if (Widgets.Checkbox("Never overwrite game files", ref never))
        {
            config.NeverOverwriteGameFiles = never;
            save();
        }

        Widgets.Muted("The keybind file is not written to disk, so changes need to be applied every time the game is "
                      + "opened. Saving in the game's own Keybind window still writes them, and the game saves the "
                      + "movement type itself.");
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Caution);
        ImGui.TextWrapped("Applying stored HUD layouts does NOT work while this is turned on. Storing them in your "
                          + "presets still works.");
        ImGui.PopStyleColor();

        ImGui.Spacing();
        Widgets.Heading("Automation");
        var show = config.ShowCraftersAndGatherers;
        if (Widgets.Checkbox("Show Crafters & Gatherers in Automation Selection", ref show))
        {
            config.ShowCraftersAndGatherers = show;
            save();
        }

        var noCooldown = config.DisableJobCommandCooldown;
        if (Widgets.Checkbox("Disable the job change command cooldown", ref noCooldown))
        {
            config.DisableJobCommandCooldown = noCooldown;
            save();
        }

        Widgets.Muted("By default, a job's command does not run within 3 seconds of the last one, to prevent an "
                      + "accidental loop.");
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Caution);
        ImGui.TextWrapped("Without the wait, a command that changes your job can loop without end. Be careful.");
        ImGui.PopStyleColor();

        ImGui.Spacing();
        Widgets.Heading("Window and chat");
        var allowLoad = config.AlwaysAllowLoad;
        if (Widgets.Checkbox("Keep \"Load\" clickable on the active preset", ref allowLoad))
        {
            config.AlwaysAllowLoad = allowLoad;
            save();
        }

        var hideUndo = config.HideUndoButton;
        if (Widgets.Checkbox("Always hide the \"Undo load\" button", ref hideUndo))
        {
            config.HideUndoButton = hideUndo;
            save();
        }

        var hideChat = config.HideChatMessages;
        if (Widgets.Checkbox("Hide KeySwap's chat messages", ref hideChat))
        {
            config.HideChatMessages = hideChat;
            save();
        }

        ImGui.Spacing();
        Widgets.Heading("Backups");
        BackupLimit();
        Widgets.Muted("Counted per character. Older backups are permanently deleted the next time a load makes one.");
    }

    private void BackupLimit()
    {
        var prune = pending?.Prune ?? config.DeleteOldBackups;
        if (Widgets.Checkbox("Delete old backups, always keep", ref prune))
            Change(prune, pending?.Keep ?? config.BackupsToKeep);

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * Theme.Scale);
        var keep = pending?.Keep ?? config.BackupsToKeep;
        if (ImGui.InputInt("##keep", ref keep, 1))
            Change(pending?.Prune ?? config.DeleteOldBackups, Math.Clamp(keep, 1, 999));

        if (pending is not { } change) return;
        var backups = pendingDeletes == 1 ? "1 existing backup is" : $"{pendingDeletes} existing backups are";
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Caution);
        ImGui.TextWrapped($"{backups} beyond a limit of {change.Keep}, and will be permanently deleted as loads "
                          + "make new ones.");
        ImGui.PopStyleColor();
        if (ImGui.Button($"Keep only {change.Keep}"))
            Apply(change.Prune, change.Keep);
        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
            pending = null;
    }

    /// <summary>Saves straight away unless the change would put existing backups up for deletion.</summary>
    private void Change(bool prune, int keep)
    {
        var lower = prune && (!config.DeleteOldBackups || keep < config.BackupsToKeep);
        pendingDeletes = lower ? backupsBeyond(keep) : 0;
        if (pendingDeletes > 0)
            pending = (prune, keep);
        else
            Apply(prune, keep);
    }

    private void Apply(bool prune, int keep)
    {
        config.DeleteOldBackups = prune;
        config.BackupsToKeep = keep;
        pending = null;
        save();
    }
}
