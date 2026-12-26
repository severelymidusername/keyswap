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

        var start = ImGui.GetCursorScreenPos();
        var (actions, end) = Widgets.BeginCard(job.Name, detail, found ? Theme.Muted : Theme.Danger, null,
                                                  button, inset: icon + (10 * S));
        var iconMin = start + new Vector2(13 * S, 13 * S);
        ImGui.GetWindowDrawList().AddImage(jobs.Icon(job.Id), iconMin, iconMin + new Vector2(icon));

        ImGui.SetCursorScreenPos(actions);
        var remove = widgets.IconButton("remove", FontAwesomeIcon.Trash, button, Theme.Danger, "Remove");
        Widgets.EndCard(end);
        ImGui.PopID();
        return remove;
    }
}
