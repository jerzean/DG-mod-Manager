using System;
using System.IO;
using System.Linq;
using DumpsterGangManager;

partial class Tests
{
    static bool Has(CompatibilityReport report, string code) { return report.Findings.Any(x => x.Code == code); }
    static void CompatibilityChecks()
    {
        const string hook = "RegisterHook('/Script/Engine.PlayerController:ClientRestart', function() end)\n";
        const string key = "RegisterKeyBind(Key.F8, {ModifierKey.CONTROL, ModifierKey.ALT}, function() end)\n";
        var m = Game("conflicts");
        Import(m, Zip("First/Scripts/main.lua", hook + key));
        Assert(!m.CheckCompatibility().NeedsReview, "single mod has no self conflict");
        string other = Zip("Second/Scripts/main.lua", "RegisterHook(\"Function /script/engine.playercontroller:clientrestart\", function() end)\nRegisterKeyBind(Key.F8, {ModifierKey.ALT, ModifierKey.CONTROL}, function() end)");
        using (var p = m.PrepareImport(other))
        {
            var preview = m.CheckCompatibility(p);
            Assert(Has(preview, "shared-hook"), "preview detects shared hook case and type prefix");
            Assert(Has(preview, "shared-key"), "modifier ordering normalized");
            Assert(preview.ActiveMods == 2, "preview includes incoming mod");
            Assert(!File.Exists(m.Safe(Manager.Mods + "Second/Scripts/main.lua")), "compatibility preview never installs files");
        }
        Import(m, other);
        Assert(m.CheckCompatibility().Status(Mod(m, "Second")) == "Warning", "row status shows warning");
        Assert(m.CheckCompatibility().Conflicts == 0, "shared hook is warning not proven incompatibility");
        m.Toggle(Mod(m, "Second"));
        Assert(!Has(m.CheckCompatibility(), "shared-hook"), "disabled mod excluded");
        Assert(Has(m.CheckCompatibility(null, Mod(m, "Second")), "shared-hook"), "enable preview includes stored code");
        Assert(Mod(m, "Second").Stored, "enable preview leaves mod disabled");

        var lexer = Game("lexer");
        Import(lexer, Zip("One/Scripts/main.lua", hook + "RegisterKeyBind(Key.F8, function() end)"));
        Import(lexer, Zip("Two/Scripts/main.lua", "-- " + hook + "\n--[=[\n" + hook + "\n]=]\nlocal text = [==[" + hook + "]==]\nlocal quoted = \"RegisterHook('/Script/Engine.PlayerController:ClientRestart', function() end)\"\nRegisterKeyBind(Key.F8, {ModifierKey.CONTROL}, function() end)\nfunction thing:setPlayerLimit(value) end\n"));
        Assert(!Has(lexer.CheckCompatibility(), "shared-hook"), "comments and quoted code ignored");
        Assert(!Has(lexer.CheckCompatibility(), "shared-key"), "plain key differs from modified key");
        Import(lexer, Zip("Three/Scripts/main.lua", "RegisterHook([=[/Script/Engine.PlayerController:ClientRestart]=], function() end)"));
        Assert(Has(lexer.CheckCompatibility(), "shared-hook"), "long literal hook path parsed");
        var dynamic = Game("dynamic");
        Import(dynamic, Zip("One/Scripts/main.lua", hook));
        Import(dynamic, Zip("Two/Scripts/main.lua", "RegisterHook('/Script/Engine.PlayerController:ClientRestart' .. suffix, callback)\nRegisterKeyBind(Key.F8, modifiers, callback)"));
        Assert(!Has(dynamic.CheckCompatibility(), "shared-hook"), "concatenated hook does not match literal prefix");
        Assert(Has(dynamic.CheckCompatibility(), "lua-limited"), "dynamic arguments marked unknown");

        var limits = Game("player-limits");
        Import(limits, Zip("DumpsterGangSixPlayers/Scripts/main.lua", "return 1", "DGSixPlayersExample/Scripts/main.lua", "mod:setPlayerLimit(6)"));
        Assert(limits.CheckCompatibility().Findings.Any(x => x.Code == "player-limit" && x.Level == "Conflict"), "known player-limit pair flagged");
        Assert(limits.CheckCompatibility().Status(Mod(limits, "DumpsterGangSixPlayers")) == "Conflict", "known conflict row status");
        limits.Toggle(Mod(limits, "DGSixPlayersExample"));
        Assert(!Has(limits.CheckCompatibility(), "player-limit"), "disable resolves player-limit conflict");
        Import(limits, Zip("CustomLimit/Scripts/main.lua", "mod:setPlayerLimit(8)"));
        Assert(limits.CheckCompatibility().Findings.Any(x => x.Code == "player-limit" && x.Level == "Warning"), "custom player-limit call is heuristic warning");

        var metadata = Game("metadata");
        Import(metadata, Zip("A/Scripts/main.lua", "return 1", "A/dgmm.json", "{\"schemaVersion\":1,\"conflictsWith\":[\"lua:b\"],\"exclusiveGroups\":[\"weather\"]}"));
        Import(metadata, Zip("B/Scripts/main.lua", "return 1", "B/dgmm.json", "{\"schemaVersion\":1,\"exclusiveGroups\":[\"Weather\"]}"));
        Assert(Has(metadata.CheckCompatibility(), "declared-conflict"), "one-sided declaration and case-insensitive identity");
        Assert(Has(metadata.CheckCompatibility(), "exclusive-group"), "exclusive groups compared");
        metadata.Toggle(Mod(metadata, "B")); Assert(!metadata.CheckCompatibility().NeedsReview, "disabled declared conflict excluded");
        Import(metadata, Zip("Broken/Scripts/main.lua", "return 1", "Broken/dgmm.json", "{broken"));
        Assert(Has(metadata.CheckCompatibility(), "invalid-manifest"), "invalid JSON yields warning");
        Import(metadata, Zip("BadSchema/Scripts/main.lua", "return 1", "BadSchema/dgmm.json", "{\"schemaVersion\":2}"));
        Assert(metadata.CheckCompatibility().Findings.Count(x => x.Code == "invalid-manifest") == 2, "unknown schema yields warning");

        var assets = Game("asset-declarations");
        Import(assets, Zip("First.pak", "archive one", "First.dgmm.json", "{\"schemaVersion\":1,\"assets\":[\"/Game/Characters/Raccoon.uasset\"]}"));
        Import(assets, Zip("Root/RaccoonGame/Content/Paks/LogicMods/Second.pak", "archive two", "Root/RaccoonGame/Content/Paks/LogicMods/Second.dgmm.json", "{\"schemaVersion\":1,\"assets\":[\"/game/characters/raccoon\"],\"conflictsWith\":[\"pak:~mods/First\"]}"));
        Assert(Mod(assets, "First").Files.Count == 2, "PAK manifest travels with its container");
        Assert(Has(assets.CheckCompatibility(), "shared-asset"), "declared assets normalized and compared");
        Assert(Has(assets.CheckCompatibility(), "declared-conflict"), "PAK identifier declaration");
        Assert(Has(assets.CheckCompatibility(), "binary-unknown"), "asset declaration does not imply archive inspected");
        assets.Toggle(Mod(assets, "First"));
        Assert(!File.Exists(assets.Safe(Manager.Paks + "~mods/First.dgmm.json")), "PAK disable moves sidecar");
        Assert(!Has(assets.CheckCompatibility(), "shared-asset"), "disabled PAK not compared");
        Assert(Has(assets.CheckCompatibility(null, Mod(assets, "First")), "shared-asset"), "PAK enable preview reads stored sidecar");
        assets.Toggle(Mod(assets, "First"));
        Assert(File.Exists(assets.Safe(Manager.Paks + "~mods/First.dgmm.json")), "PAK enable restores sidecar");
        assets.Remove(Mod(assets, "First")); assets.Undo();
        Assert(Has(assets.CheckCompatibility(), "shared-asset"), "remove and undo restore metadata and warnings");
        Throws(delegate { Import(assets, Zip("Orphan.dgmm.json", "{\"schemaVersion\":1}")); }, "orphan PAK manifest rejected");
        var unknown = Game("unknown");
        Import(unknown, Zip("NoMetadata.pak", "archive", "Native/dlls/main.dll", "binary"));
        Assert(unknown.CheckCompatibility().Findings.Count(x => x.Code == "binary-unknown") == 2, "both native and PAK coverage unknown");
        Assert(unknown.CheckCompatibility().Status(Mod(unknown, "NoMetadata")) == "Limited scan", "unknown PAK never labeled safe");

        var update = Game("overwrites");
        Import(update, Zip("A/Scripts/main.lua", hook));
        string before = Manager.Hash(update.Safe(Manager.Mods + "A/Scripts/main.lua"));
        using (var plan = update.PrepareImport(Zip("A/Scripts/main.lua", "return 2")))
        {
            var report = update.CheckCompatibility(plan);
            Assert(Has(report, "overwrite"), "changed existing file warns");
            Assert(report.ActiveMods == 1, "same-folder update is one mod");
            Assert(!Has(report, "shared-hook"), "update does not conflict with itself");
            Assert(Manager.Hash(update.Safe(Manager.Mods + "A/Scripts/main.lua")) == before, "overwrite preview leaves existing bytes intact");
        }
        using (var plan = update.PrepareImport(Zip("A/Scripts/main.lua", hook))) Assert(!Has(update.CheckCompatibility(plan), "overwrite"), "identical bytes are not a collision");
        Import(update, Zip("B/Scripts/main.lua", hook));
        using (var plan = update.PrepareImport(Zip("A/Scripts/main.lua", "return 1"))) Assert(!Has(update.CheckCompatibility(plan), "shared-hook"), "preview uses replacement code rather than stale hooks");
        Import(update, Zip(Manager.Mods + "shared/MyLibrary/main.lua", "return 1"));
        using (var plan = update.PrepareImport(Zip(Manager.Mods + "shared/MyLibrary/main.lua", "return 2"))) Assert(Has(update.CheckCompatibility(plan), "overwrite"), "shared library replacements warn");
        var large = Game("large-source");
        Put(large.Safe(Manager.Mods + "Huge/Scripts/main.lua"), new string(' ', 2 * 1024 * 1024 + 1));
        Put(large.Safe(Manager.Mods + "Huge/enabled.txt"), "");
        Assert(Has(large.CheckCompatibility(), "lua-limited"), "oversized Lua explicitly marked unscanned");
        Assert(large.CheckCompatibility().Format().Contains("not a guarantee"), "report always explains limitations");
        Assert(!Directory.Exists(large.Safe(Manager.Data.TrimEnd('/'))), "checking existing mods performs no game writes");
    }
}
