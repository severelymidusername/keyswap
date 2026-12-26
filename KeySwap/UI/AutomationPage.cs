using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using KeySwap.Core;
using KeySwap.Game;

namespace KeySwap.UI;

internal sealed class AutomationPage : IPage
{
    private readonly Widgets widgets;
    private readonly WindowData data;
    private readonly Configuration config;
    private readonly Jobs jobs;
    private readonly Action save;
    private readonly HashSet<uint> expanded = new();
    private uint selectedJob;
    private string selectedPreset = string.Empty;

    public AutomationPage(Widgets widgets, WindowData data, Configuration config, Jobs jobs, Action save)
    {
        this.widgets = widgets;
        this.data = data;
        this.config = config;
        this.jobs = jobs;
        this.save = save;
    }

    public string Title => "Automation";

    private static float S => Theme.Scale;

    public void Draw()
    {
        var presets = data.Presets;
        Widgets.Heading("Job presets");
        Widgets.Muted("Switching to a job loads the preset linked to it.");

        if (presets.Count == 0)
        {
            widgets.Empty(FontAwesomeIcon.Magic, "No presets to link", "Save a preset first.");
            return;
        }

        AddRow(presets);
        ImGui.Dummy(new Vector2(0, 2 * S));

        if (config.JobPresets.Count == 0)
        {
            widgets.Empty(FontAwesomeIcon.Magic, "No job presets yet", "Pick a job and a preset, then press Add.");
            return;
        }

        uint? remove = null;
        foreach (var job in jobs.All)
        {
            if (!config.JobPresets.TryGetValue(job.Id, out var preset)) continue;
            if (Card(job, preset, presets.Any(p => p.Name == preset && p.Readable)))
                remove = job.Id;
        }

        if (remove is { } id)
        {
            config.JobPresets.Remove(id);
            config.JobCommands.Remove(id);
            expanded.Remove(id);
            save();
        }
    }

    private void AddRow(IReadOnlyList<PresetInfo> presets)
    {
        var button = 72 * S;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var combo = (ImGui.GetContentRegionAvail().X - button - (spacing * 2)) / 2;

        var options = Job.Selectable(jobs.All, config.ShowCraftersAndGatherers);
        var job = options.FirstOrDefault(j => j.Id == selectedJob);
        ImGui.SetNextItemWidth(combo);
        JobCombo(options, job);

        var presetExists = presets.Any(p => p.Name == selectedPreset);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(combo);
        if (ImGui.BeginCombo("##preset", presetExists ? selectedPreset : "Preset"))
        {
            foreach (var option in presets.Where(p => p.Readable))
            {
                if (ImGui.Selectable(option.Name, option.Name == selectedPreset))
                    selectedPreset = option.Name;
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(job == null || !presetExists);
        // Adding a job that is already linked changes its preset.
        var label = job != null && config.JobPresets.ContainsKey(job.Id) ? "Change" : "Add";
        if (Widgets.AccentButton(label, new Vector2(button, ImGui.GetFrameHeight())))
        {
            config.JobPresets[selectedJob] = selectedPreset;
            save();
        }

        ImGui.EndDisabled();
    }

    private void JobCombo(IReadOnlyList<Job> options, Job? selected)
    {
        var parent = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var frame = ImGui.GetFrameHeight();
        var icon = frame - (6 * S);

        // Leading spaces leave room for the icon drawn over the closed combo.
        var preview = selected == null ? "Job" : "       " + selected.Name;
        var open = ImGui.BeginCombo("##job", preview, ImGuiComboFlags.HeightLarge);
        if (selected != null)
        {
            var min = origin + new Vector2(5 * S, 3 * S);
            parent.AddImage(jobs.Icon(selected.Id), min, min + new Vector2(icon));
        }

        if (!open) return;

        var height = 26 * S;
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            if (i > 0 && option.Group != options[i - 1].Group)
                ImGui.Separator();

            if (ImGui.Selectable($"##{option.Id}", option.Id == selectedJob, ImGuiSelectableFlags.None,
                                 new Vector2(0, height)))
                selectedJob = option.Id;

            var min = ImGui.GetItemRectMin();
            var draw = ImGui.GetWindowDrawList();
            draw.AddImage(jobs.Icon(option.Id), min, min + new Vector2(height));
            draw.AddText(min + new Vector2(height + (8 * S), (height - ImGui.GetTextLineHeight()) / 2),
                         Theme.U32(Theme.Text), option.Name);
        }

        ImGui.EndCombo();
    }

    /// <returns>True if the link should be removed.</returns>
    private bool Card(Job job, string preset, bool found)
    {
        ImGui.PushID((int)job.Id);
        var button = 32 * S;
        var icon = 34 * S;
        var detail = found ? $"Loads \"{preset}\"" : $"Preset \"{preset}\" is missing";

        var open = expanded.Contains(job.Id);
        config.JobCommands.TryGetValue(job.Id, out var command);
        var problem = command is { Command.Length: > 0 } ? JobCommandRunner.Problem(command.Command.Trim()) : null;
        var extra = Widgets.FoldHeight;
        if (open)
        {
            extra += (ImGui.GetFrameHeightWithSpacing() * 2) + (8 * S);
            if (problem != null)
                extra += ImGui.GetTextLineHeight() + (4 * S);
        }

        var start = ImGui.GetCursorScreenPos();
        var (actions, end) = Widgets.BeginCard(job.Name, detail, found ? Theme.Muted : Theme.Danger, null,
                                                  button, extra, icon + (10 * S));
        var iconMin = start + new Vector2(13 * S, 13 * S);
        ImGui.GetWindowDrawList().AddImage(jobs.Icon(job.Id), iconMin, iconMin + new Vector2(icon));

        ImGui.SetCursorScreenPos(actions);
        var remove = false;
        if (widgets.IconButton("remove", FontAwesomeIcon.Trash, button, Theme.Danger, "Remove"))
            ImGui.OpenPopup("remove?");
        Widgets.Confirm("remove?", $"Remove the job preset for {job.Name}?", "Remove", () => remove = true,
                        command is { Command.Length: > 0 }
                            ? "Its \"Run command after\" text is deleted too."
                            : "The preset itself is kept.");

        var top = new Vector2(end.X, end.Y - extra);
        if (widgets.AdvancedFold(top, open) && !expanded.Remove(job.Id))
            expanded.Add(job.Id);
        if (open)
            CommandSetting(job.Id, command, problem, top + new Vector2(16 * S, Widgets.FoldHeight + (2 * S)));

        Widgets.EndCard(end);
        ImGui.PopID();
        return remove;
    }

    private void CommandSetting(uint job, JobCommand? command, string? problem, Vector2 origin)
    {
        var enabled = command?.Enabled == true;
        ImGui.SetCursorScreenPos(origin);
        if (Widgets.Checkbox("Run command after:", ref enabled))
        {
            Setting(job).Enabled = enabled;
            save();
        }

        var y = origin.Y + ImGui.GetFrameHeightWithSpacing();
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
        var text = command?.Command ?? string.Empty;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (32 * S));
        Widgets.PushOutline();
        // The hint only shows what a command looks like; it is never stored or run.
        if (ImGui.InputTextWithHint("##command", "/echo Done!", ref text, JobCommandRunner.MaxBytes))
            Setting(job).Command = text;
        Widgets.PopOutline();
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        if (problem != null)
        {
            ImGui.GetWindowDrawList().AddText(new Vector2(origin.X, y + ImGui.GetFrameHeightWithSpacing()),
                                              Theme.U32(Theme.Caution), problem);
        }
    }

    private JobCommand Setting(uint job)
    {
        if (!config.JobCommands.TryGetValue(job, out var command))
            config.JobCommands[job] = command = new JobCommand();
        return command;
    }
}
