// MIT. Pure C# backend for GTA VI Controller Icons Mod (replaces spawning
// powershell.exe -ExecutionPolicy Bypass from the installer executable).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace LarpButtonIcons {
    static class Backend {
        const string AppId = "larp-button-icons-mod-v2";
        const string KnownGameHash = "E95020B2FA4A721DB3DF59FDECF75621730AC559D8835252F6C3B658D5A08993";
        static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle hFile, StringBuilder lpszFilePath, uint cchFilePath, uint dwFlags);

        sealed class EngineFeatures {
            public string engineKind;
            public bool darnerBindings;
            public bool darnerBindingsOnly;
            public bool nativeBindings;
            public bool enhanced;
        }

        sealed class ModPaths {
            public string Base, Backups, InputBackups, InputManifest, State, Profile, Runner, Launcher, Dxgi, Chain, Config, Art;
            public string ByKey(string key) {
                switch (key) {
                    case "Dxgi": return Dxgi;
                    case "Chain": return Chain;
                    case "Config": return Config;
                    case "Profile": return Profile;
                    case "Runner": return Runner;
                    case "Launcher": return Launcher;
                    case "Art": return Art;
                    case "State": return State;
                    default: throw new ArgumentException("Unknown path key: " + key);
                }
            }
        }

        sealed class BindingEdit {
            public string Path;
            public string ExpectedHash;
            public byte[] Bytes;
            public GtaKeyboard.Profile Profile;
        }

        static string Sha256File(string path) {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }

        static string Sha256Bytes(byte[] data) {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        static bool IsReparsePoint(string path) {
            if (!File.Exists(path) && !Directory.Exists(path)) return false;
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }

        static string ResolveRealDirectory(string dir) {
            string full = Path.GetFullPath(dir);
            if (!Directory.Exists(full)) return full;
            const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
            using (var handle = CreateFileW(full, 0, 7, IntPtr.Zero, 3, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero)) {
                if (!handle.IsInvalid) {
                    var sb = new StringBuilder(32768);
                    uint len = GetFinalPathNameByHandleW(handle, sb, (uint)sb.Capacity, 0);
                    if (len > 0 && len < sb.Capacity) {
                        string resolved = sb.ToString();
                        if (resolved.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                            resolved = @"\\" + resolved.Substring(8);
                        else if (resolved.StartsWith(@"\\?\", StringComparison.Ordinal))
                            resolved = resolved.Substring(4);
                        return Path.GetFullPath(resolved);
                    }
                }
            }
            return full;
        }

        static EngineFeatures InspectEnginePe(string path) {
            if (!File.Exists(path)) throw new InvalidOperationException("Choose the Larp or Darner engine executable, not its launcher.");
            using (var fs = File.OpenRead(path))
            using (var br = new BinaryReader(fs)) {
                if (fs.Length < 256 || br.ReadUInt16() != 0x5a4d) throw new InvalidOperationException("Not a Windows executable.");
                fs.Position = 60;
                uint pe = br.ReadUInt32();
                if (pe < 64 || pe + 256 > fs.Length) throw new InvalidOperationException("Invalid executable header.");
                fs.Position = pe;
                if (br.ReadUInt32() != 0x4550 || br.ReadUInt16() != 0x8664) throw new InvalidOperationException("A Windows x64 Larp or Darner engine is required.");
                fs.Position = pe + 24;
                if (br.ReadUInt16() != 0x20b) throw new InvalidOperationException("A native x64 engine is required.");
                fs.Position = pe + 24 + 112 + 14 * 8;
                if (br.ReadUInt32() != 0) throw new InvalidOperationException("Choose larp.exe, larp-menyoo.exe or darner.exe, not a .NET launcher.");

                string[] markers = {
                    "LARP_CACHE_DIR", "LARP_DATA_DIR", "LARP_CONTROLS", "LARP_CONTROLS_INI",
                    "LARP_MOUSE_CAMERA", "LARP_MNK_BINDINGS",
                    "DARNER_CACHE_DIR", "DARNER_DATA_DIR", "DARNER_HOME", "DARNER_MNK",
                    "DARNER_MNK_BINDINGS", "DARNER_BINDINGS_ONLY"
                };
                var found = new HashSet<string>(StringComparer.Ordinal);
                fs.Position = 0;
                byte[] buffer = new byte[131072];
                string tail = "";
                int n;
                while ((n = fs.Read(buffer, 0, buffer.Length)) > 0) {
                    string text = tail + Encoding.ASCII.GetString(buffer, 0, n);
                    foreach (string m in markers) {
                        if (!found.Contains(m) && text.IndexOf(m, StringComparison.Ordinal) >= 0) found.Add(m);
                    }
                    tail = text.Substring(Math.Max(0, text.Length - 64));
                }
                bool isLarp = found.Contains("LARP_CACHE_DIR") && found.Contains("LARP_DATA_DIR");
                bool isDarner = found.Contains("DARNER_CACHE_DIR") && found.Contains("DARNER_DATA_DIR");
                if (!isLarp && !isDarner) throw new InvalidOperationException("This executable is not a recognized Larp or Darner engine.");
                return new EngineFeatures {
                    engineKind = isDarner ? "darner" : "larp",
                    darnerBindings = isDarner && found.Contains("DARNER_MNK_BINDINGS"),
                    darnerBindingsOnly = isDarner && found.Contains("DARNER_BINDINGS_ONLY"),
                    nativeBindings = !isDarner && found.Contains("LARP_MNK_BINDINGS"),
                    enhanced = (isDarner && found.Contains("DARNER_MNK_BINDINGS"))
                        || (!isDarner && (found.Contains("LARP_MNK_BINDINGS")
                            || (found.Contains("LARP_CONTROLS") && found.Contains("LARP_CONTROLS_INI") && found.Contains("LARP_MOUSE_CAMERA"))))
                };
            }
        }

        static ModPaths GetPaths(string engineExe) {
            string engine = Path.GetDirectoryName(engineExe);
            string baseDir = Path.Combine(engine, "button-icons-mod");
            string backups = Path.Combine(baseDir, "backups");
            string inputBackups = Path.Combine(backups, "original-input");
            return new ModPaths {
                Base = baseDir,
                Backups = backups,
                InputBackups = inputBackups,
                InputManifest = Path.Combine(inputBackups, "manifest.json"),
                State = Path.Combine(baseDir, "installed.json"),
                Profile = Path.Combine(baseDir, "settings.json"),
                Runner = Path.Combine(baseDir, "Run-Larp-With-Icons.ps1"),
                Launcher = Path.Combine(engine, "Launch-Larp-Button-Icons.cmd"),
                Dxgi = Path.Combine(engine, "dxgi.dll"),
                Chain = Path.Combine(engine, "button-icons-chain.dll"),
                Config = Path.Combine(engine, "larp-button-icons.ini"),
                Art = Path.Combine(engine, "larp-button-icons.art")
            };
        }

        static void ResolveSelection(ref string engineExe, ref string runtimeRoot, ref string gameExe, out EngineFeatures features) {
            string fullEngine = Path.GetFullPath(engineExe);
            if (!File.Exists(fullEngine)) throw new InvalidOperationException("Choose the Larp or Darner engine executable, not its launcher.");
            if (IsReparsePoint(fullEngine)) throw new InvalidOperationException("Linked engine executable is not supported; select the actual executable.");
            string realDir = ResolveRealDirectory(Path.GetDirectoryName(fullEngine));
            engineExe = Path.Combine(realDir, Path.GetFileName(fullEngine));
            features = InspectEnginePe(engineExe);

            string darnerInstallRoot = "";
            if (features.engineKind == "darner") {
                string dir = Path.GetDirectoryName(engineExe);
                for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir)) {
                    if (File.Exists(Path.Combine(dir, "Engine", "current.json"))) { darnerInstallRoot = dir; break; }
                }
            }

            if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                if (features.engineKind == "darner") {
                    if (!string.IsNullOrEmpty(darnerInstallRoot)) {
                        if (string.Equals(Path.GetFileName(darnerInstallRoot), "Darner-Mirror", StringComparison.OrdinalIgnoreCase)) {
                            string parent = Path.GetDirectoryName(darnerInstallRoot);
                            if (!string.IsNullOrEmpty(parent)) {
                                string shared = Path.Combine(parent, "VIctory-NVIDIA", "launcher-data");
                                if (Directory.Exists(shared)) runtimeRoot = shared;
                            }
                        }
                        if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                            string localData = Path.Combine(darnerInstallRoot, "launcher-data");
                            if (Directory.Exists(localData)) runtimeRoot = localData;
                        }
                    }
                    if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                        string dir = Path.GetDirectoryName(engineExe);
                        for (int i = 0; i < 7 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir)) {
                            if (File.Exists(Path.Combine(dir, "darner-settings.txt"))
                                || File.Exists(Path.Combine(dir, "bindings.ini"))
                                || File.Exists(Path.Combine(dir, "game-dir.txt"))) {
                                runtimeRoot = dir;
                                break;
                            }
                        }
                    }
                    if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                        string envHome = Environment.GetEnvironmentVariable("DARNER_HOME");
                        if (!string.IsNullOrWhiteSpace(envHome) && Directory.Exists(envHome)) runtimeRoot = envHome;
                    }
                    if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                        runtimeRoot = Path.GetDirectoryName(engineExe);
                        if (string.Equals(Path.GetFileName(runtimeRoot), "bin", StringComparison.OrdinalIgnoreCase))
                            runtimeRoot = Path.GetDirectoryName(runtimeRoot);
                    }
                } else {
                    string dir = Path.GetDirectoryName(engineExe);
                    for (int i = 0; i < 7 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir)) {
                        if (File.Exists(Path.Combine(dir, "game-dir.txt"))) { runtimeRoot = dir; break; }
                    }
                    if (string.IsNullOrWhiteSpace(runtimeRoot)) {
                        runtimeRoot = Path.GetDirectoryName(engineExe);
                        if (string.Equals(Path.GetFileName(runtimeRoot), "bin", StringComparison.OrdinalIgnoreCase))
                            runtimeRoot = Path.GetDirectoryName(runtimeRoot);
                    }
                }
            }
            runtimeRoot = ResolveRealDirectory(runtimeRoot);
            if (!Directory.Exists(runtimeRoot)) throw new InvalidOperationException("Runtime folder does not exist.");

            var serializer = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            if (string.IsNullOrWhiteSpace(gameExe) && features.engineKind == "darner") {
                var candidates = new List<string> { Path.Combine(runtimeRoot, "settings.json") };
                if (!string.IsNullOrEmpty(darnerInstallRoot))
                    candidates.Add(Path.Combine(darnerInstallRoot, "launcher-data", "settings.json"));
                foreach (string sf in candidates) {
                    if (!File.Exists(sf)) continue;
                    try {
                        var parsed = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(sf, Encoding.UTF8));
                        if (parsed != null && parsed.ContainsKey("GameExe")) {
                            string g = Convert.ToString(parsed["GameExe"]);
                            if (!string.IsNullOrWhiteSpace(g) && File.Exists(g)) { gameExe = g; break; }
                        }
                    } catch { }
                }
                if (string.IsNullOrWhiteSpace(gameExe)) {
                    string envGame = Environment.GetEnvironmentVariable("DARNER_GAME_DIR");
                    if (!string.IsNullOrWhiteSpace(envGame)) {
                        string cand = Path.Combine(envGame, "game_scarlett_master.exe");
                        if (File.Exists(cand)) gameExe = cand;
                    }
                }
                if (string.IsNullOrWhiteSpace(gameExe)) {
                    string dir = !string.IsNullOrEmpty(darnerInstallRoot) ? Path.GetDirectoryName(darnerInstallRoot) : Path.GetDirectoryName(runtimeRoot);
                    for (int i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir)) {
                        string cand = Path.Combine(dir, "game_scarlett_master.exe");
                        if (File.Exists(cand)) { gameExe = cand; break; }
                    }
                }
            }
            if (string.IsNullOrWhiteSpace(gameExe)) {
                string gd = Path.Combine(runtimeRoot, "game-dir.txt");
                if (File.Exists(gd)) {
                    string firstLine = File.ReadLines(gd).FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(firstLine))
                        gameExe = Path.Combine(firstLine.Trim().Trim('"'), "game_scarlett_master.exe");
                }
            }
            if (string.IsNullOrWhiteSpace(gameExe)) {
                string dir = runtimeRoot;
                for (int i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++, dir = Path.GetDirectoryName(dir)) {
                    string cand = Path.Combine(dir, "game_scarlett_master.exe");
                    if (File.Exists(cand)) { gameExe = cand; break; }
                }
            }
            if (!string.IsNullOrWhiteSpace(gameExe)) gameExe = Path.GetFullPath(gameExe);
        }

        static Dictionary<string, object> ReadDarnerSettings(string runtimeRoot) {
            string file = Path.Combine(runtimeRoot, "darner-settings.txt");
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            bool exists = File.Exists(file);
            if (exists) {
                foreach (string line in File.ReadAllLines(file)) {
                    var m = Regex.Match(line, @"^\s*(DARNER_[A-Z0-9_]+)\s*=(.*)$");
                    if (m.Success) map[m.Groups[1].Value] = m.Groups[2].Value.Trim();
                }
            }
            string controls = (map.ContainsKey("DARNER_CONTROLS") && !string.IsNullOrEmpty(map["DARNER_CONTROLS"]))
                ? map["DARNER_CONTROLS"].ToLowerInvariant() : "auto";
            bool mnk = map.ContainsKey("DARNER_MNK") && map["DARNER_MNK"] == "1";
            bool bindingsOnly = map.ContainsKey("DARNER_BINDINGS_ONLY") && map["DARNER_BINDINGS_ONLY"] == "1";
            bool nativeMouse = !(map.ContainsKey("DARNER_NATIVE_MOUSE") && map["DARNER_NATIVE_MOUSE"] == "0");
            string prompts = map.ContainsKey("DARNER_PROMPTS") ? map["DARNER_PROMPTS"] : "";
            string warning = "";
            string summary;
            if (controls == "gamepad" || controls == "dualsense") {
                warning = "Darner CONTROLS is set to '" + controls + "' (pads only — keyboard/mouse is ignored). Installing Keyboard + Mouse switches CONTROLS to Auto with DARNER_MNK=1 and DARNER_BINDINGS_ONLY=1 (keeping controller coexistence).";
                summary = "Pads only (CONTROLS=" + controls + ")";
            } else if (!mnk) {
                warning = "Darner Mouse & Keyboard (DARNER_MNK) is currently OFF in darner-settings.txt. Installing Keyboard + Mouse enables DARNER_MNK=1 and DARNER_BINDINGS_ONLY=1 (keeping controller support via Auto).";
                summary = "Mouse & Keyboard OFF in darner-settings.txt";
            } else if (nativeMouse && !bindingsOnly) {
                warning = "Darner native mouse is active without DARNER_BINDINGS_ONLY=1: custom buttons work, but triggers & movement still use Darner built-in keys. Installing or saving Keyboard + Mouse enables DARNER_BINDINGS_ONLY=1 so every custom binding in bindings.ini is honored.";
                summary = "Native mouse active (built-in axes; DARNER_BINDINGS_ONLY not set)";
            } else {
                summary = "Mouse & Keyboard active (DARNER_MNK=1, DARNER_BINDINGS_ONLY=1, CONTROLS=Auto — KB+M and controller coexist)";
            }
            return new Dictionary<string, object> {
                { "path", file }, { "exists", exists }, { "controls", controls }, { "mnk", mnk },
                { "bindingsOnly", bindingsOnly }, { "nativeMouse", nativeMouse }, { "prompts", prompts },
                { "summary", summary }, { "warning", warning }
            };
        }

        static string UpdateDarnerSettingsText(string existing, Dictionary<string, string> updates) {
            var lines = new List<string>();
            if (!string.IsNullOrEmpty(existing)) {
                string normalized = existing.Replace("\r\n", "\n").TrimEnd('\n');
                lines.AddRange(normalized.Split('\n'));
            } else {
                lines.Add("# Saved by the F1 menu; applied over the play settings at every start (an empty value: unset).");
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Count; i++) {
                var m = Regex.Match(lines[i], @"^\s*(DARNER_[A-Z0-9_]+)\s*=");
                if (m.Success && updates.ContainsKey(m.Groups[1].Value)) {
                    string k = m.Groups[1].Value;
                    lines[i] = k + "=" + updates[k];
                    seen.Add(k);
                }
            }
            foreach (var kv in updates) {
                if (!seen.Contains(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
            }
            return string.Join("\r\n", lines) + "\r\n";
        }

        static void EnsureInputBackup(ModPaths p, string kind, string sourcePath) {
            var json = new JavaScriptSerializer();
            var files = new Dictionary<string, object>();
            if (File.Exists(p.InputManifest)) {
                var existing = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p.InputManifest, Encoding.UTF8));
                if (existing != null && existing.ContainsKey("files") && existing["files"] is Dictionary<string, object>) {
                    foreach (var kv in (Dictionary<string, object>)existing["files"]) files[kv.Key] = kv.Value;
                }
            }
            if (files.ContainsKey(kind)) return;
            Directory.CreateDirectory(p.InputBackups);
            string leaf = kind == "darnerSettings" ? "darner-settings.txt" : "bindings.ini";
            string backupFile = Path.Combine(p.InputBackups, leaf);
            if (File.Exists(sourcePath)) {
                byte[] raw = File.ReadAllBytes(sourcePath);
                File.WriteAllBytes(backupFile, raw);
                files[kind] = new Dictionary<string, object> {
                    { "target", Path.GetFullPath(sourcePath) },
                    { "backup", backupFile },
                    { "sha256", Sha256File(backupFile) },
                    { "existed", true }
                };
            } else {
                files[kind] = new Dictionary<string, object> {
                    { "target", Path.GetFullPath(sourcePath) },
                    { "backup", "" },
                    { "sha256", "" },
                    { "existed", false }
                };
            }
            var manifest = new Dictionary<string, object> { { "appId", AppId }, { "files", files } };
            File.WriteAllBytes(p.InputManifest, Utf8NoBom.GetBytes(json.Serialize(manifest)));
        }

        static Dictionary<string, object> ReadState(ModPaths p) {
            if (!File.Exists(p.State)) return null;
            var json = new JavaScriptSerializer();
            var state = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p.State, Encoding.UTF8));
            if (state == null || !state.ContainsKey("appId") || Convert.ToString(state["appId"]) != AppId)
                throw new InvalidOperationException("Unrecognized installation record; no files were changed.");
            return state;
        }

        static bool IsExternalDxgiProxy(string path) {
            if (!File.Exists(path) || IsReparsePoint(path)) return false;
            try {
                byte[] raw = File.ReadAllBytes(path);
                if (raw.Length < 256 || raw[0] != 0x4d || raw[1] != 0x5a) return false;
                uint pe = BitConverter.ToUInt32(raw, 60);
                if (pe < 64 || pe + 256 > raw.Length) return false;
                if (BitConverter.ToUInt32(raw, (int)pe) != 0x4550 || BitConverter.ToUInt16(raw, (int)pe + 4) != 0x8664) return false;
                if (BitConverter.ToUInt16(raw, (int)pe + 24) != 0x20b) return false;
                string ascii = Encoding.ASCII.GetString(raw);
                if (ascii.Contains("LarpButtonIconsMarker")) return false;
                return ascii.Contains("CreateDXGIFactory1") || ascii.Contains("Menyoo");
            } catch { return false; }
        }

        static void CheckPaths(ModPaths p, Dictionary<string, object> state, bool allowExternalDxgi = false) {
            foreach (string path in new[] { p.Base, p.Backups, p.State, p.Profile, p.Runner, p.Launcher, p.Dxgi, p.Chain, p.Config, p.Art }) {
                if (IsReparsePoint(path)) throw new InvalidOperationException("Linked mod path is not supported: " + path);
            }
            bool isInstalled = state != null && state.ContainsKey("installed") && state["installed"] is bool && (bool)state["installed"];
            if (isInstalled) {
                var hashes = state.ContainsKey("hashes") ? state["hashes"] as Dictionary<string, object> : null;
                if (hashes == null) throw new InvalidOperationException("Corrupt installation record.");
                string artHash = hashes.ContainsKey("Art") ? Convert.ToString(hashes["Art"]) : "";
                if (!string.IsNullOrEmpty(artHash)) {
                    if (!File.Exists(p.Art) || !string.Equals(Sha256File(p.Art), artHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Managed icon artwork file changed or is missing; nothing was overwritten.");
                } else if (File.Exists(p.Art)) {
                    throw new InvalidOperationException("An unrecognized icon artwork file exists.");
                }
                foreach (string key in new[] { "Dxgi", "Config", "Profile", "Runner", "Launcher" }) {
                    string fp = p.ByKey(key);
                    string expected = hashes.ContainsKey(key) ? Convert.ToString(hashes[key]) : "";
                    if (!File.Exists(fp) || !string.Equals(Sha256File(fp), expected, StringComparison.OrdinalIgnoreCase)) {
                        if (key == "Dxgi" && allowExternalDxgi && (!File.Exists(fp) || IsExternalDxgiProxy(fp))) continue;
                        throw new InvalidOperationException("A managed file changed or is missing: " + fp + ". Nothing was overwritten.");
                    }
                }
                string origHash = state.ContainsKey("originalDxgiHash") ? Convert.ToString(state["originalDxgiHash"]) : "";
                if (!string.IsNullOrEmpty(origHash)) {
                    if (!allowExternalDxgi && (!File.Exists(p.Chain) || !string.Equals(Sha256File(p.Chain), origHash, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("The original DXGI mod chain changed; nothing was overwritten.");
                } else if (File.Exists(p.Chain)) {
                    throw new InvalidOperationException("An unrecognized DXGI chain exists.");
                }
            } else {
                foreach (string key in new[] { "Chain", "Config", "Runner", "Launcher", "Profile", "Art" }) {
                    string fp = p.ByKey(key);
                    if (File.Exists(fp) || Directory.Exists(fp)) throw new InvalidOperationException("An unmanaged file already exists: " + fp);
                }
                if (state == null && Directory.Exists(p.Base) && Directory.GetFileSystemEntries(p.Base).Length > 0)
                    throw new InvalidOperationException("The button-icons-mod folder contains unknown files.");
                if (File.Exists(p.Dxgi) && Encoding.ASCII.GetString(File.ReadAllBytes(p.Dxgi)).Contains("LarpButtonIconsMarker"))
                    throw new InvalidOperationException("An icon-mod DLL exists without its installation record. Restore its original backup first.");
            }
        }

        static void EnsureClosed() {
            foreach (var proc in Process.GetProcesses()) {
                try {
                    if (Regex.IsMatch(proc.ProcessName, @"^(larp|darner)(-|$)", RegexOptions.IgnoreCase))
                        throw new InvalidOperationException("Close the running game before installing, changing or removing the icon mod.");
                } catch (InvalidOperationException) { throw; } catch { } finally { proc.Dispose(); }
            }
        }

        static void RunTransaction(ModPaths p, Dictionary<string, byte[]> plan) {
            Directory.CreateDirectory(p.Base);
            Directory.CreateDirectory(p.Backups);
            string backup = Path.Combine(p.Backups, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff"));
            Directory.CreateDirectory(backup);
            var before = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in plan) {
                if (File.Exists(kv.Key)) {
                    byte[] old = File.ReadAllBytes(kv.Key);
                    before[kv.Key] = old;
                    File.WriteAllBytes(Path.Combine(backup, Path.GetFileName(kv.Key)), old);
                } else {
                    before[kv.Key] = null;
                }
            }
            try {
                foreach (var kv in plan) {
                    if (kv.Value == null) {
                        if (File.Exists(kv.Key)) File.Delete(kv.Key);
                    } else {
                        File.WriteAllBytes(kv.Key, kv.Value);
                    }
                }
            } catch {
                foreach (var kv in before) {
                    if (kv.Value == null) {
                        if (File.Exists(kv.Key)) try { File.Delete(kv.Key); } catch { }
                    } else {
                        try { File.WriteAllBytes(kv.Key, kv.Value); } catch { }
                    }
                }
                throw;
            }
        }

        static GtaKeyboard.Profile ReadKeyboardProfile(EngineFeatures features, string engineExe, string runtimeRoot, BindingEdit bindingEdit) {
            if (bindingEdit != null) return bindingEdit.Profile;
            if (features.darnerBindings)
                return GtaKeyboard.Keyboard.ReadDarner(engineExe, runtimeRoot, Environment.GetEnvironmentVariable("DARNER_MNK_BINDINGS") ?? "");
            if (features.nativeBindings)
                return GtaKeyboard.Keyboard.ReadNative(engineExe, runtimeRoot, Environment.GetEnvironmentVariable("LARP_MNK_BINDINGS") ?? "");
            return GtaKeyboard.Keyboard.Read(engineExe, runtimeRoot, features.enhanced, Environment.GetEnvironmentVariable("LARP_CONTROLS_INI") ?? "");
        }

        static bool TryParseKeyboardPack(string artPack, out bool isAuto, out bool isLegacy, out string mode, out string color) {
            isAuto = false; isLegacy = false; mode = "text"; color = "white";
            if (string.IsNullOrEmpty(artPack)) return false;
            if (artPack == "keyboard-auto") { isAuto = true; return true; }
            if (artPack == "keyboard-white") { isLegacy = true; return true; }
            if (artPack == "keyboard-pc") return true;
            if (artPack == "keyboard-icons") { mode = "icons"; return true; }
            if (artPack == "keyboard-pink") { mode = "icons"; color = "pink"; return true; }
            if (artPack == "keyboard-mint") { mode = "icons"; color = "mint"; return true; }
            if (artPack.StartsWith("keyboard-pc-", StringComparison.Ordinal)) {
                color = artPack.Substring("keyboard-pc-".Length);
                return GtaKeyboard.Keyboard.IsValidColor(color);
            }
            if (artPack.StartsWith("keyboard-icons-", StringComparison.Ordinal)) {
                mode = "icons";
                color = artPack.Substring("keyboard-icons-".Length);
                return GtaKeyboard.Keyboard.IsValidColor(color);
            }
            return false;
        }
        public static Dictionary<string, string> PreviewKeyboard(string resourcesDir, string engineExe, string runtimeRoot, string mode, string color) {
            GtaKeyboard.Profile profile;
            if (!string.IsNullOrEmpty(engineExe) && File.Exists(engineExe)) {
                string g = "";
                EngineFeatures features;
                string rt = runtimeRoot;
                ResolveSelection(ref engineExe, ref rt, ref g, out features);
                profile = ReadKeyboardProfile(features, engineExe, rt, null);
                if (!profile.enhanced) profile = GtaKeyboard.Keyboard.Pc("");
            } else {
                profile = GtaKeyboard.Keyboard.Pc("");
            }
            var art = GtaKeyboard.Keyboard.Generate(profile, KeyboardSourceZip(resourcesDir), mode, color);
            return new Dictionary<string, string> { { "face", art.face }, { "controls", art.controls }, { "all", art.all } };
        }

        static string KeyboardSourceZip(string resourcesDir) {
            string p = Path.Combine(resourcesDir, "keyboard-source.zip");
            if (File.Exists(p)) return p;
            return Path.Combine(resourcesDir, "assets", "kenney-input-prompts.zip");
        }

        static Dictionary<string, object> Inspect(string resourcesDir, string engineExe, string runtimeRoot, string gameExe, BindingEdit bindingEdit) {
            EngineFeatures features;
            ResolveSelection(ref engineExe, ref runtimeRoot, ref gameExe, out features);
            var p = GetPaths(engineExe);
            var state = ReadState(p);
            bool supported = false;
            string message = "Could not find game_scarlett_master.exe next to this engine. Click Select Game… to choose your GTA VI game executable.";
            if (!string.IsNullOrEmpty(gameExe) && File.Exists(gameExe)) {
                supported = string.Equals(Sha256File(gameExe), KnownGameHash, StringComparison.OrdinalIgnoreCase);
                message = supported
                    ? "GTA VI 1.0.2.1 verified. Choose your icon pack and click Install. Restart the game after changing packs."
                    : "This game executable does not match the supported 1.0.2.1 build. No files have been changed.";
            }
            bool isInstalled = state != null && state.ContainsKey("installed") && state["installed"] is bool && (bool)state["installed"];
            bool dxgiChanged = false, dxgiExternalUpdate = false;
            if (isInstalled) {
                var stHashes = state.ContainsKey("hashes") ? state["hashes"] as Dictionary<string, object> : null;
                string expectedDxgi = stHashes != null && stHashes.ContainsKey("Dxgi") ? Convert.ToString(stHashes["Dxgi"]) : "";
                if (!string.IsNullOrEmpty(expectedDxgi) && (!File.Exists(p.Dxgi) || !string.Equals(Sha256File(p.Dxgi), expectedDxgi, StringComparison.OrdinalIgnoreCase))) {
                    dxgiChanged = true;
                    dxgiExternalUpdate = File.Exists(p.Dxgi) && IsExternalDxgiProxy(p.Dxgi);
                    message += dxgiExternalUpdate
                        ? " External dxgi.dll update detected (e.g. Menyoo) — click Re-install Icons to re-chain it."
                        : " dxgi.dll is missing or was modified outside this installer — click Re-install Icons to restore it.";
                } else {
                    message += " Installed choice: " + Convert.ToString(state["style"]) + ".";
                }
            }

            Dictionary<string, object> darnerSettings = null;
            string inputModeSummary, inputModeWarning = "";
            if (features.engineKind == "darner") {
                darnerSettings = ReadDarnerSettings(runtimeRoot);
                inputModeSummary = Convert.ToString(darnerSettings["summary"]);
                inputModeWarning = Convert.ToString(darnerSettings["warning"]);
            } else if (features.nativeBindings) {
                inputModeSummary = "Native Larp bindings.ini (LARP_MNK_BINDINGS — keyboard/mouse and controller coexist)";
            } else if (features.enhanced) {
                inputModeSummary = "Enhanced Larp controls.ini (LARP_CONTROLS=mnk)";
            } else {
                inputModeSummary = "Legacy Larp (controller packs only)";
            }

            var keyboard = ReadKeyboardProfile(features, engineExe, runtimeRoot, bindingEdit);
            string kbSource = KeyboardSourceZip(resourcesDir);
            var art = GtaKeyboard.Keyboard.Generate(keyboard, kbSource, "text");
            var artIcons = GtaKeyboard.Keyboard.Generate(keyboard, kbSource, "icons");
            var artPink = GtaKeyboard.Keyboard.Generate(keyboard, kbSource, "pink");
            var artMint = GtaKeyboard.Keyboard.Generate(keyboard, kbSource, "mint");
            var details = new Dictionary<string, object> {
                { "mode", keyboard.mode }, { "enhanced", keyboard.enhanced }, { "inputSchema", keyboard.inputSchema },
                { "source", keyboard.source }, { "controlsPath", keyboard.controlsPath }, { "controlsSha256", keyboard.controlsSha256 },
                { "rows", keyboard.rows }, { "face", art.face }, { "controls", art.controls }, { "all", art.all },
                { "faceIcons", artIcons.face }, { "controlsIcons", artIcons.controls }, { "allIcons", artIcons.all },
                { "facePink", artPink.face }, { "controlsPink", artPink.controls }, { "allPink", artPink.all },
                { "faceMint", artMint.face }, { "controlsMint", artMint.controls }, { "allMint", artMint.all },
                { "inputModeSummary", inputModeSummary }, { "inputModeWarning", inputModeWarning }
            };
            return new Dictionary<string, object> {
                { "ok", true }, { "supported", supported }, { "engineKind", features.engineKind },
                { "engineExe", engineExe }, { "runtimeRoot", runtimeRoot }, { "gameExe", gameExe },
                { "keyboardProfile", details }, { "darnerSettings", darnerSettings },
                { "inputModeSummary", inputModeSummary }, { "inputModeWarning", inputModeWarning },
                { "hasInputBackup", File.Exists(p.InputManifest) }, { "installed", isInstalled },
                { "dxgiChanged", dxgiChanged }, { "dxgiExternalUpdate", dxgiExternalUpdate },
                { "installedStyle", isInstalled && state.ContainsKey("style") ? Convert.ToString(state["style"]) : "" },
                { "installedArtPack", isInstalled && state.ContainsKey("artPack") ? Convert.ToString(state["artPack"]) : "" },
                { "message", message }, { "launcher", p.Launcher }
            };
        }

        static Dictionary<string, object> Apply(string resourcesDir, string engineExe, string runtimeRoot, string gameExe, string style, string consoleProfile, string artPack, BindingEdit bindingEdit) {
            if (style == "Keyboard" && string.IsNullOrEmpty(artPack)) artPack = "keyboard-pc";
            var info = Inspect(resourcesDir, engineExe, runtimeRoot, gameExe, bindingEdit);
            if (!(bool)info["supported"]) throw new InvalidOperationException(Convert.ToString(info["message"]));

            EngineFeatures features;
            ResolveSelection(ref engineExe, ref runtimeRoot, ref gameExe, out features);
            EnsureClosed();
            var p = GetPaths(engineExe);
            var state = ReadState(p);
            CheckPaths(p, state, true);

            string dll = Path.Combine(resourcesDir, "button-icons-dxgi.dll");
            if (!File.Exists(dll)) dll = Path.Combine(resourcesDir, "payload", "button-icons-dxgi.dll");
            string manifestPath = Path.Combine(Path.GetDirectoryName(dll), "payload-manifest.json");
            if (!File.Exists(dll) || !File.Exists(manifestPath))
                throw new InvalidOperationException("Native icon-mod payload is missing. Use the complete portable folder or rebuild with Build-Native.ps1.");
            var json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            var payloadObj = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifestPath, Encoding.UTF8));
            string expectedDllHash = payloadObj != null && payloadObj.ContainsKey("sha256") ? Convert.ToString(payloadObj["sha256"]) : "";
            byte[] dllBytes = File.ReadAllBytes(dll);
            if (!string.Equals(Sha256Bytes(dllBytes), expectedDllHash, StringComparison.OrdinalIgnoreCase)
                || !Encoding.ASCII.GetString(dllBytes).Contains("LarpButtonIconsMarker"))
                throw new InvalidOperationException("Native payload verification failed.");

            bool wasInstalled = state != null && state.ContainsKey("installed") && state["installed"] is bool && (bool)state["installed"];
            byte[] original = null;
            string originalHash = "", originalBackup = "";
            bool rechainedExternal = false;
            if (wasInstalled) {
                var stHashes = state.ContainsKey("hashes") ? state["hashes"] as Dictionary<string, object> : null;
                string expectedDxgi = stHashes != null && stHashes.ContainsKey("Dxgi") ? Convert.ToString(stHashes["Dxgi"]) : "";
                if (!string.IsNullOrEmpty(expectedDxgi) && File.Exists(p.Dxgi)
                    && !string.Equals(Sha256File(p.Dxgi), expectedDxgi, StringComparison.OrdinalIgnoreCase)
                    && IsExternalDxgiProxy(p.Dxgi)) {
                    original = File.ReadAllBytes(p.Dxgi);
                    originalHash = Sha256Bytes(original);
                    Directory.CreateDirectory(p.Backups);
                    originalBackup = Path.Combine(p.Backups, "original-dxgi-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".dll");
                    File.WriteAllBytes(originalBackup, original);
                    if (!string.Equals(Sha256File(originalBackup), originalHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Updated external DXGI backup verification failed.");
                    rechainedExternal = true;
                } else {
                    originalHash = state.ContainsKey("originalDxgiHash") ? Convert.ToString(state["originalDxgiHash"]) : "";
                    originalBackup = state.ContainsKey("originalBackup") ? Convert.ToString(state["originalBackup"]) : "";
                }
            } else if (File.Exists(p.Dxgi)) {
                original = File.ReadAllBytes(p.Dxgi);
                originalHash = Sha256Bytes(original);
                Directory.CreateDirectory(p.Backups);
                originalBackup = Path.Combine(p.Backups, "original-dxgi-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".dll");
                File.WriteAllBytes(originalBackup, original);
                if (!string.Equals(Sha256File(originalBackup), originalHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Original DXGI backup verification failed.");
            }

            byte[] artBytes = null;
            string actualArtHash = "";
            GtaKeyboard.Profile keyboard = null;
            bool kbAuto, kbLegacy; string kbMode, kbColor;
            if (style == "Keyboard" && TryParseKeyboardPack(artPack, out kbAuto, out kbLegacy, out kbMode, out kbColor)) {
                keyboard = ReadKeyboardProfile(features, engineExe, runtimeRoot, bindingEdit);
                if (!kbAuto && !kbLegacy && !keyboard.enhanced)
                    throw new InvalidOperationException("This engine lacks PC keyboard/mouse support (or bindings.ini is missing). Select a compatible Larp or Darner engine to install keyboard/mouse icons.");
                if (kbLegacy && keyboard.enhanced)
                    throw new InvalidOperationException("This Enhanced engine uses PC bindings. Choose Auto or PC to generate matching icons.");
                var generated = GtaKeyboard.Keyboard.Generate(keyboard, KeyboardSourceZip(resourcesDir), kbMode, kbColor);
                artBytes = generated.pack;
                actualArtHash = generated.sha256;
            } else if (!string.IsNullOrEmpty(artPack)) {
                string artZip = Path.Combine(resourcesDir, "art-packs.zip");
                if (!File.Exists(artZip)) artZip = Path.Combine(resourcesDir, "assets", "art-packs.zip");
                using (var zip = ZipFile.OpenRead(artZip)) {
                    List<ArtChoice> catalog;
                    using (var sr = new StreamReader(zip.GetEntry("catalog.json").Open(), Encoding.UTF8))
                        catalog = json.Deserialize<List<ArtChoice>>(sr.ReadToEnd());
                    var matches = catalog.Where(c => string.Equals(c.id, artPack, StringComparison.Ordinal) && string.Equals(c.family, style, StringComparison.Ordinal)).ToList();
                    if (matches.Count != 1) throw new InvalidOperationException("The selected icon artwork is not in this release.");
                    var entry = zip.GetEntry(artPack + ".bin");
                    if (entry == null || entry.Length > 4194304) throw new InvalidOperationException("Invalid artwork size.");
                    using (var ms = new MemoryStream())
                    using (var es = entry.Open()) { es.CopyTo(ms); artBytes = ms.ToArray(); }
                    actualArtHash = Sha256Bytes(artBytes);
                    if (!string.Equals(actualArtHash, matches[0].sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Selected artwork checksum failed.");
                }
            } else if (style == "Switch") {
                throw new InvalidOperationException("Choose the Solid or Outline Switch artwork pack.");
            }

            var profileObj = new Dictionary<string, object> {
                { "appId", AppId }, { "schema", 2 }, { "engineKind", features.engineKind },
                { "engineExe", engineExe }, { "runtimeRoot", runtimeRoot }, { "gameExe", gameExe },
                { "style", style }, { "artPack", artPack }, { "consoleProfile", consoleProfile }
            };
            if (keyboard != null) {
                profileObj["keyboardMode"] = keyboard.mode;
                profileObj["inputSchema"] = keyboard.inputSchema;
                profileObj["controlsPath"] = keyboard.controlsPath;
                profileObj["controlsSha256"] = keyboard.controlsSha256;
            }

            var plan = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (original != null) plan[p.Chain] = original;
            string nativeStyle = !string.IsNullOrEmpty(artPack) ? "Pack" : style;
            plan[p.Config] = Utf8NoBom.GetBytes("; GTA VI Controller Icons - restart after changing packs.\r\nstyle=" + nativeStyle + "\r\npack=" + artPack + "\r\n");
            if (artBytes != null) plan[p.Art] = artBytes;
            else if (wasInstalled && state.ContainsKey("hashes") && state["hashes"] is Dictionary<string, object> && ((Dictionary<string, object>)state["hashes"]).ContainsKey("Art"))
                plan[p.Art] = null;
            plan[p.Profile] = Utf8NoBom.GetBytes(json.Serialize(profileObj));
            plan[p.Runner] = File.ReadAllBytes(Path.Combine(resourcesDir, "Run-Larp-With-Icons.ps1"));
            plan[p.Launcher] = Utf8NoBom.GetBytes("@echo off\r\npowershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File \"%~dp0button-icons-mod\\Run-Larp-With-Icons.ps1\"\r\n");
            plan[p.Dxgi] = dllBytes;
            // Clean up any stale self-copy left behind when an external installer
            // (e.g. Menyoo v3.1.8+) renamed our previous dxgi.dll to dxgi_chain.dll.
            string engineDir = Path.GetDirectoryName(engineExe);
            foreach (string staleName in new[] { "dxgi_chain.dll", "dxgi_orig.dll", "dxgi.dll.bak" }) {
                string stalePath = Path.Combine(engineDir, staleName);
                if (File.Exists(stalePath) && !IsReparsePoint(stalePath)
                    && Encoding.ASCII.GetString(File.ReadAllBytes(stalePath)).Contains("LarpButtonIconsMarker")) {
                    plan[stalePath] = null;
                }
            }

            var hashes = new Dictionary<string, object>();
            foreach (string key in new[] { "Dxgi", "Config", "Profile", "Runner", "Launcher" })
                hashes[key] = Sha256Bytes(plan[p.ByKey(key)]);
            if (artBytes != null) hashes["Art"] = actualArtHash;
            var record = new Dictionary<string, object> {
                { "appId", AppId }, { "installed", true }, { "style", style }, { "artPack", artPack },
                { "hashes", hashes }, { "originalDxgiHash", originalHash }, { "originalBackup", originalBackup },
                { "installedUtc", DateTime.UtcNow.ToString("o") }
            };
            plan[p.State] = Utf8NoBom.GetBytes(json.Serialize(record));

            if (features.engineKind == "darner") {
                string dsPath = Path.Combine(runtimeRoot, "darner-settings.txt");
                if (IsReparsePoint(dsPath)) throw new InvalidOperationException("Linked darner-settings.txt is not supported.");
                if (File.Exists(dsPath) || style == "Keyboard") {
                    var updates = new Dictionary<string, string> { { "DARNER_PROMPTS", "xbox" } };
                    if (style == "Keyboard") {
                        updates["DARNER_MNK"] = "1";
                        updates["DARNER_BINDINGS_ONLY"] = "1";
                        updates["DARNER_CONTROLS"] = "";
                    }
                    string existingText = File.Exists(dsPath) ? File.ReadAllText(dsPath, Encoding.UTF8) : "";
                    string updatedText = UpdateDarnerSettingsText(existingText, updates);
                    if (!string.Equals(updatedText, existingText, StringComparison.Ordinal)) {
                        EnsureInputBackup(p, "darnerSettings", dsPath);
                        plan[dsPath] = Utf8NoBom.GetBytes(updatedText);
                    }
                }
            }
            if (bindingEdit != null) {
                if (!string.Equals(Sha256File(bindingEdit.Path), bindingEdit.ExpectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Bindings changed during editing. Reopen the editor before saving.");
                EnsureInputBackup(p, "bindings", bindingEdit.Path);
                plan[bindingEdit.Path] = bindingEdit.Bytes;
            }

            RunTransaction(p, plan);

            string message = "Installed " + style + " icons. Restart using your usual launcher. Use Restore Icons to undo the artwork mod. Your saves and shader caches are kept.";
            if (keyboard != null && keyboard.mode == "PC") {
                if (features.engineKind == "darner") {
                    message = "Installed Darner Keyboard + Mouse icons and enabled DARNER_MNK=1, DARNER_BINDINGS_ONLY=1, CONTROLS=Auto (controller coexistence kept) and DARNER_PROMPTS=xbox in darner-settings.txt. Restart with Launch-Darner-Official.cmd or Launch Game.";
                } else {
                    string cfgName = keyboard.inputSchema == "native-bindings" ? "bindings.ini" : "controls.ini";
                    message = "Installed PC keyboard/mouse icons matched to your bindings. Use Launch-CNF.cmd or Launch Game to start. Reapply the pack after editing " + cfgName + ".";
                }
            }
            if (rechainedExternal) message += " Re-chained updated external dxgi.dll (e.g. Menyoo).";
            return new Dictionary<string, object> {
                { "ok", true }, { "supported", true }, { "installed", true }, { "engineKind", features.engineKind },
                { "engineExe", engineExe }, { "runtimeRoot", runtimeRoot }, { "gameExe", gameExe },
                { "launcher", p.Launcher }, { "message", message }
            };
        }

        static Dictionary<string, object> SaveBindings(string resourcesDir, string engineExe, string runtimeRoot, string gameExe, string consoleProfile, string artPack, string bindingsDraft, string expectedHash) {
            EngineFeatures features;
            ResolveSelection(ref engineExe, ref runtimeRoot, ref gameExe, out features);
            EnsureClosed();
            if (!features.nativeBindings && !features.darnerBindings)
                throw new InvalidOperationException("The bindings editor supports native Larp and Darner bindings.ini.");
            var current = ReadKeyboardProfile(features, engineExe, runtimeRoot, null);
            if ((current.inputSchema != "native-bindings" && current.inputSchema != "darner-bindings") || string.IsNullOrEmpty(current.controlsPath))
                throw new InvalidOperationException("Select a runtime with an existing bindings.ini first.");
            string target = Path.GetFullPath(current.controlsPath);
            if (!string.Equals(Path.GetExtension(target), ".ini", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only the selected bindings INI file can be edited.");
            for (string walk = target; !string.IsNullOrEmpty(walk); walk = Path.GetDirectoryName(walk)) {
                if (IsReparsePoint(walk)) throw new InvalidOperationException("The bindings path contains a link; select its actual runtime folder.");
            }
            if (string.IsNullOrEmpty(expectedHash) || !Regex.IsMatch(expectedHash, "^[a-fA-F0-9]{64}$")
                || !string.Equals(Sha256File(target), expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Bindings changed since the editor opened. Reopen it before saving.");
            if (string.IsNullOrEmpty(bindingsDraft) || !File.Exists(bindingsDraft))
                throw new InvalidOperationException("Missing bindings draft.");
            var profile = features.darnerBindings ? GtaKeyboard.Keyboard.Darner(bindingsDraft) : GtaKeyboard.Keyboard.Native(bindingsDraft);
            profile.controlsPath = target;
            profile.source = target;
            var edit = new BindingEdit { Path = target, ExpectedHash = expectedHash, Bytes = File.ReadAllBytes(bindingsDraft), Profile = profile };
            string chosenPack = !string.IsNullOrEmpty(artPack) && artPack.StartsWith("keyboard-", StringComparison.Ordinal) ? artPack : "keyboard-pc";
            var result = Apply(resourcesDir, engineExe, runtimeRoot, gameExe, "Keyboard", consoleProfile, chosenPack, edit);
            result["message"] = "Bindings saved and matching keyboard/mouse icons installed. Original bindings/settings are backed up separately (use Restore Input Settings to revert them). Restart the game to use the changes.";
            return result;
        }

        static Dictionary<string, object> RestoreInput(string engineExe, string runtimeRoot, string gameExe) {
            EngineFeatures features;
            ResolveSelection(ref engineExe, ref runtimeRoot, ref gameExe, out features);
            EnsureClosed();
            var p = GetPaths(engineExe);
            if (!File.Exists(p.InputManifest)) throw new InvalidOperationException("No saved input settings or bindings backup exists for this engine.");
            var json = new JavaScriptSerializer();
            var manifest = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p.InputManifest, Encoding.UTF8));
            if (manifest == null || !manifest.ContainsKey("appId") || Convert.ToString(manifest["appId"]) != AppId)
                throw new InvalidOperationException("Unrecognized input backup record; no files were changed.");
            var files = manifest.ContainsKey("files") ? manifest["files"] as Dictionary<string, object> : null;
            if (files == null || files.Count == 0) throw new InvalidOperationException("Input backup manifest is empty.");
            var plan = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var restoredNames = new List<string>();
            string backupRoot = Path.GetFullPath(p.InputBackups).TrimEnd('\\') + "\\";
            foreach (var kv in files) {
                var entry = kv.Value as Dictionary<string, object>;
                if (entry == null) continue;
                string target = Path.GetFullPath(Convert.ToString(entry["target"]));
                if (IsReparsePoint(target)) throw new InvalidOperationException("Linked input target is not supported: " + target);
                bool existed = entry.ContainsKey("existed") && entry["existed"] is bool && (bool)entry["existed"];
                if (existed) {
                    string bak = Path.GetFullPath(Convert.ToString(entry["backup"]));
                    if (!bak.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Input backup is outside the mod backup folder.");
                    string expectedSha = Convert.ToString(entry["sha256"]);
                    if (IsReparsePoint(bak) || !File.Exists(bak) || !string.Equals(Sha256File(bak), expectedSha, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Input backup checksum verification failed.");
                    plan[target] = File.ReadAllBytes(bak);
                } else {
                    plan[target] = null;
                }
                restoredNames.Add(Path.GetFileName(target));
            }
            if (plan.Count == 0) throw new InvalidOperationException("Input backup manifest is empty.");
            RunTransaction(p, plan);
            return new Dictionary<string, object> {
                { "ok", true }, { "restored", restoredNames },
                { "message", "Restored original input files (" + string.Join(", ", restoredNames) + "). Installed icon artwork was left untouched; reapply Keyboard + Mouse if you want icons regenerated to match." }
            };
        }

        static Dictionary<string, object> Remove(string engineExe, string runtimeRoot, string gameExe) {
            EngineFeatures features;
            ResolveSelection(ref engineExe, ref runtimeRoot, ref gameExe, out features);
            EnsureClosed();
            var p = GetPaths(engineExe);
            var state = ReadState(p);
            bool isInstalled = state != null && state.ContainsKey("installed") && state["installed"] is bool && (bool)state["installed"];
            if (!isInstalled) return new Dictionary<string, object> { { "ok", true }, { "installed", false }, { "message", "No installed icon mod found." } };
            // A Menyoo update can replace the icon proxy in dxgi.dll while leaving
            // the install record and old chain copy behind.  That DLL is a trusted
            // external proxy; preserve it and remove only icon-owned files.
            bool externalDxgi = File.Exists(p.Dxgi) && IsExternalDxgiProxy(p.Dxgi);
            CheckPaths(p, state, externalDxgi);
            var plan = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            string origHash = state.ContainsKey("originalDxgiHash") ? Convert.ToString(state["originalDxgiHash"]) : "";
            if (!string.IsNullOrEmpty(origHash)) {
                string original = Path.GetFullPath(Convert.ToString(state["originalBackup"]));
                string backupsRoot = Path.GetFullPath(p.Backups).TrimEnd('\\') + "\\";
                if (!original.StartsWith(backupsRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Original backup is outside the mod backup folder.");
                if (IsReparsePoint(original) || !File.Exists(original) || !string.Equals(Sha256File(original), origHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Original DXGI backup verification failed.");
                if (!externalDxgi) plan[p.Dxgi] = File.ReadAllBytes(original);
            } else {
                plan[p.Dxgi] = null;
            }
            foreach (string key in new[] { "Chain", "Config", "Profile", "Runner", "Launcher", "Art" })
                plan[p.ByKey(key)] = null;
            state["installed"] = false;
            plan[p.State] = Utf8NoBom.GetBytes(new JavaScriptSerializer().Serialize(state));
            RunTransaction(p, plan);
            return new Dictionary<string, object> {
                { "ok", true }, { "installed", false },
                { "message", externalDxgi
                    ? "Icon artwork removed. The current recognized Menyoo dxgi.dll was preserved; the stale icon chain and icon files were removed. Edited bindings and input settings were kept."
                    : "Icon artwork removed and original DXGI/Menyoo restored exactly. Edited bindings and input settings were kept (use Restore Input Settings to revert those separately)." }
            };
        }

        // Explicit user-confirmed escape hatch for a proxy replaced by another
        // mod.  It never overwrites that DLL: it copies it into the installer
        // backup directory, then removes only files recorded as icon-owned.
        static Dictionary<string, object> ForceRemove(string engineExe, string runtimeRoot, string gameExe) {
            ResolveSelection(ref engineExe, ref runtimeRoot, ref gameExe, out _);
            EnsureClosed();
            var p = GetPaths(engineExe);
            var state = ReadState(p);
            if (state == null || !(state.ContainsKey("installed") && state["installed"] is bool && (bool)state["installed"]))
                return new Dictionary<string, object> { { "ok", true }, { "installed", false }, { "message", "No installed icon mod found." } };
            Directory.CreateDirectory(p.Backups);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            var preserved = new List<string>();
            foreach (string source in new[] { p.Dxgi, p.Chain }) {
                if (!File.Exists(source) || IsReparsePoint(source)) continue;
                string target = Path.Combine(p.Backups, "force-preserved-" + stamp + "-" + Path.GetFileName(source));
                File.Copy(source, target, false);
                preserved.Add(target);
            }
            var plan = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in new[] { "Dxgi", "Chain", "Config", "Profile", "Runner", "Launcher", "Art" })
                plan[p.ByKey(key)] = null;
            state["installed"] = false;
            plan[p.State] = Utf8NoBom.GetBytes(new JavaScriptSerializer().Serialize(state));
            RunTransaction(p, plan);
            return new Dictionary<string, object> {
                { "ok", true }, { "installed", false },
                { "message", "Forced icon removal completed. The existing DXGI/proxy files were preserved in the installer backup folder (" + string.Join(", ", preserved.Select(Path.GetFileName)) + "). Reinstall Menyoo or the other proxy if needed." }
            };
        }

        public static Dictionary<string, object> Execute(string resourcesDir, string action, string engineExe, string runtimeRoot, string gameExe, string style, string consoleProfile, string artPack = "", string bindingsDraft = "", string expectedHash = "") {
            switch (action) {
                case "Inspect": return Inspect(resourcesDir, engineExe, runtimeRoot, gameExe, null);
                case "Apply": return Apply(resourcesDir, engineExe, runtimeRoot, gameExe, style, consoleProfile, artPack, null);
                case "Remove": return Remove(engineExe, runtimeRoot, gameExe);
                case "ForceRemove": return ForceRemove(engineExe, runtimeRoot, gameExe);
                case "SaveBindings": return SaveBindings(resourcesDir, engineExe, runtimeRoot, gameExe, consoleProfile, artPack, bindingsDraft, expectedHash);
                case "RestoreInput": return RestoreInput(engineExe, runtimeRoot, gameExe);
                default: throw new InvalidOperationException("Unknown action: " + action);
            }
        }
    }
}
