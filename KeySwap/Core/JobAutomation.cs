using System.Collections.Generic;

namespace KeySwap.Core;

/// <summary>Decides when a job switch should load a preset. Call <see cref="Tick"/> every frame.</summary>
public sealed class JobAutomation
{
    private readonly IReadOnlyDictionary<uint, string> rules;
    private uint lastJob;
    private bool pending;

    public JobAutomation(IReadOnlyDictionary<uint, string> rules) => this.rules = rules;

    /// <param name="job">The current job id, or 0 when no character is loaded.</param>
    /// <param name="canApply">False while a load would be refused; the switch is remembered until then.</param>
    /// <returns>The preset to load now, or null.</returns>
    public string? Tick(uint job, bool canApply)
    {
        if (job == 0)
        {
            lastJob = 0;
            pending = false;
            return null;
        }

        if (job != lastJob)
        {
            // The job seen at login is the starting point, not a switch.
            pending = lastJob != 0;
            lastJob = job;
        }

        if (!pending) return null;
        if (!rules.TryGetValue(job, out var preset))
        {
            pending = false;
            return null;
        }

        if (!canApply) return null;
        pending = false;
        return preset;
    }
}
