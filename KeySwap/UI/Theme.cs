using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace KeySwap.UI;

/// <summary>Colours and style for KeySwap's own window. Pushed and popped around it only.</summary>
internal static class Theme
{
    public static readonly Vector4 Background = Hex(0x10161E, 0.98f);
    public static readonly Vector4 Card = Hex(0x18222E);
    public static readonly Vector4 CardHover = Hex(0x203040);
    public static readonly Vector4 Border = Hex(0x2D4358);
    public static readonly Vector4 Accent = Hex(0x8FD3F4);
    public static readonly Vector4 AccentHover = Hex(0xB8E6FB);
    public static readonly Vector4 AccentDeep = Hex(0x2E6C94);
    public static readonly Vector4 Text = Hex(0xE8F4FB);
    public static readonly Vector4 Muted = Hex(0x8AA4BA);
    public static readonly Vector4 OnAccent = Hex(0x0A1721);
    public static readonly Vector4 Success = Hex(0x6FD6A4);
    public static readonly Vector4 Warning = Hex(0xF5A04C);
    public static readonly Vector4 Danger = Hex(0xF0707E);
    public static readonly Vector4 Clear = new(0, 0, 0, 0);

    private const int VarCount = 5;
    private const int ContentVarCount = 3;
    private const int ColorCount = 19;

    public static float Scale => ImGuiHelpers.GlobalScale;

    public static uint U32(Vector4 color) => ImGui.GetColorU32(color);

    public static Vector4 Fade(Vector4 color, float alpha) => color with { W = color.W * alpha };

    public static void Push()
    {
        var s = Scale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 12 * s);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(16, 14) * s);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 10 * s);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 10 * s);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 10 * s);

        ImGui.PushStyleColor(ImGuiCol.WindowBg, Background);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Clear);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, Card);
        ImGui.PushStyleColor(ImGuiCol.Border, Border);
        ImGui.PushStyleColor(ImGuiCol.TitleBg, Background);
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, Card);
        ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, Background);
        ImGui.PushStyleColor(ImGuiCol.Text, Text);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, Muted);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Card);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, CardHover);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, CardHover);
        ImGui.PushStyleColor(ImGuiCol.Button, CardHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Border);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, AccentDeep);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Clear);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, Border);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Accent);
        ImGui.PushStyleColor(ImGuiCol.ResizeGrip, Fade(Accent, 0.25f));
    }

    /// <summary>
    /// Sizing for the window's contents only. Frame padding must stay the user's own while the title
    /// bar is drawn: ImGui and Dalamud place the title bar buttons with it, and changing it makes them overlap.
    /// </summary>
    public static void PushContent()
    {
        var s = Scale;
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 8 * s);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(11, 7) * s);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 8) * s);
    }

    public static void PopContent() => ImGui.PopStyleVar(ContentVarCount);

    public static void Pop()
    {
        ImGui.PopStyleColor(ColorCount);
        ImGui.PopStyleVar(VarCount);
    }

    private static Vector4 Hex(uint rgb, float alpha = 1f)
        => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
}
