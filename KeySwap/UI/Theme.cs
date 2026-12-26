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
    /// <summary>Edge of small controls, which would otherwise vanish into the card behind them.</summary>
    public static readonly Vector4 Outline = Hex(0x6E93B0);

    public static readonly Vector4 Accent = Hex(0x8FD3F4);
    public static readonly Vector4 AccentHover = Hex(0xB8E6FB);
    public static readonly Vector4 AccentDeep = Hex(0x2E6C94);
    public static readonly Vector4 Text = Hex(0xE8F4FB);
    public static readonly Vector4 Muted = Hex(0x8AA4BA);
    public static readonly Vector4 OnAccent = Hex(0x0A1721);
    public static readonly Vector4 Success = Hex(0x6FD6A4);
    public static readonly Vector4 Warning = Hex(0xF5A04C);
    /// <summary>Marks experimental features.</summary>
    public static readonly Vector4 Caution = Hex(0xF5D24C);

    /// <summary>Marks the game-start restore point.</summary>
    public static readonly Vector4 Restore = Hex(0xE89AC7);

    public static readonly Vector4 Danger = Hex(0xF0707E);
    public static readonly Vector4 Clear = new(0, 0, 0, 0);

    private const int VarCount = 5;
    private const int ContentVarCount = 3;

    private static readonly (ImGuiCol Slot, Vector4 Color)[] Colors =
    {
        (ImGuiCol.WindowBg, Background),
        (ImGuiCol.ChildBg, Clear),
        (ImGuiCol.PopupBg, Card),
        (ImGuiCol.Border, Border),
        (ImGuiCol.TitleBg, Background),
        (ImGuiCol.TitleBgActive, Card),
        (ImGuiCol.TitleBgCollapsed, Background),
        (ImGuiCol.Text, Text),
        (ImGuiCol.TextDisabled, Muted),
        (ImGuiCol.TextSelectedBg, AccentDeep),
        (ImGuiCol.FrameBg, Card),
        (ImGuiCol.FrameBgHovered, CardHover),
        (ImGuiCol.FrameBgActive, CardHover),
        (ImGuiCol.Button, CardHover),
        (ImGuiCol.ButtonHovered, Border),
        (ImGuiCol.ButtonActive, AccentDeep),
        // Highlighted rows in drop-down lists.
        (ImGuiCol.Header, AccentDeep),
        (ImGuiCol.HeaderHovered, Border),
        (ImGuiCol.HeaderActive, AccentDeep),
        (ImGuiCol.Separator, Border),
        (ImGuiCol.ScrollbarBg, Clear),
        (ImGuiCol.ScrollbarGrab, Border),
        (ImGuiCol.ScrollbarGrabHovered, AccentDeep),
        (ImGuiCol.ScrollbarGrabActive, Accent),
        (ImGuiCol.CheckMark, Accent),
        (ImGuiCol.ResizeGrip, Accent with { W = 0.25f }),
        (ImGuiCol.ResizeGripHovered, Accent with { W = 0.6f }),
        (ImGuiCol.ResizeGripActive, Accent),
    };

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

        foreach (var (slot, color) in Colors)
            ImGui.PushStyleColor(slot, color);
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
        ImGui.PopStyleColor(Colors.Length);
        ImGui.PopStyleVar(VarCount);
    }

    private static Vector4 Hex(uint rgb, float alpha = 1f)
        => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
}
