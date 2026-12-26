using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The name, preset count and movement switch above the tabs.</summary>
internal sealed class Header : IDisposable
{
    private readonly Widgets widgets;
    private readonly WindowData data;
    private readonly KeySwapService service;
    private readonly Action<Func<Outcome>> run;
    private readonly IFontHandle titleFont;

    public Header(IUiBuilder ui, Widgets widgets, WindowData data, KeySwapService service, Action<Func<Outcome>> run)
    {
        this.widgets = widgets;
        this.data = data;
        this.service = service;
        this.run = run;
        titleFont = ui.FontAtlas.NewDelegateFontHandle(
            e => e.OnPreBuild(toolkit => toolkit.AddDalamudDefaultFont(28)));
    }

    private static float S => Theme.Scale;

    public void Dispose() => titleFont.Dispose();

    public void Draw(bool showMovement)
    {
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var size = 46 * S;
        draw.AddRectFilled(start, start + new Vector2(size), Theme.U32(Theme.AccentDeep), 12 * S);
        draw.AddRect(start, start + new Vector2(size), Theme.U32(Theme.Accent), 12 * S);
        widgets.Icon(draw, FontAwesomeIcon.Keyboard, start + new Vector2(size / 2), Theme.Text);

        var textX = start.X + size + (12 * S);
        using (titleFont.Push())
            draw.AddText(new Vector2(textX, start.Y - (2 * S)), Theme.U32(Theme.Text), "KeySwap");

        if (showMovement)
            MovementSwitch(new Vector2(start.X + ImGui.GetContentRegionAvail().X, start.Y), size);
        ImGui.SetCursorScreenPos(start);

        var count = data.Presets.Count == 1 ? "1 preset" : $"{data.Presets.Count} presets";
        draw.AddText(new Vector2(textX, start.Y + size - ImGui.GetTextLineHeight()), Theme.U32(Theme.Muted),
                     count);

        ImGui.Dummy(new Vector2(size, size + (4 * S)));
    }

    /// <summary>The swap button in the header's top right, with a dot naming the active type.</summary>
    private void MovementSwitch(Vector2 topRight, float height)
    {
        const string title = "Movement";
        var label = data.Movement?.ToString() ?? "Not logged in";
        var dot = 4 * S;
        var radius = 6 * S;
        var gap = 6 * S;
        var titleWidth = ImGui.CalcTextSize(title).X;
        var labelWidth = ImGui.CalcTextSize(label).X + (dot * 2) + (6 * S);
        var width = Math.Max(titleWidth + ((gap + radius) * 2), labelWidth) + (16 * S);
        var min = new Vector2(topRight.X - width, topRight.Y);

        ImGui.SetCursorScreenPos(min);
        ImGui.BeginDisabled(data.Movement == null);
        if (ImGui.Button("##swapMovement", new Vector2(width, height)))
            run(service.SwapMovement);

        var draw = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();
        var top = min.Y + ((height - (line * 2) - (2 * S)) / 2);
        var middle = min.X + (width / 2);
        draw.AddText(new Vector2(middle - (titleWidth / 2), top), Theme.U32(Theme.Text), title);
        // Two half circles around the word, "(" and ")", which together read as a rotation.
        var reach = (titleWidth / 2) + gap;
        var centerY = top + (line / 2);
        HalfArrow(draw, new Vector2(middle - reach, centerY), radius, MathF.PI * 0.5f, Theme.Muted);
        HalfArrow(draw, new Vector2(middle + reach, centerY), radius, MathF.PI * 1.5f, Theme.Muted);

        var left = middle - (labelWidth / 2);
        var y = top + line + (2 * S);
        var color = data.Movement == null ? Theme.Muted : Theme.Accent;
        draw.AddCircleFilled(new Vector2(left + dot, y + (line / 2)), dot, Theme.U32(color));
        draw.AddText(new Vector2(left + (dot * 2) + (6 * S), y), Theme.U32(color), label);
        ImGui.EndDisabled();
    }

    /// <summary>A half circle drawn clockwise from <paramref name="from"/>, with a head on its far end.</summary>
    private static void HalfArrow(ImDrawListPtr draw, Vector2 center, float radius, float from, Vector4 color)
    {
        var to = from + MathF.PI;
        var packed = Theme.U32(color);
        draw.PathArcTo(center, radius, from, to, 16);
        draw.PathStroke(packed, ImDrawFlags.None, 1.4f * S);

        var outward = new Vector2(MathF.Cos(to), MathF.Sin(to));
        var ahead = new Vector2(-outward.Y, outward.X);
        var end = center + (outward * radius);
        draw.AddTriangleFilled(end + (ahead * 3f * S), end + (outward * 2.3f * S), end - (outward * 2.3f * S), packed);
    }
}
