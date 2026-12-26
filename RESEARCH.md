# keyswap: research notes (2026-12-24)

Checked against game `2026.11.25.0000.0000`, the Dalamud dev libraries installed on this machine
(FFXIVClientStructs 7.58.1.9648), and public docs. **Nothing here has been run in the live game.**

## Plugin basics

- Template: [goatcorp/SamplePlugin](https://github.com/goatcorp/SamplePlugin), project SDK `Dalamud.NET.Sdk/15.0.0` (API 15). The manifest is generated from the `.csproj`.
- Entry point is a class implementing `IDalamudPlugin`; services are injected with `[PluginService]`; UI is ImGui; `Dispose()` must undo every registration.
- Local testing: add the built DLL's path under `/xlsettings` > Experimental > Dev Plugin Locations.
- Official repo: see the [restrictions](https://dalamud.dev/plugin-publishing/restrictions) (no automation; nothing a player could not do) and the AI usage policy linked from [getting started](https://dalamud.dev/plugin-development/getting-started/) (undisclosed AI use may result in a ban).

## Keybinds in memory (mapped by FFXIVClientStructs)

- `UIInputData.Instance()` holds `NumKeybinds` and `Keybind* Keybinds`, indexed by `InputId`. The game has 679 (`0x2A7`) entries.
- `Keybind` is 11 bytes: 2 keyboard slots and 2 gamepad slots (key byte + modifier byte each), then 3 unnamed bytes. Copy all 11.
- `GetKeybind(InputId)` reads. `SetKeybind(InputId, Keybind*)` (virtual, slot 2) copies the 11 bytes into the array and notifies a callback.
- `UIInputData`'s override also mirrors InputId `0x14C` to `0x0C` and `0x14D` to `0x0D`, so apply in ascending order and compare the result afterwards.

## Saving to disk (NOT mapped; read from `ffxiv_dx11.exe`)

- The `UIInputData` constructor builds a `UserFileManager.UserFileEvent` at offset `+0x9D0`, with file name `KEYBIND.DAT`.
- Its vtable matches the library's `UserFileEvent` slots: `GetHasChanges` returns byte `+0x44`, `GetIsSavePending` byte `+0x45`, `SaveFile(bool force)` is slot 14.
- `WriteFile` serialises all 679 entries from the in-memory array, so `SaveFile(true)` should persist whatever is currently applied.
- `SetKeybind` itself does not write the file, and was not seen to set `HasChanges`.
- `SaveFile` returns without writing unless `force` is set, `HasChanges` is set or a write is already pending. So
  **Never overwrite game files** works by not asking for the save. Not confirmed in game: whether anything forces a
  save of this file later, such as at logout.

So: `((UserFileEvent*)((byte*)UIInputData.Instance() + 0x9D0))->SaveFile(true)`.

Confirmed in game: the save works, but the file is written a moment after `SaveFile` returns, so check for it
with a delay rather than immediately.

The offset can move in a game patch. Before calling, check that the object's file name reads `KEYBIND.DAT`
(at `+0x30`); otherwise apply in memory only and tell the user.

## Prior art

[Shintaxo's Keybind Profiles](https://github.com/Shintaxo/FFXIV-Plugins) covers primary hotbar binds only. Its 0.1.5
release disabled native saving after an "unavailable" KEYBIND user file error, so binds can revert on restart. Source not reviewed.

## Proposed design

- A preset is all entries, stored by `InputId` in the plugin config folder (JSON), usable across characters.
- Before any apply: write a timestamped backup of the current binds, and copy `KEYBIND.DAT`. No backup, no apply.
- Apply with `SetKeybind`, read back to verify, then save. Offer "Restore backup".
- Apply only on a user action (button or `/keyswap <name>`). Refuse while the game's Keybind window is open.

## To verify in game

First in-game run (2026-12-24): reported working. The items below were not confirmed one by one.

1. New binds work at once, without a restart.
2. Hotbar key labels refresh.
3. `SaveFile(true)` updates `KEYBIND.DAT` and the binds survive a restart.
4. Gamepad binds apply the same way.

## HUD layouts (investigated 2026-12-24, implemented 2026-12-26, not yet tried in game)

Read from the game's `ChangeHudLayout`: the active data set's entries start at `+0x9D48`, layout `n` is the 112
entries from `n * 112` (36 bytes each), and the current layout is at `+0xDC48`, all as FFXIVClientStructs maps them.
It accepts `0`-`3`, ends by calling `ApplyHudLayout` and marks `ADDON.DAT` as changed. `/hudlayout` calls it as
`(index, false, true)`.

- File: `ADDON.DAT` in the character's `FFXIV_CHR...` folder. It holds all four HUD layouts and also window positions,
  so replacing the whole file would move more than the HUD.
- Memory: `AddonConfig` (FFXIVClientStructs) is itself a `UserFileEvent`, so `SaveFile` is mapped; no hand-found
  offset is needed, unlike keybinds.
  - `ActiveDataSet->HudLayoutConfigEntries`: 448 entries = 4 layouts x 112 elements (36 bytes each in memory).
  - `ActiveDataSet->CurrentHudLayout`, `HudLayoutNames[4]`.
  - `ChangeHudLayout(index, ..)`, `ApplyHudLayout()`, `SaveFile(force)`.
- Native switching: `/hudlayout 1`-`4` (from the game's TextCommand sheet).
- Entries identify elements by `AddonNameHash`. Hotbar shapes and visibility, job gauges and minimap options may
  hold state outside these entries; check before copying layouts.
- Prior art: [HUD Manager](https://github.com/zacharied/FFXIV-Plugin-HudManager) stores unlimited layouts and swaps
  them by job and condition; 2.7.2.2 was accepted into the official repository in
  [September 2026](https://github.com/goatcorp/DalamudPluginsD17/pull/9346). Its older releases warned of HUD config
  corruption involving Crystalline Conflict elements.
