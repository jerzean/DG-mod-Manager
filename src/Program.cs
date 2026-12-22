using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Dumpster Gang Mod Manager")]
[assembly: AssemblyDescription("Portable ZIP mod manager for Dumpster Gang")]
[assembly: AssemblyVersion("0.2.2.0")]
[assembly: AssemblyFileVersion("0.2.2.0")]
namespace DumpsterGangManager
{
    static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\DumpsterGangModManager", out created))
            {
                if (!created) { MessageBox.Show("Dumpster Gang Mod Manager is already open."); return; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainWindow(args.Length == 2 && args[0] == "--game" ? args[1] : null));
            }
        }
    }
    public sealed class MainWindow : Form
    {
        readonly Color ink = Color.FromArgb(235, 238, 241), surface = Color.FromArgb(30, 34, 40), amber = Color.FromArgb(246, 184, 75);
        readonly TextBox game = new TextBox();
        readonly ListView list = new ListView();
        readonly Label status = new Label(), loader = new Label(), count = new Label(), details = new Label();
        readonly List<Control> actions = new List<Control>();
        readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DumpsterGangModManager", "game.txt");
        Manager manager;
        CompatibilityReport compatibility = new CompatibilityReport();
        bool busy;
        Button toggle, remove, install, undo, api, upgrade;
        readonly Label buildInfo = new Label();
        public MainWindow(string initial)
        {
            Text = "Dumpster Gang Mod Manager  /  0.2.2"; Size = new Size(1100, 750); MinimumSize = new Size(1040, 690);
            StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 10); BackColor = Color.FromArgb(20, 23, 28); ForeColor = ink;
            Icon = SystemIcons.Application;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 20), ColumnCount = 1, RowCount = 8 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            Controls.Add(layout);
            var header = new Panel { Dock = DockStyle.Fill };
            header.Controls.Add(new Label { Text = "DUMPSTER GANG", Font = new Font("Segoe UI Semibold", 23), ForeColor = amber, AutoSize = true, Location = new Point(0, 0) });
            header.Controls.Add(new Label { Text = "MOD MANAGER   /   0.2.2", Font = new Font("Segoe UI", 9), ForeColor = Color.Silver, AutoSize = true, Location = new Point(3, 43) });
            buildInfo.Location = new Point(315, 6); buildInfo.Size = new Size(395, 52);
            buildInfo.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(buildInfo);
            upgrade = Button("Update Six Players", async delegate { await UpgradeSixPlayers(); }, true);
            upgrade.Location = new Point(720, 11);
            header.Controls.Add(upgrade);
            layout.Controls.Add(header);
            var paths = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Margin = new Padding(0) };
            paths.RowStyles.Add(new RowStyle(SizeType.Absolute, 20)); paths.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            paths.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); paths.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108)); paths.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            paths.Controls.Add(new Label { Text = "GAME FOLDER", AutoSize = true, ForeColor = Color.Silver, Font = new Font("Segoe UI", 9) }, 0, 0);
            game.Dock = DockStyle.Fill; game.BackColor = surface; game.ForeColor = ink; game.ReadOnly = true; game.BorderStyle = BorderStyle.FixedSingle;
            paths.Controls.Add(game, 0, 1);
            var browse = Button("Browse…", delegate { Browse(); }); browse.AutoSize = false; browse.MinimumSize = Size.Empty; browse.Margin = new Padding(6, 0, 0, 0); browse.Padding = Padding.Empty; browse.Dock = DockStyle.Fill; paths.Controls.Add(browse, 1, 1);
            var detect = Button("Find game", delegate { Detect(); }); detect.AutoSize = false; detect.MinimumSize = Size.Empty; detect.Margin = new Padding(6, 0, 0, 0); detect.Padding = Padding.Empty; detect.Dock = DockStyle.Fill; paths.Controls.Add(detect, 2, 1);
            layout.Controls.Add(paths);
            var health = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = surface, ColumnCount = 2, Margin = new Padding(0, 8, 0, 8), Padding = new Padding(12, 8, 12, 4) };
            health.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); health.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            loader.AutoSize = true; count.AutoSize = true; count.TextAlign = ContentAlignment.MiddleRight;
            health.Controls.Add(loader); health.Controls.Add(count); layout.Controls.Add(health);
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
            toolbar.Controls.Add(Button("Import ZIP…", delegate { ChooseZip(); }, true));
            install = Button("Install loader", async delegate { await InstallLoader(); }); toolbar.Controls.Add(install);
            api = Button("Install mod API", async delegate { await InstallApi(); }); toolbar.Controls.Add(api);
            toolbar.Controls.Add(Button("Browse Nexus", delegate { Open("https://www.nexusmods.com/dumpstergang/mods/"); }));
            toolbar.Controls.Add(Button("Refresh", delegate { RefreshMods(); }));
            toolbar.Controls.Add(Button("Check conflicts", async delegate { await ShowCompatibility(); }));
            layout.Controls.Add(toolbar);
            list.Dock = DockStyle.Fill; list.View = View.Details; list.FullRowSelect = true; list.MultiSelect = false; list.HideSelection = false;
            list.BackColor = surface; list.ForeColor = ink; list.BorderStyle = BorderStyle.None; list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.Columns.Add("MOD", 360); list.Columns.Add("TYPE", 105); list.Columns.Add("STATUS", 100); list.Columns.Add("FILES", 65); list.Columns.Add("COMPATIBILITY", 160);
            list.SelectedIndexChanged += delegate { UpdateSelection(); }; list.DoubleClick += async delegate { await ToggleSelected(); };
            list.AllowDrop = true; list.DragEnter += delegate(object sender, DragEventArgs e) { if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            list.DragDrop += async delegate(object sender, DragEventArgs e)
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files.Length != 1 || !files[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { Info("Drop one ZIP archive at a time."); return; }
                await Import(files[0]);
            };
            layout.Controls.Add(list);
            details.Dock = DockStyle.Fill; details.ForeColor = Color.Silver; details.Padding = new Padding(0, 12, 0, 0); details.AutoEllipsis = true; layout.Controls.Add(details);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
            toggle = Button("Enable / Disable", async delegate { await ToggleSelected(); }); footer.Controls.Add(toggle);
            remove = Button("Remove", async delegate { await RemoveSelected(); }); footer.Controls.Add(remove);
            undo = Button("Undo last change", async delegate { await Undo(); }); footer.Controls.Add(undo);
            footer.Controls.Add(Button("Open mods", delegate { if (NeedGame()) OpenFolder(Manager.Mods); }));
            footer.Controls.Add(Button("Launch game", delegate { if (NeedGame()) Launch(); }, true));
            layout.Controls.Add(footer);
            status.Dock = DockStyle.Fill; status.ForeColor = Color.Silver; status.AutoEllipsis = true; status.Text = "Select your game folder to get started."; layout.Controls.Add(status);
            Shown += delegate
            {
                if (initial != null) SetGame(initial);
                else if (File.Exists(config) && Directory.Exists(File.ReadAllText(config).Trim())) SetGame(File.ReadAllText(config).Trim());
                else Detect();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) { e.Cancel = true; Info("Wait for the current operation to finish."); } };
            RefreshMods();
        }
        Button Button(string title, EventHandler handler, bool primary = false)
        {
            var button = new Button { Text = title, AutoSize = true, Height = 36, MinimumSize = new Size(95, 36), Padding = new Padding(10, 0, 10, 0), Margin = new Padding(0, 4, 8, 4), FlatStyle = FlatStyle.Flat, BackColor = primary ? amber : surface, ForeColor = primary ? Color.FromArgb(20, 23, 28) : ink, Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0; button.Click += handler; actions.Add(button); return button;
        }
        void Info(string text) { MessageBox.Show(this, text, "Dumpster Gang Mod Manager", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        bool Confirm(string text) { return MessageBox.Show(this, text, "Review changes", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK; }
        bool NeedGame() { if (manager != null) return true; Info("Choose your Dumpster Gang installation folder first."); return false; }
        void Error(Exception ex) { status.Text = "Stopped: " + ex.Message; MessageBox.Show(this, ex.Message, "Could not complete the operation", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        void SetGame(string root)
        {
            try
            {
                var next = new Manager(root); next.CheckLayout(); bool recovered = next.Recover();
                manager = next; game.Text = next.Root;
                Directory.CreateDirectory(Path.GetDirectoryName(config)); File.WriteAllText(config, next.Root);
                RefreshMods(); status.Text = recovered ? "Recovered an interrupted operation. Your previous files were restored." : "Ready. Import a downloaded ZIP or drop it onto the mod list.";
            }
            catch (Exception ex) { Error(ex); }
        }
        void Browse()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Select the Dumpster Gang folder containing RaccoonGame.exe", ShowNewFolderButton = false })
                if (dialog.ShowDialog(this) == DialogResult.OK) SetGame(dialog.SelectedPath);
        }
        void Detect()
        {
            try
            {
                var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    if (key != null && key.GetValue("SteamPath") is string) libraries.Add((string)key.GetValue("SteamPath"));
                libraries.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
                foreach (string steam in libraries.ToArray())
                {
                    string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf)) foreach (Match match in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\"")) libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
                }
                foreach (string lib in libraries)
                {
                    string manifest = Path.Combine(lib, "steamapps", "appmanifest_2870790.acf");
                    if (!File.Exists(manifest)) continue;
                    var match = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s*\"([^\"]+)\"");
                    if (match.Success) { SetGame(Path.Combine(lib, "steamapps", "common", match.Groups[1].Value)); return; }
                }
                status.Text = "Game not found automatically. Click Browse and select its installation folder.";
            }
            catch (Exception ex) { Error(ex); }
        }
        Mod Selected { get { return list.SelectedItems.Count == 0 ? null : (Mod)list.SelectedItems[0].Tag; } }
        void UpdateSelection()
        {
            Mod mod = Selected; toggle.Enabled = !busy && mod != null; remove.Enabled = !busy && mod != null;
            toggle.Text = mod == null ? "Enable / Disable" : (mod.Enabled ? "Disable" : "Enable");
            details.Text = mod == null ? "* No flags does not guarantee compatibility. Select Check conflicts for details and scan limits." : mod.Relative + "  |  " + compatibility.Status(mod);
        }
        void RefreshMods()
        {
            try
            {
                upgrade.Enabled = false;
                buildInfo.Text = "";
                list.Items.Clear();
                if (manager != null)
                {
                    int previousLimit;
                    var state = manager.SixPlayersState(out previousLimit);
                    buildInfo.Text = manager.BuildLabel() + "\nSix Players  /  " + state;
                    upgrade.Enabled = !busy && previousLimit != 0;
                }
                var mods = manager == null ? new List<Mod>() : manager.Scan();
                compatibility = manager == null ? new CompatibilityReport() : manager.CheckCompatibility();
                foreach (var mod in mods)
                {
                    string check = compatibility.Status(mod);
                    var item = new ListViewItem(new[] { mod.Name, mod.Kind, mod.Enabled ? "Enabled" : "Disabled", mod.Files.Count.ToString(), check });
                    item.Tag = mod; item.ForeColor = !mod.Enabled ? Color.Gray : check == "Conflict" ? Color.FromArgb(255, 135, 130) : check == "Warning" ? amber : ink; list.Items.Add(item);
                }
                loader.Text = manager == null ? "No game selected" : manager.HasLoader ? "UE4SS loader installed" : "UE4SS loader not installed";
                loader.ForeColor = manager != null && manager.HasLoader ? Color.FromArgb(130, 215, 164) : amber;
                count.Text = mods.Count + " mods  /  " + mods.Count(x => x.Enabled) + " enabled  /  " + compatibility.Conflicts + " conflicts, " + compatibility.Warnings + " warnings";
                install.Enabled = !busy && manager != null && !manager.HasLoader; api.Enabled = !busy && manager != null;
                undo.Enabled = !busy && manager != null && manager.LastAction() != null;
                UpdateSelection();
            }
            catch (Exception ex) { Error(ex); }
        }
        async Task Work(string message, Action action)
        {
            if (busy) return;
            busy = true; foreach (var control in actions) control.Enabled = false; list.Enabled = false; status.Text = message; UseWaitCursor = true;
            try { await Task.Run(action); status.Text = "Done. " + message.TrimEnd('.') + ". Changes apply on the next game launch."; }
            catch (Exception ex) { Error(ex); }
            finally { busy = false; UseWaitCursor = false; foreach (var control in actions) control.Enabled = true; list.Enabled = true; RefreshMods(); }
        }
        async void ChooseZip()
        {
            if (!NeedGame()) return;
            using (var dialog = new OpenFileDialog { Filter = "Mod ZIP archives (*.zip)|*.zip", Title = "Select a mod downloaded from Nexus Mods" })
                if (dialog.ShowDialog(this) == DialogResult.OK) await Import(dialog.FileName);
        }
        async Task Import(string file)
        {
            if (!NeedGame() || busy) return;
            ImportPlan plan = null;
            CompatibilityReport report = null;
            await Work("Reading mod archive...", delegate
            {
                plan = manager.PrepareImport(file);
                try { report = manager.CheckCompatibility(plan); } catch { plan.Dispose(); plan = null; throw; }
            });
            if (plan == null) return;
            using (plan)
            {
                int changed = plan.Files.Keys.Count(x => File.Exists(manager.Safe(x)));
                string text = "Install these items?\n\n" + String.Join("\n", plan.Names.Take(20)) + "\n\n" + plan.Files.Count + " files to write; " + changed + " existing files will be backed up.\n" + plan.Ignored + " files outside supported mod folders will be ignored.\n\nMods can run code in the game. Install archives from authors you trust.";
                if (!manager.HasLoader && plan.Files.Keys.Any(x => x.StartsWith(Manager.Mods) || x.StartsWith(Manager.Paks + "LogicMods/"))) text += "\n\nInstall the loader afterward to run these mods.";
                if (!Confirm(text)) { status.Text = "Import cancelled. No game files changed."; return; }
                if (report.NeedsReview && !ReviewCompatibility(report, "Review conflicts before importing", "Install anyway")) { status.Text = "Import cancelled after conflict review. No game files changed."; return; }
                await Work("Installed " + String.Join(", ", plan.Names), delegate { manager.Apply(plan); });
            }
        }
        static string ExtractResource(string name)
        {
            string file = Path.Combine(Path.GetTempPath(), "dgmm-" + Guid.NewGuid().ToString("N") + ".zip");
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (resource == null) throw new IOException("Missing bundled resource: " + name);
                using (var output = File.Create(file)) resource.CopyTo(output);
            }
            return file;
        }
        async Task UpgradeSixPlayers()
        {
            if (!NeedGame()) return;
            int limit;
            manager.SixPlayersState(out limit);
            if (limit == 0) { RefreshMods(); return; }
            string prompt = manager.BuildLabel() + "\n\nUpdate Six Players to " + Manager.SixPlayersVersion + " for game " + Manager.SupportedGame + "?\nOnly the Lua script will change. Undo last change restores it.\nHost a new lobby after restarting the game.";
            bool preserve = true;
            if (limit != 6)
            {
                var choice = MessageBox.Show(this, prompt + "\n\nKeep your custom limit of " + limit +
                    " players?\nYes keeps " + limit + " (experimental). No resets to 6.\nCancel leaves the mod unchanged.",
                    "Update Six Players", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
                if (choice == DialogResult.Cancel) return;
                preserve = choice == DialogResult.Yes;
            }
            else if (!Confirm(prompt)) return;
            await Work("Updated Six Players to " + Manager.SixPlayersVersion, delegate { manager.UpdateSixPlayers(limit, preserve); });
        }
        async Task InstallLoader()
        {
            if (!NeedGame()) return;
            await Work("Installed UE4SS 4.0.0 and the mod API", delegate
            {
                string zip = ExtractResource("loader.zip");
                try { manager.InstallLoader(zip); } finally { File.Delete(zip); }
            });
        }
        async Task InstallApi()
        {
            if (!NeedGame()) return;
            await Work("Installed Dumpster Gang Mod API 0.1.0", delegate
            {
                string zip = ExtractResource("api.zip");
                try { using (var plan = manager.PrepareImport(zip)) manager.Apply(plan); } finally { File.Delete(zip); }
            });
        }
        async Task ToggleSelected()
        {
            Mod mod = Selected; if (mod == null || busy) return;
            if (!mod.Enabled)
            {
                CompatibilityReport report = null;
                await Work("Checking compatibility...", delegate { report = manager.CheckCompatibility(null, mod); });
                if (report == null || (report.NeedsReview && !ReviewCompatibility(report, "Review conflicts before enabling", "Enable anyway"))) return;
            }
            await Work((mod.Enabled ? "Disabled " : "Enabled ") + mod.Name, delegate { manager.Toggle(mod); });
        }
        async Task RemoveSelected()
        {
            Mod mod = Selected; if (mod == null || busy) return;
            if (!Confirm("Remove " + mod.Name + " and its " + mod.Files.Count + " files?\n\nA backup is kept. Undo last change can restore it.")) return;
            await Work("Removed " + mod.Name, delegate { manager.Remove(mod); });
        }
        async Task Undo()
        {
            if (!NeedGame()) return;
            try { if (!Confirm("Undo the last change?\n\n" + manager.LastAction())) return; await Work("Restored the previous files", delegate { manager.Undo(); }); }
            catch (Exception ex) { Error(ex); }
        }
        void OpenFolder(string relative)
        {
            try { string path = manager.Safe(relative.TrimEnd('/')); if (!Directory.Exists(path)) { Info("Install the loader first to create the mods folder."); return; } Open(path); }
            catch (Exception ex) { Error(ex); }
        }
        void Launch()
        {
            try
            {
                Manager.CheckStopped(); string exe = Path.Combine(manager.Root, "RaccoonGame.exe");
                if (!File.Exists(exe)) throw new IOException("RaccoonGame.exe is missing from the selected game folder.");
                var report = manager.CheckCompatibility();
                if (report.NeedsReview && !ReviewCompatibility(report, "Review conflicts before launching", "Launch anyway")) return;
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = manager.Root, UseShellExecute = true });
                status.Text = "Launched Dumpster Gang. Keep Steam running for online play.";
            }
            catch (Exception ex) { Error(ex); }
        }
        void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception ex) { Error(ex); } }
        async Task ShowCompatibility()
        {
            if (!NeedGame() || busy) return;
            CompatibilityReport report = null;
            await Work("Checking compatibility...", delegate { report = manager.CheckCompatibility(); });
            if (report != null) { ReviewCompatibility(report, "Mod compatibility report", null); status.Text = report.Conflicts + " conflicts; " + report.Warnings + " warnings. Check the report's scan limits."; }
        }
        bool ReviewCompatibility(CompatibilityReport report, string title, string proceed)
        {
            using (var dialog = new Form { Text = title, Size = new Size(860, 650), MinimumSize = new Size(660, 450), StartPosition = FormStartPosition.CenterParent, Font = Font, BackColor = BackColor, ForeColor = ink, MinimizeBox = false, MaximizeBox = true })
            {
                var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 3 };
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 45)); grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
                grid.Controls.Add(new Label { Text = report.Conflicts + " conflicts  /  " + report.Warnings + " warnings", ForeColor = report.NeedsReview ? amber : ink, Font = new Font(Font.FontFamily, 14), Dock = DockStyle.Fill });
                grid.Controls.Add(new TextBox { Text = report.Format(), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, Dock = DockStyle.Fill, BackColor = surface, ForeColor = ink, BorderStyle = BorderStyle.FixedSingle });
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
                var cancel = new Button { Text = proceed == null ? "Close" : "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, Height = 34 };
                buttons.Controls.Add(cancel); dialog.CancelButton = cancel; dialog.AcceptButton = cancel;
                if (proceed != null) buttons.Controls.Add(new Button { Text = proceed, DialogResult = DialogResult.OK, AutoSize = true, Height = 34 });
                grid.Controls.Add(buttons); dialog.Controls.Add(grid);
                return dialog.ShowDialog(this) == DialogResult.OK;
            }
        }
    }
}
