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

namespace OpenProStreetLauncher
{
    readonly struct DiagnosticsResult
    {
        public DiagnosticsResult(int filesIncluded, long totalBytes, List<string> entries)
        {
            FilesIncluded = filesIncluded;
            TotalBytes = totalBytes;
            Entries = entries;
        }

        public int FilesIncluded { get; }
        public long TotalBytes { get; }
        public List<string> Entries { get; }
    }

    // Collects everything needed to fix a problem on someone else's machine into one shareable zip:
    // a summary with automatic findings, every config (passwords redacted), an inventory of the game
    // folder with versions and hashes, the client's log and crash reports, the launcher's record of
    // how the game exited, and on Windows the system's own crash records (Event Log, WER, dumps).
    // Account passwords, tokens and identity.key are never included.
    static class Diagnostics
    {
        const long MaxEntryBytes = 8L * 1024 * 1024;
        const long MaxDumpBytes = 24L * 1024 * 1024;
        const int MaxInventoryFiles = 600;
        public const string LaunchLogName = "launches.log";
        const int MaxLaunchLogLines = 200;

        public static string DefaultFileName()
        {
            return "openprostreet-diagnostics-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".zip";
        }

        internal static bool IsSensitiveFile(string fileName)
        {
            string name = (Path.GetFileName(fileName) ?? "").Trim();
            if (name.Length == 0) return true;
            if (name.EndsWith(".key", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.EndsWith(".pem", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool IsDump(string name) =>
            name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".mdmp", StringComparison.OrdinalIgnoreCase);

        // Keeps all settings intact while masking [Account] Password=... regardless of casing or comments.
        public static string RedactClientIni(string rawText) => RedactIni(rawText, (section, key) =>
            string.Equals(section, "Account", StringComparison.OrdinalIgnoreCase) && string.Equals(key, "Password", StringComparison.OrdinalIgnoreCase));

        // For other plugins' configs: masks any value whose key names a password, token or secret.
        public static string RedactAnyIni(string rawText) => RedactIni(rawText, (section, key) =>
            Regex.IsMatch(key, "password|passwd|token|secret|apikey|api_key", RegexOptions.IgnoreCase) ||
            (string.Equals(section, "Account", StringComparison.OrdinalIgnoreCase) && string.Equals(key, "Password", StringComparison.OrdinalIgnoreCase)));

        static string RedactIni(string rawText, Func<string, string, bool> sensitive)
        {
            if (string.IsNullOrEmpty(rawText)) return "";
            string newline = rawText.Contains("\r\n") ? "\r\n" : "\n";
            string[] lines = rawText.Replace("\r\n", "\n").Split('\n');
            bool trailingNewline = rawText.EndsWith("\n");
            int count = trailingNewline && lines.Length > 0 && lines[^1].Length == 0 ? lines.Length - 1 : lines.Length;
            StringBuilder sb = new StringBuilder(rawText.Length);
            string section = "";

            for (int i = 0; i < count; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();
                if (trimmed.StartsWith('[') && trimmed.Contains(']'))
                {
                    section = trimmed.Substring(1, trimmed.IndexOf(']') - 1).Trim();
                }
                else if (!trimmed.StartsWith(';') && !trimmed.StartsWith('#'))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && sensitive(section, line.Substring(0, eq).Trim()))
                    {
                        string val = line.Substring(eq + 1).Trim();
                        line = line.Substring(0, eq + 1) + (val.Length > 0 ? "<redacted>" : "");
                    }
                }
                sb.Append(line);
                if (i + 1 < count || trailingNewline) sb.Append(newline);
            }
            return sb.ToString();
        }

        // ---- Launch history: how the game ended each time the launcher started it ----

        public static string ExitCodeName(int code)
        {
            switch (unchecked((uint)code))
            {
                case 0: return "normal exit";
                case 1: return "exit code 1";
                case 0xC0000005: return "crash: ACCESS_VIOLATION";
                case 0xC0000409: return "crash: STACK_BUFFER_OVERRUN / fail fast";
                case 0xC00000FD: return "crash: STACK_OVERFLOW";
                case 0xC0000374: return "crash: HEAP_CORRUPTION";
                case 0xC000001D: return "crash: ILLEGAL_INSTRUCTION";
                case 0xC0000094: return "crash: INT_DIVIDE_BY_ZERO";
                case 0xC0000135: return "failed to start: a DLL is missing (DLL_NOT_FOUND)";
                case 0xC0000139: return "failed to start: ENTRYPOINT_NOT_FOUND";
                case 0xC0000142: return "failed to start: DLL_INIT_FAILED";
                case 0xC000007B: return "failed to start: INVALID_IMAGE_FORMAT (32/64-bit DLL mix-up)";
                case 0x80000003: return "crash: BREAKPOINT";
                case 0xE06D7363: return "crash: unhandled C++ exception";
                case 0x40010004: return "killed (DBG_TERMINATE_PROCESS)";
                case 0xC000013A: return "closed by Ctrl+C / console close";
                default:
                    return (unchecked((uint)code) & 0xC0000000) == 0xC0000000 ? "crash: NTSTATUS error" : "exit code " + code;
            }
        }

        public static bool IsCrashExit(int code) => (unchecked((uint)code) & 0xC0000000) == 0xC0000000 || unchecked((uint)code) == 0x80000003 || unchecked((uint)code) == 0xE06D7363;

        public static void RecordGameExit(string dataDir, DateTime started, DateTime ended, int exitCode, string how)
        {
            try
            {
                Directory.CreateDirectory(dataDir);
                string path = Path.Combine(dataDir, LaunchLogName);
                List<string> lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
                lines.Add($"{started:yyyy-MM-dd HH:mm:ss}  ran {(ended - started).TotalSeconds,7:0.0}s  exit 0x{unchecked((uint)exitCode):X8}  {ExitCodeName(exitCode)}  ({how})");
                if (lines.Count > MaxLaunchLogLines) lines = lines.Skip(lines.Count - MaxLaunchLogLines).ToList();
                File.WriteAllLines(path, lines);
            }
            catch (Exception) { }
        }

        // ---- The bundle ----

        public static DiagnosticsResult CreateBundle(string gameDir, string destinationZipPath, IEnumerable<string> extraAppDataDirs = null)
        {
            if (string.IsNullOrWhiteSpace(destinationZipPath))
                throw new ArgumentException("Destination path is required.", nameof(destinationZipPath));

            string parent = Path.GetDirectoryName(Path.GetFullPath(destinationZipPath));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

            List<string> entries = new List<string>();
            List<string> problems = new List<string>(); // what went wrong while collecting, so gaps aren't mistaken for absence
            long totalBytes = 0;

            string tempZip = destinationZipPath + ".tmp";
            if (File.Exists(tempZip)) File.Delete(tempZip);

            try
            {
                using (FileStream fs = File.Create(tempZip))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    void AddTextEntry(string entryName, string content)
                    {
                        if (entries.Contains(entryName)) return;
                        byte[] data = Encoding.UTF8.GetBytes(content ?? "");
                        ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                        using Stream s = entry.Open();
                        s.Write(data, 0, data.Length);
                        entries.Add(entryName);
                        totalBytes += data.Length;
                    }

                    void AddFileEntry(string entryName, string sourcePath)
                    {
                        if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath) || IsSensitiveFile(sourcePath)) return;
                        if (entries.Contains(entryName)) return;
                        try
                        {
                            using FileStream src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                            long len = src.Length;
                            // A cut dump can't be opened, so a dump is whole or left out.
                            if (IsDump(sourcePath) && len > MaxDumpBytes)
                            {
                                problems.Add($"skipped {sourcePath}: {len / (1024 * 1024)} MB dump is over the limit");
                                return;
                            }
                            ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                            using Stream dst = entry.Open();
                            if (len <= MaxEntryBytes || IsDump(sourcePath))
                            {
                                src.CopyTo(dst);
                                totalBytes += len;
                            }
                            else
                            {
                                // Keep the newest tail for oversized log files so crashes are never clipped off.
                                byte[] header = Encoding.UTF8.GetBytes($"[Truncated: showing last {MaxEntryBytes} of {len} bytes]\n");
                                dst.Write(header, 0, header.Length);
                                src.Seek(-MaxEntryBytes, SeekOrigin.End);
                                src.CopyTo(dst);
                                totalBytes += header.Length + MaxEntryBytes;
                            }
                            entries.Add(entryName);
                        }
                        catch (Exception e) { problems.Add($"couldn't read {sourcePath}: {e.Message}"); }
                    }

                    void Try(string what, Action action)
                    {
                        try { action(); }
                        catch (Exception e) { problems.Add(what + ": " + e.Message); }
                    }

                    List<string> appDataDirs = FindAppDataDirs(extraAppDataDirs).ToList();
                    bool haveGame = !string.IsNullOrEmpty(gameDir) && Directory.Exists(gameDir);

                    AddTextEntry("summary.txt", BuildSummary(gameDir, appDataDirs));

                    if (haveGame)
                    {
                        string scripts = Game.ScriptsDir(gameDir);
                        string clientIni = Game.FindFile(scripts, Game.ClientIni);
                        if (clientIni != null && File.Exists(clientIni))
                            Try("client ini", () => AddTextEntry("config/" + Path.GetFileName(clientIni), RedactClientIni(File.ReadAllText(clientIni))));

                        string multifixIni = ConsoleWindow.IniPath(gameDir);
                        if (multifixIni != null) AddFileEntry("config/" + Path.GetFileName(multifixIni), multifixIni);

                        // Every other plugin's config too: a third-party plugin is a common cause.
                        foreach ((string dir, string prefix) in new[] { (scripts, "config/"), (gameDir, "config/game/") })
                        {
                            if (!Directory.Exists(dir)) continue;
                            Try("ini files in " + dir, () =>
                            {
                                foreach (string ini in Directory.GetFiles(dir, "*.ini"))
                                {
                                    string name = Path.GetFileName(ini);
                                    if (IsSensitiveFile(name) || entries.Contains("config/" + name)) continue;
                                    if (new FileInfo(ini).Length > MaxEntryBytes) continue;
                                    AddTextEntry(prefix + name, RedactAnyIni(File.ReadAllText(ini)));
                                }
                            });
                        }

                        Try("file inventory", () => AddTextEntry("files.txt", BuildInventory(gameDir)));

                        CollectLogs(gameDir, "game", AddFileEntry);
                        if (Directory.Exists(scripts)) CollectLogs(scripts, "scripts", AddFileEntry);
                    }

                    int appIdx = 0;
                    foreach (string dir in appDataDirs)
                    {
                        string prefix = appIdx == 0 ? "appdata" : $"appdata-{appIdx}";
                        CollectAppDataFiles(dir, prefix, AddFileEntry);
                        CollectNewest(Path.Combine(dir, "crashes"), "crash-*.txt", 8, prefix + "/crashes", AddFileEntry);
                        CollectNewest(Path.Combine(dir, "crashes"), "crash-*.dmp", 2, prefix + "/crashes", AddFileEntry);
                        appIdx++;
                    }

                    Try("system info", () => AddTextEntry("system.txt", BuildSystemInfo(gameDir)));

                    if (OperatingSystem.IsWindows())
                    {
                        Try("Windows Event Log", () => AddTextEntry("windows/events.txt", QueryCrashEvents()));
                        Try("Windows Error Reporting", () => CollectWer(AddFileEntry));
                        string crashDumps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");
                        CollectNewest(crashDumps, "nfs.exe*.dmp", 1, "windows/crashdumps", AddFileEntry);
                        if (haveGame) Try("VirtualStore", () => CollectVirtualStore(gameDir, AddTextEntry));
                    }
                    else
                    {
                        // PROTON_LOG=1 writes steam-<appid>.log to the home folder.
                        CollectNewest(LauncherSettings.Home, "steam-*.log", 2, "proton", AddFileEntry);
                    }

                    if (problems.Count > 0) AddTextEntry("collection-problems.txt", string.Join(Environment.NewLine, problems) + Environment.NewLine);
                }

                File.Move(tempZip, destinationZipPath, true);
            }
            catch
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch (Exception) { }
                throw;
            }

            return new DiagnosticsResult(entries.Count, totalBytes, entries);
        }

        static void CollectLogs(string dir, string archivePrefix, Action<string, string> addFile)
        {
            string[] files;
            try { files = Directory.GetFiles(dir); }
            catch (Exception) { return; }

            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (IsSensitiveFile(name)) continue;
                bool isLog = name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || IsDump(name);
                if (!isLog) continue;
                addFile(archivePrefix + "/" + name, file);
            }
        }

        static void CollectAppDataFiles(string dir, string archivePrefix, Action<string, string> addFile)
        {
            string[] files;
            try { files = Directory.GetFiles(dir, "*", SearchOption.TopDirectoryOnly); }
            catch (Exception) { return; }

            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (IsSensitiveFile(name)) continue;
                if (string.Equals(name, "event_catalog.json", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                addFile(archivePrefix + "/" + name, file);
            }
        }

        static void CollectNewest(string dir, string pattern, int count, string archivePrefix, Action<string, string> addFile)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles(pattern).OrderByDescending(f => f.LastWriteTimeUtc).Take(count))
                    addFile(archivePrefix + "/" + f.Name, f.FullName);
            }
            catch (Exception) { }
        }

        static IEnumerable<string> FindAppDataDirs(IEnumerable<string> extraDirs)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Consider(string candidate, List<string> list)
            {
                if (string.IsNullOrWhiteSpace(candidate) || !Directory.Exists(candidate)) return;
                string full = Path.GetFullPath(candidate);
                if (seen.Add(full)) list.Add(full);
            }

            List<string> results = new List<string>();
            if (extraDirs != null)
            {
                foreach (string d in extraDirs) Consider(d, results);
                return results;
            }

            if (OperatingSystem.IsWindows())
            {
                Consider(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenProStreet"), results);
            }
            else
            {
                Consider(LauncherSettings.ConfigDir, results);
                Consider(LauncherSettings.DataDir, results);
                string prefixUsers = Path.Combine(WinePrefix.DriveC(LauncherSettings.PrefixDir), "users");
                if (Directory.Exists(prefixUsers))
                {
                    try
                    {
                        foreach (string userDir in Directory.GetDirectories(prefixUsers))
                        {
                            Consider(Path.Combine(userDir, "AppData", "Local", "OpenProStreet"), results);
                        }
                    }
                    catch (Exception) { }
                }
            }
            return results;
        }

        // ---- Summary and findings ----

        static string BuildSummary(string gameDir, List<string> appDataDirs)
        {
            StringBuilder sb = new StringBuilder();
            Version launcherVer = typeof(Diagnostics).Assembly.GetName().Version;
            sb.AppendLine("OpenProStreet Diagnostics Summary");
            sb.AppendLine("Generated (UTC): " + DateTime.UtcNow.ToString("O"));
            sb.AppendLine("Launcher Version: " + (launcherVer != null ? launcherVer.ToString() : "unknown"));
            sb.AppendLine("Launcher Client Branch: " + SafeGet(() => LauncherSettings.ClientBranch));
            sb.AppendLine("OS: " + RuntimeInformation.OSDescription);
            sb.AppendLine("Arch: " + RuntimeInformation.OSArchitecture);
            sb.AppendLine("Game Dir: " + (string.IsNullOrEmpty(gameDir) ? "(not set)" : gameDir));

            if (!string.IsNullOrEmpty(gameDir) && Directory.Exists(gameDir))
            {
                string exe = Game.ExePath(gameDir);
                sb.AppendLine("nfs.exe: " + (exe ?? "(missing)"));
                if (exe != null)
                {
                    sb.AppendLine("Supported Exe (v1.1): " + Game.IsSupportedExe(exe));
                    sb.AppendLine("Console Subsystem: " + (ConsoleWindow.Shown(gameDir)?.ToString() ?? "unknown"));
                    sb.AppendLine("Framerate Uncapped: " + (Framerate.Uncapped(gameDir)?.ToString() ?? "unknown"));
                }

                string scripts = Game.ScriptsDir(gameDir);
                string clientAsi = Game.FindFile(scripts, Game.ClientAsi);
                sb.AppendLine("Client ASI: " + (clientAsi != null ? (Game.ProductVersionOf(clientAsi) ?? Game.FileVersionOf(clientAsi)?.ToString() ?? "present") : "(missing)"));
                sb.AppendLine("Client INI: " + (Game.FindFile(scripts, Game.ClientIni) != null ? "present" : "(missing: the client runs on defaults)"));
                string loader = Game.FindFile(gameDir, Game.Loader);
                sb.AppendLine("dinput8.dll: " + (loader != null ? (Game.ProductVersionOf(loader) ?? "present, no version") : "(missing)"));
                if (Directory.Exists(scripts))
                {
                    try
                    {
                        List<string> plugins = Directory.GetFiles(scripts, "*.asi").Select(Path.GetFileName).ToList();
                        plugins.Sort(StringComparer.OrdinalIgnoreCase);
                        sb.AppendLine("Scripts ASIs: " + (plugins.Count > 0 ? string.Join(", ", plugins) : "(none)"));
                    }
                    catch (Exception) { }
                }
            }

            // How the game ended the last few times the launcher started it.
            foreach (string dir in appDataDirs)
            {
                string launches = Path.Combine(dir, LaunchLogName);
                if (!File.Exists(launches)) continue;
                string[] last = SafeGet(() => File.ReadAllLines(launches).TakeLast(5).ToArray()) ?? Array.Empty<string>();
                if (last.Length == 0) continue;
                sb.AppendLine();
                sb.AppendLine("Last game launches:");
                foreach (string l in last) sb.AppendLine("  " + l);
                break;
            }

            // The newest client crash report's headline, so the cause is on the first page.
            FileInfo newestCrash = appDataDirs
                .Select(d => Path.Combine(d, "crashes"))
                .Where(Directory.Exists)
                .SelectMany(d => SafeGet(() => new DirectoryInfo(d).GetFiles("crash-*.txt")) ?? Array.Empty<FileInfo>())
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (newestCrash != null)
            {
                sb.AppendLine();
                sb.AppendLine($"Newest client crash report: {newestCrash.Name} ({newestCrash.LastWriteTime:yyyy-MM-dd HH:mm})");
                foreach (string l in (SafeGet(() => File.ReadLines(newestCrash.FullName).Take(9).ToArray()) ?? Array.Empty<string>()).Skip(1))
                    sb.AppendLine("  " + l);
            }

            if (OperatingSystem.IsWindows())
            {
                List<string> crashes = SafeGet(() => RecentGameCrashes(10)) ?? new List<string>();
                sb.AppendLine();
                sb.AppendLine("Recent nfs.exe crashes (Windows Event Log):");
                if (crashes.Count == 0) sb.AppendLine("  (none in the last 14 days)");
                foreach (string c in crashes) sb.AppendLine("  " + c);
            }

            List<string> findings = Findings(gameDir, appDataDirs);
            sb.AppendLine();
            sb.AppendLine("Findings:");
            if (findings.Count == 0) sb.AppendLine("  (nothing unusual detected)");
            foreach (string f in findings) sb.AppendLine("  - " + f);

            return sb.ToString();
        }

        // Things known to break the game, checked automatically.
        internal static List<string> Findings(string gameDir, IEnumerable<string> appDataDirs)
        {
            List<string> found = new List<string>();
            bool haveGame = !string.IsNullOrEmpty(gameDir) && Directory.Exists(gameDir);
            if (!haveGame)
            {
                found.Add("No game folder is set.");
                return found;
            }

            string scripts = Game.ScriptsDir(gameDir);
            string exe = Game.ExePath(gameDir);
            if (exe == null) found.Add("nfs.exe is missing.");
            else if (!Game.IsSupportedExe(exe)) found.Add("nfs.exe is not the unpacked v1.1 the client needs.");
            if (!Game.HasGameData(gameDir))
                found.Add(Game.IsDiscCopy(gameDir)
                    ? "NO GAME DATA: this folder is a copy of the DVD (Group*.cab installer archives), not an installed game. GLOBAL/CARS/TRACKS are missing, so nfs.exe crashes at start (nfs.exe+0x2D98C1). Install the game and point the launcher at the installed folder."
                    : "NO GAME DATA: GLOBAL\\GlobalMemoryFile.bin is missing, so nfs.exe crashes at start (nfs.exe+0x2D98C1).");
            string loaderPath = Game.FindFile(gameDir, Game.Loader);
            if (loaderPath == null) found.Add("dinput8.dll (Ultimate ASI Loader) is missing, so no plugin loads.");
            else if (Game.PeMachine(loaderPath) != Game.MachineX86)
                found.Add($"dinput8.dll is not 32-bit (PE machine 0x{Game.PeMachine(loaderPath):X}, the x64 Ultimate ASI Loader?): the game can't load it, so no plugin (OpenProStreet, MultiFix) runs. The launcher's Replace button installs the Win32 one.");
            if (Game.FindFile(scripts, Game.MultiFixAsi) != null && Game.VcRuntimeX86Missing(gameDir))
                found.Add("The 32-bit (x86) Visual C++ 2015-2022 runtime is missing (no x86 vcruntime140.dll in SysWOW64), so XNFSPS-MultiFix.asi fails to load (often error 193 when an x64 copy from PATH, e.g. Python, is found instead) and its crash fixes don't run. Install " + Game.VcRedistX86Url + ".");
            if (Game.FindFile(scripts, Game.ClientAsi) == null) found.Add("OpenProStreetClient.asi is missing from scripts.");
            if (Game.FindFile(scripts, Game.DiscordSdk) == null && Game.FindFile(gameDir, Game.DiscordSdk) == null)
                found.Add("discord_game_sdk.dll is missing next to the client.");
            if (Game.HasGameData(gameDir))
            {
                List<string> unpatched = UnpatchedDataFiles(gameDir);
                if (unpatched.Count == PatchedDataFiles.Length)
                    found.Add("GAME DATA IS NOT 1.1: none of the data files the official 1.1 patch replaces match it (" + string.Join(", ", unpatched) +
                              "). The unpacked 1.1 nfs.exe crashes at start on 1.0 data (nfs.exe+0x2D4D18). Install the official 1.1 patch on the game, then use the unpacked 1.1 exe.");
                else if (unpatched.Count > 0)
                    found.Add("GAME DATA IS PARTLY 1.1: some files the official 1.1 patch replaces match it, these don't: " + string.Join(", ", unpatched) +
                              ". A mix of 1.0 and 1.1 data (an incomplete patch, or 1.1 files copied over a 1.0 install) crashes at start in nfs.exe+0x2D3E40..0x2D3E4E or +0x2D4D18. Reinstall the game and apply the complete official 1.1 patch.");
            }
            if (Game.FindFile(scripts, Game.ClientIni) == null) found.Add("OpenProStreetClient.ini doesn't exist: the client runs on defaults (never saved in launcher Settings).");

            try
            {
                string[] rootAsis = Directory.GetFiles(gameDir, "*.asi");
                if (rootAsis.Length > 0) found.Add("ASI plugins in the game folder itself (also loaded): " + string.Join(", ", rootAsis.Select(Path.GetFileName)));
                if (Directory.Exists(scripts))
                {
                    string[] known = { Game.ClientAsi, Game.MultiFixAsi, Game.XtendedInputAsi, Game.HdReflectionsAsi };
                    string[] extra = Directory.GetFiles(scripts, "*.asi").Select(Path.GetFileName)
                        .Where(n => !known.Contains(n, StringComparer.OrdinalIgnoreCase)).ToArray();
                    if (extra.Length > 0) found.Add("Third-party ASI plugins in scripts: " + string.Join(", ", extra));
                    string[] duplicates = Directory.GetFiles(scripts, "*", SearchOption.AllDirectories)
                        .Select(Path.GetFileName)
                        .Where(n => n.StartsWith("OpenProStreetClient", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                        .ToArray();
                    if (duplicates.Length > 1) found.Add("More than one OpenProStreetClient*.asi: " + string.Join(", ", duplicates));
                }
                string[] hooks = { "d3d9.dll", "d3d8.dll", "dsound.dll", "winmm.dll", "version.dll", "dxgi.dll", "xinput1_3.dll", "binkw32.dll.bak", "vorbisFile.dll" };
                string[] present = hooks.Where(h => Game.FindFile(gameDir, h) != null).ToArray();
                if (present.Length > 0) found.Add("DLLs in the game folder that load into the game: " + string.Join(", ", present));
            }
            catch (Exception) { }

            if (OperatingSystem.IsWindows())
            {
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                string programFiles64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if ((!string.IsNullOrEmpty(programFiles) && gameDir.StartsWith(programFiles, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(programFiles64) && gameDir.StartsWith(programFiles64, StringComparison.OrdinalIgnoreCase)))
                    found.Add("The game is under Program Files: writes may go to VirtualStore instead (see windows/virtualstore).");
                foreach (string layer in CompatLayers())
                    found.Add("Windows compatibility settings on nfs.exe: " + layer);
            }

            foreach (string dir in appDataDirs)
            {
                string launches = Path.Combine(dir, LaunchLogName);
                if (!File.Exists(launches)) continue;
                int crashes = (SafeGet(() => File.ReadAllLines(launches).TakeLast(10).ToArray()) ?? Array.Empty<string>()).Count(l => l.Contains("crash:") || l.Contains("failed to start"));
                if (crashes > 0) found.Add($"{crashes} of the last game launches ended in a crash (see {LaunchLogName}).");
            }

            return found;
        }

        static IEnumerable<string> CompatLayers()
        {
            List<string> layers = new List<string>();
            if (!OperatingSystem.IsWindows()) return layers;
            const string key = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
            foreach (Microsoft.Win32.RegistryKey root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            {
                try
                {
                    using Microsoft.Win32.RegistryKey k = root.OpenSubKey(key);
                    if (k == null) continue;
                    foreach (string name in k.GetValueNames())
                    {
                        if (!name.EndsWith(Game.ExeName, StringComparison.OrdinalIgnoreCase) &&
                            !name.EndsWith("autorun.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        layers.Add($"{(root == Microsoft.Win32.Registry.CurrentUser ? "HKCU" : "HKLM")} {name} = {k.GetValue(name)}");
                    }
                }
                catch (Exception) { }
            }
            return layers;
        }

        // Data files the official 1.1 patch replaces. The unpacked 1.1 exe on unpatched 1.0 data
        // crashes at start in the chunk check at nfs.exe+0x2D4D18 while loading them.
        static readonly (string Path, string Sha256)[] PatchedDataFiles =
        {
            (@"GLOBAL\GlobalMemoryFile.bin", "e0ec8310b5f2b448dcaaec1192b27ddde10954eac26a83492274c74544684582"),
            (@"GLOBAL\InGameMemoryFile.bin", "e162fdffe7d491f92899cfb735fdb8ce7d49456ac64fd91c9936051f3fe5ab34"),
            (@"GLOBAL\PermanentMemoryFile.bin", "0b89a89cb5c7d1a287eff8c331a9722e6ca5abf62da221e05b5bf7c0c6f57ba2"),
            (@"GLOBAL\CarHeadersMemoryFile.bin", "2b118f8a16b9876ca27ef54436959d9e07503f77c242a1397b5ab44d7b7a7806"),
            (@"LANGUAGES\English_Global.bin", "b238a5b12955d62dcc57b46bcabb91f917ad6a67a0836b2a9205c0d13f3f3d69"),
            (@"LANGUAGES\German_Global.bin", "d5c419771481a141e53d26fe0e67164db423813849d723b8abf8f98255484597"),
        };

        static string FindInGame(string gameDir, string relative)
        {
            string[] parts = relative.Split('\\');
            string dir = Game.FindDir(gameDir, parts[0]);
            return dir == null ? null : Game.FindFile(dir, parts[1]);
        }

        // The patched data files that are missing or differ from the 1.1 patch's.
        internal static List<string> UnpatchedDataFiles(string gameDir)
        {
            List<string> bad = new List<string>();
            foreach ((string rel, string sha) in PatchedDataFiles)
            {
                string file = FindInGame(gameDir, rel);
                if (file == null) bad.Add(rel + " (missing)");
                else if (!string.Equals(Sha256(file), sha, StringComparison.OrdinalIgnoreCase)) bad.Add(rel + " (differs)");
            }
            return bad;
        }

        // ---- Game folder inventory ----

        static readonly string[] BinaryExtensions = { ".exe", ".dll", ".asi" };

        static string BuildInventory(string gameDir)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Game folder inventory: " + gameDir);
            sb.AppendLine("Binaries list file version, product version and SHA-256.");
            sb.AppendLine();
            int count = 0;

            void Describe(string file, string relative)
            {
                if (count >= MaxInventoryFiles) return;
                count++;
                FileInfo info = new FileInfo(file);
                StringBuilder line = new StringBuilder();
                line.Append($"{relative,-60} {info.Length,12:N0}  {info.LastWriteTime:yyyy-MM-dd HH:mm}");
                if (BinaryExtensions.Contains(info.Extension, StringComparer.OrdinalIgnoreCase) && info.Length < 256L * 1024 * 1024)
                {
                    Version fv = Game.FileVersionOf(file);
                    string pv = Game.ProductVersionOf(file);
                    if (fv != null) line.Append("  fv=" + fv);
                    if (pv != null) line.Append("  pv=" + pv);
                    line.Append("  sha256=" + Sha256(file));
                }
                sb.AppendLine(line.ToString());
            }

            sb.AppendLine("[game folder]");
            foreach (string f in Directory.GetFiles(gameDir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                Describe(f, Path.GetFileName(f));
            sb.AppendLine();
            sb.AppendLine("[subfolders]");
            foreach (string d in Directory.GetDirectories(gameDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                sb.AppendLine(Path.GetFileName(d) + "/");

            string scripts = Game.ScriptsDir(gameDir);
            if (Directory.Exists(scripts))
            {
                sb.AppendLine();
                sb.AppendLine("[scripts, recursive]");
                foreach (string f in Directory.GetFiles(scripts, "*", SearchOption.AllDirectories)
                             .Where(f => !f.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)) // texture packs: thousands of files
                             .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    Describe(f, Path.GetRelativePath(gameDir, f));
                int textures = SafeGet(() => Directory.GetFiles(scripts, "*.dds", SearchOption.AllDirectories).Length);
                if (textures > 0) sb.AppendLine($"({textures} .dds texture files not listed)");
            }

            sb.AppendLine();
            sb.AppendLine("[data files the 1.1 patch replaces]");
            foreach ((string rel, string sha) in PatchedDataFiles)
            {
                string file = FindInGame(gameDir, rel);
                if (file == null) { sb.AppendLine(rel + "  (missing)"); continue; }
                FileInfo info = new FileInfo(file);
                string actual = Sha256(file);
                sb.AppendLine($"{rel,-60} {info.Length,12:N0}  {info.LastWriteTime:yyyy-MM-dd HH:mm}  sha256={actual}  {(string.Equals(actual, sha, StringComparison.OrdinalIgnoreCase) ? "= 1.1" : "!= 1.1")}");
            }

            foreach (string sub in new[] { "GLOBAL", "LANGUAGES" })
            {
                string dir = Game.FindDir(gameDir, sub);
                if (dir == null) continue;
                sb.AppendLine();
                sb.AppendLine($"[{sub}, sizes and dates]");
                foreach (string f in Directory.GetFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    FileInfo info = new FileInfo(f);
                    sb.AppendLine($"{Path.GetRelativePath(gameDir, f),-60} {info.Length,12:N0}  {info.LastWriteTime:yyyy-MM-dd HH:mm}");
                }
            }

            foreach (string sub in new[] { "MODS", "plugins", "update" })
            {
                string dir = Path.Combine(gameDir, sub);
                if (!Directory.Exists(dir)) continue;
                sb.AppendLine();
                sb.AppendLine($"[{sub}, top level]");
                foreach (string f in Directory.GetFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)) Describe(f, Path.GetRelativePath(gameDir, f));
                foreach (string d in Directory.GetDirectories(dir)) sb.AppendLine(Path.GetRelativePath(gameDir, d) + "/");
            }

            if (count >= MaxInventoryFiles) sb.AppendLine($"(stopped after {MaxInventoryFiles} files)");
            return sb.ToString();
        }

        static string Sha256(string path)
        {
            try
            {
                using FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
            }
            catch (Exception) { return "?"; }
        }

        // ---- System ----

        static string BuildSystemInfo(string gameDir)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OS: " + RuntimeInformation.OSDescription + " (" + RuntimeInformation.OSArchitecture + ")");
            sb.AppendLine("Runtime: " + RuntimeInformation.FrameworkDescription);
            sb.AppendLine("Processors: " + Environment.ProcessorCount);
            sb.AppendLine("Memory: " + (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024)) + " MB");
            sb.AppendLine("Culture: " + System.Globalization.CultureInfo.CurrentCulture.Name);
            if (!string.IsNullOrEmpty(gameDir) && Directory.Exists(gameDir))
            {
                try
                {
                    DriveInfo drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(gameDir)));
                    sb.AppendLine($"Game drive: {drive.Name} {drive.DriveFormat}, {drive.AvailableFreeSpace / (1024 * 1024)} MB free");
                }
                catch (Exception) { }
                string writable = SafeGet(() =>
                {
                    string probe = Path.Combine(gameDir, ".ops-write-test");
                    File.WriteAllText(probe, "");
                    File.Delete(probe);
                    return "yes";
                }) ?? "no";
                sb.AppendLine("Game folder writable: " + writable);
            }

            if (OperatingSystem.IsWindows())
            {
                sb.AppendLine();
                sb.AppendLine("Display adapters:");
                const string adapters = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                try
                {
                    using Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(adapters);
                    foreach (string sub in k?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                        try
                        {
                            using Microsoft.Win32.RegistryKey a = k.OpenSubKey(sub);
                            object desc = a?.GetValue("DriverDesc");
                            if (desc == null) continue;
                            sb.AppendLine($"  {desc}  driver {a.GetValue("DriverVersion")} ({a.GetValue("DriverDate")})");
                        }
                        catch (Exception) { }
                    }
                }
                catch (Exception e) { sb.AppendLine("  (couldn't read: " + e.Message + ")"); }

                sb.AppendLine();
                sb.AppendLine("Compatibility settings (AppCompatFlags\\Layers) for the game:");
                List<string> layers = CompatLayers().ToList();
                if (layers.Count == 0) sb.AppendLine("  (none)");
                foreach (string l in layers) sb.AppendLine("  " + l);
            }
            else
            {
                sb.AppendLine("Proton prefix: " + SafeGet(() => LauncherSettings.PrefixDir));
            }
            return sb.ToString();
        }

        // ---- Windows crash records ----

        const string CrashEventQuery =
            "*[System[(Provider[@Name='Application Error'] or Provider[@Name='Windows Error Reporting'] or " +
            "Provider[@Name='Application Hang'] or Provider[@Name='.NET Runtime']) and TimeCreated[timediff(@SystemTime) <= 1209600000]]]";

        // Known crash sites in the unpacked nfs.exe v1.1, so the summary names the cause.
        static readonly Dictionary<string, string> KnownCrashOffsets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "0x002d98c1", "game data missing: GLOBAL\\GlobalMemoryFile.bin couldn't be opened (not an installed game folder)" },
            { "0x002d3e40", "a loaded memory file (GLOBAL\\*MemoryFile.bin) has the wrong layout: 1.0 or partly patched game data with the 1.1 exe" },
            { "0x002d3e4e", "a loaded memory file (GLOBAL\\*MemoryFile.bin) has the wrong layout: 1.0 or partly patched game data with the 1.1 exe" },
            { "0x002d4d18", "a loaded data file failed the game's chunk check: corrupt data, or 1.0 game data with the 1.1 exe (install the official 1.1 patch)" },
        };

        // Read through the event API rather than wevtutil's text, which is localized and in the
        // console's code page.
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        static IEnumerable<System.Diagnostics.Eventing.Reader.EventRecord> CrashEvents(int max)
        {
            var query = new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName, CrashEventQuery)
            {
                ReverseDirection = true,
            };
            using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(query);
            for (int i = 0; i < max; i++)
            {
                System.Diagnostics.Eventing.Reader.EventRecord record = reader.ReadEvent();
                if (record == null) yield break;
                yield return record;
            }
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        static string Prop(System.Diagnostics.Eventing.Reader.EventRecord r, int i)
        {
            try { return i < r.Properties.Count ? Convert.ToString(r.Properties[i].Value, System.Globalization.CultureInfo.InvariantCulture) : ""; }
            catch (Exception) { return ""; }
        }

        // "2026-12-15 01:11:26  nfs.exe+0x002d98c1  c0000005  C:\proostreet\nfs.exe  -> cause" from Application Error (1000).
        static List<string> RecentGameCrashes(int max)
        {
            List<string> lines = new List<string>();
            if (!OperatingSystem.IsWindows()) return lines;
            foreach (var r in CrashEvents(500))
            {
                using (r)
                {
                    if (r.ProviderName != "Application Error" || r.Id != 1000) continue;
                    if (!string.Equals(Prop(r, 0), Game.ExeName, StringComparison.OrdinalIgnoreCase)) continue;
                    string module = Prop(r, 3), code = Prop(r, 6), offset = Prop(r, 7), path = Prop(r, 10);
                    if (!code.StartsWith("0x")) code = "0x" + code;
                    if (!offset.StartsWith("0x")) offset = "0x" + offset;
                    string cause = string.Equals(module, Game.ExeName, StringComparison.OrdinalIgnoreCase) && KnownCrashOffsets.TryGetValue(offset, out string known) ? "  -> " + known : "";
                    lines.Add($"{r.TimeCreated:yyyy-MM-dd HH:mm:ss}  {module}+{offset}  {code}  {path}{cause}");
                    if (lines.Count >= max) break;
                }
            }
            return lines;
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        static string QueryCrashEvents()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Application Error / WER / Hang / .NET Runtime events from the last 14 days mentioning nfs.exe or OpenProStreet (newest first).");
            sb.AppendLine("Look at: Faulting module name, Exception code, Fault offset.");
            sb.AppendLine();
            if (!OperatingSystem.IsWindows()) return sb.ToString();
            int kept = 0;
            foreach (var r in CrashEvents(600))
            {
                using (r)
                {
                    string description = SafeGet(() => r.FormatDescription()) ?? "";
                    string props = string.Join(" | ", Enumerable.Range(0, SafeGet(() => r.Properties.Count)).Select(i => Prop(r, i)));
                    if (description.IndexOf("nfs.exe", StringComparison.OrdinalIgnoreCase) < 0 && props.IndexOf("nfs.exe", StringComparison.OrdinalIgnoreCase) < 0 &&
                        description.IndexOf("OpenProStreet", StringComparison.OrdinalIgnoreCase) < 0 && props.IndexOf("OpenProStreet", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    sb.AppendLine($"[{r.TimeCreated:yyyy-MM-dd HH:mm:ss}] {r.ProviderName} (event {r.Id})");
                    sb.AppendLine("Data: " + props);
                    sb.AppendLine(description.Trim());
                    sb.AppendLine();
                    if (++kept >= 30) break;
                }
            }
            if (kept == 0) sb.AppendLine("(none found)");
            return sb.ToString();
        }

        static void CollectWer(Action<string, string> addFile)
        {
            List<DirectoryInfo> reports = new List<DirectoryInfo>();
            foreach (string root in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                         Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                     })
            {
                foreach (string kind in new[] { "ReportArchive", "ReportQueue" })
                {
                    string dir = Path.Combine(root, "Microsoft", "Windows", "WER", kind);
                    if (!Directory.Exists(dir)) continue;
                    try { reports.AddRange(new DirectoryInfo(dir).GetDirectories("*nfs.exe*")); }
                    catch (Exception) { }
                }
            }
            int dumps = 0;
            foreach (DirectoryInfo report in reports.OrderByDescending(d => d.LastWriteTimeUtc).Take(5))
            {
                FileInfo[] files;
                try { files = report.GetFiles(); }
                catch (UnauthorizedAccessException) { continue; } // the machine-wide archive needs admin; the Event Log has the same facts
                foreach (FileInfo f in files)
                {
                    if (f.Name.EndsWith(".wer", StringComparison.OrdinalIgnoreCase) || f.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                        f.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                        addFile("windows/wer/" + report.Name + "/" + f.Name, f.FullName);
                    else if (IsDump(f.Name) && dumps < 1)
                    {
                        addFile("windows/wer/" + report.Name + "/" + f.Name, f.FullName);
                        dumps++;
                    }
                }
            }
        }

        // UAC redirects writes into a Program Files game folder to VirtualStore, so the game and the
        // launcher can see different INIs.
        static void CollectVirtualStore(string gameDir, Action<string, string> addText)
        {
            string full = Path.GetFullPath(gameDir);
            string root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return;
            string shadow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VirtualStore", full.Substring(root.Length));
            if (!Directory.Exists(shadow)) return;
            foreach (string f in Directory.GetFiles(shadow, "*", SearchOption.AllDirectories).Take(50))
            {
                string name = Path.GetFileName(f);
                if (IsSensitiveFile(name) || new FileInfo(f).Length > MaxEntryBytes) continue;
                if (!name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                string text = File.ReadAllText(f);
                if (name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) text = RedactAnyIni(text);
                addText("windows/virtualstore/" + Path.GetRelativePath(shadow, f).Replace('\\', '/'), text);
            }
        }

        static T SafeGet<T>(Func<T> get)
        {
            try { return get(); }
            catch (Exception) { return default; }
        }
    }
}
