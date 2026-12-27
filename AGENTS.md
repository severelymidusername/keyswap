# KeySwap: notes for agents

A Dalamud plugin for FFXIV that saves keybind presets and loads them without restarting the game.

## Working with the author

- The author wants to understand this code well enough to be able to submit it to the official Dalamud repository in the future.
  Explain what a change does and why. When they are rewriting a part themselves, explain and review; do not write it
  for them.
- The first version was AI-written. Keep any AI disclosure truthful
  ([AI policy](https://dalamud.dev/plugin-publishing/ai-policy)); disclosures and PR descriptions must be written by
  a human.
- The project is published anonymously. Commit and publish only as `severelymidusername`, and keep other names,
  emails and local user paths out of committed files and releases. Check `git config user.name` before committing and
  the active `gh` account before pushing.
- Private notes go in `.local/`, which Git ignores.

## Build and test

```powershell
dotnet run --project tests/KeySwap.Tests
```

```powershell
dotnet build KeySwap/KeySwap.csproj -c Release
```

The tests run against a fake game. They cannot tell whether a game patch broke anything; that needs an in-game check:
save a preset, change a bind, load the preset, and confirm it still holds after restarting the game.

## Layout

| Path | Contents |
|---|---|
| `KeySwap/Core/` | Presets, backups, loading, job automation. No game access; covered by the tests |
| `KeySwap/Game/` | Everything that reads or writes the game |
| `KeySwap/UI/` | The window. Each tab is an `IPage` listed in `Plugin.cs`; reuse `Widgets` and `Theme` |
| `KeySwap/Plugin.cs` | Start-up, the `/keyswap` command, wiring |
| `docs/` | How the game access works, and what to do after a patch |
| `pluginmaster.json` | Custom repository entry, edited by hand |

## Do not break

- Every load backs up the current binds first. Do not add a path that overwrites them without a backup.
- `Game/GameKeybinds.cs` finds the game's keybind save object at a hand-found offset and checks its file name is
  `KEYBIND.DAT` before every save. Never remove or loosen that check; a patch can move the offset.
- Keybinds `0x14C` and `0x14D` mirror to `0x0C` and `0x0D`, so the latter two are written last.
- HUD Layout Overwrite is destructive and experimental. Every HUD change is backed up first, layouts stored under
  another game version are skipped, and it is skipped entirely under "Never overwrite game files".
- Presets store each action's `InputId` name as well as its number, so they survive renumbering.

## Releasing

Only when the author asks.

1. Raise `<Version>` and rewrite `<Changelog>` in `KeySwap/KeySwap.csproj`, test and build. Put the same text in
   `Changelog` in both `pluginmaster.json` files; Dalamud does not read the GitHub release notes.
2. Commit, push, and create release `vX.Y.Z` with `KeySwap/bin/Release/KeySwap/latest.zip`.
3. Then set `AssemblyVersion` (and `DalamudApiLevel` if it changed) in `pluginmaster.json`, commit and push.
4. Make the same change in [severelymidusername/plugins](https://github.com/severelymidusername/plugins).
