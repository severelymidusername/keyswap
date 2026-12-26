# Updating KeySwap

Researched 2026-12-26. Built for Dalamud API 15 (`Dalamud.NET.Sdk/15.0.0`, .NET 10), game `2026.11.25`.

## Which kind of update is it?

| What happened | What users see | What you do |
|---|---|---|
| Small game patch, same API level | The plugin still loads once Dalamud supports the patch | Run the in-game checks. Release only if something broke |
| New Dalamud API level (major patch) | Dalamud stops loading KeySwap | Rebuild against the new SDK, fix errors, check, release |

Dalamud v16 is announced to release with patch 8.0, date not stated. See
[versions](https://dalamud.dev/versions/) and [v16](https://dalamud.dev/versions/v16/) (not final).

## Preparing early for a new API level

Checked 2026-12-26. None of the builds below have been tried.

**Plan:** port on a separate branch while the next Dalamud is in development; after the game patch lands, test with
the in-development Dalamud; release when Dalamud does.

1. Make a separate copy of the project, so your normal build output is not overwritten:

   ```powershell
   git worktree add ..\keyswap-api16 -b api16
   ```

2. Get the in-development Dalamud. Either:
   - **Its test channel (easiest).** Dalamud publishes an `api16` track, which needs a beta key; ask in the Dalamud
     Discord's plugin development channel. Choose it in the in-game branch switcher (`/xldev` > Dalamud). The files
     land in a version-named folder under `%APPDATA%\XIVLauncher\addon\Hooks\`.
   - **Build it.** Needs Visual Studio 2026 with the C++ and .NET workloads, CMake 4.2+ and Git
     ([building](https://dalamud.dev/building/)):

     ```powershell
     git clone --recursive --branch api16 https://github.com/goatcorp/Dalamud.git ..\Dalamud-api16
     ```

     ```powershell
     ..\Dalamud-api16\build.cmd Release
     ```

3. Point the build at those files. The SDK reads `DALAMUD_HOME`; use the folder that contains `Dalamud.dll`
   (for your own build, expected to be `bin\Release`). It lasts for that PowerShell window only.

   ```powershell
   $env:DALAMUD_HOME = "C:\path\to\that\folder"
   ```

   ```powershell
   dotnet build KeySwap/KeySwap.csproj -c Release
   ```

   The first output line, `Dalamud.NET.Sdk: root at ...`, shows which Dalamud was used.

No `Dalamud.NET.Sdk` 16 is on NuGet yet (latest 15.0.0). Building with SDK 15 against API 16 libraries shows the code
errors, but the package is still marked API 15, so **do not release it**. When SDK 16 appears, put its version in the
`.csproj` and remove nothing else by hand unless the [v16 notes](https://dalamud.dev/versions/v16/) say so.

To run a Dalamud you built yourself, start the game without Dalamud and use `Dalamud.Injector.exe inject -a`
(developers only, see the building page).

## Steps

1. Wait until Dalamud works with the new game version.
2. For a new API level, change the first line of `KeySwap/KeySwap.csproj` to the matching `Dalamud.NET.Sdk` version.
3. Build and test, then fix any errors:

   ```powershell
   dotnet run --project tests/KeySwap.Tests
   ```

   ```powershell
   dotnet build KeySwap/KeySwap.csproj -c Release
   ```

   The tests use a fake game. They cannot detect anything a patch changed.
4. Run the in-game checks below with a Dev Plugin Location pointing at the new DLL.
5. Release (below).

## What can break

| Part | Where | Sign | Fix |
|---|---|---|---|
| Keybind save object at `+0x9D0`, file name at `+0x30` (found by hand) | `Game/GameKeybinds.cs` | "NOT saved to disk ... save routine was not where expected". Binds still load for the session | Find the new offset (below) |
| `SaveFile`, `SetKeybind`, keybind array (FFXIVClientStructs) | `Game/GameKeybinds.cs` | Build error, or "keybind data looks different" | Follow the library's breaking-change notes |
| Mirrored ids `0x14C`→`0x0C`, `0x14D`→`0x0D` (found by hand) | `Core/KeybindApplier.cs` | "N binds did not take", load rolled back | Re-read the game's `SetKeybind` override |
| Action names (`InputId`) | presets | "N unknown actions were skipped" | Usually nothing: users re-save the preset |
| `UiControlOption.MoveMode` | `Game/GameKeybinds.cs` | Build error, or movement will not change | Find the option's new name |
| Job sheet and icons | `Game/Jobs.cs`, `Core/Job.cs` | Build error, a new job missing or misplaced | v16 moves sheets to `Dalamud.Excel.Sheets` |

A wrong save offset is caught by the file-name check, so nothing is written to the wrong place.

### Finding the save offset again

First see whether FFXIVClientStructs now maps it; if so, use that. Otherwise, in a disassembler on `ffxiv_dx11.exe`:
find the code that references the string `KEYBIND.DAT`. It is in the `UIInputData` constructor, just after
`lea rcx,[reg+9D0h]`; the number there is the offset. (Claude Code did this with the `Iced.dll` that ships with Dalamud.)

## In-game checks

Back up `KEYBIND.DAT` first.

1. Save a preset, change one key in the game, load the preset: the key works and the hotbar label updates.
2. The chat message ends in "and saved". Restart the game: the binds are still there.
3. Swap movement type: the label matches the game's Control Settings.
4. Switch between two linked jobs.
5. Open the Automation tab: all jobs have names, icons and the right order.

## Release

1. Raise `<Version>` in the `.csproj`, then build.
2. Commit, switch to the publishing account, and push:

   ```powershell
   gh auth switch --user severelymidusername
   ```

3. Create a release tagged for the new version:

   ```powershell
   gh release create vX.Y.Z KeySwap/bin/Release/KeySwap/latest.zip --title "KeySwap X.Y.Z" --notes "What changed"
   ```

4. In `pluginmaster.json`, set `AssemblyVersion` to the new version **and `DalamudApiLevel` to the new level**.
   This file is written by hand; the build does not update it. Commit and push it after the release exists.
5. Make the same two changes to KeySwap's entry in `..\plugins\pluginmaster.json`
   ([severelymidusername/plugins](https://github.com/severelymidusername/plugins)), then commit and push there.
   People who added that address get no update until you do.
6. Switch `gh` back to your usual account.

To let people try a build first, the manifest also supports `TestingAssemblyVersion`, `TestingDalamudApiLevel` and
`DownloadLinkTesting` ([custom repositories](https://dalamud.dev/plugin-publishing/custom-repositories)). The testing
link must then point at that release's own zip, not `releases/latest`.
