using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The window's frame: header, first-run notice, tabs and footer. Contents belong to the pages.</summary>
internal sealed class MainWindow : Window
{
    private readonly Widgets widgets;
    private readonly WindowData data;
    private readonly Header header;
    private readonly Footer footer;
    private readonly IReadOnlyList<IPage> pages;
    private readonly Func<bool> overwriteAccepted;
    private readonly Action acceptOverwrite;
    private IPage page;

    public MainWindow(Widgets widgets, WindowData data, Header header, Footer footer, IReadOnlyList<IPage> pages,
                      Func<bool> overwriteAccepted, Action acceptOverwrite)
        // The spaces keep the title clear of the rounded corner. The title bar's own padding cannot be changed.
        : base("  KeySwap###KeySwap")
    {
        this.widgets = widgets;
        this.data = data;
        this.header = header;
        this.footer = footer;
        this.pages = pages;
        this.overwriteAccepted = overwriteAccepted;
        this.acceptOverwrite = acceptOverwrite;
        page = pages[0];
        Size = new Vector2(460, 540);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(440, 380),
            MaximumSize = new Vector2(900, 1200),
        };
    }

    private static float S => Theme.Scale;

    public void Report(Outcome outcome)
    {
        footer.Report(outcome);
        data.Invalidate();
    }

    /// <summary>Opens the window on the page of the given type.</summary>
    public void Open<T>() where T : IPage
    {
        page = pages.OfType<T>().First();
        IsOpen = true;
    }

    public override void OnOpen() => data.Invalidate();

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        Theme.PushContent();
        try
        {
            DrawContents();
        }
        finally
        {
            Theme.PopContent();
        }
    }

    private void DrawContents()
    {
        data.Refresh();
        header.Draw(overwriteAccepted());
        if (!overwriteAccepted())
        {
            Notice();
            return;
        }

        Tabs();
        page.DrawToolbar();

        // Each page keeps its own scroll position.
        if (ImGui.BeginChild($"##page{page.Title}", new Vector2(0, -footer.Height())))
            page.Draw();
        ImGui.EndChild();

        footer.Draw();
    }

    /// <summary>Shown in place of the window's contents until it has been accepted once.</summary>
    private void Notice()
    {
        const string message =
            "This plugin overwrites a settings file (KEYBIND.DAT). A backup is created before any change, "
            + "but be aware that your files are being overwritten.";

        ImGui.Dummy(new Vector2(0, 8 * S));
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var wrap = width - (32 * S);
        var height = ImGui.CalcTextSize(message, false, wrap).Y + (60 * S);

        draw.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Card), 10 * S);
        draw.AddRect(min, min + new Vector2(width, height), Theme.U32(Theme.Fade(Theme.Accent, 0.8f)), 10 * S);
        widgets.Icon(draw, FontAwesomeIcon.ExclamationTriangle, min + new Vector2(width / 2, 22 * S), Theme.Accent);

        ImGui.SetCursorScreenPos(min + new Vector2(16, 44) * S);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextUnformatted(message);
        ImGui.PopTextWrapPos();

        ImGui.SetCursorScreenPos(min + new Vector2(0, height + (12 * S)));
        if (Widgets.AccentButton("I understand", new Vector2(width, 36 * S)))
            acceptOverwrite();
    }

    /// <summary>Equal-width tabs, continuing on another row once there are too many to fit.</summary>
    private void Tabs()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var available = ImGui.GetContentRegionAvail().X;
        var narrowest = pages.Max(p => ImGui.CalcTextSize(p.Title).X) + (ImGui.GetStyle().FramePadding.X * 2);
        var perRow = Math.Clamp((int)((available + spacing) / (narrowest + spacing)), 1, pages.Count);
        var width = (available - (spacing * (perRow - 1))) / perRow;

        for (var i = 0; i < pages.Count; i++)
        {
            if (i % perRow != 0)
                ImGui.SameLine();
            if (Tab(pages[i].Title, page == pages[i], width))
            {
                page = pages[i];
                data.Invalidate();
            }
        }
    }

    private static bool Tab(string label, bool selected, float width)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.Clear);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.Card);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.CardHover);
        ImGui.PushStyleColor(ImGuiCol.Text, selected ? Theme.Text : Theme.Muted);
        var clicked = ImGui.Button(label, new Vector2(width, 0));
        ImGui.PopStyleColor(4);

        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, max.Y + (2 * S)), new Vector2(max.X, max.Y + (2 * S)),
                                          Theme.U32(selected ? Theme.Accent : Theme.Border), (selected ? 2.5f : 1f) * S);
        return clicked;
    }
}
