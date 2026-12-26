using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Windowing;
using KeySwap.Core;

namespace KeySwap.UI;

internal sealed class MainWindow : Window, IDisposable
{
    private const int BackupsShown = 20;
    private const long RefreshMs = 1500;
    private const float UndoHeight = 32;

    private enum Page { Presets, Automation, Backups, Settings }

    private readonly IUiBuilder ui;
    private readonly KeySwapService service;
    private readonly PresetStore store;
    private readonly Action<Func<Outcome>> run;
    private readonly AutomationTab automation;
    private readonly SettingsTab settings;
    private readonly Func<bool> hideUndo;
    private bool canUndo;
    private readonly Func<bool> overwriteAccepted;
    private readonly Action acceptOverwrite;
    private readonly IFontHandle titleFont;

    private IReadOnlyList<PresetInfo> presets = Array.Empty<PresetInfo>();
    private IReadOnlyList<BackupInfo> backups = Array.Empty<BackupInfo>();
    private readonly HashSet<string> expanded = new();
    private MovementType? currentMovement;
    private string newName = string.Empty;
    private Outcome? status;
    private Page page;
    private long nextRefresh;
    private volatile bool stale = true;

    public MainWindow(IUiBuilder ui, KeySwapService service, PresetStore store, Action<Func<Outcome>> run,
                      Func<bool> overwriteAccepted, Action acceptOverwrite,
                      AutomationTab automation, SettingsTab settings,
                      Func<bool> hideUndo)
        : base("KeySwap###KeySwap")
    {
        this.ui = ui;
        this.service = service;
        this.store = store;
        this.run = run;
        this.automation = automation;
        this.settings = settings;
        this.hideUndo = hideUndo;
        this.overwriteAccepted = overwriteAccepted;
        this.acceptOverwrite = acceptOverwrite;
        titleFont = ui.FontAtlas.NewDelegateFontHandle(
            e => e.OnPreBuild(toolkit => toolkit.AddDalamudDefaultFont(28)));
        Size = new Vector2(460, 540);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(440, 380),
            MaximumSize = new Vector2(900, 1200),
        };
    }

    private static float S => Theme.Scale;

    public void Dispose() => titleFont.Dispose();

    public void Report(Outcome outcome)
    {
        if (outcome is not { Ok: true, Quiet: true })
            status = outcome;
        stale = true;
    }

    public void OpenSettings()
    {
        page = Page.Settings;
        IsOpen = true;
    }

    public override void OnOpen() => stale = true;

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
        Refresh();
        Header();
        if (!overwriteAccepted())
        {
            Notice();
            return;
        }

        SaveRow();
        Tabs();

        // Room kept at the bottom for the undo button and the last result.
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var undoShown = canUndo && !hideUndo();
        var footer = (undoShown ? (UndoHeight * S) + spacing : 0)
                     + (status == null ? 0 : StatusHeight(status) + spacing);
        if (ImGui.BeginChild("##list", new Vector2(0, -footer)))
        {
            switch (page)
            {
                case Page.Automation: automation.Draw(this, presets); break;
                case Page.Backups: Backups(); break;
                case Page.Settings: settings.Draw(); break;
                default: Presets(); break;
            }
        }

        ImGui.EndChild();

        if (undoShown)
            UndoButton();

        if (status != null)
            StatusBanner(status);
    }

    private void Refresh()
    {
        var now = Environment.TickCount64;
        var changed = stale;
        if (!changed && now < nextRefresh) return;
        stale = false;
        nextRefresh = now + RefreshMs;

        // Presets are compared on a timer, since binds can change in the game's own window.
        presets = service.DescribePresets();
        currentMovement = service.CurrentMovement;
        canUndo = service.CanUndoLoad;
        if (changed)
            backups = service.DescribeBackups(BackupsShown);
    }

    private void Header()
    {
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var size = 46 * S;
        draw.AddRectFilled(start, start + new Vector2(size), Theme.U32(Theme.AccentDeep), 12 * S);
        draw.AddRect(start, start + new Vector2(size), Theme.U32(Theme.Accent), 12 * S);
        Icon(draw, FontAwesomeIcon.Keyboard, start + new Vector2(size / 2), Theme.Text);

        var textX = start.X + size + (12 * S);
        using (titleFont.Push())
            draw.AddText(new Vector2(textX, start.Y - (2 * S)), Theme.U32(Theme.Text), "KeySwap");

        if (overwriteAccepted())
            MovementSwitch(new Vector2(start.X + ImGui.GetContentRegionAvail().X, start.Y), size);
        ImGui.SetCursorScreenPos(start);

        var count = presets.Count == 1 ? "1 preset" : $"{presets.Count} presets";
        draw.AddText(new Vector2(textX, start.Y + size - ImGui.GetTextLineHeight()), Theme.U32(Theme.Muted),
                     count);

        ImGui.Dummy(new Vector2(size, size + (4 * S)));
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
        Icon(draw, FontAwesomeIcon.ExclamationTriangle, min + new Vector2(width / 2, 22 * S), Theme.Accent);

        ImGui.SetCursorScreenPos(min + new Vector2(16, 44) * S);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextUnformatted(message);
        ImGui.PopTextWrapPos();

        ImGui.SetCursorScreenPos(min + new Vector2(0, height + (12 * S)));
        if (AccentButton("I understand", new Vector2(width, 36 * S)))
            acceptOverwrite();
    }

    /// <summary>The swap button in the header's top right, with a dot naming the active type.</summary>
    private void MovementSwitch(Vector2 topRight, float height)
    {
        const string title = "Movement";
        var label = currentMovement?.ToString() ?? "Not logged in";
        var dot = 4 * S;
        var radius = 6 * S;
        var gap = 6 * S;
        var titleWidth = ImGui.CalcTextSize(title).X;
        var labelWidth = ImGui.CalcTextSize(label).X + (dot * 2) + (6 * S);
        var width = Math.Max(titleWidth + ((gap + radius) * 2), labelWidth) + (16 * S);
        var min = new Vector2(topRight.X - width, topRight.Y);

        ImGui.SetCursorScreenPos(min);
        ImGui.BeginDisabled(currentMovement == null);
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
        var color = currentMovement == null ? Theme.Muted : Theme.Accent;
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

    private void UndoButton()
    {
        const string label = "Undo load";
        var size = new Vector2(ImGui.GetContentRegionAvail().X, UndoHeight * S);
        if (ImGui.Button("##undoLoad", size))
        {
            canUndo = false;
            run(service.UndoLoad);
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Put back the binds from before the last load");

        var min = ImGui.GetItemRectMin();
        var middle = min + (size / 2);
        var textWidth = ImGui.CalcTextSize(label).X;
        var left = middle.X - ((textWidth + (22 * S)) / 2);
        var draw = ImGui.GetWindowDrawList();
        Icon(draw, FontAwesomeIcon.Undo, new Vector2(left + (7 * S), middle.Y), Theme.Accent);
        draw.AddText(new Vector2(left + (22 * S), middle.Y - (ImGui.GetTextLineHeight() / 2)), Theme.U32(Theme.Text), label);
    }

    private void SaveRow()
    {
        var buttonWidth = 96 * S;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - buttonWidth - ImGui.GetStyle().ItemSpacing.X);
        var enter = ImGui.InputTextWithHint("##name", "Name your current binds…", ref newName, 64,
                                            ImGuiInputTextFlags.EnterReturnsTrue);

        var name = newName.Trim();
        ImGui.SameLine();
        ImGui.BeginDisabled(name.Length == 0);
        var clicked = AccentButton("Save", new Vector2(buttonWidth, ImGui.GetFrameHeight()));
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

    private void Tabs()
    {
        var width = (ImGui.GetContentRegionAvail().X - (ImGui.GetStyle().ItemSpacing.X * 3)) / 4;
        if (Tab("Presets", page == Page.Presets, width)) page = Page.Presets;
        ImGui.SameLine();
        if (Tab("Automation", page == Page.Automation, width)) page = Page.Automation;
        ImGui.SameLine();
        if (Tab("Backups", page == Page.Backups, width))
        {
            page = Page.Backups;
            stale = true;
        }

        ImGui.SameLine();
        if (Tab("Settings", page == Page.Settings, width)) page = Page.Settings;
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

    private void Presets()
    {
        if (presets.Count == 0)
        {
            Empty(FontAwesomeIcon.Keyboard, "No presets yet", "Name your current binds above and press Save.");
            return;
        }

        foreach (var preset in presets)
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
            { Modified: true, Differences: 0 } => ("Last loaded  ·  movement type differs", Theme.Warning),
            { Modified: true, Differences: { } n } => ($"Last loaded  ·  {n} {(n == 1 ? "bind differs" : "binds differ")}", Theme.Warning),
            { Differences: 0 } => ("Movement type differs", Theme.Muted),
            { Differences: { } n } => ($"{n} {(n == 1 ? "bind differs" : "binds differ")}", Theme.Muted),
            _ => ($"Saved {Format(preset.CreatedUtc)}", Theme.Muted),
        };

        if (preset.Movement is { } movement)
            detail += $"  ·  {movement} movement";

        var open = expanded.Contains(name);
        var row = ImGui.GetFrameHeightWithSpacing();
        var extra = !preset.Readable ? 0
            : (28 * S) + (open ? (row * 2) + ImGui.GetTextLineHeight() + (12 * S) : 0);
        var (actions, end) = BeginCard(name, detail, color,
            preset.Active ? Theme.Success : preset.Modified ? Theme.Warning : null, buttons, extra);
        if (ImGui.IsItemHovered() && preset.CreatedUtc != null)
            ImGui.SetTooltip($"{name}\nSaved {Format(preset.CreatedUtc)}");

        ImGui.SetCursorScreenPos(actions);
        ImGui.BeginDisabled(!preset.Readable || preset.Active);
        if (AccentButton("Load", new Vector2(load, icon)))
            run(() => service.LoadPreset(name));
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (IconButton("overwrite", FontAwesomeIcon.Save, icon, Theme.Text, "Overwrite with current binds"))
            ImGui.OpenPopup("overwrite?");
        ImGui.SameLine();
        if (IconButton("delete", FontAwesomeIcon.Trash, icon, Theme.Danger, "Delete preset"))
            ImGui.OpenPopup("delete?");

        Confirm("overwrite?", $"Replace \"{name}\" with your current binds?", "Overwrite",
                () => run(() => service.SavePreset(name, true)));
        Confirm("delete?", $"Delete \"{name}\"?", "Delete", () => run(() => service.DeletePreset(name)));

        if (preset.Readable)
            AdvancedSettings(preset, new Vector2(end.X, end.Y - extra), open);

        EndCard(end);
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
        Icon(draw, open ? FontAwesomeIcon.AngleDown : FontAwesomeIcon.AngleRight, new Vector2(left + (6 * S), middle), color);
        draw.AddText(new Vector2(left + (18 * S), middle - (ImGui.GetTextLineHeight() / 2)), Theme.U32(color), label);

        if (!open) return;

        var row = ImGui.GetFrameHeightWithSpacing();
        var y = top.Y + (30 * S);
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        var apply = preset.Movement != null;
        if (ImGui.Checkbox("Apply movement type", ref apply))
        {
            // Start from what the game uses now, so ticking the box alone changes nothing.
            var value = apply ? currentMovement ?? MovementType.Standard : (MovementType?)null;
            run(() => service.SetMovement(name, value));
        }

        ImGui.SetCursorScreenPos(new Vector2(left + (24 * S), y + row));
        ImGui.BeginDisabled(preset.Movement == null);
        if (ImGui.RadioButton("Standard", preset.Movement == MovementType.Standard))
            run(() => service.SetMovement(name, MovementType.Standard));
        ImGui.SameLine(0, 18 * S);
        if (ImGui.RadioButton("Legacy", preset.Movement == MovementType.Legacy))
            run(() => service.SetMovement(name, MovementType.Legacy));
        ImGui.EndDisabled();

        var current = currentMovement == null ? "unknown" : currentMovement.ToString();
        draw.AddText(new Vector2(left, y + (row * 2)), Theme.U32(Theme.Muted), $"The game is currently set to {current}.");
    }

    private void Backups()
    {
        if (backups.Count == 0)
        {
            Empty(FontAwesomeIcon.History, "No backups yet", "One is made before every load.");
            return;
        }

        var button = 92 * S;
        foreach (var backup in backups)
        {
            ImGui.PushID(backup.File);
            var detail = !backup.Readable ? "File cannot be read"
                : backup.ThisCharacter ? "This character" : "Another character";
            if (backup.Movement is { } movement)
                detail += $"  ·  also restores {movement} movement";
            var title = backup.CreatedUtc == null ? backup.File : Format(backup.CreatedUtc);
            var (actions, end) = BeginCard(title, detail, backup.Readable ? Theme.Muted : Theme.Danger, null, button);

            ImGui.SetCursorScreenPos(actions);
            ImGui.BeginDisabled(!backup.Readable);
            if (ImGui.Button("Restore", new Vector2(button, 32 * S)))
            {
                var file = backup.File;
                run(() => service.RestoreBackup(file));
            }

            ImGui.EndDisabled();
            EndCard(end);
            ImGui.PopID();
        }

        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextWrapped($"Backups are kept in {store.BackupDir}");
        ImGui.PopStyleColor();
    }

    /// <summary>Draws a card's background and text. Returns where its buttons go and where it ends.</summary>
    internal static (Vector2 Actions, Vector2 End) BeginCard(
        string title, string detail, Vector4 detailColor, Vector4? highlight, float buttonsWidth, float extra = 0, float inset = 0)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 60 * S);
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
        draw.AddText(new Vector2(textMin.X, min.Y + size.Y - (11 * S) - ImGui.GetTextLineHeight()), Theme.U32(detailColor), detail);
        draw.PopClipRect();

        // An item over the text area, so a tooltip can be attached to it.
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(Math.Max(1, textMax.X - min.X), size.Y));
        return (actions, new Vector2(min.X, max.Y));
    }

    internal static void EndCard(Vector2 end)
    {
        ImGui.SetCursorScreenPos(end);
        ImGui.Dummy(new Vector2(0, 0));
    }

    private static void Confirm(string id, string question, string action, Action confirmed)
    {
        if (!ImGui.BeginPopup(id)) return;
        ImGui.TextUnformatted(question);
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextUnformatted("The old file is kept in the backup folder.");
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

    internal static bool AccentButton(string label, Vector2 size)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.Accent);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Theme.AccentHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Theme.AccentDeep);
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.OnAccent);
        var clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    internal bool IconButton(string id, FontAwesomeIcon icon, float size, Vector4 color, string tooltip)
    {
        var clicked = ImGui.Button("##" + id, new Vector2(size));
        var center = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
        Icon(ImGui.GetWindowDrawList(), icon, center, color);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
        return clicked;
    }

    private void Icon(ImDrawListPtr draw, FontAwesomeIcon icon, Vector2 center, Vector4 color)
    {
        using (ui.IconFontFixedWidthHandle.Push())
        {
            var glyph = icon.ToIconString();
            draw.AddText(center - (ImGui.CalcTextSize(glyph) / 2), Theme.U32(color), glyph);
        }
    }

    internal void Empty(FontAwesomeIcon icon, string title, string hint)
    {
        var origin = ImGui.GetCursorScreenPos();
        var middle = origin.X + (ImGui.GetContentRegionAvail().X / 2);
        var draw = ImGui.GetWindowDrawList();
        var y = origin.Y + (40 * S);

        Icon(draw, icon, new Vector2(middle, y), Theme.Accent);
        y += 24 * S;
        draw.AddText(new Vector2(middle - (ImGui.CalcTextSize(title).X / 2), y), Theme.U32(Theme.Text), title);
        y += ImGui.GetTextLineHeight() + (6 * S);
        draw.AddText(new Vector2(middle - (ImGui.CalcTextSize(hint).X / 2), y), Theme.U32(Theme.Muted), hint);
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
        Icon(draw, outcome.Ok ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.ExclamationTriangle,
             min + new Vector2(20 * S, size.Y / 2), color);

        ImGui.SetCursorScreenPos(min + new Vector2(38, 10) * S);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextUnformatted(outcome.Message);
        ImGui.PopTextWrapPos();

        ImGui.SetCursorScreenPos(min + new Vector2(size.X - (30 * S), (size.Y - (24 * S)) / 2));
        ImGui.PushStyleColor(ImGuiCol.Button, Theme.Clear);
        if (IconButton("dismiss", FontAwesomeIcon.Times, 24 * S, Theme.Muted, "Dismiss"))
            status = null;
        ImGui.PopStyleColor();
    }

    private static string Format(DateTime? utc)
        => utc?.ToLocalTime().ToString("d MMM yyyy, HH:mm") ?? "unknown";
}
