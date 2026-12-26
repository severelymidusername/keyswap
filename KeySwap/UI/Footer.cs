using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using KeySwap.Core;

namespace KeySwap.UI;

/// <summary>The undo button and the last result, pinned below every page.</summary>
internal sealed class Footer
{
    private const float UndoHeight = 32;

    private readonly Widgets widgets;
    private readonly WindowData data;
    private readonly KeySwapService service;
    private readonly Action<Func<Outcome>> run;
    private readonly Func<bool> hideUndo;
    private Outcome? status;
    private bool undoRunning;
    // Worked out when the button is pressed, not every frame.
    private string undoSummary = string.Empty;

    public Footer(Widgets widgets, WindowData data, KeySwapService service, Action<Func<Outcome>> run,
                  Func<bool> hideUndo)
    {
        this.widgets = widgets;
        this.data = data;
        this.service = service;
        this.run = run;
        this.hideUndo = hideUndo;
    }

    private static float S => Theme.Scale;

    private bool UndoShown => data.CanUndo && !undoRunning && !hideUndo();

    public void Report(Outcome outcome)
    {
        if (outcome is not { Ok: true, Quiet: true })
            status = outcome;
        undoRunning = false;
    }

    /// <summary>Room to leave under the page for what <see cref="Draw"/> will show.</summary>
    public float Height()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        return (UndoShown ? (UndoHeight * S) + spacing : 0)
               + (status == null ? 0 : StatusHeight(status) + spacing);
    }

    public void Draw()
    {
        if (UndoShown)
            UndoButton();

        if (status != null)
            StatusBanner(status);
    }

    private void UndoButton()
    {
        const string label = "Undo load";
        var size = new Vector2(ImGui.GetContentRegionAvail().X, UndoHeight * S);
        if (ImGui.Button("##undoLoad", size))
        {
            undoSummary = Widgets.Summary(service.PreviewUndo());
            ImGui.OpenPopup("undo?");
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Put back what the last load changed");

        var min = ImGui.GetItemRectMin();
        var middle = min + (size / 2);
        var textWidth = ImGui.CalcTextSize(label).X;
        var left = middle.X - ((textWidth + (22 * S)) / 2);
        var draw = ImGui.GetWindowDrawList();
        widgets.Icon(draw, FontAwesomeIcon.Undo, new Vector2(left + (7 * S), middle.Y), Theme.Accent);
        draw.AddText(new Vector2(left + (22 * S), middle.Y - (ImGui.GetTextLineHeight() / 2)), Theme.U32(Theme.Text), label);

        Widgets.Confirm("undo?", "Undo the last load? This changes:", "Undo", () =>
        {
            undoRunning = true;
            run(service.UndoLoad);
        }, undoSummary);
    }

    private static float StatusWrapWidth() => ImGui.GetContentRegionAvail().X - (72 * S);

    private static float StatusHeight(Outcome outcome)
        => Math.Max(40 * S, ImGui.CalcTextSize(outcome.Message, false, StatusWrapWidth()).Y + (20 * S));

    private void StatusBanner(Outcome outcome)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var wrap = StatusWrapWidth();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, StatusHeight(outcome));
        var color = outcome.Ok ? Theme.Success : Theme.Danger;

        draw.AddRectFilled(min, min + size, Theme.U32(Theme.Fade(color, 0.12f)), 10 * S);
        draw.AddRect(min, min + size, Theme.U32(Theme.Fade(color, 0.5f)), 10 * S);
        widgets.Icon(draw, outcome.Ok ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.ExclamationTriangle,
             min + new Vector2(20 * S, size.Y / 2), color);

        ImGui.SetCursorScreenPos(min + new Vector2(38, 10) * S);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextUnformatted(outcome.Message);
        ImGui.PopTextWrapPos();

        ImGui.SetCursorScreenPos(min + new Vector2(size.X - (30 * S), (size.Y - (24 * S)) / 2));
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.Clear);
        if (widgets.IconButton("dismiss", FontAwesomeIcon.Times, 24 * S, Theme.Muted, "Dismiss"))
            status = null;
        ImGui.PopStyleColor();
    }
}
