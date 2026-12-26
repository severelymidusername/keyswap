using System;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The binds saved before every load, newest first.</summary>
internal sealed class BackupsPage : IPage
{
    private readonly Widgets widgets;
    private readonly WindowData data;
    private readonly KeySwapService service;
    private readonly PresetStore store;
    private readonly Action<Func<Outcome>> run;

    public BackupsPage(Widgets widgets, WindowData data, KeySwapService service, PresetStore store,
                       Action<Func<Outcome>> run)
    {
        this.widgets = widgets;
        this.data = data;
        this.service = service;
        this.store = store;
        this.run = run;
    }

    public string Title => "Backups";

    private static float S => Theme.Scale;

    public void Draw()
    {
        if (data.Backups.Count == 0)
        {
            widgets.Empty(FontAwesomeIcon.History, "No backups yet", "One is made before every load.");
            return;
        }

        var restore = 80 * S;
        var icon = 32 * S;
        var buttons = restore + ImGui.GetStyle().ItemSpacing.X + icon;
        foreach (var backup in data.Backups)
        {
            ImGui.PushID(backup.File);
            var detail = !backup.Readable ? "File cannot be read"
                : backup.ThisCharacter ? "This character" : "Another character";
            if (backup.Movement is { } movement)
                detail += $", restores {movement}";
            if (backup.Hud)
                detail += backup.Movement == null ? ", restores HUD" : ", HUD";
            var title = backup.CreatedUtc == null ? backup.File : Widgets.Format(backup.CreatedUtc);
            var (actions, end) = Widgets.BeginCard(title, detail, backup.Readable ? Theme.Muted : Theme.Danger, null, buttons);

            // The card may cut long text off, so hovering shows all of it.
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{title}\n{detail}");

            ImGui.SetCursorScreenPos(actions);
            ImGui.BeginDisabled(!backup.Readable);
            if (ImGui.Button("Restore", new Vector2(restore, icon)))
            {
                var file = backup.File;
                run(() => service.RestoreBackup(file));
            }

            ImGui.EndDisabled();

            // A backup that cannot be read can still be deleted.
            ImGui.SameLine();
            if (widgets.IconButton("delete", FontAwesomeIcon.Trash, icon, Theme.Danger, "Delete backup"))
                ImGui.OpenPopup("delete?");
            var doomed = backup.File;
            Widgets.Confirm("delete?", $"Delete the backup from {title}?", "Delete",
                            () => run(() => service.DeleteBackup(doomed)), "This cannot be undone.");

            Widgets.EndCard(end);
            ImGui.PopID();
        }

        if (data.Backups.Count == WindowData.BackupsShown)
            Widgets.Muted($"Only the newest {WindowData.BackupsShown} are listed. Older ones are in the folder.");

        if (ImGui.Button("Open backup folder"))
            Process.Start(new ProcessStartInfo(store.BackupDir) { UseShellExecute = true });
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(store.BackupDir);
    }
}
