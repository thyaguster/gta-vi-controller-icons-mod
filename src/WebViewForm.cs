using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LarpButtonIcons {
    sealed class WebViewInstallerForm : Form {
        readonly WebView2 webView = new WebView2();
        readonly bool autoDetect;
        readonly string capturePath;
        readonly string renderBindingsFile;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        List<string> engines = new List<string>();
        string selectedEngine = "", folder = "", runtime = "", game = "", launcher = "", engineKind = "";
        string installedStyle = "", installedArtPack = "", inputModeSummary = "", inputModeWarning = "";
        bool busy, supported, installed, hasInputBackup, dxgiChanged, dxgiExternalUpdate;
        Dictionary<string, object> keyboardDetails;
        string[] editorLines;
        string editorFile = "", editorSchema = "";

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

        public WebViewInstallerForm(bool autoDetect = true, string capturePath = null, string renderBindingsFile = null) {
            this.autoDetect = autoDetect;
            this.capturePath = capturePath;
            this.renderBindingsFile = renderBindingsFile;
            Text = "GTA VI Controller Icons Mod — v" + typeof(WebViewInstallerForm).Assembly.GetName().Version.ToString(3);
            try { var appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (capturePath != null) {
                ClientSize = new Size(1140, 820);
                MinimumSize = new Size(980, 680);
            } else {
                int w = Math.Min(1140, Math.Max(940, (int)(wa.Width * 0.90)));
                int h = Math.Min(840, Math.Max(660, (int)(wa.Height * 0.90)));
                ClientSize = new Size(w, h);
                MinimumSize = new Size(Math.Min(940, wa.Width), Math.Min(660, wa.Height));
            }
            StartPosition = capturePath == null ? FormStartPosition.CenterScreen : FormStartPosition.Manual;
            if (capturePath != null) { ShowInTaskbar = false; Location = new Point(-32000, -32000); }
            BackColor = Color.FromArgb(15, 13, 26);
            webView.Dock = DockStyle.Fill;
            webView.DefaultBackgroundColor = BackColor;
            Controls.Add(webView);
            FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            Shown += async (s, e) => {
                int dark = 1; try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
                await InitWebViewAsync();
            };
        }

        async Task InitWebViewAsync() {
            try {
                string userData = Path.Combine(Path.GetTempPath(), "gta-vi-button-icons-webview2");
                Directory.CreateDirectory(userData);
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                await webView.EnsureCoreWebView2Async(env);
                webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                webView.CoreWebView2.Settings.IsZoomControlEnabled = false;
                webView.CoreWebView2.WebMessageReceived += OnWebMessage;
                string html = File.ReadAllText(Path.Combine(Program.Resources, "ui.html"), Encoding.UTF8);
                webView.NavigateToString(html);
            } catch (Exception ex) {
                if (capturePath != null) {
                    File.WriteAllText(capturePath + ".error.txt", ex.ToString());
                    Environment.ExitCode = 1;
                    Close();
                    return;
                }
                // Fallback gracefully to classic WinForms UI if WebView2 runtime is unavailable.
                Hide();
                using (var fallback = new InstallerForm(autoDetect)) {
                    fallback.ShowDialog();
                }
                Close();
            }
        }

        void Post(object payload) {
            if (webView.CoreWebView2 == null) return;
            string text = json.Serialize(payload);
            if (InvokeRequired) BeginInvoke(new Action(() => webView.CoreWebView2.PostWebMessageAsString(text)));
            else webView.CoreWebView2.PostWebMessageAsString(text);
        }

        void Reply(int id, bool ok, object data = null, string error = null) {
            Post(new { replyId = id, ok, data, error });
        }

        Dictionary<string, string> LoadStaticStrips() {
            var map = new Dictionary<string, string>();
            using (var zip = ZipFile.OpenRead(Path.Combine(Program.Resources, "art-packs.zip"))) {
                foreach (var c in Artwork.Choices) {
                    foreach (string strip in new[] { "face", "controls" }) {
                        var entry = zip.GetEntry(c.id + "-" + strip + ".png");
                        if (entry == null) continue;
                        using (var s = entry.Open()) using (var m = new MemoryStream()) {
                            s.CopyTo(m);
                            map[c.id + "-" + strip] = Convert.ToBase64String(m.ToArray());
                        }
                    }
                }
            }
            return map;
        }

        string LoadStaticGallery(string packId) {
            using (var zip = ZipFile.OpenRead(Path.Combine(Program.Resources, "art-packs.zip"))) {
                var entry = zip.GetEntry(packId + "-all.png");
                if (entry == null) throw new FileNotFoundException("Gallery image not found for " + packId);
                using (var s = entry.Open()) using (var m = new MemoryStream()) {
                    s.CopyTo(m);
                    return Convert.ToBase64String(m.ToArray());
                }
            }
        }

        object BuildStatePayload(string message = null, bool isError = false) {
            return new {
                engines,
                selectedEngine,
                folder,
                gameExe = game,
                supported,
                installed,
                dxgiChanged,
                dxgiExternalUpdate,
                installedStyle,
                installedArtPack,
                engineKind,
                inputModeSummary,
                inputModeWarning,
                hasInputBackup,
                launcherExists = !string.IsNullOrEmpty(launcher) && File.Exists(launcher),
                keyboardProfile = keyboardDetails,
                message,
                isError
            };
        }

        async void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e) {
            int id = 0;
            try {
                var msg = json.Deserialize<Dictionary<string, object>>(e.TryGetWebMessageAsString());
                id = msg.ContainsKey("id") ? Convert.ToInt32(msg["id"]) : 0;
                string action = Convert.ToString(msg["action"]);
                var data = msg.ContainsKey("data") && msg["data"] is Dictionary<string, object>
                    ? (Dictionary<string, object>)msg["data"]
                    : new Dictionary<string, object>();

                switch (action) {
                    case "ready": {
                        Post(new {
                            @event = "init",
                            data = new {
                                version = typeof(WebViewInstallerForm).Assembly.GetName().Version.ToString(3),
                                choices = Artwork.Choices,
                                strips = LoadStaticStrips(),
                                state = BuildStatePayload()
                            }
                        });
                        Reply(id, true);
                        if (autoDetect) AutoDetect();
                        if (renderBindingsFile == "__GALLERY__") {
                            Post(new { @event = "openGallery" });
                        } else if (!string.IsNullOrEmpty(renderBindingsFile) && File.Exists(renderBindingsFile)) {
                            Post(new { @event = "openBindingsEditor", data = ReadBindingsModel(renderBindingsFile, "darner-bindings") });
                        }
                        if (!string.IsNullOrEmpty(capturePath)) {
                            await Task.Delay(renderBindingsFile == "__GALLERY__" ? 700 : 350);
                            using (var fs = File.Create(capturePath)) {
                                await webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                            }
                            Close();
                        }
                        break;
                    }
                    case "browseFolder": {
                        using (var dialog = new FolderBrowserDialog { Description = "Choose your GTA VI game folder or Larp / Darner installation folder", ShowNewFolderButton = false }) {
                            if (dialog.ShowDialog(this) == DialogResult.OK) SetFolder(dialog.SelectedPath, true);
                        }
                        Reply(id, true);
                        break;
                    }
                    case "selectEngine": {
                        using (var dialog = new OpenFileDialog { Title = "Choose the existing Larp or Darner engine", Filter = "Larp / Darner engine|larp*.exe;darner*.exe|Windows executable|*.exe", CheckFileExists = true }) {
                            if (dialog.ShowDialog(this) == DialogResult.OK) {
                                engines = new List<string> { dialog.FileName };
                                selectedEngine = dialog.FileName;
                                folder = Path.GetDirectoryName(dialog.FileName);
                                runtime = "";
                                if (string.IsNullOrEmpty(game) || !File.Exists(game)) game = "";
                                RunBackend("Inspect", "Xbox", "");
                            }
                        }
                        Reply(id, true);
                        break;
                    }
                    case "selectGame": {
                        using (var dialog = new OpenFileDialog { Title = "Choose GTA VI game executable (game_scarlett_master.exe)", Filter = "GTA VI game executable|game_scarlett_master.exe|Windows executable|*.exe", CheckFileExists = true }) {
                            if (dialog.ShowDialog(this) == DialogResult.OK) {
                                game = dialog.FileName;
                                if (!string.IsNullOrEmpty(selectedEngine)) {
                                    RunBackend("Inspect", "Xbox", "");
                                } else {
                                    Post(new { @event = "state", data = BuildStatePayload("Game executable selected. Now choose your Larp or Darner engine via Select engine… or Browse Folder…", false) });
                                }
                            }
                        }
                        Reply(id, true);
                        break;
                    }
                    case "chooseEngine": {
                        string eng = data.ContainsKey("engine") ? Convert.ToString(data["engine"]) : "";
                        if (!string.IsNullOrEmpty(eng) && !busy) {
                            selectedEngine = eng; runtime = "";
                            if (string.IsNullOrEmpty(game) || !File.Exists(game)) game = "";
                            RunBackend("Inspect", "Xbox", "");
                        }
                        Reply(id, true);
                        break;
                    }
                    case "inspect": {
                        RunBackend("Inspect", "Xbox", "");
                        Reply(id, true);
                        break;
                    }
                    case "apply": {
                        string style = Convert.ToString(data["style"]);
                        string pack = Convert.ToString(data["pack"]);
                        RunBackend("Apply", style, pack);
                        Reply(id, true);
                        break;
                    }
                    case "remove": {
                        RunBackend("Remove", "Xbox", "");
                        Reply(id, true);
                        break;
                    }
                    case "restoreInput": {
                        RunBackend("RestoreInput", "Xbox", "");
                        Reply(id, true);
                        break;
                    }
                    case "launch": {
                        if (!string.IsNullOrEmpty(launcher) && File.Exists(launcher)) {
                            Process.Start(new ProcessStartInfo(launcher) { UseShellExecute = true });
                        }
                        Reply(id, true);
                        break;
                    }
                    case "getGallery": {
                        string packId = Convert.ToString(data["packId"]);
                        Reply(id, true, new { all = LoadStaticGallery(packId) });
                        break;
                    }
                    case "getAllGalleries": {
                        string kbColor = data.ContainsKey("kbColor") ? Convert.ToString(data["kbColor"]) : "white";
                        var list = new List<object>();
                        bool kbEnhanced = keyboardDetails != null && Bool(keyboardDetails, "enhanced");
                        string kbAll = kbEnhanced ? Str(keyboardDetails, "all") : "";
                        string kbAllIcons = kbEnhanced ? Str(keyboardDetails, "allIcons") : "";
                        string kbAllPink = kbEnhanced ? Str(keyboardDetails, "allPink") : "";
                        string kbAllMint = kbEnhanced ? Str(keyboardDetails, "allMint") : "";
                        Dictionary<string, string> customText = null, customIcons = null;
                        if (!string.IsNullOrEmpty(kbColor) && kbColor != "white") {
                            customText = Backend.PreviewKeyboard(Program.Resources, selectedEngine, runtime, "text", kbColor);
                            customIcons = Backend.PreviewKeyboard(Program.Resources, selectedEngine, runtime, "icons", kbColor);
                        }
                        foreach (var c in Artwork.Choices) {
                            string label = c.label;
                            string img;
                            if (c.id == "keyboard-pc" && customText != null) { img = customText["all"]; label = "Text (" + kbColor + ")"; }
                            else if (c.id == "keyboard-icons" && customIcons != null) { img = customIcons["all"]; label = "Icons (" + kbColor + ")"; }
                            else img = (c.id == "keyboard-pc" && !string.IsNullOrEmpty(kbAll)) ? kbAll
                                : (c.id == "keyboard-icons" && !string.IsNullOrEmpty(kbAllIcons)) ? kbAllIcons
                                : (c.id == "keyboard-pink" && !string.IsNullOrEmpty(kbAllPink)) ? kbAllPink
                                : (c.id == "keyboard-mint" && !string.IsNullOrEmpty(kbAllMint)) ? kbAllMint
                                : LoadStaticGallery(c.id);
                            list.Add(new { c.id, c.family, label, c.iconCount, all = img });
                        }
                        Reply(id, true, new { galleries = list });
                        break;
                    }
                    case "previewKeyboard": {
                        string mode = data.ContainsKey("mode") ? Convert.ToString(data["mode"]) : "text";
                        string color = data.ContainsKey("color") ? Convert.ToString(data["color"]) : "white";
                        Reply(id, true, Backend.PreviewKeyboard(Program.Resources, selectedEngine, runtime, mode, color));
                        break;
                    }
                    case "openBindings": {
                        string path = Str(keyboardDetails, "controlsPath");
                        string schema = Str(keyboardDetails, "inputSchema");
                        if (string.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Bindings file not found.");
                        Reply(id, true, ReadBindingsModel(path, schema));
                        break;
                    }
                    case "saveBindings": {
                        string expectedHash = Convert.ToString(data["expectedHash"]);
                        string pack = data.ContainsKey("pack") ? Convert.ToString(data["pack"]) : "";
                        var editsObj = data["edits"] as System.Collections.IEnumerable;
                        await SaveBindingsAsync(expectedHash, editsObj, pack);
                        Reply(id, true);
                        break;
                    }
                    default:
                        Reply(id, false, null, "Unknown action: " + action);
                        break;
                }
            } catch (Exception ex) {
                Reply(id, false, null, (ex.InnerException ?? ex).Message);
            }
        }

        object ReadBindingsModel(string file, string schema) {
            byte[] original = File.ReadAllBytes(file);
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(original)).Replace("-", "");
            editorLines = new UTF8Encoding(false, true).GetString(original).TrimStart('\ufeff').Replace("\r\n", "\n").Split('\n');
            editorFile = file;
            editorSchema = string.IsNullOrEmpty(schema) ? "native-bindings" : schema;
            var rows = new List<object>();
            for (int i = 0; i < editorLines.Length; i++) {
                string text = editorLines[i].Split('#')[0];
                int eq = text.IndexOf('=');
                if (eq < 0) continue;
                rows.Add(new { line = i, key = text.Substring(0, eq).Trim(), value = text.Substring(eq + 1).Trim() });
            }
            return new { file, schema = editorSchema, expectedHash = hash, rows };
        }

        async Task SaveBindingsAsync(string expectedHash, System.Collections.IEnumerable editsObj, string pack = "") {
            if (editorLines == null) throw new InvalidOperationException("No bindings file is loaded.");
            var edited = (string[])editorLines.Clone();
            foreach (var item in editsObj) {
                var d = (Dictionary<string, object>)item;
                int i = Convert.ToInt32(d["line"]);
                string val = Convert.ToString(d["value"]).Trim();
                string original = editorLines[i];
                int eq = original.IndexOf('=');
                int comment = original.IndexOf('#', eq + 1);
                edited[i] = original.Substring(0, eq + 1) + " " + val + (comment >= 0 ? " " + original.Substring(comment) : "");
            }
            string draft = Path.Combine(Program.Resources, "bindings-draft-" + Guid.NewGuid().ToString("N") + ".ini");
            try {
                File.WriteAllText(draft, string.Join("\n", edited), new UTF8Encoding(false));
                var assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(Program.Resources, "KeyboardArt.dll")));
                string method = editorSchema == "darner-bindings" ? "Darner" : "Native";
                assembly.GetType("GtaKeyboard.Keyboard", true).GetMethod(method).Invoke(null, new object[] { draft });
            } catch (Exception err) {
                try { if (File.Exists(draft)) File.Delete(draft); } catch { }
                throw new InvalidOperationException((err.InnerException ?? err).Message);
            }
            busy = true;
            Post(new { @event = "busy", data = new { busy = true, message = "Saving bindings and generating matching icons…" } });
            try {
                string eng = selectedEngine, rt = runtime, g = game;
                var result = await Task.Run(() => {
                    string chosenPack = !string.IsNullOrEmpty(pack) && pack.StartsWith("keyboard-", StringComparison.Ordinal) ? pack : "keyboard-pc";
                    var saved = Program.Run("SaveBindings", eng, rt, g, "Keyboard", "series-x", chosenPack, draft, expectedHash);
                    var inspection = Program.Run("Inspect", eng, rt, g, "Xbox", "series-x");
                    inspection["message"] = Str(saved, "message");
                    return inspection;
                });
                ApplyInspection(result);
            } finally {
                try { if (File.Exists(draft)) File.Delete(draft); } catch { }
                busy = false;
                Post(new { @event = "busy", data = new { busy = false } });
            }
        }

        void AutoDetect() {
            string prefs = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gta-icons-selection.json");
            try {
                if (File.Exists(prefs)) {
                    var obj = json.Deserialize<Dictionary<string, string>>(File.ReadAllText(prefs));
                    if (obj != null && obj.ContainsKey("gameExe") && File.Exists(obj["gameExe"])) {
                        game = obj["gameExe"];
                    }
                    if (obj != null && obj.ContainsKey("folder") && Directory.Exists(obj["folder"])) {
                        if (SetFolder(obj["folder"], false)) return;
                    }
                }
            } catch { }
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent) {
                if (SetFolder(dir.FullName, false)) return;
            }
        }

        bool SetFolder(string path, bool feedback) {
            var candidates = new List<string>();
            Action<string> add = file => {
                string full = Path.GetFullPath(file);
                if (File.Exists(full) && !candidates.Any(c => string.Equals(c, full, StringComparison.OrdinalIgnoreCase))) candidates.Add(full);
            };
            foreach (string suffix in new[] { "", "bin", "menyoo\\bin", "Runtime\\menyoo\\bin", "Runtime\\bin", "CNF\\Runtime\\menyoo\\bin", "CNF\\Runtime\\bin", "Current\\Larp", "Current\\Darner", "Larp", "Darner" }) {
                string dir = Path.Combine(path, suffix);
                if (!Directory.Exists(dir)) continue;
                try {
                    foreach (string file in Directory.GetFiles(dir, "*.exe")) {
                        string n = Path.GetFileName(file).ToLowerInvariant();
                        if (n == "larp.exe" || n == "larp-menyoo.exe" || n == "darner.exe" || (n.StartsWith("darner-") && n.EndsWith(".exe"))) add(file);
                    }
                } catch { }
            }
            foreach (string suffix in new[] { "Engine", "Darner-Mirror\\Engine", "VIctory-NVIDIA\\Engine" }) {
                string manifest = Path.Combine(path, suffix, "current.json");
                if (!File.Exists(manifest)) continue;
                try {
                    var obj = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifest));
                    object rel;
                    if (obj != null && obj.TryGetValue("executable", out rel)) {
                        string exe = Convert.ToString(rel);
                        if (!string.IsNullOrWhiteSpace(exe)) add(Path.Combine(Path.GetDirectoryName(manifest), exe));
                    }
                } catch { }
            }
            if (candidates.Count == 0) {
                if (feedback) Post(new { @event = "state", data = BuildStatePayload("No Larp or Darner engine found in that folder. Choose its installation folder or use Select engine…", true) });
                return false;
            }
            engines = candidates.OrderBy(p => Path.GetFileName(p).Equals("larp-menyoo.exe", StringComparison.OrdinalIgnoreCase) ? 0 : Path.GetFileName(p).Equals("darner.exe", StringComparison.OrdinalIgnoreCase) ? 1 : 2).ToList();
            selectedEngine = engines[0];
            folder = path;
            runtime = "";
            string localGame = Path.Combine(path, "game_scarlett_master.exe");
            if (File.Exists(localGame)) game = localGame;
            else if (string.IsNullOrEmpty(game) || !File.Exists(game)) game = "";
            RunBackend("Inspect", "Xbox", "");
            return true;
        }

        async void RunBackend(string action, string style, string pack) {
            if (busy) return;
            if (string.IsNullOrEmpty(selectedEngine)) {
                Post(new { @event = "state", data = BuildStatePayload("Choose your GTA VI folder or existing Larp / Darner engine first.", true) });
                return;
            }
            string eng = selectedEngine, rt = runtime, g = game;
            if (action == "Inspect") supported = false;
            busy = true;
            string busyMsg = action == "Inspect" ? "Checking your existing game and icon installation…"
                : action == "Remove" ? "Restoring original icons and DXGI / Menyoo…"
                : action == "RestoreInput" ? "Restoring original keyboard/mouse input settings…"
                : "Installing " + style + " icons…";
            Post(new { @event = "busy", data = new { busy = true, message = busyMsg } });
            try {
                var result = await Task.Run(() => {
                    var res = Program.Run(action, eng, rt, g, style, "series-x", pack);
                    if (action != "Inspect") {
                        var inspection = Program.Run("Inspect", eng, rt, g, "Xbox", "series-x");
                        inspection["message"] = Str(res, "message");
                        return inspection;
                    }
                    return res;
                });
                ApplyInspection(result);
            } catch (Exception ex) {
                Post(new { @event = "state", data = BuildStatePayload(ex.Message, true) });
                if (action == "Remove" && MessageBox.Show(this,
                    "The current dxgi.dll cannot be verified as the original icon chain. It may belong to Menyoo or another mod.\r\n\r\nForce removal will preserve copies in the icon-mod backup folder, remove the icon layer, and may require reinstalling that other mod. Continue?",
                    "Force restore", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes) {
                    busy = false;
                    Post(new { @event = "busy", data = new { busy = false } });
                    RunBackend("ForceRemove", "Xbox", "");
                    return;
                }
            } finally {
                busy = false;
                Post(new { @event = "busy", data = new { busy = false } });
            }
        }

        void ApplyInspection(Dictionary<string, object> d) {
            runtime = Str(d, "runtimeRoot");
            game = Str(d, "gameExe");
            supported = Bool(d, "supported");
            installed = Bool(d, "installed");
            dxgiChanged = Bool(d, "dxgiChanged");
            dxgiExternalUpdate = Bool(d, "dxgiExternalUpdate");
            installedStyle = Str(d, "installedStyle");
            installedArtPack = Str(d, "installedArtPack");
            engineKind = Str(d, "engineKind");
            inputModeSummary = Str(d, "inputModeSummary");
            inputModeWarning = Str(d, "inputModeWarning");
            hasInputBackup = Bool(d, "hasInputBackup");
            launcher = Str(d, "launcher");
            object profile;
            if (d.TryGetValue("keyboardProfile", out profile) && profile is Dictionary<string, object>) {
                keyboardDetails = (Dictionary<string, object>)profile;
            }
            if (string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(selectedEngine)) folder = Path.GetDirectoryName(selectedEngine);
            try {
                var saved = new Dictionary<string, string> { { "folder", folder } };
                if (!string.IsNullOrEmpty(game) && File.Exists(game)) saved["gameExe"] = game;
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gta-icons-selection.json"),
                    json.Serialize(saved));
            } catch { }
            Post(new { @event = "state", data = BuildStatePayload(Str(d, "message"), false) });
        }

        static string Str(Dictionary<string, object> d, string key) {
            if (d == null) return "";
            object value;
            return d.TryGetValue(key, out value) ? Convert.ToString(value) : "";
        }
        static bool Bool(Dictionary<string, object> d, string key) {
            if (d == null) return false;
            object value;
            return d.TryGetValue(key, out value) && value is bool && (bool)value;
        }
    }
}
