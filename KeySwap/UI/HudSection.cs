using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The HUD controls inside a preset's advanced settings: switching, and the experimental overwrite.</summary>
internal sealed class HudSection
{
    private readonly KeySwapService service;
    private readonly Action<Func<Outcome>> run;
    private readonly Func<bool> neverSave;

    public HudSection(KeySwapService service, Action<Func<Outcome>> run, Func<bool> neverSave)
    {
        this.service = service;
        this.run = run;
        this.neverSave = neverSave;
    }

    private static float S => Theme.Scale;

    private static float TextRow => ImGui.GetTextLineHeight() + (4 * S);

    /// <summary>Room the section needs, so the card can be drawn around it.</summary>
    public float Height(PresetInfo preset)
        => (TextRow * (1 + (ShowsNeverSave(preset) ? 1 : 0) + (preset.HudStale ? 1 : 0)))
           + (ImGui.GetFrameHeightWithSpacing() * 4);

    public void Draw(PresetInfo preset, Vector2 top)
    {
        var name = preset.Name;
        var y = top.Y;

        // Switching is its own setting: it works whether or not layouts are overwritten.
        ImGui.SetCursorScreenPos(new Vector2(top.X, y));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Switch to HUD layout");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(140 * S);
        var current = preset.Hud?.SwitchTo;
        Widgets.PushOutline();
        var open = ImGui.BeginCombo("##hudSwitch", SwitchName(current));
        Widgets.PopOutline();
        if (open)
        {
            foreach (var option in new int?[] { null, 0, 1, 2, 3 })
            {
                if (ImGui.Selectable(SwitchName(option), option == current))
                    run(() => service.SetHudSwitch(name, option));
            }

            ImGui.EndCombo();
        }

        y += ImGui.GetFrameHeightWithSpacing();
        // Off by default, and off keeps the stored layouts; the controls below stay usable to manage them.
        ImGui.SetCursorScreenPos(new Vector2(top.X, y));
        var enabled = preset.Hud?.Enabled == true;
        if (Widgets.Checkbox("Apply HUD layouts", ref enabled, "(experimental)"))
        {
            var value = enabled;
            run(() => service.SetHudEnabled(name, value));
        }

        y += ImGui.GetFrameHeightWithSpacing();

        var left = top.X + (24 * S);
        Line(left, ref y, "Replaces the ticked layouts. Backed up first.", Theme.Muted);

        ImGui.SetCursorScreenPos(new Vector2(left, y));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Layouts");
        for (var slot = 0; slot < Hud.Slots; slot++)
        {
            ImGui.SameLine(0, 14 * S);
            var ticked = preset.Hud?.Layouts.Any(l => l.Slot == slot) == true;
            if (Widgets.Checkbox($"{slot + 1}##hud", ref ticked))
            {
                var (index, include) = (slot, ticked);
                run(() => service.SetHudSlot(name, index, include));
            }
        }

        y += ImGui.GetFrameHeightWithSpacing();
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        ImGui.BeginDisabled(preset.Hud == null || preset.Hud.Layouts.Count == 0);
        if (ImGui.Button("Store current HUD layouts"))
            run(() => service.StoreHud(name));
        ImGui.EndDisabled();

        y += ImGui.GetFrameHeightWithSpacing();
        if (preset.HudStale)
            Line(left, ref y, "Stored before a patch. Store again to apply.", Theme.Caution);
        if (ShowsNeverSave(preset))
            Line(top.X, ref y, "Not applied: never overwrite is on.", Theme.Caution);
    }

    private bool ShowsNeverSave(PresetInfo preset) => preset.Hud?.Applies == true && neverSave();

    private static string SwitchName(int? slot) => slot is { } s ? $"Layout {s + 1}" : "Don't switch";

    private static void Line(float x, ref float y, string text, Vector4 color)
    {
        ImGui.GetWindowDrawList().AddText(new Vector2(x, y), Theme.U32(color), text);
        y += TextRow;
    }
}
