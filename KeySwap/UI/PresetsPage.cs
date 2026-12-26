using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>Saving, loading and managing presets.</summary>
internal sealed class PresetsPage : IPage
{
    private readonly Widgets widgets;
    private readonly WindowData data;
    private readonly KeySwapService service;
    private readonly Action<Func<Outcome>> run;
    private readonly HudSection hud;
    private readonly HashSet<string> expanded = new();
    private string newName = string.Empty;

    public PresetsPage(Widgets widgets, WindowData data, KeySwapService service, Action<Func<Outcome>> run,
                       HudSection hud)
    {
        this.hud = hud;
        this.widgets = widgets;
        this.data = data;
        this.service = service;
        this.run = run;
    }

    public string Title => "Presets";

    private static float S => Theme.Scale;

    public void DrawToolbar()
    {
        var buttonWidth = 96 * S;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - buttonWidth - ImGui.GetStyle().ItemSpacing.X);
        var enter = ImGui.InputTextWithHint("##name", "Name your current binds", ref newName, 64,
                                            ImGuiInputTextFlags.EnterReturnsTrue);

        var name = newName.Trim();
        ImGui.SameLine();
        ImGui.BeginDisabled(name.Length == 0);
        var clicked = Widgets.AccentButton("Save", new Vector2(buttonWidth, ImGui.GetFrameHeight()));
        ImGui.EndDisabled();

        if ((clicked || enter) && name.Length > 0)
        {
            run(() =>
            {
                var outcome = service.SavePreset(name, false);
                if (outcome.Ok) newName = string.Empty;
                return outcome;
            });
        }
    }

    public void Draw()
    {
        if (data.Presets.Count == 0)
        {
            widgets.Empty(FontAwesomeIcon.Keyboard, "No presets yet", "Name your current binds above and press Save.");
            return;
        }

        foreach (var preset in data.Presets)
            PresetCard(preset);
    }

    private void PresetCard(PresetInfo preset)
    {
        var name = preset.Name;
        ImGui.PushID(name);

        var icon = 32 * S;
        var load = 72 * S;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var buttons = load + (icon * 2) + (spacing * 2);

        var (detail, color) = preset switch
        {
            { Readable: false } => ("File cannot be read", Theme.Danger),
            { Active: true } => ("Active now", Theme.Success),
            { Modified: true, Differences: 0, HudDiffers: true } => ("Last loaded, HUD differs", Theme.Warning),
            { Modified: true, Differences: 0 } => ("Last loaded, movement differs", Theme.Warning),
            { Modified: true, Differences: { } n } => ($"Last loaded, {Binds(n)}", Theme.Warning),
            { Differences: 0, HudDiffers: true } => ("HUD layout differs", Theme.Muted),
            { Differences: 0 } => ("Movement type differs", Theme.Muted),
            { Differences: { } n } => (Binds(n), Theme.Muted),
            _ => ($"Saved {Widgets.Format(preset.CreatedUtc)}", Theme.Muted),
        };

        var movementNote = preset.Movement is { } movement ? $"{movement} movement" : null;
        if (preset.Hud is { Enabled: true })
            movementNote = movementNote == null ? "HUD" : $"{movementNote}, HUD";

        var open = expanded.Contains(name);
        var row = ImGui.GetFrameHeightWithSpacing();
        var extra = !preset.Readable ? 0
            : (28 * S) + (open ? (row * 2) + ImGui.GetTextLineHeight() + (20 * S) + hud.Height(preset) : 0);
        var (actions, end) = Widgets.BeginCard(name, detail, color,
            preset.Active ? Theme.Success : preset.Modified ? Theme.Warning : null, buttons, extra, note: movementNote);
        // The card may cut long text off, so hovering shows all of it.
        if (ImGui.IsItemHovered() && preset.CreatedUtc != null)
        {
            var more = movementNote == null ? string.Empty : $"\n{movementNote}";
            ImGui.SetTooltip($"{name}\n{detail}{more}\nSaved {Widgets.Format(preset.CreatedUtc)}");
        }

        ImGui.SetCursorScreenPos(actions);
        ImGui.BeginDisabled(!preset.Readable || preset.Active);
        if (Widgets.AccentButton("Load", new Vector2(load, icon)))
            run(() => service.LoadPreset(name));
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (widgets.IconButton("overwrite", FontAwesomeIcon.Save, icon, Theme.Text, "Overwrite with current binds"))
            ImGui.OpenPopup("overwrite?");
        ImGui.SameLine();
        if (widgets.IconButton("delete", FontAwesomeIcon.Trash, icon, Theme.Danger, "Delete preset"))
            ImGui.OpenPopup("delete?");

        Widgets.Confirm("overwrite?", $"Replace \"{name}\" with your current binds?", "Overwrite",
                () => run(() => service.SavePreset(name, true)));
        Widgets.Confirm("delete?", $"Delete \"{name}\"?", "Delete", () => run(() => service.DeletePreset(name)));

        if (preset.Readable)
            AdvancedSettings(preset, new Vector2(end.X, end.Y - extra), open);

        Widgets.EndCard(end);
        ImGui.PopID();
    }

    private void AdvancedSettings(PresetInfo preset, Vector2 top, bool open)
    {
        var name = preset.Name;
        var left = top.X + (16 * S);
        var draw = ImGui.GetWindowDrawList();
        draw.AddLine(top + new Vector2(12 * S, 0), top + new Vector2(ImGui.GetContentRegionAvail().X - (12 * S), 0),
                     Theme.U32(Theme.Border));

        // The little arrow that folds the section out.
        const string label = "Advanced settings";
        var toggle = new Vector2(left, top.Y + (3 * S));
        ImGui.SetCursorScreenPos(toggle);
        var size = new Vector2((24 * S) + ImGui.CalcTextSize(label).X, 22 * S);
        if (ImGui.InvisibleButton("advanced", size))
        {
            if (!expanded.Remove(name))
                expanded.Add(name);
        }

        var color = ImGui.IsItemHovered() ? Theme.Accent : Theme.Muted;
        var middle = toggle.Y + (size.Y / 2);
        widgets.Icon(draw, open ? FontAwesomeIcon.AngleDown : FontAwesomeIcon.AngleRight, new Vector2(left + (6 * S), middle), color);
        draw.AddText(new Vector2(left + (18 * S), middle - (ImGui.GetTextLineHeight() / 2)), Theme.U32(color), label);

        if (!open) return;

        var row = ImGui.GetFrameHeightWithSpacing();
        var y = top.Y + (30 * S);
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        var apply = preset.Movement != null;
        if (Widgets.Checkbox("Apply movement type", ref apply))
        {
            // Start from what the game uses now, so ticking the box alone changes nothing.
            var value = apply ? data.Movement ?? MovementType.Standard : (MovementType?)null;
            run(() => service.SetMovement(name, value));
        }

        ImGui.SetCursorScreenPos(new Vector2(left + (24 * S), y + row));
        ImGui.BeginDisabled(preset.Movement == null);
        if (Widgets.RadioButton("Standard", preset.Movement == MovementType.Standard))
            run(() => service.SetMovement(name, MovementType.Standard));
        ImGui.SameLine(0, 18 * S);
        if (Widgets.RadioButton("Legacy", preset.Movement == MovementType.Legacy))
            run(() => service.SetMovement(name, MovementType.Legacy));
        ImGui.EndDisabled();

        var current = data.Movement?.ToString() ?? "unknown";
        draw.AddText(new Vector2(left, y + (row * 2)), Theme.U32(Theme.Muted), $"The game is currently set to {current}.");

        hud.Draw(preset, new Vector2(left, y + (row * 2) + ImGui.GetTextLineHeight() + (10 * S)));
    }

    private static string Binds(int count) => count == 1 ? "1 bind differs" : $"{count} binds differ";
}
