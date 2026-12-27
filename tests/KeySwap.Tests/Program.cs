using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KeySwap.Core;

var failures = 0;
var root = Path.Combine(Path.GetTempPath(), "keyswap-tests-" + Guid.NewGuid().ToString("N"));

void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}");
    if (!ok) failures++;
}

byte[] Seeded(int seed)
{
    var fake = new FakeGame();
    fake.Fill(seed);
    return fake.Read(0);
}

(FakeGame, PresetStore, KeySwapService) Setup(string name)
{
    var game = new FakeGame();
    var store = new PresetStore(Path.Combine(root, name));
    return (game, store, new KeySwapService(game, store));
}

try
{
    {
        var (game, store, service) = Setup("roundtrip");
        game.Fill(1);
        var original = game.Snapshot();
        Check(service.SavePreset("raid", false).Ok, "a preset saves");
        game.Fill(2);
        var other = game.Snapshot();
        var loaded = service.LoadPreset("raid");
        Check(loaded.Ok && game.Snapshot() == original, "loading restores every bind, mirrored ids included");
        Check(game.Saves == 1, "a successful load saves once");
        Check(store.ListBackups().Count == 1, "a load makes one backup");
        Check(service.RestoreLatest().Ok && game.Snapshot() == other, "restore brings back the previous binds");
        Check(service.LoadPreset("raid").Ok && service.LoadPreset("raid").Message.Contains("already active"),
              "loading the active preset changes nothing");
    }

    {
        var (game, store, service) = Setup("dat");
        game.KeybindFilePath = Path.Combine(root, "KEYBIND.DAT");
        File.WriteAllText(game.KeybindFilePath, "old file");
        service.SavePreset("a", false);
        game.Fill(5);
        service.LoadPreset("a");
        var copies = Directory.GetFiles(store.BackupDir, "*.KEYBIND.DAT");
        Check(copies.Length == 1 && File.ReadAllText(copies[0]) == "old file", "KEYBIND.DAT is copied before a load");
    }

    {
        var (game, store, service) = Setup("nobackup");
        service.SavePreset("a", false);
        game.Fill(5);
        var before = game.Snapshot();
        Directory.Delete(store.BackupDir, true);
        File.WriteAllText(store.BackupDir, "blocks the folder");
        Check(!service.LoadPreset("a").Ok && game.Snapshot() == before && game.Saves == 0,
              "if the backup fails, nothing is changed");
    }

    {
        var (game, _, service) = Setup("window");
        service.SavePreset("a", false);
        game.Fill(5);
        game.IsKeybindWindowOpen = true;
        var before = game.Snapshot();
        Check(!service.LoadPreset("a").Ok && game.Snapshot() == before, "loading is refused while the Keybind window is open");
    }

    {
        var (game, _, service) = Setup("rollback");
        service.SavePreset("a", false);
        game.Fill(5);
        var before = game.Snapshot();
        game.ThrowOnceAtId = 200;
        Check(!service.LoadPreset("a").Ok && game.Snapshot() == before && game.Saves == 0,
              "a failure part way through is rolled back and not saved");
    }

    {
        var (game, _, service) = Setup("unsaved");
        service.SavePreset("a", false);
        game.Fill(5);
        game.SaveWorks = false;
        var result = service.LoadPreset("a");
        Check(!result.Ok && result.Message.Contains("NOT saved"), "a failed disk save is reported");
    }

    {
        var (game, store, service) = Setup("renumber");
        game.Fill(1);
        service.SavePreset("a", false);
        var expected = game.Read(100);
        game.Shift = 1; // a patch renumbers: the action once at 100 is now at 101
        game.Fill(7);
        var target = KeybindApplier.Resolve(store.LoadPreset("a"), game, out var skipped);
        Check(target[101].SequenceEqual(expected) && skipped == 1, "binds follow action names when ids move");
    }

    {
        var (game, store, service) = Setup("files");
        service.SavePreset("a", false);
        Check(!service.SavePreset("a", false).Ok, "saving does not silently overwrite");
        game.Fill(3);
        Check(service.SavePreset("a", true).Ok, "explicit overwrite works");
        service.DeletePreset("a");
        var kept = Directory.GetFiles(Path.Combine(store.BackupDir, "presets"));
        Check(store.ListPresets().Count == 0 && kept.Length == 2, "overwritten and deleted presets are kept");
        foreach (var bad in new[] { "", "..", "a/b", "..\\x", "restore", "CON", "x.", " y" })
            Check(PresetStore.CheckName(bad) != null, $"name rejected: '{bad}'");
        Check(!service.LoadPreset("..\\..\\x").Ok && !service.LoadPreset("missing").Ok, "bad or missing names do not load");
    }

    {
        var (game, store, service) = Setup("corrupt");
        service.SavePreset("a", false);
        var path = Path.Combine(root, "corrupt", "presets", "a.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"Data\": \"", "\"Data\": \"FF"));
        game.Fill(5);
        var before = game.Snapshot();
        Check(!service.LoadPreset("a").Ok && game.Snapshot() == before && store.ListBackups().Count == 0,
              "a damaged preset changes nothing");
    }

    {
        var (game, store, service) = Setup("overview");
        game.Fill(1);
        service.SavePreset("one", false);
        game.Fill(2);
        service.SavePreset("two", false);
        File.WriteAllText(Path.Combine(root, "overview", "presets", "broken.json"), "{");
        var presets = service.DescribePresets().ToDictionary(p => p.Name);
        Check(presets["two"].Active && !presets["one"].Active && presets["one"].Differences > 0, "the active preset is identified");
        Check(!presets["broken"].Readable, "an unreadable preset is flagged, not thrown");
        service.LoadPreset("one");
        var backups = service.DescribeBackups(10);
        Check(backups.Count == 2 && backups[0] is { GameStart: true }
              && backups[1] is { ThisCharacter: true, Readable: true, GameStart: false }, "backups are described");
    }

    {
        var (game, store, service) = Setup("movement");
        service.SavePreset("a", false);
        game.Movement = MovementType.Legacy;
        service.LoadPreset("a");
        Check(game.Movement == MovementType.Legacy, "a preset without the setting leaves movement alone");

        Check(service.SetMovement("a", MovementType.Standard).Ok, "the movement setting can be set on a preset");
        var info = service.DescribePresets().Single();
        Check(info is { Active: false, Differences: 0, MovementDiffers: true }, "a movement difference means not active");
        var loaded = service.LoadPreset("a");
        Check(loaded.Ok && game.Movement == MovementType.Standard && game.Saves == 0,
              "movement applies even when binds match, without saving binds");
        Check(service.RestoreLatest().Ok && game.Movement == MovementType.Legacy, "restore puts the movement type back");

        game.Fill(4);
        service.SavePreset("a", true);
        Check(store.LoadPreset("a").Movement == MovementType.Standard, "overwriting binds keeps the advanced setting");
        Check(File.ReadAllText(Path.Combine(root, "movement", "presets", "a.json")).Contains("\"Standard\""),
              "the setting is stored by name");

        game.Fill(9);
        game.Movement = MovementType.Standard;
        var backupsBefore = store.ListBackups().Count;
        service.LoadPreset("a");
        var newest = store.LoadBackup(store.ListBackups()[0]);
        Check(store.ListBackups().Count == backupsBefore + 1 && newest.Movement == null,
              "a load that leaves movement unchanged does not record it");

        game.Movement = MovementType.Legacy;
        game.MovementWorks = false;
        var failed = service.LoadPreset("a");
        Check(!failed.Ok && failed.Message.Contains("could NOT"), "a failed movement change is reported");

        service.SetMovement("a", null);
        Check(store.LoadPreset("a").Movement == null, "the setting can be turned off again");
    }

    {
        var (game, _, service) = Setup("latewrite");
        service.SavePreset("a", false);
        game.Fill(5);
        game.WriteDelay = 3;
        var late = await service.LoadPreset("a").Settle(10, 1);
        Check(late.Ok && late.Message.Contains("and saved"), "a save that lands late still counts");
        game.Fill(6);
        game.WriteDelay = -1;
        var never = await service.LoadPreset("a").Settle(3, 1);
        Check(!never.Ok && never.Message.Contains("not seen to change"), "a save that never lands is reported");
    }

    {
        var (game, store, service) = Setup("deletebackup");
        game.Fill(1);
        service.SavePreset("a", false);
        game.Fill(2);
        var dat = Path.Combine(root, "deletebackup", "KEYBIND.DAT");
        File.WriteAllText(dat, "old file");
        game.KeybindFilePath = dat;
        service.LoadPreset("a");
        var file = store.ListBackups().Single();
        Check(!service.DeleteBackup("..\\presets\\a.json").Ok && store.ListPresets().Count == 1,
              "only backups can be deleted this way");
        Check(service.DeleteBackup(file).Ok && store.ListBackups().Count == 0
              && Directory.GetFiles(store.BackupDir, "*.KEYBIND.DAT").Length == 0,
              "deleting a backup removes it and its KEYBIND.DAT copy");
        Check(!service.CanUndoLoad && !service.UndoLoad().Ok, "a load cannot be undone once its backup is deleted");
    }

    {
        var game = new FakeGame();
        var hud = new FakeHud();
        var never = false;
        var store = new PresetStore(Path.Combine(root, "hud"));
        var service = new KeySwapService(game, store, neverSave: () => never, hud: hud);
        game.Fill(1);
        hud.Fill(0, 10);
        hud.Fill(2, 30);
        service.SavePreset("a", false);
        Check(store.LoadPreset("a").Hud == null, "a new preset leaves the HUD alone");
        Check(service.SetHudSlot("a", 0, true).Ok && service.SetHudSlot("a", 2, true).Ok
              && store.LoadPreset("a").Hud!.Layouts.Select(l => l.Slot).SequenceEqual(new[] { 0, 2 }),
              "ticking a layout stores it, and only ticked ones are stored");
        var stored = hud.Snapshot();
        hud.Fill(0, 11);
        hud.Fill(1, 21);
        var edited = hud.Snapshot();
        Check(service.LoadPreset("a").Ok && hud.Snapshot() == edited && hud.Saves == 0
              && service.DescribePresets().Single() is { Active: true, HudDiffers: false },
              "stored layouts are not applied until the preset's HUD overwrite is on");
        Check(service.SetHudEnabled("a", true).Ok && store.LoadPreset("a").Hud!.Layouts.Count == 2, "it can be turned on");
        Check(service.DescribePresets().Single() is { Active: false, HudDiffers: true }, "a HUD difference means not active");

        var addon = Path.Combine(root, "hud", "ADDON.DAT");
        File.WriteAllText(addon, "old hud file");
        hud.FilePath = addon;
        var loaded = service.LoadPreset("a");
        Check(loaded.Ok && hud.ReadSlot(0)[0] == 10 && hud.ReadSlot(1)[0] == 21 && hud.ReadSlot(2)[0] == 30,
              "loading overwrites only the ticked layouts");
        Check(hud.Saves == 1 && hud.Reloads == 1 && game.Saves == 0, "the HUD is redrawn and saved, the unchanged keybinds are not");
        Check(Directory.GetFiles(store.BackupDir, "*.ADDON.DAT").Length == 1, "ADDON.DAT is copied first");
        Check(service.CanUndoLoad && service.UndoLoad().Ok && hud.Snapshot() == edited, "undo puts the layouts back");

        service.SetHudSwitch("a", 2);
        Check(service.LoadPreset("a").Ok && hud.CurrentSlot == 2, "a preset can switch layout");
        Check(service.UndoLoad().Ok && hud.CurrentSlot == 0 && hud.Snapshot() == edited, "undo switches back too");

        Check(service.SavePreset("a", true).Ok && store.LoadPreset("a").Hud!.SwitchTo == 2
              && store.LoadPreset("a").Hud!.Layouts.Count == 2, "overwriting binds keeps the HUD settings");
        service.StoreHud("a");
        Check(Convert.FromHexString(store.LoadPreset("a").Hud!.Layouts[0].Data)[0] == 11, "the store button replaces ticked layouts");
        service.SetHudSwitch("a", null);
        service.SetHudSlot("a", 0, false);
        service.SetHudSlot("a", 2, false);
        service.SetHudEnabled("a", false);
        Check(store.LoadPreset("a").Hud!.Layouts is { Count: 2 } kept && kept.All(l => l.Excluded)
              && !service.StoreHud("a").Ok, "unticking everything keeps the stored copies");
        var copy = store.LoadPreset("a").Hud!.Layouts[0].Data;
        hud.Fill(0, 55);
        service.SetHudEnabled("a", true);
        var onScreen = hud.Snapshot();
        Check(service.LoadPreset("a").Ok && hud.Snapshot() == onScreen, "unticked layouts are not applied");
        service.SetHudSlot("a", 0, true);
        Check(store.LoadPreset("a").Hud!.Layouts[0] is { Excluded: false } back && back.Data == copy,
              "ticking again brings back the same copy");
        service.SetHudSlot("a", 2, true);
        service.SetHudSlot("a", 2, false);
        var unticked = store.LoadPreset("a").Hud!.Layouts[1].Data;
        hud.Fill(2, 66);
        Check(service.StoreHud("a").Ok && store.LoadPreset("a").Hud!.Layouts[1].Data == unticked
              && store.LoadPreset("a").Hud!.Layouts[0].Data != copy, "storing replaces only ticked copies");

        service.SetHudSlot("a", 0, true);
        service.SetHudEnabled("a", true);
        hud.Fill(0, 99);
        var before = hud.Snapshot();
        hud.IsEditorOpen = true;
        Check(!service.LoadPreset("a").Ok && hud.Snapshot() == before && !service.StoreHud("a").Ok && !service.CanLoadNow,
              "nothing happens while the HUD editor is open");
        hud.IsEditorOpen = false;
        never = true;
        var session = service.LoadPreset("a");
        Check(session.Ok && hud.Snapshot() == before && session.Message.Contains("left alone"),
              "never overwriting skips the HUD");
        Check(service.StoreHud("a").Ok, "but layouts can still be stored");
        never = false;
        hud.Fill(0, 98);
        before = hud.Snapshot();
        game.GameVersion += "-patched";
        var stale = service.LoadPreset("a");
        Check(stale.Ok && hud.Snapshot() == before && stale.Message.Contains("skipped"), "layouts from before a patch are skipped");
        service.StoreHud("a");
        hud.Fill(0, 97);
        before = hud.Snapshot();
        game.Fill(5);
        var binds = game.Snapshot();
        hud.DropNextWrite = true;
        var failed = service.LoadPreset("a");
        Check(!failed.Ok && hud.Snapshot() == before && game.Snapshot() == binds, "a layout that does not take rolls everything back");
        hud.ThrowOnReload = true;
        var thrown = service.LoadPreset("a");
        Check(!thrown.Ok && game.Snapshot() == binds && hud.Snapshot() == before && thrown.Message.Contains("ADDON.DAT"),
              "an error while restoring the HUD still restores the keybinds");
        hud.ThrowOnReload = false;
        never = true;
        Check(service.LoadPreset("a").Ok, "keybinds load with the HUD skipped");
        Check(service.LoadPreset("a", true) is { Ok: true, Quiet: true }, "an automatic load that changes nothing stays silent");
        never = false;
        Check(service.DeleteBackup(store.ListBackups()[0]).Ok
              && Directory.GetFiles(store.BackupDir, "*.ADDON.DAT").Length == store.ListBackups().Count(f => store.LoadBackup(f).Hud != null),
              "deleting a backup removes its ADDON.DAT copy");
    }

    {
        var ran = new List<string>();
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var runner = new JobCommandRunner(ran.Add, () => now);
        Check(runner.Run(null) == null && runner.Run(new JobCommand { Command = "/echo hi" }) == null
              && runner.Run(new JobCommand { Enabled = true }) == null && ran.Count == 0,
              "a job command is off by default and an empty one runs nothing");
        Check(runner.Run(new JobCommand { Enabled = true, Command = "  /echo hi " }) == null && ran.SequenceEqual(new[] { "/echo hi" }),
              "a ticked command runs");
        now = now.AddSeconds(1);
        Check(runner.Run(new JobCommand { Enabled = true, Command = "/echo again" }) is { Ok: false } && ran.Count == 1,
              "commands cannot run back to back");
        now = now.AddSeconds(5);
        Check(runner.Run(new JobCommand { Enabled = true, Command = "hello everyone" }) is { Ok: false }
              && runner.Run(new JobCommand { Enabled = true, Command = "/echo a\n/echo b" }) is { Ok: false }
              && runner.Run(new JobCommand { Enabled = true, Command = "/" + new string('a', 600) }) is { Ok: false }
              && ran.Count == 1,
              "chat text, several lines and over-long commands are refused");
        var eager = new JobCommandRunner(ran.Add, () => now, () => true);
        var hi = new JobCommand { Enabled = true, Command = "/echo hi" };
        Check(eager.Run(hi) == null && eager.Run(hi) == null && ran.Count == 3,
              "with the cooldown disabled, commands run back to back");
    }

    {
        var game = new FakeGame();
        var hud = new FakeHud();
        var service = new KeySwapService(game, new PresetStore(Path.Combine(root, "hudswitch")), hud: hud);
        hud.Fill(0, 10);
        service.SavePreset("a", false);
        service.SetHudSlot("a", 0, true);
        service.SetHudSwitch("a", 3);
        hud.Fill(0, 11);
        var edited = hud.Snapshot();
        var loaded = service.LoadPreset("a");
        Check(loaded.Ok && hud.CurrentSlot == 3 && hud.Snapshot() == edited && loaded.Message.Contains("switched to HUD layout 4"),
              "a preset can switch layout without overwriting any");
        hud.Fill(1, 22);
        var later = hud.Snapshot();
        Check(service.UndoLoad().Ok && hud.CurrentSlot == 0 && hud.Snapshot() == later,
              "undoing a switch keeps HUD edits made since");
    }

    {
        var game = new FakeGame();
        var hud = new FakeHud();
        var store = new PresetStore(Path.Combine(root, "startpoint"));
        var service = new KeySwapService(game, store, hud: hud, backupLimit: () => 1, gameRun: "one");
        var original = game.Read(5);
        var file = PresetStore.StartPointFile(game.CharacterId);
        Check(service.EnsureStartPoint() && service.DescribeBackups(20) is [{ GameStart: true }],
              "a restore point is taken and listed");
        var changed = (byte[])original.Clone();
        changed[0] ^= 1;
        game.Write(5, changed);
        var reloaded = new KeySwapService(game, store, hud: hud, gameRun: "one");
        Check(reloaded.EnsureStartPoint() && store.LoadBackup(file).Binds[5].Data == Convert.ToHexString(original),
              "reloading the plugin keeps the restore point");
        Check(!service.DeleteBackup(file).Ok && store.StartPointExists(game.CharacterId),
              "the restore point cannot be deleted");
        store.PruneBackups(game.CharacterId, 1);
        Check(service.RestoreBackup(file).Ok && game.Read(5).SequenceEqual(original),
              "restoring it brings back the game-start binds");
        game.Write(5, changed);
        var next = new KeySwapService(game, store, hud: hud, gameRun: "two");
        Check(next.EnsureStartPoint() && store.LoadBackup(file).Binds[5].Data == Convert.ToHexString(changed),
              "the next game start replaces it");
    }

    {
        var game = new FakeGame();
        var hud = new FakeHud();
        var store = new PresetStore(Path.Combine(root, "preview"));
        var service = new KeySwapService(game, store, hud: hud);
        hud.Fill(0, 10);
        game.Fill(1);
        service.SavePreset("a", false);
        service.SetHudSlot("a", 0, true);
        service.SetHudEnabled("a", true);
        hud.Fill(0, 11);
        game.Fill(2);
        service.LoadPreset("a");
        var preview = service.PreviewUndo();
        Check(preview is { Binds: > 0, Layouts.Count: 1 } && preview.Layouts[0] is { Slot: 0, Elements: > 0 }
              && preview.Lines().Count >= 2, "undo says how much it would change");
        Check(store.CountBeyond(1) == 0, "one backup is within a limit of one");
        game.Fill(3);
        service.LoadPreset("a");
        Check(store.CountBeyond(1) == 1 && store.CountBeyond(2) == 0, "backups beyond a limit are counted");
    }

    {
        var game = new FakeGame();
        var store = new PresetStore(Path.Combine(root, "spare"));
        var service = new KeySwapService(game, store, backupLimit: () => 1);
        game.Fill(1);
        service.SavePreset("a", false);
        game.Fill(2);
        service.LoadPreset("a");
        var oldest = store.ListBackups()[0];
        game.Fill(3);
        Check(service.RestoreBackup(oldest).Ok && store.ListBackups().Contains(oldest),
              "the backup being restored is not pruned");
    }

    foreach (var byCommand in new[] { false, true })
    {
        var game = new FakeGame();
        var hud = new FakeHud();
        var service = new KeySwapService(game, new PresetStore(Path.Combine(root, "undoslots" + byCommand)), hud: hud);
        hud.Fill(0, 10);
        service.SavePreset("a", false);
        service.SetHudSlot("a", 0, true);
        service.SetHudEnabled("a", true);
        hud.Fill(0, 11);
        var before = hud.ReadSlot(0);
        service.LoadPreset("a");
        hud.Fill(1, 22);
        var edited = hud.ReadSlot(1);
        var preview = service.PreviewUndo();
        var undone = byCommand ? service.RestoreLatest() : service.UndoLoad();
        Check(preview is { Layouts.Count: 1 } && undone.Ok && hud.ReadSlot(0).SequenceEqual(before)
              && hud.ReadSlot(1).SequenceEqual(edited),
              $"{(byCommand ? "restore" : "undo")} only puts back the layouts the load replaced");
    }

    foreach (var late in new[] { false, true })
    {
        var game = new FakeGame();
        var hud = new FakeHud { Unavailable = "not ready" };
        var store = new PresetStore(Path.Combine(root, "latehud" + late));
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var service = new KeySwapService(game, store, () => now, hud: hud, gameRun: "one");
        var file = PresetStore.StartPointFile(game.CharacterId);
        var first = service.EnsureStartPoint();
        var binds = store.LoadBackup(file).Binds;
        game.Fill(7);
        now = now.AddSeconds(late ? 31 : 5);
        hud.Unavailable = null;
        var second = service.EnsureStartPoint();
        var set = store.LoadBackup(file);
        Check(!first && second && set.Binds.SequenceEqual(binds) && (set.Hud == null) == late,
              late ? "HUD layouts are not added to a restore point long after it was taken"
                   : "HUD layouts are added to a restore point once the HUD is ready");
    }

    {
        var game = new FakeGame();
        var store = new PresetStore(Path.Combine(root, "sessiononly"));
        var never = true;
        var service = new KeySwapService(game, store, neverSave: () => never);
        game.Fill(1);
        var wanted = game.Snapshot();
        service.SavePreset("a", false);
        game.Fill(2);
        var loaded = service.LoadPreset("a");
        Check(loaded.Ok && game.Snapshot() == wanted && game.Saves == 0, "never overwriting applies binds without saving");
        Check(loaded.Written == null && loaded.IfNotWritten == null && loaded.Message.Contains("until the game closes"),
              "and says they last until the game closes, with no save to wait for");
        Check(service.UndoLoad().Ok && game.Saves == 0, "undo does not save either");
        never = false;
        Check(service.LoadPreset("a").Ok && game.Saves == 1, "turning the option off saves again");
    }

    {
        var (game, store, _) = Setup("notice");
        var accepted = false;
        var service = new KeySwapService(game, store, overwriteAccepted: () => accepted);
        service.SavePreset("a", false);
        game.Fill(5);
        var before = game.Snapshot();
        Check(!service.LoadPreset("a").Ok && game.Snapshot() == before && game.Saves == 0 && store.ListBackups().Count == 0,
              "nothing is loaded before the notice is accepted");
        accepted = true;
        Check(service.LoadPreset("a").Ok, "loading works once it is accepted");
    }

    {
        var rules = new Dictionary<uint, string> { [19] = "tank", [24] = "heal" };
        var auto = new JobAutomation(rules);
        Check(auto.Tick(19, true) == null, "the job at login does not load anything");
        Check(auto.Tick(19, true) == null && auto.Tick(24, true) == "heal" && auto.Tick(24, true) == null,
              "a job switch loads its preset once");
        Check(auto.Tick(5, true) == null, "a job without a rule loads nothing");
        Check(auto.Tick(19, false) == null && auto.Tick(19, false) == null && auto.Tick(19, true) == "tank",
              "a switch waits until loading is possible");
        Check(auto.Tick(24, false) == null && auto.Tick(5, true) == null, "a newer switch replaces a waiting one");
        Check(auto.Tick(0, true) == null && auto.Tick(24, true) == null, "logging back in does not count as a switch");
    }

    {
        var (game, store, service) = Setup("dedupe");
        game.KeybindFilePath = Path.Combine(root, "dedupe.DAT");
        game.Fill(1);
        service.SavePreset("a", false);
        game.Fill(2);
        service.SavePreset("b", false);
        for (var i = 0; i < 6; i++)
        {
            var name = i % 2 == 0 ? "a" : "b";
            File.WriteAllText(game.KeybindFilePath, game.Snapshot());
            Thread.Sleep(5);
            service.LoadPreset(name);
        }

        Check(store.ListBackups().Count == 2 && Directory.GetFiles(store.BackupDir, "*.KEYBIND.DAT").Length == 2,
              "switching back and forth keeps two backups, not six");
        var newest = store.LoadBackup(store.ListBackups()[0]);
        game.Fill(1);
        Check(newest.Binds[100].Data == Convert.ToHexString(game.Read(100)), "the newest backup is the state before the last load");
        var again = service.LoadPreset("a", true);
        var repeat = service.LoadPreset("a", true);
        Check(repeat is { Ok: true, Quiet: true }, "an automatic load of the active preset is silent");
    }

    {
        var all = new[]
        {
            new Job(8, "Carpenter", "CRP", 101, false), new Job(25, "Black Mage", "BLM", 41, false),
            new Job(1, "Gladiator", "GLA", 2, true), new Job(23, "Bard", "BRD", 31, false),
            new Job(16, "Miner", "MIN", 201, false), new Job(20, "Monk", "MNK", 21, false),
            new Job(19, "Paladin", "PLD", 1, false), new Job(24, "White Mage", "WHM", 11, false),
        };
        string Names(bool crafters) => string.Join(" ", Job.Selectable(all, crafters).Select(j => j.Abbreviation));
        Check(Names(false) == "PLD WHM MNK BRD BLM", "jobs are ordered by role, without classes or crafters");
        Check(Names(true) == "PLD WHM MNK BRD BLM CRP MIN", "crafters and gatherers go at the end when enabled");
        Check(Job.Selectable(all, true).Select(j => j.Group).SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6 }),
              "each role is its own group");
    }

    {
        var (game, store, _) = Setup("prune");
        game.KeybindFilePath = Path.Combine(root, "prune.DAT");
        int? limit = null;
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var service = new KeySwapService(game, store, () => now = now.AddSeconds(1), backupLimit: () => limit);
        store.SaveBackup(KeybindApplier.Capture(game, now, characterId: 7));
        void LoadNew(int seed)
        {
            game.Fill(seed);
            service.SavePreset("p" + seed, false);
            game.Fill(seed + 100);
            File.WriteAllText(game.KeybindFilePath!, game.Snapshot());
            service.LoadPreset("p" + seed);
        }

        for (var i = 1; i <= 8; i++) LoadNew(i);
        Check(store.ListBackups().Count == 9, "nothing is deleted while the setting is off");
        limit = 5;
        LoadNew(9);
        var left = store.ListBackups().Select(f => store.LoadBackup(f)).ToList();
        Check(left.Count(b => b.CharacterId == 42) == 5, "only the newest five are kept");
        Check(left.Count(b => b.CharacterId == 7) == 1, "another character's backups are left alone");
        Check(Directory.GetFiles(store.BackupDir, "*.KEYBIND.DAT").Length == 5, "their KEYBIND.DAT copies go with them");
        Check(left[0].Binds[0].Data == Convert.ToHexString(Seeded(109)), "the newest backup survives");
    }

    {
        var (game, store, service) = Setup("swap");
        var before = game.Snapshot();
        Check(service.SwapMovement() is { Ok: true, Quiet: true } && game.Movement == MovementType.Legacy,
              "the swap button switches Standard to Legacy");
        Check(service.SwapMovement().Ok && game.Movement == MovementType.Standard, "and back again");
        Check(game.Snapshot() == before && game.Saves == 0 && store.ListBackups().Count == 0, "swapping touches no keybinds");
        game.MovementWorks = false;
        Check(!service.SwapMovement().Ok, "a failed swap is reported");
    }

    {
        var (game, _, service) = Setup("modified");
        PresetInfo Info(string name) => service.DescribePresets().Single(p => p.Name == name);
        game.Fill(1);
        service.SavePreset("a", false);
        game.Fill(2);
        service.SavePreset("b", false);
        service.LoadPreset("a");
        Check(Info("a") is { Active: true, Modified: false }, "the loaded preset is marked active");
        game.Fill(3);
        Check(Info("a") is { Active: false, Modified: true } && !Info("b").Modified, "changing binds marks only it as modified");
        service.SavePreset("a", true);
        Check(Info("a") is { Active: true, Modified: false }, "overwriting it makes it active again");
        service.LoadPreset("b");
        game.Fill(3);
        Check(Info("a") is { Active: true } && !Info("b").Modified, "matching another preset moves the marker");
        game.Fill(4);
        Check(Info("a").Modified, "and later changes are counted against that one");
        service.RestoreLatest();
        game.Fill(9);
        service.LoadPreset("a");
        service.RestoreLatest();
        Check(service.DescribePresets().All(p => !p.Modified), "restoring a backup marks nothing as modified");
    }

    {
        var (game, store, service) = Setup("undo");
        game.Fill(1);
        service.SavePreset("a", false);
        game.Fill(2);
        var before = game.Snapshot();
        Check(!service.CanUndoLoad, "nothing to undo before a load");
        service.LoadPreset("a");
        Check(service.CanUndoLoad, "undo is offered after a load");
        service.LoadPreset("a");
        Check(service.CanUndoLoad, "loading the active preset keeps the earlier undo");
        game.IsKeybindWindowOpen = true;
        Check(!service.CanUndoLoad, "undo is hidden while it would be refused");
        game.IsKeybindWindowOpen = false;
        Check(service.UndoLoad().Ok && game.Snapshot() == before, "undo puts the earlier binds back");
        Check(!service.CanUndoLoad && !service.UndoLoad().Ok, "undo is offered once");

        service.LoadPreset("a");
        KeybindApplier.Apply(KeybindApplier.Resolve(store.LoadBackup(store.ListBackups()[0]), game, out _), game);
        Check(!service.CanUndoLoad, "undo is hidden once the earlier binds are already back");
    }
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}

Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} checks FAILED.");
return failures == 0 ? 0 : 1;

internal sealed class FakeGame : IGameKeybinds
{
    private readonly byte[][] binds = Enumerable.Range(0, 679).Select(_ => new byte[11]).ToArray();

    public int Shift { get; set; }
    public int Saves { get; private set; }
    public bool SaveWorks { get; set; } = true;
    public int ThrowOnceAtId { get; set; } = -1;

    public string? Unavailable => null;
    public bool IsKeybindWindowOpen { get; set; }
    public ulong CharacterId => 42;
    public string GameVersion { get; set; } = "test";
    public string? KeybindFilePath { get; set; }
    public int Count => binds.Length;

    public MovementType? Movement { get; set; } = MovementType.Standard;
    public bool MovementWorks { get; set; } = true;

    public bool TrySetMovement(MovementType type)
    {
        if (MovementWorks) Movement = type;
        return MovementWorks;
    }

    public string? NameOf(int id) => id >= Shift ? $"ACTION_{id - Shift}" : $"NEW_{id}";

    public byte[] Read(int id) => (byte[])binds[id].Clone();

    public void Write(int id, byte[] data)
    {
        if (id == ThrowOnceAtId)
        {
            ThrowOnceAtId = -1;
            throw new InvalidOperationException("simulated failure");
        }

        binds[id] = (byte[])data.Clone();
        // Same side effect as the game's override.
        if (id == 0x14C) binds[0x0C] = (byte[])data.Clone();
        if (id == 0x14D) binds[0x0D] = (byte[])data.Clone();
    }

    /// <summary>How many checks fail before the file shows as written; -1 for never.</summary>
    public int WriteDelay { get; set; }

    public bool TrySave(out Func<bool>? written, out string detail)
    {
        var checks = 0;
        var delay = WriteDelay;
        written = SaveWorks ? () => delay >= 0 && checks++ >= delay : null;
        detail = SaveWorks ? string.Empty : "simulated";
        if (SaveWorks) Saves++;
        return SaveWorks;
    }

    public void Fill(int seed)
    {
        var random = new Random(seed);
        foreach (var bind in binds) random.NextBytes(bind);
    }

    public string Snapshot() => string.Concat(binds.Select(Convert.ToHexString));
}

sealed class FakeHud : IGameHud
{
    private readonly byte[][] slots = Enumerable.Range(0, Hud.Slots).Select(_ => new byte[Hud.SlotSize]).ToArray();

    public int Saves { get; private set; }
    public int Reloads { get; private set; }
    public bool DropNextWrite { get; set; }
    public bool ThrowOnReload { get; set; }
    public string? Unavailable { get; set; }
    public bool IsEditorOpen { get; set; }
    public string? FilePath { get; set; }
    public int CurrentSlot { get; private set; }

    public void Fill(int slot, byte value) => Array.Fill(slots[slot], value);

    public string Snapshot() => string.Concat(slots.Select(Convert.ToHexString));

    public byte[] ReadSlot(int slot) => (byte[])slots[slot].Clone();

    public void WriteSlot(int slot, byte[] data)
    {
        if (DropNextWrite) DropNextWrite = false;
        else slots[slot] = (byte[])data.Clone();
    }

    public void Reload()
    {
        if (ThrowOnReload) throw new InvalidOperationException("The HUD reload failed.");
        Reloads++;
    }

    public void SwitchTo(int slot) => CurrentSlot = slot;

    public bool TrySave(out Func<bool>? written, out string detail)
    {
        Saves++;
        written = null;
        detail = string.Empty;
        return true;
    }
}
