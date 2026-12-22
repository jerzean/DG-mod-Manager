using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace DumpsterGangManager
{
    public sealed class CompatibilityFinding
    {
        public string Level, Code, Summary, Detail;
        public string[] ModIds;
    }
    public sealed class CompatibilityReport
    {
        public readonly List<CompatibilityFinding> Findings = new List<CompatibilityFinding>();
        public int ActiveMods;
        public const string Limits = "This is a static check, not a guarantee of compatibility. Shared hooks and hotkeys can be intentional. Dynamic Lua behavior, compiled DLL behavior and internal PAK/IoStore assets are not inspected. Asset overlap checks use author declarations only. No mods are executed by this scan.";
        public int Conflicts { get { return Findings.Count(x => x.Level == "Conflict"); } }
        public int Warnings { get { return Findings.Count(x => x.Level == "Warning"); } }
        public bool NeedsReview { get { return Conflicts + Warnings > 0; } }
        public void Add(string level, string code, string summary, string detail, params string[] ids)
        {
            if (Findings.Count < 400) Findings.Add(new CompatibilityFinding { Level = level, Code = code, Summary = summary, Detail = detail, ModIds = ids });
            else if (!Findings.Any(x => x.Code == "truncated")) Findings.Add(new CompatibilityFinding { Level = "Warning", Code = "truncated", Summary = "Report limit reached", Detail = "Only the first 400 findings are shown. Disable some mods and check again.", ModIds = new string[0] });
        }
        public string Status(Mod mod)
        {
            if (!mod.Enabled) return "Not active";
            string id = Manager.ModId(mod);
            var findings = Findings.Where(x => x.ModIds.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
            if (findings.Any(x => x.Level == "Conflict")) return "Conflict";
            if (findings.Any(x => x.Level == "Warning")) return "Warning";
            return findings.Any(x => x.Level == "Unknown") ? "Limited scan" : "No flags*";
        }
        public string Format()
        {
            var text = new StringBuilder();
            text.AppendLine(ActiveMods + " active mods checked. " + Conflicts + " conflicts; " + Warnings + " warnings.");
            text.AppendLine(Limits); text.AppendLine();
            if (!NeedsReview) text.AppendLine("No known conflicts or supported overlaps were detected. Untested combinations may still conflict.\r\n");
            foreach (var finding in Findings.OrderBy(x => x.Level == "Conflict" ? 0 : x.Level == "Warning" ? 1 : 2))
            {
                text.AppendLine("[" + finding.Level.ToUpperInvariant() + "] " + finding.Summary);
                text.AppendLine(finding.Detail); text.AppendLine();
            }
            return text.ToString();
        }
    }
    public sealed class CompatibilityManifest
    {
        public int schemaVersion { get; set; }
        public string[] conflictsWith { get; set; }
        public string[] exclusiveGroups { get; set; }
        public string[] assets { get; set; }
    }
    sealed class ModProbe
    {
        public Mod Mod;
        public string Id;
        public bool Active;
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Hooks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Conflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Assets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool PlayerLimit, KnownPlayerLimit;
    }
    public sealed partial class Manager
    {
        public static string ModId(Mod mod)
        {
            return mod.Kind == "UE4SS" ? "lua:" + mod.Name : "pak:" + mod.Relative.Substring(Paks.Length);
        }
        static Mod OwnerOf(string file)
        {
            if (file.StartsWith(Mods, StringComparison.OrdinalIgnoreCase))
            {
                string rest = file.Substring(Mods.Length); int slash = rest.IndexOf('/');
                if (slash <= 0 || rest.StartsWith("shared/", StringComparison.OrdinalIgnoreCase)) return null;
                string name = rest.Substring(0, slash);
                return new Mod { Name = name, Relative = Mods + name, Kind = "UE4SS", Enabled = true };
            }
            if (file.StartsWith(Paks + "~mods/", StringComparison.OrdinalIgnoreCase) || file.StartsWith(Paks + "LogicMods/", StringComparison.OrdinalIgnoreCase))
                return new Mod { Name = Path.GetFileName(PakStem(file)), Relative = PakStem(file), Kind = file.StartsWith(Paks + "LogicMods/", StringComparison.OrdinalIgnoreCase) ? "Blueprint" : "PAK", Enabled = true };
            return null;
        }
        public CompatibilityReport CheckCompatibility(ImportPlan incoming = null, Mod enabling = null)
        {
            var report = new CompatibilityReport();
            var probes = new Dictionary<string, ModProbe>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in Scan())
            {
                string id = ModId(mod);
                if (probes.ContainsKey(id))
                {
                    report.Add("Warning", "duplicate-install", "Active and stored copies: " + mod.Name, "Both an installed and a disabled copy were found. Resolve the duplicate files before enabling or updating this mod.", id);
                    continue;
                }
                var probe = new ModProbe { Id = id, Mod = mod, Active = mod.Enabled || (enabling != null && mod.Relative.Equals(enabling.Relative, StringComparison.OrdinalIgnoreCase)) };
                foreach (string file in mod.Files) probe.Files[mod.Stored ? file.Substring(Disabled.Length) : file] = Safe(file);
                probes[id] = probe;
            }
            if (incoming != null)
                foreach (var change in incoming.Files)
                {
                    Mod owner = OwnerOf(change.Key);
                    if (owner != null)
                    {
                        string id = ModId(owner); ModProbe probe;
                        if (!probes.TryGetValue(id, out probe)) probes[id] = probe = new ModProbe { Id = id, Mod = owner };
                        probe.Active = true;
                        if (change.Value == null) probe.Files.Remove(change.Key); else probe.Files[change.Key] = change.Value;
                    }
                    if (change.Value != null && !change.Key.Equals(Mods + "mods.txt", StringComparison.OrdinalIgnoreCase) && !change.Key.EndsWith("/enabled.txt", StringComparison.OrdinalIgnoreCase) && File.Exists(Safe(change.Key)) && Hash(Safe(change.Key)) != Hash(change.Value))
                    {
                        report.Add("Warning", "overwrite", "Existing file will be replaced", change.Key + "\r\nThis may be a normal update or a collision with another package. A backup will be saved; review before continuing.", owner == null ? "shared" : ModId(owner));
                    }
                }
            var active = probes.Values.Where(x => x.Active).ToList(); report.ActiveMods = active.Count;
            long budget = 64L * 1024 * 1024;
            foreach (var probe in active) Inspect(probe, report, ref budget);
            for (int i = 0; i < active.Count; i++)
                for (int j = i + 1; j < active.Count; j++) Compare(active[i], active[j], report);
            return report;
        }
        static bool Declares(ModProbe a, ModProbe b) { return a.Conflicts.Contains(b.Id); }
        static void Compare(ModProbe a, ModProbe b, CompatibilityReport report)
        {
            string pair = a.Mod.Name + " + " + b.Mod.Name;
            if (Declares(a, b) || Declares(b, a)) report.Add("Conflict", "declared-conflict", "Author-declared incompatibility: " + pair, "A dgmm.json manifest declares these mods incompatible. Disable one, or consult the authors before using both.", a.Id, b.Id);
            foreach (string group in a.Groups.Intersect(b.Groups, StringComparer.OrdinalIgnoreCase))
                report.Add("Conflict", "exclusive-group", "Exclusive mod group: " + pair, "Both manifests claim exclusive group '" + group + "'. Use only one enabled mod from this group.", a.Id, b.Id);
            if (a.PlayerLimit && b.PlayerLimit)
                report.Add(a.KnownPlayerLimit && b.KnownPlayerLimit ? "Conflict" : "Warning", "player-limit", "Multiple player-limit mods: " + pair, "Both mods are known player-limit mods or contain a setPlayerLimit call. They may overwrite each other's lobby settings. Enable only one player-limit mod.", a.Id, b.Id);
            foreach (string hook in a.Hooks.Keys.Intersect(b.Hooks.Keys, StringComparer.OrdinalIgnoreCase))
                report.Add("Warning", "shared-hook", "Shared Lua hook: " + pair, hook + "\r\n" + a.Hooks[hook] + "\r\n" + b.Hooks[hook] + "\r\nBoth register callbacks for this function. This is a potential interaction, not proof of incompatibility.", a.Id, b.Id);
            foreach (string key in a.Keys.Keys.Intersect(b.Keys.Keys, StringComparer.OrdinalIgnoreCase))
                report.Add("Warning", "shared-key", "Shared hotkey: " + pair, key + "\r\n" + a.Keys[key] + "\r\n" + b.Keys[key] + "\r\nBoth callbacks may run on the same key combination.", a.Id, b.Id);
            foreach (string asset in a.Assets.Intersect(b.Assets, StringComparer.OrdinalIgnoreCase))
                report.Add("Warning", "shared-asset", "Declared asset overlap: " + pair, asset + "\r\nBoth author manifests list this asset. Load order may determine the winner. The container contents have not been independently inspected.", a.Id, b.Id);
        }
        static void Inspect(ModProbe probe, CompatibilityReport report, ref long budget)
        {
            probe.KnownPlayerLimit = probe.Mod.Kind == "UE4SS" && (probe.Mod.Name.Equals("DumpsterGangSixPlayers", StringComparison.OrdinalIgnoreCase) || probe.Mod.Name.Equals("DGSixPlayersExample", StringComparison.OrdinalIgnoreCase));
            probe.PlayerLimit = probe.KnownPlayerLimit;
            string manifestName = probe.Mod.Kind == "UE4SS" ? probe.Mod.Relative + "/dgmm.json" : probe.Mod.Relative + ".dgmm.json";
            string manifest;
            if (probe.Files.TryGetValue(manifestName, out manifest))
            {
                try
                {
                    if (new FileInfo(manifest).Length > 65536) throw new InvalidDataException("Manifest exceeds 64 KB.");
                    var data = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 16 }.Deserialize<CompatibilityManifest>(File.ReadAllText(manifest));
                    if (data == null || data.schemaVersion != 1) throw new InvalidDataException("Expected schemaVersion 1.");
                    string[] conflicts = ValidateItems(data.conflictsWith), groups = ValidateItems(data.exclusiveGroups), assets = ValidateItems(data.assets);
                    if (conflicts.Any(x => !x.StartsWith("lua:", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("pak:", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException("conflictsWith entries must use lua: or pak: identifiers.");
                    assets = assets.Select(NormalizeAsset).ToArray();
                    foreach (string value in conflicts) probe.Conflicts.Add(value);
                    foreach (string value in groups) probe.Groups.Add(value);
                    foreach (string value in assets) probe.Assets.Add(value);
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)) throw;
                    report.Add("Warning", "invalid-manifest", "Unreadable compatibility metadata: " + probe.Mod.Name, manifestName + "\r\n" + ex.Message + "\r\nThese declarations could not be fully checked.", probe.Id);
                }
            }
            if (probe.Mod.Kind != "UE4SS" || probe.Files.Keys.Any(x => x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                report.Add("Unknown", "binary-unknown", "Binary contents not inspected: " + probe.Mod.Name, probe.Mod.Kind == "UE4SS" ? "Compiled DLL behavior cannot be inferred by this scan." : "Internal PAK/IoStore assets and Blueprint logic are not inspected. Different archive names can still replace the same asset. Optional author asset declarations are compared when present.", probe.Id);
            long modBudget = 16L * 1024 * 1024; bool limited = false;
            foreach (var file in probe.Files.Where(x => x.Key.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)))
            {
                long size = new FileInfo(file.Value).Length;
                if (size > 2 * 1024 * 1024 || size > modBudget || size > budget) { limited = true; continue; }
                budget -= size; modBudget -= size;
                bool dynamicCalls = false;
                ScanLua(File.ReadAllText(file.Value), file.Key, probe, ref dynamicCalls);
                limited |= dynamicCalls;
            }
            if (limited) report.Add("Unknown", "lua-limited", "Some Lua code could not be checked: " + probe.Mod.Name, "Some hook/hotkey arguments are dynamic, or a source scan limit was reached (2 MB/file, 16 MB/mod, 64 MB total). Runtime behavior is not evaluated.", probe.Id);
        }
        static string[] ValidateItems(string[] values)
        {
            if (values == null) return new string[0];
            if (values.Length > 256 || values.Any(x => String.IsNullOrWhiteSpace(x) || x.Length > 512 || x.Any(Char.IsControl))) throw new InvalidDataException("Lists allow at most 256 nonempty strings, 512 characters each, without control characters.");
            return values.Select(x => x.Trim()).ToArray();
        }
        static string NormalizeAsset(string value)
        {
            value = value.Trim().Replace('\\', '/');
            if (!value.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase) || value.Split('/').Any(x => x == ".." || x == ".")) throw new InvalidDataException("Assets must be canonical /Game/... package paths.");
            foreach (string extension in new[] { ".uasset", ".uexp", ".ubulk", ".umap" })
                if (value.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return value.Substring(0, value.Length - extension.Length);
            return value;
        }
        sealed class LuaToken
        {
            public string Value; public bool String;
            public LuaToken(string value, bool isString = false) { Value = value; String = isString; }
        }
        // Lightweight lexical pass: strings are values, not executable source; comments are discarded.
        // It deliberately does not execute Lua, follow require(), or evaluate expressions.
        static List<LuaToken> Tokens(string code)
        {
            var tokens = new List<LuaToken>(); int i = 0;
            while (i < code.Length)
            {
                if (Char.IsWhiteSpace(code[i])) { i++; continue; }
                bool comment = i + 1 < code.Length && code[i] == '-' && code[i + 1] == '-';
                if (comment) i += 2;
                int equal = i + 1;
                if (i < code.Length && code[i] == '[')
                {
                    while (equal < code.Length && code[equal] == '=') equal++;
                    if (equal < code.Length && code[equal] == '[')
                    {
                        string close = "]" + new string('=', equal - i - 1) + "]";
                        int end = code.IndexOf(close, equal + 1, StringComparison.Ordinal);
                        if (end < 0) { if (!comment) tokens.Add(new LuaToken(code.Substring(equal + 1), true)); break; }
                        if (!comment) tokens.Add(new LuaToken(code.Substring(equal + 1, end - equal - 1).TrimStart('\r', '\n'), true));
                        i = end + close.Length; continue;
                    }
                }
                if (comment) { while (i < code.Length && code[i] != '\n') i++; continue; }
                if (code[i] == '\'' || code[i] == '"')
                {
                    char quote = code[i++]; var value = new StringBuilder();
                    while (i < code.Length && code[i] != quote)
                    {
                        char c = code[i++];
                        if (c == '\\' && i < code.Length) { c = code[i++]; if (c == 'n') c = '\n'; else if (c == 'r') c = '\r'; else if (c == 't') c = '\t'; }
                        value.Append(c);
                    }
                    if (i < code.Length) i++;
                    tokens.Add(new LuaToken(value.ToString(), true)); continue;
                }
                if (Char.IsLetterOrDigit(code[i]) || code[i] == '_')
                {
                    int start = i++; while (i < code.Length && (Char.IsLetterOrDigit(code[i]) || code[i] == '_')) i++;
                    tokens.Add(new LuaToken(code.Substring(start, i - start))); continue;
                }
                tokens.Add(new LuaToken(code[i++].ToString()));
            }
            return tokens;
        }
        static void ScanLua(string code, string source, ModProbe probe, ref bool dynamicCalls)
        {
            var t = Tokens(code);
            for (int i = 0; i + 2 < t.Count; i++)
            {
                if (t[i].String || t[i + 1].Value != "(" || (i > 0 && t[i - 1].Value == "function")) continue;
                if (i >= 3 && (t[i - 1].Value == ":" || t[i - 1].Value == ".") && t[i - 3].Value == "function") continue;
                string name = t[i].Value;
                if (name == "setPlayerLimit" && i > 0 && (t[i - 1].Value == ":" || t[i - 1].Value == ".")) probe.PlayerLimit = true;
                if (name == "RegisterHook" || name == "installHook" || (name == "hook" && i > 0 && t[i - 1].Value == ":"))
                {
                    if (i + 3 < t.Count && t[i + 2].String && t[i + 3].Value == ",")
                    {
                        string path = t[i + 2].Value.Trim(); int slash = path.IndexOf('/');
                        if (slash >= 0) path = path.Substring(slash);
                        if (path.StartsWith("/", StringComparison.Ordinal) && path.Contains(":")) probe.Hooks[path] = source;
                        else dynamicCalls = true;
                    }
                    else dynamicCalls = true;
                }
                if (name == "RegisterKeyBind")
                {
                    if (i + 6 >= t.Count || t[i + 2].String || t[i + 2].Value != "Key" || t[i + 3].Value != "." || t[i + 4].String || t[i + 5].Value != ",") { dynamicCalls = true; continue; }
                    string key = t[i + 4].Value; int p = i + 6; var modifiers = new List<string>(); bool valid = true;
                    if (t[p].Value == "{")
                    {
                        p++;
                        while (p < t.Count && t[p].Value != "}")
                        {
                            if (p + 2 >= t.Count || t[p].String || t[p].Value != "ModifierKey" || t[p + 1].Value != "." || t[p + 2].String) { valid = false; break; }
                            modifiers.Add(t[p + 2].Value); p += 3;
                            if (p < t.Count && t[p].Value == ",") p++;
                            else if (p < t.Count && t[p].Value != "}") { valid = false; break; }
                        }
                        if (p + 1 >= t.Count || t[p].Value != "}" || t[p + 1].Value != ",") valid = false;
                    }
                    else if (t[p].Value != "function") { valid = false; }
                    if (valid) probe.Keys[String.Join("+", modifiers.Distinct().OrderBy(x => x).Concat(new[] { key }))] = source;
                    else dynamicCalls = true;
                }
            }
        }
    }
}
