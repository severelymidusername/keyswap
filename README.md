# KeySwap: keybind presets for FFXIV

KeySwap is a Dalamud plugin for Final Fantasy XIV (XIVLauncher) that saves your keybinds (hotkeys) as named
presets and loads them without restarting the game. It has an in-game window for all of this, opened with
`/keyswap`:

- **Keybind profiles or loadouts:** switch in the window or with `/keyswap <name>`.
- **Per job:** load a preset automatically when you change job.
- **HUD and movement:** a preset can also switch HUD layout and Standard or Legacy movement.

It does not change which actions are on your hotbars.

**KeySwap overwrites your keybind file (`KEYBIND.DAT`)**, unless you turn on **Never overwrite game files**. It
backs up before every load, but use it at your own risk. It is a third-party plugin, and a game patch can stop it saving until it is updated.

## Install

1. In game, open `/xlsettings` > **Experimental** > **Custom Plugin Repositories**, add this address and save:

   ```
   https://raw.githubusercontent.com/severelymidusername/keyswap/main/pluginmaster.json
   ```

2. Open `/xlplugins`, search for **KeySwap** and install it.

### Alternative: all my plugins

Add this address instead to get all my public plugins, KeySwap included, from one place
([severelymidusername/plugins](https://github.com/severelymidusername/plugins)):

```
https://raw.githubusercontent.com/severelymidusername/plugins/main/pluginmaster.json
```

Use one address or the other, not both.

## Commands

| Command | Effect |
|---|---|
| `/keyswap` | Open the window |
| `/keyswap save <name>` | Save the current binds |
| `/keyswap <name>` or `/keyswap load <name>` | Load a preset |
| `/keyswap restore` | Bring back the binds from before the last load (run again to flip back) |

Close the game's Keybind window before loading.

The first time you open KeySwap it warns that loading overwrites `KEYBIND.DAT`. Nothing can be loaded until
you press **I understand**.

## Chat messages

Tick **Hide KeySwap's chat messages** under **Settings** to keep results out of chat, errors included. They
still show in the window's message bar and in `/xllog`.

## Never overwrite game files

Tick this under **Settings** to apply presets to the running game only. KeySwap then never asks the game to write
`KEYBIND.DAT`, so your saved binds come back when the game is restarted and presets need to be loaded again.

- If you save in the game's own Keybind window, the game writes whatever is applied at that moment.
- A preset's movement type is a game setting, which the game saves itself.
- Job presets load on a job change, not at login.

## Undo load

After a preset is loaded, an **Undo load** button appears at the bottom of the window. It does what
`/keyswap restore` does for that load, and only shows while it would change something. It is forgotten when the
plugin or game restarts; the backup stays on the **Backups** tab. Tick **Always hide the "Undo load" button**
under **Settings** to never show it.

**Undo load**, and **Restore** on the **Backups** tab, first list what would change, counted: keybinds, movement
type and elements per HUD layout. Of the HUD, **Undo load** (and `/keyswap restore` right after a load) puts back
only the layouts that load replaced. `/keyswap restore` does not ask.

## Card borders

- **Green:** the preset matches your current binds (and its movement type, if it sets one).
- **Orange:** the preset you last used on this character, changed since. The card says **Last loaded**. Overwrite it to keep the changes,
  or load it to undo them.

## Movement type button

The **Movement** button, top right of the window, switches between Standard and Legacy. The dot under it names
the one in use. It changes only that setting.

## Advanced settings

Each preset card has an **Advanced settings** arrow.

- **Apply movement type:** when ticked, loading the preset also switches the game's movement setting to
  **Standard** or **Legacy**, whichever is chosen for that preset. No other game setting is touched.
  Unticked (the default), movement is left alone. If a load changed it, restoring that backup changes it back.

## Switching HUD layout

Under a preset's **Advanced settings**, tick **Switch to HUD layout** and choose **HUD 1** to **HUD 4** to show
that layout when the preset loads. It is off by default. It works whether or not the preset overwrites any layouts, is backed
up like other HUD changes, and is skipped under **Never overwrite game files**.

## HUD Layout Overwrite (experimental)

**This replaces HUD layouts you have set up.** It is off for every preset until you tick **Replace HUD layouts**
under **Advanced settings**, and it has not been tried across game patches. Unticked, a preset keeps its stored
layouts without applying them.

- **Layouts 1-4:** ticking one for the first time stores what it holds now. Unticking keeps that copy, and ticking
  it again uses it as it was. Loading the preset overwrites the ticked layouts with the stored copies. **Store
  current HUD layouts** replaces the copies of the ticked ones, after asking.
- Job presets apply it too, so HUD edits made since you stored a layout are replaced on a job change.
- Before any HUD change, all four layouts, the one on screen and a copy of `ADDON.DAT` are backed up.
  **Restore** and **Undo load** put the layouts back.
- Nothing is loaded while the game's HUD Layout editor is open. Layouts stored before a game patch are skipped
  until you store them again.
- With **Never overwrite game files** on, HUD layouts are not applied at all. Storing them still works.

Hotbar shapes, job gauges and minimap settings may not be part of a stored layout.

## Automation

On the **Automation** tab, link a job to a preset under **Job presets**. Switching to that job loads the preset,
including its movement type. Links apply to all characters. Nothing happens at login, only on a switch.
If the game's Keybind window is open, the preset loads once it is closed.

Each job's card has its own **Advanced settings**:

- **Run command after:** when ticked, the command in the box is entered after that job's preset has loaded on a
  job change. Off by default; the `/echo Done!` shown in the empty box is only an example. It must start with `/`,
  it does not run if the load fails, and commands cannot run within three seconds of each other. That wait stops a
  command that changes your job from looping; **Disable the job change command cooldown** on the **Settings** tab
  removes it, so be careful.

The job list follows the game's own menu order. Crafters and gatherers are hidden unless you tick
**Show Crafters & Gatherers in Automation Selection** on the **Settings** tab, which adds them at the end.
Starting classes such as Gladiator are not listed.

Repeated switching does not pile up backups: a recent identical backup is moved to the front instead.

### Game-start restore point

The first time a character logs in after the game starts, their keybinds, movement type and HUD layouts are saved
as a restore point. It is listed first on the **Backups** tab, in pink, and restoring it works like any other
backup. It cannot be deleted from the plugin and is never pruned; the next game start replaces it. Reloading or
updating the plugin keeps it. If the plugin is installed while the game is running, it holds the setup from that
moment instead. If the game's HUD data is not ready yet, the HUD layouts are added as soon as it is, within 30
seconds.

## Build

```powershell
dotnet run --project tests/KeySwap.Tests
```

```powershell
dotnet build KeySwap/KeySwap.csproj -c Release
```

To try a local build, add the full path of `KeySwap\bin\Release\KeySwap.dll` under `/xlsettings` >
**Experimental** > **Dev Plugin Locations**.

## Files

Under `%APPDATA%\XIVLauncher\pluginConfigs\KeySwap\`:

- `presets\`: your presets.
- `backups\`: the game-start restore points (in `game-start\`), the binds from before every load, each with a
  copy of `KEYBIND.DAT`, plus overwritten
  and deleted presets (backups made before a HUD change also copy `ADDON.DAT`). **Delete old backups, always keep N** on the **Settings** tab is on by default with N = 5:
  after a load makes a backup, that character's backups beyond the newest N are permanently deleted. Untick it
  to keep them all. Lowering the number, or ticking the box, warns first if that puts existing backups up for
  deletion. The backup being restored is never pruned by that restore. Old preset copies are never deleted. The trash icon on the **Backups** tab permanently
  deletes a single backup, after asking.

If something goes wrong beyond `/keyswap restore`, close the game and copy a `*.KEYBIND.DAT` backup over
`KEYBIND.DAT` in the character's `FFXIV_CHR...` folder.

After a game patch, saving to disk may stop working until the plugin is updated. See [how it works](docs/how-it-works.md) and [updating](docs/updating.md).
