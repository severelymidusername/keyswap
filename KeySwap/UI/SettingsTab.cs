using System;
using Dalamud.Bindings.ImGui;

namespace KeySwap.UI;

internal sealed class SettingsTab
{
    private readonly Configuration config;
    private readonly Action save;

    public SettingsTab(Configuration config, Action save)
    {
        this.config = config;
        this.save = save;
    }

    public void Draw()
    {
        var show = config.ShowCraftersAndGatherers;
        if (ImGui.Checkbox("Show Crafters & Gatherers in Automation Selection", ref show))
        {
            config.ShowCraftersAndGatherers = show;
            save();
        }

        var hideUndo = config.HideUndoButton;
        if (ImGui.Checkbox("Always hide the \"Undo load\" button", ref hideUndo))
        {
            config.HideUndoButton = hideUndo;
            save();
        }

        var hideChat = config.HideChatMessages;
        if (ImGui.Checkbox("Hide KeySwap's chat messages", ref hideChat))
        {
            config.HideChatMessages = hideChat;
            save();
        }

        var prune = config.DeleteOldBackups;
        if (ImGui.Checkbox("Delete old backups, always keep", ref prune))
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

        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextWrapped("Counted per character. Older backups are permanently deleted the next time a load makes one.");
        ImGui.PopStyleColor();
    }
}
