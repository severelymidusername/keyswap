using System.Collections.Generic;
using System.Linq;

namespace KeySwap.Core;

/// <param name="Priority">The game's menu order: tanks 1+, healers 11+, melee 21+, physical ranged 31+,
/// magic ranged 41+, crafters 101+, gatherers 201+.</param>
/// <param name="IsBaseClass">A starting class such as Gladiator, superseded by its job.</param>
public sealed record Job(uint Id, string Name, string Abbreviation, int Priority, bool IsBaseClass)
{
    public bool IsCrafterOrGatherer => Priority >= 100;

    /// <summary>Tank, healer, melee, physical ranged, magic ranged, crafter, gatherer.</summary>
    public int Group => Priority switch
    {
        >= 200 => 6,
        >= 100 => 5,
        _ => (Priority - 1) / 10,
    };

    /// <summary>The jobs offered in the automation dropdown, in order.</summary>
    public static IReadOnlyList<Job> Selectable(IEnumerable<Job> all, bool craftersAndGatherers)
        => all.Where(job => !job.IsBaseClass && (craftersAndGatherers || !job.IsCrafterOrGatherer))
              .OrderBy(job => job.Priority)
              .ToList();
}
