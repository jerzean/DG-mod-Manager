using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace DumpsterGangManager
{
    public sealed class Mod
    {
        public string Name, Kind, Relative;
        public bool Enabled, Stored;
        public List<string> Files = new List<string>();
    }
    public sealed class Journal
    {
        public string Description { get; set; }
        public Dictionary<string, string> Before { get; set; }
        public Dictionary<string, string> After { get; set; }
    }
    public sealed class ImportPlan : IDisposable
    {
        public string Stage, Description;
        public Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<string> Names = new List<string>();
        public List<string> LuaNames = new List<string>();
        public int Ignored;
        public void Dispose() { if (Stage != null && Directory.Exists(Stage)) Directory.Delete(Stage, true); }
    }
    public sealed partial class Manager
    {
        static Manager()
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        }
        public const string Bin = "RaccoonGame/Binaries/Win64/";
        public const string Mods = Bin + "ue4ss/Mods/";
        public const string Paks = "RaccoonGame/Content/Paks/";
        public const string Data = ".dgmm/";
        public const string Disabled = Data + "disabled/";
        public readonly string Root;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16777216 };
        public Action<int> TestFault;
        public Manager(string root)
        {
            Root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            if (!File.Exists(Path.Combine(Root, Bin.Replace('/', Path.DirectorySeparatorChar), "RaccoonGame-Win64-Shipping.exe")))
                throw new InvalidOperationException("Select the Dumpster Gang installation folder containing RaccoonGame.exe and the RaccoonGame folder.");
            Safe(Data + "state.json");
        }
        public static string ValidateRelative(string relative)
        {
            relative = relative.Replace('\\', '/');
            if (String.IsNullOrWhiteSpace(relative) || relative.StartsWith("/") || relative.IndexOf(':') >= 0)
                throw new InvalidDataException("Unsafe archive path: " + relative);
            foreach (string part in relative.Split('/'))
                if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])($|\.)", RegexOptions.IgnoreCase))
                    throw new InvalidDataException("Unsafe archive path: " + relative);
            return relative;
        }
        public string Safe(string relative)
        {
            string full = Path.GetFullPath(Path.Combine(Root, ValidateRelative(relative).Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Path leaves the game folder.");
            for (string p = full; p != null; p = Path.GetDirectoryName(p))
            {
                if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked files and folders are not supported: " + p);
            }
            return full;
        }
        public static string Hash(string path)
        {
            if (!File.Exists(path)) return null;
            using (var s = File.OpenRead(path)) using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
        static void Write(string path, string contents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            File.WriteAllText(temp, contents, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        public static void CheckStopped()
        {
            foreach (var process in Process.GetProcesses())
                using (process)
                    if (process.ProcessName.Equals("RaccoonGame", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.Equals("RaccoonGame-Win64-Shipping", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Close Dumpster Gang before changing mods.");
        }
        public List<string> Tree(string relative)
        {
            var result = new List<string>();
            string path = Safe(relative.TrimEnd('/'));
            if (!Directory.Exists(path)) return result;
            foreach (string file in Directory.GetFiles(path))
            {
                string rel = file.Substring(Root.Length + 1).Replace('\\', '/'); Safe(rel); result.Add(rel);
            }
            foreach (string dir in Directory.GetDirectories(path)) result.AddRange(Tree(dir.Substring(Root.Length + 1).Replace('\\', '/')));
            return result;
        }
        public bool HasLoader { get { return File.Exists(Safe(Bin + "dwmapi.dll")) && File.Exists(Safe(Bin + "ue4ss/UE4SS.dll")); } }
        public void CheckLayout()
        {
            string ini = Safe(Bin + "ue4ss/UE4SS-settings.ini");
            if (File.Exists(ini))
                foreach (string line in File.ReadAllLines(ini))
                    if (Regex.IsMatch(line, @"^\s*[+\-]?(ModsFolderPath|ModsFolderPaths|ControllingModsTxt)\s*=\s*[^;\s]", RegexOptions.IgnoreCase))
                        throw new InvalidOperationException("This UE4SS setup uses custom mod folders or a custom controlling list. This version manages the standard ue4ss/Mods folder only.");
            if (File.Exists(Safe(Mods + "mods.json"))) throw new InvalidOperationException("Found a custom mods.json. This version manages standard UE4SS mods.txt installations only.");
        }
        public List<Mod> Scan()
        {
            CheckLayout();
            var result = new List<Mod>();
            foreach (string prefix in new[] { "", Disabled })
            {
                string folder = Safe(prefix + Mods.TrimEnd('/'));
                if (Directory.Exists(folder))
                    foreach (string dir in Directory.GetDirectories(folder).OrderBy(x => x))
                    {
                        string name = Path.GetFileName(dir);
                        if (name.Equals("shared", StringComparison.OrdinalIgnoreCase)) continue;
                        string rel = Mods + name;
                        Safe(prefix + rel);
                        if (!File.Exists(Safe(prefix + rel + "/Scripts/main.lua")) && !File.Exists(Safe(prefix + rel + "/dlls/main.dll"))) continue;
                        result.Add(new Mod { Name = name, Relative = rel, Kind = "UE4SS", Stored = prefix != "", Enabled = prefix == "" && LuaEnabled(name), Files = Tree(prefix + rel) });
                    }
                foreach (string area in new[] { "~mods", "LogicMods" })
                {
                    var allFiles = Tree(prefix + Paks + area);
                    var groups = allFiles.Where(IsPak).GroupBy(PakStem, StringComparer.OrdinalIgnoreCase);
                    foreach (var group in groups)
                        result.Add(new Mod { Name = Path.GetFileName(group.Key), Kind = area == "LogicMods" ? "Blueprint" : "PAK", Relative = group.Key.Substring(prefix.Length), Enabled = prefix == "", Stored = prefix != "", Files = group.Concat(allFiles.Where(x => x.Equals(group.Key + ".dgmm.json", StringComparison.OrdinalIgnoreCase))).ToList() });
                }
            }
            return result.OrderBy(x => x.Kind).ThenBy(x => x.Name).ToList();
        }
        bool LuaEnabled(string name)
        {
            if (File.Exists(Safe(Mods + name + "/enabled.txt"))) return true;
            string path = Safe(Mods + "mods.txt");
            if (!File.Exists(path)) return false;
            return File.ReadAllLines(path).Any(x => Regex.IsMatch(x, "^\\s*" + Regex.Escape(name) + @"\s*:\s*1\s*(;.*)?$", RegexOptions.IgnoreCase));
        }
        string LoadList(IEnumerable<string> names, bool enabled)
        {
            var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            string path = Safe(Mods + "mods.txt");
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            lines.RemoveAll(x => { var m = Regex.Match(x, @"^\s*([^;:]+?)\s*:\s*[01]\s*(;.*)?$"); return m.Success && wanted.Contains(m.Groups[1].Value.Trim()); });
            int index = lines.FindIndex(x => Regex.IsMatch(x, @"^\s*Keybinds\s*:", RegexOptions.IgnoreCase));
            if (index < 0) index = lines.Count;
            lines.InsertRange(index, wanted.OrderBy(x => x).Select(x => x + " : " + (enabled ? "1" : "0")));
            return String.Join(Environment.NewLine, lines) + Environment.NewLine;
        }
        static bool IsPak(string path) { return new[] { ".pak", ".utoc", ".ucas" }.Contains(Path.GetExtension(path).ToLowerInvariant()); }
        static bool IsPakManifest(string path) { return path.EndsWith(".dgmm.json", StringComparison.OrdinalIgnoreCase); }
        static string PakStem(string path) { return IsPakManifest(path) ? path.Substring(0, path.Length - ".dgmm.json".Length) : path.Substring(0, path.LastIndexOf('.')); }
        static string StageText(ImportPlan plan, string text)
        {
            string path = Path.Combine(plan.Stage, Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, text, new UTF8Encoding(false)); return path;
        }
        static ImportPlan NewPlan(string description)
        {
            string stage = Path.Combine(Path.GetTempPath(), "DumpsterGangManager", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage); return new ImportPlan { Stage = stage, Description = description };
        }
        public ImportPlan PrepareImport(string archive)
        {
            CheckLayout();
            var plan = NewPlan("Import " + Path.GetFileName(archive));
            try
            {
                using (var zip = ZipFile.OpenRead(archive))
                {
                    if (zip.Entries.Count > 20000) throw new InvalidDataException("ZIP has too many entries (maximum 20,000).");
                    long total = 0;
                    var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in zip.Entries)
                    {
                        string name = entry.FullName.Replace('\\', '/');
                        ValidateRelative(name.TrimEnd('/'));
                        if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new InvalidDataException("ZIP links are unsupported.");
                        if (name.EndsWith("/")) continue;
                        total = checked(total + entry.Length);
                        if (total > 2147483648L || entry.Length > 1073741824L) throw new InvalidDataException("ZIP exceeds the limit: 2 GB expanded, 1 GB per file.");
                        if (entries.ContainsKey(name)) throw new InvalidDataException("Duplicate ZIP path: " + name);
                        entries.Add(name, entry);
                    }
                    // Prefer an explicit game/Mods tree; examples in documentation are not installed.
                    string modRoot = null;
                    foreach (string marker in new[] { Mods, "ue4ss/Mods/", "Mods/" })
                    {
                        var roots = entries.Keys.Select(n => FindRoot(n, marker)).Where(n => n != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        if (roots.Count > 1) throw new InvalidDataException("ZIP contains multiple mod layouts. Repack only the intended mods.");
                        if (roots.Count == 1) { modRoot = roots[0]; break; }
                    }
                    var luaRoots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string name in entries.Keys)
                    {
                        foreach (string suffix in new[] { "/Scripts/main.lua", "/dlls/main.dll" })
                        {
                            if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                            string root = name.Substring(0, name.Length - suffix.Length);
                            if (modRoot != null && !root.StartsWith(modRoot, StringComparison.OrdinalIgnoreCase)) continue;
                            string modName = root.Substring(root.LastIndexOf('/') + 1);
                            if (modRoot != null && !root.Equals(modRoot + modName, StringComparison.OrdinalIgnoreCase)) continue;
                            if (modName.Equals("shared", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid mod name: shared");
                            if (luaRoots.Values.Contains(modName, StringComparer.OrdinalIgnoreCase) && !luaRoots.ContainsKey(root)) throw new InvalidDataException("Ambiguous mod folders: " + modName);
                            luaRoots[root] = modName;
                        }
                    }
                    foreach (var entry in entries)
                    {
                        string dest = null;
                        foreach (var lua in luaRoots)
                            if (entry.Key.StartsWith(lua.Key + "/", StringComparison.OrdinalIgnoreCase))
                            { dest = Mods + lua.Value + entry.Key.Substring(lua.Key.Length); break; }
                        if (dest == null && modRoot != null && entry.Key.StartsWith(modRoot + "shared/", StringComparison.OrdinalIgnoreCase))
                            dest = Mods + entry.Key.Substring(modRoot.Length);
                        if (dest == null && (IsPak(entry.Key) || IsPakManifest(entry.Key)))
                        {
                            // A PAK embedded inside a Lua mod was already handled above.
                            string area = FindRoot(entry.Key, "LogicMods/");
                            if (area != null) dest = Paks + "LogicMods/" + entry.Key.Substring(area.Length);
                            else
                            {
                                area = FindRoot(entry.Key, "~mods/");
                                if (area != null) dest = Paks + "~mods/" + entry.Key.Substring(area.Length);
                                else if (FindRoot(entry.Key, "Content/Paks/") != null)
                                    throw new InvalidDataException("PAK files directly in Content/Paks are not accepted. Package replacements inside ~mods or LogicMods.");
                                else dest = Paks + "~mods/" + Path.GetFileName(entry.Key);
                            }
                            if (Path.GetFileNameWithoutExtension(dest).Equals("global", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(dest).StartsWith("RaccoonGame-Windows", StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Base-game archives cannot be installed as mods.");
                        }
                        if (dest == null) { plan.Ignored++; continue; }
                        Safe(dest);
                        if (plan.Files.ContainsKey(dest)) throw new InvalidDataException("Multiple ZIP files map to " + dest);
                        string staged = Path.Combine(plan.Stage, Guid.NewGuid().ToString("N"));
                        using (var source = entry.Value.Open()) using (var output = File.Create(staged))
                        {
                            var buffer = new byte[81920]; int read; long copied = 0;
                            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                            { copied += read; if (copied > entry.Value.Length) throw new InvalidDataException("Invalid ZIP length."); output.Write(buffer, 0, read); }
                            if (copied != entry.Value.Length) throw new InvalidDataException("Incomplete ZIP entry.");
                        }
                        plan.Files.Add(dest, staged);
                    }
                    if (plan.Files.Count == 0) throw new InvalidDataException("No supported mods found. Use a ZIP containing ModName/Scripts/main.lua, ModName/dlls/main.dll, shared libraries under Mods/shared, or PAK files.");
                    plan.LuaNames.AddRange(luaRoots.Values.Distinct(StringComparer.OrdinalIgnoreCase));
                    plan.Names.AddRange(plan.LuaNames);
                    plan.Names.AddRange(plan.Files.Keys.Where(x => x.StartsWith(Paks)).Select(x => Path.GetFileName(PakStem(x))).Distinct(StringComparer.OrdinalIgnoreCase));
                    if (plan.Files.Keys.Any(x => x.StartsWith(Mods + "shared/", StringComparison.OrdinalIgnoreCase))) plan.Names.Add("Shared Lua libraries");
                    foreach (string name in plan.LuaNames)
                        if (Tree(Disabled + Mods + name).Count > 0) throw new InvalidOperationException("Enable or remove " + name + " before updating it.");
                    foreach (string dest in plan.Files.Keys)
                        if (File.Exists(Safe(Disabled + dest))) throw new InvalidOperationException("A disabled copy already exists. Enable or remove it before updating.");
                    if (plan.LuaNames.Count > 0)
                    {
                        plan.Files[Mods + "mods.txt"] = StageText(plan, LoadList(plan.LuaNames, true));
                        foreach (string name in plan.LuaNames) plan.Files[Mods + name + "/enabled.txt"] = StageText(plan, "");
                    }
                    // IoStore containers must travel together; .pak alone is valid.
                    foreach (string dest in plan.Files.Keys.Where(x => x.StartsWith(Paks) && IsPakManifest(x)))
                        if (!plan.Files.Keys.Any(x => IsPak(x) && PakStem(x).Equals(PakStem(dest), StringComparison.OrdinalIgnoreCase)))
                            throw new InvalidDataException("PAK metadata needs a matching PAK or IoStore container in the ZIP: " + Path.GetFileName(dest));
                    foreach (string dest in plan.Files.Keys.Where(x => x.StartsWith(Paks) && (x.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".ucas", StringComparison.OrdinalIgnoreCase))))
                    {
                        string companion = Path.ChangeExtension(dest, dest.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) ? ".ucas" : ".utoc").Replace('\\', '/');
                        if (!plan.Files.ContainsKey(companion)) throw new InvalidDataException("ZIP is missing the IoStore companion for " + Path.GetFileName(dest));
                    }
                }
                return plan;
            }
            catch { plan.Dispose(); throw; }
        }
        static string FindRoot(string name, string marker)
        {
            int index = name.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index >= 0 && (index == 0 || name[index - 1] == '/')) return name.Substring(0, index + marker.Length);
            return null;
        }
        public void Apply(ImportPlan plan)
        {
            CheckStopped(); CheckLayout();
            Recover();
            // Freeze sources before changing any destination (moves can reference other changed files).
            foreach (string key in plan.Files.Keys.ToList())
                if (plan.Files[key] != null)
                {
                    string frozen = Path.Combine(plan.Stage, Guid.NewGuid().ToString("N"));
                    File.Copy(plan.Files[key], frozen); plan.Files[key] = frozen;
                }
            string id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string backup = Data + "backups/" + id + "/";
            var journal = new Journal { Description = plan.Description, Before = new Dictionary<string, string>(), After = new Dictionary<string, string>() };
            foreach (var change in plan.Files)
            {
                string target = Safe(change.Key);
                if (Directory.Exists(target)) throw new IOException("A folder conflicts with " + change.Key);
                if (File.Exists(target))
                {
                    string copy = backup + "files/" + journal.Before.Count.ToString("D6");
                    Directory.CreateDirectory(Path.GetDirectoryName(Safe(copy))); File.Copy(target, Safe(copy));
                    journal.Before[change.Key] = copy;
                }
                else journal.Before[change.Key] = null;
                journal.After[change.Key] = change.Value == null ? null : Hash(change.Value);
            }
            Write(Safe(backup + "journal.json"), Json.Serialize(journal));
            Write(Safe(Data + "pending.txt"), backup);
            try
            {
                int count = 0;
                foreach (var change in plan.Files)
                {
                    string target = Safe(change.Key);
                    if (change.Value == null) { if (File.Exists(target)) File.Delete(target); }
                    else { Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Copy(change.Value, target, true); }
                    if (TestFault != null) TestFault(++count);
                }
                Write(Safe(Data + "last.txt"), backup);
                File.Delete(Safe(Data + "pending.txt"));
            }
            catch
            {
                Restore(journal);
                File.Delete(Safe(Data + "pending.txt"));
                throw;
            }
        }
        void Restore(Journal journal)
        {
            foreach (var before in journal.Before.Reverse())
            {
                string target = Safe(before.Key);
                if (before.Value == null) { if (File.Exists(target)) File.Delete(target); }
                else { Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Copy(Safe(before.Value), target, true); }
            }
        }
        Journal ReadJournal(string backup)
        {
            ValidateRelative(backup.TrimEnd('/'));
            if (!backup.StartsWith(Data + "backups/", StringComparison.Ordinal) || !backup.EndsWith("/")) throw new InvalidDataException("Invalid backup record.");
            var journal = Json.Deserialize<Journal>(File.ReadAllText(Safe(backup + "journal.json")));
            if (journal == null || journal.Before == null || journal.After == null) throw new InvalidDataException("Incomplete backup record.");
            foreach (var before in journal.Before)
            {
                if (!before.Key.StartsWith(Bin, StringComparison.OrdinalIgnoreCase) && !before.Key.StartsWith(Paks, StringComparison.OrdinalIgnoreCase) && !before.Key.StartsWith(Disabled, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid backup destination.");
                Safe(before.Key);
                if (before.Value != null && (!before.Value.StartsWith(backup + "files/", StringComparison.Ordinal) || !File.Exists(Safe(before.Value)))) throw new IOException("Backup file is missing.");
            }
            return journal;
        }
        public bool Recover()
        {
            string pending = Safe(Data + "pending.txt");
            if (!File.Exists(pending)) return false;
            CheckStopped();
            Restore(ReadJournal(File.ReadAllText(pending)));
            File.Delete(pending); return true;
        }
        public string LastAction()
        {
            string path = Safe(Data + "last.txt");
            return File.Exists(path) ? ReadJournal(File.ReadAllText(path)).Description : null;
        }
        public void Undo()
        {
            CheckStopped(); CheckLayout(); Recover();
            string path = Safe(Data + "last.txt");
            if (!File.Exists(path)) throw new InvalidOperationException("There is no operation to undo.");
            Journal journal = ReadJournal(File.ReadAllText(path));
            foreach (var after in journal.After)
                if (Hash(Safe(after.Key)) != after.Value) throw new InvalidOperationException("Files changed since the last operation. Undo stopped to preserve your changes: " + after.Key);
            using (var plan = NewPlan("Undo: " + journal.Description))
            {
                foreach (var before in journal.Before) plan.Files[before.Key] = before.Value == null ? null : Safe(before.Value);
                Apply(plan);
            }
        }
        public void Toggle(Mod mod)
        {
            CheckLayout();
            using (var plan = NewPlan((mod.Enabled ? "Disable " : "Enable ") + mod.Name))
            {
                if (mod.Enabled || mod.Stored)
                    foreach (string file in mod.Files)
                    {
                        string dest = mod.Stored ? file.Substring(Disabled.Length) : Disabled + file;
                        if (File.Exists(Safe(dest))) throw new IOException("Both active and disabled files exist: " + dest);
                        plan.Files[dest] = Safe(file); plan.Files[file] = null;
                    }
                if (mod.Kind == "UE4SS")
                {
                    plan.Files[Mods + "mods.txt"] = StageText(plan, LoadList(new[] { mod.Name }, !mod.Enabled));
                    if (!mod.Enabled) plan.Files[Mods + mod.Name + "/enabled.txt"] = StageText(plan, "");
                }
                Apply(plan);
            }
        }
        public void Remove(Mod mod)
        {
            using (var plan = NewPlan("Remove " + mod.Name))
            {
                foreach (string file in mod.Files) plan.Files[file] = null;
                if (mod.Kind == "UE4SS") plan.Files[Mods + "mods.txt"] = StageText(plan, LoadList(new[] { mod.Name }, false));
                Apply(plan);
            }
        }
        public void InstallLoader(string payload)
        {
            CheckLayout();
            if (HasLoader) throw new InvalidOperationException("UE4SS is already installed. Existing loader files and settings were kept.");
            if (File.Exists(Safe(Bin + "dwmapi.dll")) || File.Exists(Safe(Bin + "ue4ss/UE4SS.dll")))
                throw new InvalidOperationException("An existing or incomplete loader is present. Resolve it before installing; the manager will not replace a different DLL.");
            using (var plan = NewPlan("Install UE4SS 4.0.0 and Dumpster Gang API"))
            using (var zip = ZipFile.OpenRead(payload))
            {
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith("/")) continue;
                    ValidateRelative(name);
                    if (!name.StartsWith(Bin, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid loader payload.");
                    if (File.Exists(Safe(name))) continue;
                    string dest = Path.Combine(plan.Stage, Guid.NewGuid().ToString("N")); entry.ExtractToFile(dest); plan.Files[name] = dest;
                }
                plan.Files[Mods + "mods.txt"] = StageText(plan, LoadList(new[] { "BPModLoaderMod", "BPML_GenericFunctions" }, true));
                Apply(plan);
            }
        }
    }
}
