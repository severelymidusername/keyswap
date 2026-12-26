using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using KeySwap.Core;
using Lumina.Excel.Sheets;

namespace KeySwap.Game;

/// <summary>Job names and icons from the game's own data.</summary>
internal sealed class Jobs
{
    // The game's framed job icons are numbered from here by job id.
    private const uint IconBase = 62100;

    private readonly ITextureProvider textures;

    public Jobs(IDataManager data, ITextureProvider textures)
    {
        this.textures = textures;
        All = data.GetExcelSheet<ClassJob>()
                  .Where(row => row.RowId > 0 && !row.Name.IsEmpty)
                  .Select(row => new Job(row.RowId,
                                         CultureInfo.CurrentCulture.TextInfo.ToTitleCase(row.Name.ExtractText()),
                                         row.Abbreviation.ExtractText(),
                                         row.UIPriority,
                                         // Combat jobs have a job index; base classes do not.
                                         row.JobIndex == 0 && row.DohDolJobIndex < 0))
                  .OrderBy(job => job.Priority)
                  .ToList();
    }

    public IReadOnlyList<Job> All { get; }

    public ImTextureID Icon(uint id)
        => textures.GetFromGameIcon(new GameIconLookup(IconBase + id)).GetWrapOrEmpty().Handle;
}
