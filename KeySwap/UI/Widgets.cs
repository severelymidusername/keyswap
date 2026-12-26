using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The pieces every page is built from, so that new pages look like the old ones.</summary>
internal sealed class Widgets
{
    private const float CardHeight = 60;

    private readonly IUiBuilder ui;

    public Widgets(IUiBuilder ui) => this.ui = ui;

    private static float S => Theme.Scale;

    public static string Format(DateTime? utc)
        => utc?.ToLocalTime().ToString("d MMM yyyy, HH:mm") ?? "unknown";

    public static void Muted(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    // Use these rather than ImGui's own, which are as tall as a text field and look made for touch.
    /// <param name="caution">Text after the label, shown in yellow.</param>
    public static bool Checkbox(string label, ref bool value, string? caution = null)
    {
        if (!Toggle(label, value, round: false, caution)) return false;
        value = !value;
        return true;
    }

    public static bool RadioButton(string label, bool selected) => Toggle(label, selected, round: true, null);

    /// <summary>
    /// A box or circle the height of the text, in a row as tall as other controls so that they line up.
    /// The label can be clicked too.
    /// </summary>
    private static bool Toggle(string label, bool selected, bool round, string? caution)
    {
        var text = label.Split("##")[0];
        var size = ImGui.GetTextLineHeight();
        var gap = 7 * S;
        var height = ImGui.GetFrameHeight();
        var origin = ImGui.GetCursorScreenPos();
        var textWidth = ImGui.CalcTextSize(text).X;
        var cautionWidth = caution == null ? 0 : ImGui.CalcTextSize(" " + caution).X;
        var clicked = ImGui.InvisibleButton(label, new Vector2(size + gap + textWidth + cautionWidth, height));
        var fill = Theme.U32(ImGui.IsItemHovered() ? Theme.CardHover : Theme.Card);

        // GetColorU32 applies the disabled fade, and Text picks up a colour pushed by the caller.
        var draw = ImGui.GetWindowDrawList();
        var min = origin + new Vector2(0, (height - size) / 2);
        var center = min + new Vector2(size / 2);
        var edge = Theme.U32(Theme.Outline);
        var mark = Theme.U32(Theme.Accent);
        if (round)
        {
            draw.AddCircleFilled(center, size / 2, fill, 20);
            draw.AddCircle(center, size / 2, edge, 20, 1.2f * S);
            if (selected)
                draw.AddCircleFilled(center, size * 0.25f, mark, 16);
        }
        else
        {
            draw.AddRectFilled(min, min + new Vector2(size), fill, 4 * S);
            draw.AddRect(min, min + new Vector2(size), edge, 4 * S, ImDrawFlags.None, 1.2f * S);
            if (selected)
            {
                var corner = min + (new Vector2(0.43f, 0.72f) * size);
                draw.AddLine(min + (new Vector2(0.22f, 0.50f) * size), corner, mark, 2 * S);
                draw.AddLine(corner, min + (new Vector2(0.79f, 0.29f) * size), mark, 2 * S);
            }
        }

        var textX = min.X + size + gap;
        draw.AddText(new Vector2(textX, min.Y), ImGui.GetColorU32(ImGuiCol.Text), text);
        if (caution != null)
            draw.AddText(new Vector2(textX + textWidth, min.Y), Theme.U32(Theme.Caution), " " + caution);
        return clicked;
    }

    public static void PushOutline()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1.2f * S);
        ImGui.PushStyleColor(ImGuiCol.Border, Theme.Outline);
    }

    public static void PopOutline()
    {
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
    }

    /// <summary>A title for a group of controls, with a rule under it.</summary>
    public static void Heading(string title)
    {
        ImGui.TextColored(Theme.Accent, title);
        ImGui.Separator();
    }

    public static bool AccentButton(string label, Vector2 size)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.Accent);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.AccentHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.AccentDeep);
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.OnAccent);
        var clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    /// <summary>The popup opened with <c>ImGui.OpenPopup(id)</c> before something is replaced or deleted.</summary>
    /// <param name="consequence">What happens to the thing being replaced or deleted.</param>
    /// <summary>The consequence text for undoing or restoring: what changes, counted.</summary>
    public static string Summary(RestorePreview? preview)
        => (preview == null ? "What would change cannot be worked out." : string.Join("\n", preview.Lines()))
           + "\n\nYour current setup is backed up first.";

    public static void Confirm(string id, string question, string action, Action confirmed,
                               string consequence = "The old file is kept in the backup folder.")
    {
        if (!ImGui.BeginPopup(id)) return;
        ImGui.TextUnformatted(question);
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextUnformatted(consequence);
        ImGui.PopStyleColor();

        if (AccentButton(action, new Vector2(110 * S, 0)))
        {
            confirmed();
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel", new Vector2(90 * S, 0)))
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    public void Icon(ImDrawListPtr draw, FontAwesomeIcon icon, Vector2 center, Vector4 color)
    {
        using (ui.IconFontFixedWidthHandle.Push())
        {
            var glyph = icon.ToIconString();
            draw.AddText(center - (ImGui.CalcTextSize(glyph) / 2), Theme.U32(color), glyph);
        }
    }

    public bool IconButton(string id, FontAwesomeIcon icon, float size, Vector4 color, string tooltip)
    {
        var clicked = ImGui.Button("##" + id, new Vector2(size));
        var center = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
        Icon(ImGui.GetWindowDrawList(), icon, center, color);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
        return clicked;
    }

    /// <summary>Shown where a list has nothing in it yet: what is missing and what to do about it.</summary>
    public void Empty(FontAwesomeIcon icon, string title, string hint)
    {
        var origin = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var middle = origin.X + (width / 2);
        var draw = ImGui.GetWindowDrawList();
        var y = origin.Y + (40 * S);

        Icon(draw, icon, new Vector2(middle, y), Theme.Accent);
        y += 24 * S;
        draw.AddText(new Vector2(middle - (ImGui.CalcTextSize(title).X / 2), y), Theme.U32(Theme.Text), title);
        y += ImGui.GetTextLineHeight() + (6 * S);
        draw.AddText(new Vector2(middle - (ImGui.CalcTextSize(hint).X / 2), y), Theme.U32(Theme.Muted), hint);

        // Claim the space drawn over, so anything added below does not overlap it.
        ImGui.Dummy(new Vector2(width, y + ImGui.GetTextLineHeight() - origin.Y));
    }

    /// <summary>Draws a card's background and text. Returns where its buttons go and where it ends.</summary>
    /// <param name="note">Extra text after the title, left out when there is no room for it.</param>
    public static (Vector2 Actions, Vector2 End) BeginCard(
        string title, string detail, Vector4 detailColor, Vector4? highlight, float buttonsWidth, float extra = 0,
        float inset = 0, string? note = null)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, CardHeight * S);
        var max = min + size + new Vector2(0, extra);
        var hovered = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max);

        draw.AddRectFilled(min, max, Theme.U32(hovered ? Theme.CardHover : Theme.Card), 10 * S);
        draw.AddRect(min, max, Theme.U32(highlight ?? Theme.Border), 10 * S, ImDrawFlags.None,
                     (highlight == null ? 1f : 1.6f) * S);
        if (highlight is { } mark)
        {
            draw.AddRectFilled(min + new Vector2(0, 12 * S), new Vector2(min.X + (4 * S), min.Y + size.Y - (12 * S)),
                               Theme.U32(mark), 2 * S);
        }

        var textMin = min + (new Vector2(16, 11) * S) + new Vector2(inset, 0);
        var actions = new Vector2(max.X - buttonsWidth - (12 * S), min.Y + ((size.Y - (32 * S)) / 2));
        var textMax = new Vector2(actions.X - (8 * S), min.Y + size.Y);

        draw.PushClipRect(textMin, textMax, true);
        draw.AddText(textMin, Theme.U32(Theme.Text), title);
        if (note != null)
        {
            var noteX = textMin.X + ImGui.CalcTextSize(title).X + (10 * S);
            if (noteX + ImGui.CalcTextSize(note).X <= textMax.X)
                draw.AddText(new Vector2(noteX, textMin.Y), Theme.U32(Theme.Muted), note);
        }

        draw.AddText(new Vector2(textMin.X, min.Y + size.Y - (11 * S) - ImGui.GetTextLineHeight()), Theme.U32(detailColor), detail);
        draw.PopClipRect();

        // An item over the text area, so a tooltip can be attached to it.
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(Math.Max(1, textMax.X - min.X), size.Y));
        return (actions, new Vector2(min.X, max.Y));
    }

    /// <summary>
    /// The "Advanced settings" arrow at the foot of a card, with the rule above it. Returns true when clicked.
    /// </summary>
    /// <param name="top">The left end of the rule; the fold takes <see cref="FoldHeight"/> below it.</param>
    public bool AdvancedFold(Vector2 top, bool open)
    {
        var left = top.X + (16 * S);
        var draw = ImGui.GetWindowDrawList();
        draw.AddLine(top + new Vector2(12 * S, 0), top + new Vector2(ImGui.GetContentRegionAvail().X - (12 * S), 0),
                     Theme.U32(Theme.Border));

        const string label = "Advanced settings";
        var toggle = new Vector2(left, top.Y + (3 * S));
        ImGui.SetCursorScreenPos(toggle);
        var size = new Vector2((24 * S) + ImGui.CalcTextSize(label).X, 22 * S);
        var clicked = ImGui.InvisibleButton("advanced", size);

        var color = ImGui.IsItemHovered() ? Theme.Accent : Theme.Muted;
        var middle = toggle.Y + (size.Y / 2);
        Icon(draw, open ? FontAwesomeIcon.AngleDown : FontAwesomeIcon.AngleRight, new Vector2(left + (6 * S), middle), color);
        draw.AddText(new Vector2(left + (18 * S), middle - (ImGui.GetTextLineHeight() / 2)), Theme.U32(color), label);
        return clicked;
    }

    public static float FoldHeight => 28 * S;

    public static void EndCard(Vector2 end)
    {
        ImGui.SetCursorScreenPos(end);
        ImGui.Dummy(new Vector2(0, 0));
    }
}
