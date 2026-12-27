# How KeySwap works with the game

What the code in `KeySwap/Game/` relies on. Checked against game `2026.11.25.0000.0000` and FFXIVClientStructs
7.58.1.9648. Parts marked "found by hand" were read from `ffxiv_dx11.exe` and are the likeliest to break in a patch.

## Keybinds in memory

Mapped by FFXIVClientStructs.

- `UIInputData.Instance()` holds `NumKeybinds` and `Keybind* Keybinds`, indexed by `InputId`. There are 679
  (`0x2A7`) entries.
- A `Keybind` is 11 bytes: 2 keyboard slots and 2 gamepad slots (a key byte and a modifier byte each), then 3
  unnamed bytes. All 11 are copied.
- `SetKeybind(InputId, Keybind*)` copies the 11 bytes into the array and notifies a callback.
- It also copies `InputId` `0x14C` onto `0x0C` and `0x14D` onto `0x0D` (found by hand). KeySwap writes `0x0C` and
  `0x0D` last, then reads everything back to check it took.

## Saving keybinds to disk

Found by hand; FFXIVClientStructs does not map it.

- The `UIInputData` constructor builds a `UserFileManager.UserFileEvent` at offset `+0x9D0`, for `KEYBIND.DAT`.
- `WriteFile` writes all 679 entries from the array in memory, so saving persists whatever is applied.
- `SetKeybind` does not write the file. `SaveFile` does nothing unless it is forced, `HasChanges` is set or a write
  is already pending. KeySwap sets `HasChanges` and calls `SaveFile(true)`.
- The file is written a moment after `SaveFile` returns, so KeySwap checks for it after a delay.
- **Never overwrite game files** works by not asking for the save. Not confirmed in game: whether anything else,
  such as logging out, saves the file later.

The offset can move in a patch, so before every save KeySwap checks that the object's file name (at `+0x30`) reads
`KEYBIND.DAT`. If it does not, binds are applied in memory only and the user is told.

## HUD layouts

Mapped by FFXIVClientStructs. Storing, loading and restoring layouts has been tested in game.

- `AddonConfig.Instance()->ActiveDataSet->HudLayoutConfigEntries` has 448 entries: 4 layouts of 112 elements, 36
  bytes each. Layout `n` starts at entry `n * 112`. `CurrentHudLayout` is the one on screen.
- After writing a layout, `ApplyHudLayout()` redraws it. `AddonConfig` is itself a `UserFileEvent`, so `SaveFile`
  is mapped and no offset is needed.
- Switching layout calls `ChangeHudLayout(index, false, true)`, as the game's `/hudlayout` command does.
- The file is `ADDON.DAT`, which also holds window positions. KeySwap therefore changes layouts in memory and lets
  the game write the file, rather than replacing it.
- Hotbar shapes and visibility, job gauges and minimap options may be stored outside these entries.

## Not confirmed in game

KeySwap has been used in game to save and load keybinds. These have not been checked one by one:

- Hotbar key labels refresh after a load.
- Gamepad binds apply the same way as keyboard binds.

## Related projects

- [Keybind Profiles](https://github.com/Shintaxo/FFXIV-Plugins) covers primary hotbar binds only.
- [HUD Manager](https://github.com/zacharied/FFXIV-Plugin-HudManager) stores any number of HUD layouts and swaps
  them by job and condition.
