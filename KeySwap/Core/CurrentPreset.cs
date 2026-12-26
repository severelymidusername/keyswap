using System.Collections.Generic;

namespace KeySwap.Core;

/// <summary>Remembers which preset each character last used, so later changes to it can be shown.</summary>
public sealed class CurrentPreset
{
    private readonly IDictionary<ulong, string> byCharacter;
    private readonly System.Action save;

    public CurrentPreset(IDictionary<ulong, string>? byCharacter = null, System.Action? save = null)
    {
        this.byCharacter = byCharacter ?? new Dictionary<ulong, string>();
        this.save = save ?? (() => { });
    }

    public string? Get(ulong character) => byCharacter.TryGetValue(character, out var name) ? name : null;

    public void Set(ulong character, string? name)
    {
        if (character == 0 || Get(character) == name) return;
        if (name == null) byCharacter.Remove(character);
        else byCharacter[character] = name;
        save();
    }
}
