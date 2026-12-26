using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The HUD controls inside a preset's advanced settings: switching, and the experimental overwrite.</summary>
internal sealed class HudSection
{
    private readonly WindowData data;
    private readonly KeySwapService service;
    private readonly Action<Func<Outcome>> run;
    private readonly Func<bool> neverSave;

    public HudSection(WindowData data, KeySwapService service, Action<Func<Outcome>> run, Func<bool> neverSave)
    {
        this.data = data;
        this.service = service;
        this.run = run;
        this.neverSave = neverSave;
    }

    private static float S => Theme.Scale;

    private static float TextRow => ImGui.GetTextLineHeight() + (4 * S);

    /// <summary>Room the section needs, so the card can be drawn around it.</summary>
    public float Height(PresetInfo preset)
        => (TextRow * (3 + (Kept(preset) == null ? 0 : 1) + (ShowsNeverSave(preset) ? 1 : 0)
                       + (preset.HudStale ? 1 : 0)))
           + (ImGui.GetFrameHeightWithSpacing() * 4);

    public void Draw(PresetInfo preset, Vector2 top)
    {
        var name = preset.Name;
        var y = top.Y;

        // Switching is its own setting: it works whether or not layouts are overwritten.
        ImGui.SetCursorScreenPos(new Vector2(top.X, y));
        var current = preset.Hud?.SwitchTo;
        var switches = current != null;
        if (Widgets.Checkbox("Switch to HUD layout", ref switches))
        {
            // Start from the layout on screen, so ticking the box alone changes nothing.
            var value = switches ? data.HudSlot ?? 0 : (int?)null;
            run(() => service.SetHudSwitch(name, value));
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(!switches);
        ImGui.SetNextItemWidth(100 * S);
        Widgets.PushOutline();
        var open = ImGui.BeginCombo("##hudSwitch", SwitchName(current ?? data.HudSlot ?? 0));
        Widgets.PopOutline();
        if (open)
        {
            for (var option = 0; option < Hud.Slots; option++)
            {
                if (ImGui.Selectable(SwitchName(option), option == current))
                {
                    var chosen = option;
                    run(() => service.SetHudSwitch(name, chosen));
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        y += ImGui.GetFrameHeightWithSpacing();

        // Off by default, and off keeps the stored layouts; the controls below stay usable to manage them.
        ImGui.SetCursorScreenPos(new Vector2(top.X, y));
        var enabled = preset.Hud?.Enabled == true;
        if (Widgets.Checkbox("Replace HUD layouts", ref enabled, "(experimental)"))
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
            var ticked = preset.Hud?.Layouts.Any(l => l.Slot == slot && !l.Excluded) == true;
            if (Widgets.Checkbox($"{slot + 1}##hud", ref ticked))
            {
                var (index, include) = (slot, ticked);
                run(() => service.SetHudSlot(name, index, include));
            }
        }

        y += ImGui.GetFrameHeightWithSpacing();
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        var stored = Numbers(preset, excluded: false);
        ImGui.BeginDisabled(stored == null);
        if (ImGui.Button("Store current HUD layouts"))
            ImGui.OpenPopup("store?");
        ImGui.EndDisabled();
        Widgets.Confirm("store?", $"Overwrite the stored copy of HUD layout {stored}?", "Overwrite",
                        () => run(() => service.StoreHud(name)));

        y += ImGui.GetFrameHeightWithSpacing();
        // Two lines, so that it fits the narrowest window.
        Line(left, ref y, "Stores where your HUD elements are now and", Theme.Muted);
        Line(left, ref y, "puts them there when this preset loads.", Theme.Muted);
        if (Kept(preset) is { } kept)
            Line(left, ref y, $"Unticked, copy still kept: {kept}", Theme.Muted);
        if (preset.HudStale)
            Line(left, ref y, "Stored before a patch. Store again to apply.", Theme.Caution);
        if (ShowsNeverSave(preset))
            Line(top.X, ref y, "Not applied: never overwrite is on.", Theme.Caution);
    }

    private bool ShowsNeverSave(PresetInfo preset) => preset.Hud?.Applies == true && neverSave();

    /// <summary>The layout numbers stored but unticked, or null if there are none.</summary>
    private static string? Kept(PresetInfo preset) => Numbers(preset, excluded: true);

    private static string? Numbers(PresetInfo preset, bool excluded)
    {
        var numbers = preset.Hud?.Layouts.Where(l => l.Excluded == excluded).Select(l => l.Slot + 1).ToList();
        return numbers is { Count: > 0 } ? string.Join(", ", numbers) : null;
    }

    private static string SwitchName(int slot) => $"HUD {slot + 1}";

    private static void Line(float x, ref float y, string text, Vector4 color)
    {
        ImGui.GetWindowDrawList().AddText(new Vector2(x, y), Theme.U32(color), text);
        y += TextRow;
    }
}
