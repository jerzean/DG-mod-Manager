using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using DumpsterGangManager;
partial class Tests
{
    static string temp;
    static int assertions;
    static void Assert(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
    static void Throws(Action action, string message) { bool threw = false; try { action(); } catch { threw = true; } Assert(threw, message); }
    static void Put(string file, string text) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text); }
    static string Zip(params string[] entries)
    {
        string file = Path.Combine(temp, Guid.NewGuid().ToString("N") + ".zip");
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            for (int i = 0; i < entries.Length; i += 2) using (var writer = new StreamWriter(zip.CreateEntry(entries[i]).Open())) writer.Write(entries[i + 1]);
        return file;
    }
    static Manager Game(string name)
    {
        string root = Path.Combine(temp, name);
        Put(Path.Combine(root, Manager.Bin, "RaccoonGame-Win64-Shipping.exe"), "fake executable for filesystem tests only");
        return new Manager(root);
    }
    static void Import(Manager m, string zip) { using (var p = m.PrepareImport(zip)) m.Apply(p); }
    static Mod Mod(Manager m, string name) { return m.Scan().Single(x => x.Name == name); }
    static void BuildChecks()
    {
        var game = Game("steamapps/common/Dumpster Gang");
        string path = Path.Combine(temp, "steamapps/appmanifest_2870790.acf");
        string manifest = "\"AppState\"\n{\n\t\"appid\" \"2870790\"\n\t\"installdir\" \"Dumpster Gang\"\n\t\"buildid\" \"27175098\"\n\t\"TargetBuildID\" \"987654\"\n}";
        Assert(game.BuildLabel().Contains("unknown"), "no guessed build");
        Put(path, manifest);
        Assert(game.BuildLabel().Contains("1.0.1"), "installed build takes precedence over update target");
        Put(path, manifest.Replace("27175098", "27465015"));
        Assert(game.BuildLabel().Contains("1.0.2.1") && game.BuildLabel().Contains("27465015"), "current networking-hotfix build recognized");
        Assert(Game("steamapps/common/Copy").BuildLabel().Contains("unknown"), "exclude copies");
        Put(path, manifest.Replace("2870790", "1234"));
        Assert(game.BuildLabel().Contains("unknown"), "unrelated manifest");
        Put(path, manifest.Replace("27175098", "28000000"));
        Assert(game.BuildLabel().Contains("untested"), "new build visible");
        Throws(game.UpdateSixPlayers, "update is not a fresh install");
        string target = game.Safe(Manager.Mods + "DumpsterGangSixPlayers/Scripts/main.lua");
        Put(target, "my custom player count");
        Throws(game.UpdateSixPlayers, "reject customized code");
        Assert(File.ReadAllText(target) == "my custom player count", "preserve edits");
        File.Copy("resources/SixPlayers.lua", target, true);
        Assert(game.SixPlayersState() == Manager.SixPlayersVersion, "bundled script matches expected release");
        Throws(game.UpdateSixPlayers, "no repeated update");
    }
    static void UpgradeChecks(Manager game)
    {
        const string name = "DumpsterGangSixPlayers";
        const string script = Manager.Mods + name + "/Scripts/main.lua";
        string list = Manager.Hash(game.Safe(Manager.Mods + "mods.txt"));
        string before = Manager.Hash(game.Safe(script));
        Assert(game.SixPlayersState() == Manager.OriginalSix, "original script detected");
        game.UpdateSixPlayers();
        Assert(game.SixPlayersState() == Manager.SixPlayersVersion && Mod(game, name).Enabled, "upgrade enabled script");
        Assert(Manager.Hash(game.Safe(Manager.Mods + "mods.txt")) == list, "load order unchanged");
        Assert(File.ReadAllText(game.Safe(Manager.Bin + "ue4ss/UE4SS-settings.ini")) == "; existing settings\n", "loader settings unchanged");
        Assert(Manager.Hash(game.Safe(script)) == Manager.Hash("resources/SixPlayers.lua"), "embedded script matches source");
        game.Undo();
        Assert(Manager.Hash(game.Safe(script)) == before, "undo restores original bytes");
        string original = File.ReadAllText(game.Safe(script));
        string custom = original.Replace("local MAX_PLAYERS = 6", "local MAX_PLAYERS = 8");
        Put(game.Safe(script), custom);
        int limit;
        game.SixPlayersState(out limit);
        Assert(limit == 8, "recognize a limit-only customization");
        Throws(game.UpdateSixPlayers, "stale confirmation blocked");
        game.UpdateSixPlayers(8, true);
        Assert(game.SixPlayersState() == Manager.SixPlayersVersion + " (8 slots)" && File.ReadAllText(game.Safe(script)).Contains("local MAX_PLAYERS = 8"), "preserved custom eight");
        game.Undo();
        Assert(File.ReadAllText(game.Safe(script)) == custom, "restore custom eight");
        game.UpdateSixPlayers(8, false);
        Assert(game.SixPlayersState() == Manager.SixPlayersVersion, "explicit reset to six");
        game.Undo();
        Put(game.Safe(script), custom + "-- additional edits");
        Throws(delegate { game.UpdateSixPlayers(8, true); }, "unrelated edits refused");
        Put(game.Safe(script), original);
        game.Toggle(Mod(game, name));
        game.UpdateSixPlayers();
        Assert(game.SixPlayersState() == Manager.SixPlayersVersion && Mod(game, name).Stored && !File.Exists(game.Safe(script)), "upgrade while disabled");
        game.Undo();
        Assert(Manager.Hash(game.Safe(Manager.Disabled + script)) == before, "undo disabled upgrade");
        Put(game.Safe(script), "another copy");
        Throws(game.UpdateSixPlayers, "duplicate scripts blocked");
        Assert(Manager.Hash(game.Safe(Manager.Disabled + script)) == before, "duplicate did not change original");
    }
    static void PreviousReleaseChecks()
    {
        const string name = "DumpsterGangSixPlayers";
        const string script = Manager.Mods + name + "/Scripts/main.lua";
        foreach (string version in new[] { "0.1.0", "0.2.0" })
        {
            var game = Game("previous-" + version);
            string original = File.ReadAllText(Path.Combine("tests", "fixtures", "SixPlayers-v" + version + ".lua"));
            Put(game.Safe(script), original);
            Put(game.Safe(Manager.Mods + "mods.txt"), "; keep this order\nOther : 1\n" + name + " : 1\n");
            int limit;
            Assert(game.SixPlayersState(out limit).StartsWith(version) && limit == 6, "known previous release offers upgrade: " + version);
            string orderHash = Manager.Hash(game.Safe(Manager.Mods + "mods.txt"));
            game.UpdateSixPlayers();
            Assert(game.SixPlayersState(out limit) == Manager.SixPlayersVersion && limit == 0, "current release needs no repeat update: " + version);
            Assert(Manager.Hash(game.Safe(Manager.Mods + "mods.txt")) == orderHash, "previous-release upgrade preserves load order: " + version);
            game.Undo();
            Assert(File.ReadAllText(game.Safe(script)) == original, "previous-release undo restores bytes: " + version);

            string edited = original.Replace("local MAX_PLAYERS = 6", "local MAX_PLAYERS = 10");
            Put(game.Safe(script), edited);
            game.SixPlayersState(out limit);
            Assert(limit == 10, "previous-release custom capacity recognized: " + version);
            game.UpdateSixPlayers(10, true);
            Assert(game.SixPlayersState() == Manager.SixPlayersVersion + " (10 slots)", "previous-release capacity preserved: " + version);
            game.Undo();
            Assert(File.ReadAllText(game.Safe(script)) == edited, "custom capacity undo: " + version);
            Put(game.Safe(script), edited + "\n-- unrelated edit\n");
            Throws(delegate { game.UpdateSixPlayers(10, true); }, "previous-release edits protected: " + version);

            Put(game.Safe(script), original);
            game.Toggle(Mod(game, name));
            game.UpdateSixPlayers();
            Assert(Mod(game, name).Stored && !File.Exists(game.Safe(script)), "previous-release disabled state preserved: " + version);
            Assert(game.SixPlayersState() == Manager.SixPlayersVersion, "disabled previous release upgraded: " + version);
            game.Undo();
            Assert(File.ReadAllText(game.Safe(Manager.Disabled + script)) == original, "disabled previous-release undo: " + version);
        }
    }
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--hold") { File.WriteAllText(args[1], "ready"); Thread.Sleep(30000); return 0; }
        temp = Path.GetFullPath(Path.Combine("tests", "runtime", Guid.NewGuid().ToString("N").Substring(0, 8))); Directory.CreateDirectory(temp);
        try
        {
            PreviousReleaseChecks();
            var m = Game("basic");
            Put(m.Safe(Manager.Mods + "mods.txt"), "; user comment\r\nOther : 1\r\nTest : 0\r\nTest : 1\r\nKeybinds : 1\r\n");
            string original = File.ReadAllText(m.Safe(Manager.Mods + "mods.txt"));
            string zip = Zip("wrapper/Test/Scripts/main.lua", "return 1", "wrapper/Test/config.ini", "custom", "README.md", "readme");
            Import(m, zip);
            Assert(Mod(m, "Test").Enabled, "import enabled");
            string list = File.ReadAllText(m.Safe(Manager.Mods + "mods.txt"));
            Assert(list.Contains("; user comment") && list.Contains("Other : 1"), "preserve unrelated entries");
            Assert(list.IndexOf("Test : 1") < list.IndexOf("Keybinds : 1"), "Keybinds remains last");
            Assert(list.Split(new[] { "Test :" }, StringSplitOptions.None).Length == 2, "deduplicate changed entry");
            m.Toggle(Mod(m, "Test"));
            Assert(!Mod(m, "Test").Enabled && Mod(m, "Test").Stored, "disable physically stores mod");
            Assert(!File.Exists(m.Safe(Manager.Mods + "Test/Scripts/main.lua")), "disabled Lua is outside loader");
            Throws(delegate { Import(m, zip); }, "cannot update disabled mod");
            m.Toggle(Mod(m, "Test"));
            Assert(Mod(m, "Test").Enabled && File.ReadAllText(m.Safe(Manager.Mods + "Test/config.ini")) == "custom", "enable restores config");
            m.Remove(Mod(m, "Test")); Assert(m.Scan().Count == 0, "remove");
            m.Undo(); Assert(Mod(m, "Test").Enabled, "undo remove");
            m.Undo(); Assert(m.Scan().Count == 0, "undo is reversible");
            Import(m, zip);
            Put(m.Safe(Manager.Mods + "Test/config.ini"), "user edit");
            Throws(delegate { m.Undo(); }, "undo preserves later edits");

            var rollback = Game("rollback");
            Put(rollback.Safe(Manager.Mods + "mods.txt"), original);
            rollback.TestFault = delegate(int index) { if (index == 2) throw new IOException("Simulated write failure"); };
            Throws(delegate { Import(rollback, zip); }, "simulated failure");
            Assert(!File.Exists(rollback.Safe(Manager.Mods + "Test/Scripts/main.lua")), "rollback removes added files");
            Assert(File.ReadAllText(rollback.Safe(Manager.Mods + "mods.txt")) == original, "rollback restores exact list");
            Assert(!File.Exists(rollback.Safe(Manager.Data + "pending.txt")), "rollback clears journal");
            rollback.TestFault = null;
            Import(rollback, zip);
            string last = File.ReadAllText(rollback.Safe(Manager.Data + "last.txt"));
            Put(rollback.Safe(Manager.Data + "pending.txt"), last);
            Assert(rollback.Recover(), "recover interrupted commit");
            Assert(File.ReadAllText(rollback.Safe(Manager.Mods + "mods.txt")) == original, "recovery restores previous list");

            var paks = Game("paks");
            string pakZip = Zip("Fancy.pak", "pak", "Fancy.utoc", "utoc", "Fancy.ucas", "ucas");
            Import(paks, pakZip); Assert(Mod(paks, "Fancy").Files.Count == 3, "IoStore grouping");
            paks.Toggle(Mod(paks, "Fancy")); Assert(!Mod(paks, "Fancy").Enabled, "disable all PAK companions");
            Assert(!File.Exists(paks.Safe(Manager.Paks + "~mods/Fancy.utoc")), "disabled utoc not mounted");
            Throws(delegate { Import(paks, pakZip); }, "disabled PAK collision");
            paks.Toggle(Mod(paks, "Fancy")); Assert(Mod(paks, "Fancy").Files.Count == 3, "restore all PAK companions");
            paks.Remove(Mod(paks, "Fancy")); paks.Undo(); Assert(Mod(paks, "Fancy").Enabled, "PAK uninstall reversible");
            Import(paks, Zip("Root/RaccoonGame/Content/Paks/LogicMods/Logic.pak", "logic")); Assert(Mod(paks, "Logic").Kind == "Blueprint", "Blueprint folder retained");
            Throws(delegate { Import(paks, Zip("Lonely.utoc", "missing ucas")); }, "missing IoStore companion");
            Throws(delegate { Import(paks, Zip("RaccoonGame/Content/Paks/Base.pak", "base")); }, "base-game path rejected");
            Throws(delegate { Import(paks, Zip("global.pak", "base")); }, "base-game name rejected");
            Throws(delegate { Import(paks, Zip("one/Dup.pak", "a", "two/Dup.pak", "b")); }, "flattening conflict rejected");

            foreach (string bad in new[] { "../escape.txt", "/absolute", "C:/drive", "Mod/file:ads", "Mod/CON.lua", "Mod/trailing. /file", "Mod/../bad" })
                Throws(delegate { Import(m, Zip(bad, "bad", "Good/Scripts/main.lua", "good")); }, "reject unsafe path " + bad);
            Throws(delegate { Import(m, Zip("Same/Scripts/main.lua", "a", "same/scripts/MAIN.lua", "b")); }, "case insensitive duplicate");
            Throws(delegate { Import(m, Zip("root/Same/Scripts/main.lua", "a", "other/Same/Scripts/main.lua", "b")); }, "duplicate mod identity");
            Throws(delegate { Import(m, Zip("readme.txt", "nothing")); }, "unsupported zip rejected");
            string linked = Zip("Linked/Scripts/main.lua", "x");
            using (var z = ZipFile.Open(linked, ZipArchiveMode.Update)) z.Entries[0].ExternalAttributes = unchecked((int)0xA1FF0000);
            Throws(delegate { Import(m, linked); }, "archive symlink rejected");

            var api = Game("api");
            Import(api, Zip(Manager.Mods + "shared/DumpsterGangAPI/DumpsterGangAPI.lua", "return {}", "examples/Hello/Scripts/main.lua", "example"));
            Assert(api.Scan().Count == 0, "API examples not installed");
            Assert(File.Exists(api.Safe(Manager.Mods + "shared/DumpsterGangAPI/DumpsterGangAPI.lua")), "shared API installed");
            Import(api, Zip("Native/dlls/main.dll", "dll", "Native/config.json", "{}")); Assert(Mod(api, "Native").Enabled, "C++ mod recognized");
            Put(api.Safe(Manager.Bin + "ue4ss/UE4SS-settings.ini"), "[Overrides]\nModsFolderPath = ../other\n");
            Throws(delegate { api.Scan(); }, "custom mod directories rejected");
            Put(api.Safe(Manager.Bin + "ue4ss/UE4SS-settings.ini"), "[Overrides]\nModsFolderPath =\n");
            Put(api.Safe(Manager.Mods + "mods.json"), "{}");
            Throws(delegate { api.Scan(); }, "custom mods.json rejected");

            var loader = Game("loader");
            string payload = Path.GetFullPath("resources/loader.zip");
            loader.InstallLoader(payload); Assert(loader.HasLoader, "bundled loader install");
            Assert(File.Exists(loader.Safe(Manager.Mods + "shared/DumpsterGangAPI/DumpsterGangAPI.lua")), "loader includes API");
            Throws(delegate { loader.InstallLoader(payload); }, "existing loader kept");
            loader.Undo(); Assert(!loader.HasLoader, "loader installation undo");
            Put(loader.Safe(Manager.Bin + "dwmapi.dll"), "some other DLL");
            Throws(delegate { loader.InstallLoader(payload); }, "unknown proxy not overwritten");
            Assert(File.ReadAllText(loader.Safe(Manager.Bin + "dwmapi.dll")) == "some other DLL", "proxy preserved");

            var existing = Game("existing");
            Put(existing.Safe(Manager.Mods + "Manual/Scripts/main.lua"), "manual");
            Assert(!Mod(existing, "Manual").Enabled, "detect existing inactive mod");
            existing.Toggle(Mod(existing, "Manual")); Assert(Mod(existing, "Manual").Enabled, "activate existing inactive mod");

            BuildChecks();
            string newSix = Path.GetFullPath("../dumpster-gang-six-players/DumpsterGang-SixPlayers-v" + Manager.SixPlayersVersion + ".zip");
            if (File.Exists(newSix))
            {
                var fresh = Game("new-six");
                Import(fresh, newSix);
                Assert(fresh.SixPlayersState() == Manager.SixPlayersVersion && Mod(fresh, "DumpsterGangSixPlayers").Enabled, "current Six Players ZIP imports");
                Assert(!fresh.HasLoader, "no loader installed by import");
                Import(fresh, Zip("LobbyMod/Scripts/main.lua", "RegisterHook('/Script/AdvancedSessions.AdvancedSessionsLibrary:MakeLiteralSessionPropertyString', handler)"));
                Assert(Has(fresh.CheckCompatibility(), "shared-hook"), "new advertisement hook overlap detected");
            }
            string oldSix = Path.GetFullPath("../dumpster-gang-six-players/DumpsterGang-SixPlayers-v0.1.0.zip");
            if (File.Exists(oldSix))
            {
                var compatibility = Game("compatibility");
                Put(compatibility.Safe(Manager.Bin + "dwmapi.dll"), "existing loader proxy");
                Put(compatibility.Safe(Manager.Bin + "ue4ss/UE4SS-settings.ini"), "; existing settings\n");
                Import(compatibility, oldSix);
                Assert(Mod(compatibility, "DumpsterGangSixPlayers").Enabled, "real Six Players ZIP imported");
                Assert(File.ReadAllText(compatibility.Safe(Manager.Bin + "dwmapi.dll")) == "existing loader proxy", "ZIP loader ignored");
                Assert(File.ReadAllText(compatibility.Safe(Manager.Bin + "ue4ss/UE4SS-settings.ini")) == "; existing settings\n", "ZIP settings ignored");
                compatibility.Toggle(Mod(compatibility, "DumpsterGangSixPlayers"));
                compatibility.Toggle(Mod(compatibility, "DumpsterGangSixPlayers"));
                Assert(Mod(compatibility, "DumpsterGangSixPlayers").Enabled, "real Six Players toggle round trip");
                UpgradeChecks(compatibility);
            }
            string apiRelease = Path.GetFullPath("../dumpster-gang-mod-api/dist/DumpsterGang-ModAPI-v0.1.0.zip");
            if (File.Exists(apiRelease))
            {
                var compatibility = Game("api-release"); Import(compatibility, apiRelease);
                Assert(compatibility.Scan().Count == 0, "real API ZIP does not enable examples");
                Assert(File.Exists(compatibility.Safe(Manager.Mods + "shared/DumpsterGangAPI/DumpsterGangAPI.lua")), "real API ZIP installed");
            }
            CompatibilityChecks();
            string heldExe = Path.Combine(temp, "RaccoonGame.exe"), ready = Path.Combine(temp, "running.txt");
            File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, heldExe);
            using (var process = Process.Start(new ProcessStartInfo(heldExe, "--hold \"" + ready + "\"") { UseShellExecute = false, CreateNoWindow = true }))
            {
                try
                {
                    for (int i = 0; i < 100 && !File.Exists(ready) && !process.HasExited; i++) Thread.Sleep(20);
                    Assert(File.Exists(ready), "running-game fixture started");
                    string before = Manager.Hash(existing.Safe(Manager.Mods + "Manual/Scripts/main.lua"));
                    Throws(delegate { existing.Remove(Mod(existing, "Manual")); }, "running game blocks writes");
                    Assert(Manager.Hash(existing.Safe(Manager.Mods + "Manual/Scripts/main.lua")) == before, "running-game rejection preserves files");
                }
                finally { if (!process.HasExited) process.Kill(); process.WaitForExit(); }
            }
            Console.WriteLine("PASS: " + assertions + " behavioral checks"); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Console.Error.WriteLine("Test files kept at " + temp); return 1; }
    }
}
