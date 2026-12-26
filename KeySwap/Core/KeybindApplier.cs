using System;
using System.Collections.Generic;
using System.Linq;

namespace KeySwap.Core;

public static class KeybindApplier
{
    public const int RecordSize = 11;

    // The game's SetKeybind copies 0x14C onto 0x0C and 0x14D onto 0x0D.
    // Writing the two copies last keeps the values that were actually saved.
    private static readonly int[] MirrorTargets = { 0x0C, 0x0D };

    public static KeybindSet Capture(IGameKeybinds game, DateTime nowUtc, ulong characterId = 0)
    {
        var set = new KeybindSet { CreatedUtc = nowUtc, GameVersion = game.GameVersion, CharacterId = characterId };
        for (var id = 0; id < game.Count; id++)
            set.Binds.Add(new KeybindEntry(id, game.NameOf(id), Convert.ToHexString(game.Read(id))));
        return set;
    }

    /// <summary>
    /// Maps a saved set onto the running game's ids. Named entries follow their name, so a patch
    /// that renumbers actions does not move binds onto the wrong ones.
    /// </summary>
    /// <exception cref="FormatException">The set is damaged.</exception>
    public static Dictionary<int, byte[]> Resolve(KeybindSet set, IGameKeybinds game, out int skipped)
    {
        if (set.Format != KeybindSet.CurrentFormat)
            throw new FormatException($"Unsupported file format {set.Format}.");

        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var id = 0; id < game.Count; id++)
        {
            if (game.NameOf(id) is { } name)
                byName.TryAdd(name, id);
        }

        var result = new Dictionary<int, byte[]>();
        skipped = 0;
        foreach (var entry in set.Binds)
        {
            int id;
            if (entry.Name is { } name)
            {
                if (!byName.TryGetValue(name, out id)) { skipped++; continue; }
            }
            else
            {
                id = entry.Id;
                if (id < 0 || id >= game.Count || game.NameOf(id) != null) { skipped++; continue; }
            }

            var data = Convert.FromHexString(entry.Data);
            if (data.Length != RecordSize)
                throw new FormatException($"Keybind {entry.Id} has {data.Length} bytes, expected {RecordSize}.");
            result[id] = data;
        }

        return result;
    }

    public static int CountDifferences(IReadOnlyDictionary<int, byte[]> target, IGameKeybinds game)
        => target.Count(pair => !game.Read(pair.Key).SequenceEqual(pair.Value));

    /// <summary>Writes the target binds and returns the ids that did not read back as written.</summary>
    public static List<int> Apply(IReadOnlyDictionary<int, byte[]> target, IGameKeybinds game)
    {
        foreach (var id in target.Keys.OrderBy(id => MirrorTargets.Contains(id)).ThenBy(id => id))
        {
            if (!game.Read(id).SequenceEqual(target[id]))
                game.Write(id, target[id]);
        }

        return target.Where(pair => !game.Read(pair.Key).SequenceEqual(pair.Value))
                     .Select(pair => pair.Key)
                     .ToList();
    }
}
