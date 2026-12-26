using System;
using Dalamud.Bindings.ImGui;

namespace KeySwap.UI;

internal sealed class SettingsPage : IPage
{
    private readonly Configuration config;
    private readonly Action save;

    public SettingsPage(Configuration config, Action save)
    {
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
        ImGui.TextWrapped("Applying stored HUD layouts does NOT work while this is turned on. Storing them in your"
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
        var prune = config.DeleteOldBackups;
        if (Widgets.Checkbox("Delete old backups, always keep", ref prune))
        {
            config.DeleteOldBackups = prune;
            save();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * Theme.Scale);
        var keep = config.BackupsToKeep;
        if (ImGui.InputInt("##keep", ref keep, 1))
        {
            config.BackupsToKeep = Math.Clamp(keep, 1, 999);
            save();
        }

        Widgets.Muted("Counted per character. Older backups are permanently deleted the next time a load makes one.");
    }
}
