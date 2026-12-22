using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DumpsterGangManager
{
    public sealed partial class Manager
    {
        const string SixFile = Mods + "DumpsterGangSixPlayers/Scripts/main.lua";
        const string OriginalHash = "dce82f8e9b22e2e6411358b17290bb4673997a9b89e16ed29781e303441e678c";
        const string PreviousHash = "c901b801255122211f6dcde5b3ca4834bfaec6182c539bc53fafa075920febb4";
        const string CurrentHash = "771658f4e2ba1735302d6403007f6a0eca3a35e308afc7d06a4da9eb5b81e4fe";
        public const string OriginalSix = "0.1.0 (update available)";
        public const string SixPlayersVersion = "0.2.1";
        public const string SupportedGame = "1.0.2.1 (Steam 27465015)";

        static string SteamField(string acf, string key)
        {
            return Regex.Match(acf, "(?im)^\\s*\"" + key + "\"\\s+\"([^\"\\r\\n]+)\"").Groups[1].Value;
        }

        public string BuildLabel()
        {
            const string unknown = "Game build unknown";
            try
            {
                var common = Directory.GetParent(Root);
                if (common == null || common.Parent == null || !common.Name.Equals("common", StringComparison.OrdinalIgnoreCase))
                    return unknown;
                var manifest = new FileInfo(Path.Combine(common.Parent.FullName, "appmanifest_2870790.acf"));
                if (!manifest.Exists || manifest.Length > 1048576) return unknown;
                string acf = File.ReadAllText(manifest.FullName);
                if (SteamField(acf, "appid") != "2870790" ||
                    !SteamField(acf, "installdir").Equals(Path.GetFileName(Root), StringComparison.OrdinalIgnoreCase))
                    return unknown;
                string id = SteamField(acf, "buildid");
                if (id == "27465015") return "Game 1.0.2.1  /  Steam 27465015";
                if (id == "27175098") return "Game 1.0.1  /  Steam 27175098";
                if (id == "27058657") return "Game 1.0.0  /  Steam 27058657";
                return Regex.IsMatch(id, "^[0-9]{1,12}$") ? "Steam " + id + " (untested)" : unknown;
            }
            catch (IOException) { return unknown; }
            catch (UnauthorizedAccessException) { return unknown; }
        }

        string SixPath()
        {
            bool live = File.Exists(Safe(SixFile)), stored = File.Exists(Safe(Disabled + SixFile));
            if (live && stored) return null;
            return stored ? Disabled + SixFile : SixFile;
        }

        // Latin-1 round trips every byte. Normalize only the decimal constant,
        // then require an exact SHA-256 match for everything else.
        static readonly Encoding Bytes = Encoding.GetEncoding(28591);
        static readonly Regex Capacity = new Regex(@"(?m)^local MAX_PLAYERS = ([1-9][0-9]{0,2})\r?$");
        static string SetLimit(string text, int limit)
        {
            var number = Capacity.Match(text).Groups[1];
            if (!number.Success) throw new IOException("Missing player limit.");
            return text.Remove(number.Index, number.Length).Insert(number.Index, limit.ToString());
        }

        public string SixPlayersState(out int upgradeFrom)
        {
            upgradeFrom = 0;
            string path = SixPath();
            if (path == null) return "Duplicate copies";
            var file = new FileInfo(Safe(path));
            if (!file.Exists) return "Not installed";
            const string unknown = "Custom or unknown version";
            if (file.Length > 65536) return unknown;
            string text = Bytes.GetString(File.ReadAllBytes(file.FullName));
            int limit;
            if (!Int32.TryParse(Capacity.Match(text).Groups[1].Value, out limit)) return unknown;
            string hash;
            using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(Bytes.GetBytes(SetLimit(text, 6)))).Replace("-", "").ToLowerInvariant();
            if (hash == OriginalHash)
            {
                upgradeFrom = limit;
                return limit == 6 ? OriginalSix : "0.1.0 (" + limit + " slots, update available)";
            }
            if (hash == PreviousHash)
            {
                upgradeFrom = limit;
                return limit == 6 ? "0.2.0 (update available)" : "0.2.0 (" + limit + " slots, update available)";
            }
            if (hash == CurrentHash) return limit == 6 ? SixPlayersVersion : SixPlayersVersion + " (" + limit + " slots)";
            return unknown;
        }
        public string SixPlayersState() { int unused; return SixPlayersState(out unused); }
        public void UpdateSixPlayers() { UpdateSixPlayers(6, true); }
        public void UpdateSixPlayers(int expectedLimit, bool preserve)
        {
            CheckStopped();
            CheckLayout();
            Recover();
            using (var plan = NewPlan("Update Six Players to " + SixPlayersVersion))
            {
                string file = Path.Combine(plan.Stage, "main.lua");
                using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("SixPlayers.lua"))
                using (var output = File.Create(file))
                {
                    if (input == null) throw new IOException("Missing Six Players update.");
                    input.CopyTo(output);
                }
                if (Hash(file) != CurrentHash) throw new IOException("Six Players update failed verification.");
                int limit;
                SixPlayersState(out limit);
                string path = SixPath();
                if (path == null || limit == 0 || limit != expectedLimit)
                    throw new InvalidOperationException("Update requires one Six Players 0.1.0 or 0.2.0 script with only the player limit edited. Refresh the mod list.");
                if (preserve && limit != 6)
                    File.WriteAllBytes(file, Bytes.GetBytes(SetLimit(Bytes.GetString(File.ReadAllBytes(file)), limit)));
                plan.Files[path] = file;
                Apply(plan);
            }
        }
    }
}
