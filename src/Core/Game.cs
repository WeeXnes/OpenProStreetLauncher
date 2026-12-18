using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace OpenProStreetLauncher
{
    // The game folder and what's in it.
    static class Game
    {
        public const string ExeName = "nfs.exe";
        public const string ClientAsi = "OpenProStreetClient.asi";
        public const string ClientIni = "OpenProStreetClient.ini";
        public const string DiscordSdk = "discord_game_sdk.dll";
        public const string MultiFixAsi = "XNFSPS-MultiFix.asi";
        public const string MultiFixIni = "XNFSPS-MultiFix.ini";
        public const string Loader = "dinput8.dll";

        // Controller support, NFS-XtendedInput, which the client builds ship. The ini holds the player's
        // own settings; the button icons go to GLOBAL.
        public const string XtendedInputAsi = "NFS_XtendedInput.asi";
        public const string XtendedInputIni = "NFS_XtendedInput.ini";
        public static readonly string[] XtendedInputScripts = { XtendedInputAsi, "NFS_XtendedInput.default.ini", "nfs_cursor.cur", "NFS_XtendedInput.LICENSE.txt" };
        public const string XtendedInputIcons = "XtendedInputButtons.tpk";

        // HD reflections, from OpenProStreet's NFSHDReflections mirror. The ini holds the player's own settings.
        public const string HdReflectionsAsi = "NFSPSHDReflections.asi";
        public const string HdReflectionsIni = "NFSPSHDReflections.ini";
        public static readonly string[] HdReflectionsScripts = { HdReflectionsAsi, "NFSPSHDReflections.LICENSE.txt" };

        // Linux file names are case sensitive, and Windows installers don't care how they spell them.
        public static string FindFile(string dir, string name)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string exact = Path.Combine(dir, name);
            if (File.Exists(exact)) return exact;
            foreach (string file in Directory.EnumerateFiles(dir))
                if (string.Equals(Path.GetFileName(file), name, StringComparison.OrdinalIgnoreCase)) return file;
            return null;
        }

        public static string FindDir(string dir, string name)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            foreach (string sub in Directory.EnumerateDirectories(dir))
                if (string.Equals(Path.GetFileName(sub), name, StringComparison.OrdinalIgnoreCase)) return sub;
            return null;
        }

        public static string ExePath(string dir) => FindFile(dir, ExeName);
        public static bool IsGameDir(string dir) => ExePath(dir) != null;

        // The first file the game opens; without it nfs.exe crashes on purpose at 0x6D98C1.
        public static bool HasGameData(string dir)
        {
            string global = FindDir(dir, "GLOBAL");
            return global != null && FindFile(global, "GlobalMemoryFile.bin") != null;
        }

        // The DVD's files copied as they are: the game data is still inside the installer's .cab files.
        public static bool IsDiscCopy(string dir)
        {
            try { return !HasGameData(dir) && Directory.GetFiles(dir, "Group*.cab").Length > 0; }
            catch (Exception) { return false; }
        }

        // The PE machine type of a dll or exe: 0x14C is 32-bit x86, 0x8664 is x64. 0 if unreadable.
        public static ushort PeMachine(string path)
        {
            try
            {
                using FileStream f = File.OpenRead(path);
                using BinaryReader r = new BinaryReader(f);
                if (f.Length < 0x40 || r.ReadUInt16() != 0x5A4D) return 0;
                f.Position = 0x3C;
                int pe = r.ReadInt32();
                if (pe <= 0 || pe + 6 > f.Length) return 0;
                f.Position = pe;
                if (r.ReadUInt32() != 0x00004550) return 0;
                return r.ReadUInt16();
            }
            catch (Exception) { return 0; }
        }

        public const ushort MachineX86 = 0x14C;

        // dinput8.dll next to nfs.exe that the 32-bit game can actually load.
        public static bool LoaderUsable(string gameDir)
        {
            string loader = FindFile(gameDir, Loader);
            return loader != null && PeMachine(loader) == MachineX86;
        }

        // XNFSPS-MultiFix.asi links against the Visual C++ 2015-2022 runtime. In the 32-bit game it needs the x86 vcruntime140.dll
        // (SysWOW64 on 64-bit Windows). Without it the ASI loader may pick up an x64 copy from PATH (Python etc.) and MultiFix
        // fails with error 193, so its crash fixes never run. Wine/Proton ship their own runtime, so this is Windows only.
        public const string VcRedistX86Url = "https://aka.ms/vs/17/release/vc_redist.x86.exe";

        public static bool VcRuntimeX86Missing(string gameDir)
        {
            if (!OperatingSystem.IsWindows()) return false;
            const string dll = "vcruntime140.dll";
            string[] dirs = { Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), gameDir, ScriptsDir(gameDir) };
            foreach (string dir in dirs)
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string path = Path.Combine(dir, dll);  // Windows file names are case-insensitive
                if (!File.Exists(path)) continue;
                if (path != null && PeMachine(path) == MachineX86) return false;
            }
            return true;
        }

        // The scripts folder, created with the usual spelling when it isn't there.
        public static string ScriptsDir(string gameDir) => FindDir(gameDir, "scripts") ?? Path.Combine(gameDir, "scripts");

        // The game's GLOBAL folder, where its texture packs are.
        public static string GlobalDir(string gameDir) => FindDir(gameDir, "GLOBAL") ?? Path.Combine(gameDir, "GLOBAL");

        public static string FindGameDir()
        {
            string own = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            if (IsGameDir(own)) return own;

            // Installed into the game folder, as <game>\.launcher\: the game is right there.
            if (OperatingSystem.IsWindows())
            {
                string installedFor = WindowsInstall.GameDirOfInstalledCopy();
                if (installedFor != null) return installedFor;
            }

            string saved = LauncherSettings.GameDir;
            if (IsGameDir(saved)) return saved;

            if (OperatingSystem.IsWindows())
            {
                foreach (string key in new[] { @"SOFTWARE\WOW6432Node\EA GAMES\Need for Speed ProStreet", @"SOFTWARE\EA GAMES\Need for Speed ProStreet" })
                {
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(key))
                        {
                            string dir = k == null ? null : k.GetValue("Install Dir") as string;
                            if (dir != null && IsGameDir(dir.TrimEnd('\\', '/'))) return dir.TrimEnd('\\', '/');
                        }
                    }
                    catch (Exception) { }
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                string installed = WinePrefix.FindGame(LauncherSettings.PrefixDir);
                if (IsGameDir(installed)) return installed;
            }

            return null;
        }

        public static bool IsWritable(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            string probe = Path.Combine(dir, ".openprostreet-write-test-" + Process.GetCurrentProcess().Id);
            try
            {
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch (Exception) { return false; }
        }

        // The client and MultiFix patch nfs.exe v1.1 at fixed addresses. Its version check pushes 1, 1
        // at 0x6CC3A6 (6A 01 6A 01), which both test. A packed exe, like the "Vitality" 1.1 No-CD,
        // has no code on disk there. The file is only read.
        public static bool IsSupportedExe(string exe)
        {
            try
            {
                byte[] b = File.ReadAllBytes(exe);
                int pe = BitConverter.ToInt32(b, 0x3C);
                int sections = BitConverter.ToUInt16(b, pe + 6);
                int optSize = BitConverter.ToUInt16(b, pe + 20);
                uint imageBase = BitConverter.ToUInt32(b, pe + 24 + 28);
                uint rva = 0x6CC3A6 - imageBase;
                for (int i = 0; i < sections; i++)
                {
                    int s = pe + 24 + optSize + i * 40;
                    uint va = BitConverter.ToUInt32(b, s + 12);
                    uint rawSize = BitConverter.ToUInt32(b, s + 16);
                    uint raw = BitConverter.ToUInt32(b, s + 20);
                    if (rva >= va && rva + 4 <= va + rawSize)
                    {
                        long at = raw + (rva - va);
                        return b[at] == 0x6A && b[at + 1] == 0x01 && b[at + 2] == 0x6A && b[at + 3] == 0x01;
                    }
                }
            }
            catch (Exception) { }
            return false;
        }

        // The file version from a Windows dll's version resource. .NET only reads these on Windows, so
        // this finds VS_FIXEDFILEINFO by its signature, 0xFEEF04BD.
        public static Version FileVersionOf(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null;
                byte[] b = File.ReadAllBytes(path);
                ReadOnlySpan<byte> signature = new byte[] { 0xBD, 0x04, 0xEF, 0xFE };
                for (int i = 0; i + 52 <= b.Length; i++)
                {
                    int found = b.AsSpan(i, b.Length - i).IndexOf(signature);
                    if (found < 0) break;
                    i += found;
                    if (i + 52 > b.Length) break;
                    // The structure's version, 1.0, follows the signature, which rules out a chance match.
                    if (BitConverter.ToUInt32(b, i + 4) != 0x00010000) continue;
                    uint ms = BitConverter.ToUInt32(b, i + 8);
                    uint ls = BitConverter.ToUInt32(b, i + 12);
                    return new Version((int)(ms >> 16), (int)(ms & 0xFFFF), (int)(ls >> 16));
                }
            }
            catch (Exception) { }
            return null;
        }

        public static string ProductVersionOf(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null;
                byte[] b = File.ReadAllBytes(path);
                byte[] needle = System.Text.Encoding.Unicode.GetBytes("ProductVersion\0");
                int hit = b.AsSpan().IndexOf(needle);
                if (hit < 0) return null;
                int pos = hit + needle.Length;
                // Align past at most 4 bytes of 0x00 padding to the UTF-16LE value string.
                for (int pad = 0; pad < 4 && pos + 1 < b.Length && b[pos] == 0 && b[pos + 1] == 0; pad += 2) pos += 2;
                int start = pos;
                while (pos + 1 < b.Length && !(b[pos] == 0 && b[pos + 1] == 0) && pos - start < 256) pos += 2;
                if (pos <= start) return null;
                string value = System.Text.Encoding.Unicode.GetString(b, start, pos - start).Trim();
                return value.Length > 0 ? value : null;
            }
            catch (Exception) { return null; }
        }

        public static string Show(Version v)
        {
            if (v == null) return "?";
            return v.Build > 0 ? v.Major + "." + v.Minor + "." + v.Build : v.Major + "." + v.Minor;
        }
    }

    // The launcher's own settings.
    static class LauncherSettings
    {
        public static string ConfigDir
        {
            get
            {
                if (OperatingSystem.IsWindows())
                {
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenProStreet");
                }
                string xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                string root = !string.IsNullOrEmpty(xdg) ? xdg : Path.Combine(Home, ".config");
                return Path.Combine(root, "OpenProStreet");
            }
        }

        public static string DataDir
        {
            get
            {
                if (OperatingSystem.IsWindows())
                {
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenProStreet");
                }
                string xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                string root = !string.IsNullOrEmpty(xdg) ? xdg : Path.Combine(Home, ".local", "share");
                return Path.Combine(root, "OpenProStreet");
            }
        }

        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        // The Proton prefix the game is installed into (Linux). Its Steam entry's prefix links here.
        public static string PrefixDir => Path.Combine(DataDir, "prefix");

        static string FilePath => Path.Combine(ConfigDir, "launcher.ini");

        public static string GameDir
        {
            get => new IniFile(FilePath).Get("Launcher", "GameDir");
            set => Save("GameDir", value);
        }

        // Set once the launcher has turned MultiFix's frame rate uncap on (see Framerate.FixOnce).
        public static bool FramerateUncapFixed
        {
            get => new IniFile(FilePath).GetBool("Launcher", "FramerateUncapFixed", false);
            set => Save("FramerateUncapFixed", value ? "1" : "0");
        }

        // Update channel for OpenProStreetClient ("master" = stable release tags, else a feature branch).
        public static string ClientBranch
        {
            get
            {
                string raw = (new IniFile(FilePath).Get("Launcher", "ClientBranch") ?? "").Trim();
                return raw.Length == 0 || string.Equals(raw, "main", StringComparison.OrdinalIgnoreCase) ? "master" : raw;
            }
            set => Save("ClientBranch", string.IsNullOrWhiteSpace(value) ? "master" : value.Trim());
        }

        // Automatically download/update server-managed SDK mods on startup and before Play.
        public static bool AutoSyncServerMods
        {
            get => new IniFile(FilePath).GetBool("Launcher", "AutoSyncServerMods", true);
            set => Save("AutoSyncServerMods", value ? "1" : "0");
        }

        // Launcher UI theme: "Dark" (default), "Light", or "System".
        public static string Theme
        {
            get
            {
                string raw = (new IniFile(FilePath).Get("Launcher", "Theme") ?? "").Trim();
                if (string.Equals(raw, "Light", StringComparison.OrdinalIgnoreCase)) return "Light";
                if (string.Equals(raw, "System", StringComparison.OrdinalIgnoreCase)) return "System";
                return "Dark";
            }
            set
            {
                string normalized = string.Equals(value, "Light", StringComparison.OrdinalIgnoreCase) ? "Light"
                    : string.Equals(value, "System", StringComparison.OrdinalIgnoreCase) ? "System"
                    : "Dark";
                Save("Theme", normalized);
            }
        }

        static void Save(string key, string value)
        {
            try
            {
                Directory.CreateDirectory(ConfigDir);
                IniFile ini = new IniFile(FilePath);
                ini.Set("Launcher", key, value);
                ini.Save();
            }
            catch (Exception) { }
        }
    }
}
