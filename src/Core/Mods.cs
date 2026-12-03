using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace OpenProStreetLauncher
{
    enum ModKind
    {
        JdmWave1,
        JdmWave2,
        RimPack,
    }

    sealed class ModPack
    {
        public ModKind Kind;
        public string Id;
        public string Name;
        public string Creator;
        public string Url;
        public string Summary;
        public string[] Folders;
    }

    sealed class ModInstallStatus
    {
        public string InstalledIn;
        public int InstalledCount;
        public int TotalCount;
        public long Bytes;

        public bool Installed => InstalledCount == TotalCount && TotalCount > 0;
        public bool Partial => InstalledCount > 0 && InstalledCount < TotalCount;
    }

    sealed class ModLinkException : Exception
    {
        public string Url { get; }

        public ModLinkException(string message, string url) : base(message)
        {
            Url = url;
        }
    }

    // Unpacks and converts supported community NFS: ProStreet mod archives directly into
    // OpenProStreet's runtime MODS/ folder without executing third-party installers or touching
    // base game files.
    static class Mods
    {
        public static readonly ModPack[] Catalog =
        {
            new ModPack
            {
                Kind = ModKind.JdmWave1,
                Id = "jdm-legends-wave-1",
                Name = "JDM Legends (1st Wave)",
                Creator = "Ti-Sonic",
                Url = "https://nfsmods.xyz/mod/1144",
                Summary = "11 add-on JDM cars (370Z Nismo, Civic Si '86, Type R FK2, Impreza GV, Mark II, NSX, R35, R31/R33, Supra Mk.III).",
                Folders = new[]
                {
                    "370ZN", "CIVICSI86", "CIVICTYPER15", "IMPREZAGV", "JZX90",
                    "NSX17", "NSXR92", "R35NFS", "SKYLINER31", "SKYLINER33", "SUPRA92",
                },
            },
            new ModPack
            {
                Kind = ModKind.JdmWave2,
                Id = "jdm-legends-wave-2",
                Name = "JDM Legends (2nd Wave)",
                Creator = "Ti-Sonic",
                Url = "https://nfsmods.xyz/mod/1557",
                Summary = "15 add-on JDM cars + Mazda 787B rotor audio & Isuzu logo (NFSMods archive contains the external download link).",
                Folders = new[]
                {
                    "300ZX", "370Z", "4200R", "787B", "CRXMUGEN",
                    "ISF", "LFA", "MAZFAM01", "MIATANA", "MIATAND",
                    "RCF", "RX7SAVANNA", "SC300", "STARION", "TOURERV",
                },
            },
            new ModPack
            {
                Kind = ModKind.RimPack,
                Id = "rim-pack",
                Name = "NFS: ProStreet Rims Pack (v2.2.3)",
                Creator = "Archie",
                Url = "https://nfsmods.xyz/mod/2510",
                Summary = "High-poly wheel models (GROUP01, GROUP02) and high-resolution Autosculpt tire brand & gradient textures (AS_RIMS_PACK).",
                Folders = new[] { "RimPack" },
            },
        };

        static readonly (string Alias, string Owner)[] JdmAliases =
        {
            ("imprezawrxgv", "imprezagv"),
            ("7m-gemod", "jzx90"),
            ("skyline_rb30mod", "skyliner31"),
            ("car_205", "787b"),
            ("isuzu", "4200r"),
            ("lex_lfa_a", "lfa"),
            ("lex_lfa_a_eng", "lfa"),
        };

        enum PartKeyType
        {
            Boolean,
            Floating,
            Color,
            String,
            TwoString,
            CarPartID,
            Key,
            Integer,
        }

        static readonly Dictionary<uint, PartKeyType> CarPartKeys = new Dictionary<uint, PartKeyType>
        {
            { 0x03B83203u, PartKeyType.Boolean },
            { 0x039DD714u, PartKeyType.Boolean },
            { 0x70FBB1E4u, PartKeyType.Boolean },
            { 0x545C3440u, PartKeyType.Boolean },
            { 0x6BFA56DAu, PartKeyType.Boolean },
            { 0xCDAB2874u, PartKeyType.Boolean },
            { 0x6B66D0E0u, PartKeyType.Boolean },
            { 0x7C811574u, PartKeyType.Boolean },
            { 0x0D128B87u, PartKeyType.Boolean },
            { 0x3DA5ADACu, PartKeyType.Boolean },
            { 0x6AB42ADFu, PartKeyType.Boolean },
            { 0xC1A84E52u, PartKeyType.Boolean },
            { 0x09163F9Fu, PartKeyType.Boolean },
            { 0x09163FA0u, PartKeyType.Boolean },
            { 0x87557E1Eu, PartKeyType.Boolean },
            { 0x6509EC92u, PartKeyType.Boolean },
            { 0x721AFF7Cu, PartKeyType.Boolean },
            { 0xF7933C86u, PartKeyType.Boolean },
            { 0xF7934315u, PartKeyType.Boolean },
            { 0xF7934316u, PartKeyType.Boolean },
            { 0xF9661A07u, PartKeyType.Boolean },
            { 0x1BC91595u, PartKeyType.Boolean },
            { 0x1BC91597u, PartKeyType.Boolean },
            { 0x1BC91598u, PartKeyType.Boolean },
            { 0x1BC9159Au, PartKeyType.Boolean },
            { 0x1BC9159Bu, PartKeyType.Boolean },
            { 0x1BC915B5u, PartKeyType.Boolean },
            { 0x1BC915BDu, PartKeyType.Boolean },
            { 0x6DB4AF51u, PartKeyType.Boolean },

            { 0x02800544u, PartKeyType.Floating },
            { 0x7822E22Bu, PartKeyType.Floating },
            { 0x7822F337u, PartKeyType.Floating },
            { 0x78230E71u, PartKeyType.Floating },
            { 0x06159D55u, PartKeyType.Floating },
            { 0x0615AE61u, PartKeyType.Floating },
            { 0x0615C99Bu, PartKeyType.Floating },
            { 0x9A9B6DDCu, PartKeyType.Floating },
            { 0xA0773FA5u, PartKeyType.Floating },

            { 0xD90271FBu, PartKeyType.Color },
            { 0xD902763Cu, PartKeyType.Color },
            { 0xD9027A7Du, PartKeyType.Color },
            { 0xD9027EBEu, PartKeyType.Color },

            { 0xFD35FE70u, PartKeyType.String },
            { 0x7D65A926u, PartKeyType.String },
            { 0x46B79643u, PartKeyType.String },

            { 0xFE613B98u, PartKeyType.TwoString },
            { 0xBB318B8Fu, PartKeyType.TwoString },

            { 0x9239CF16u, PartKeyType.CarPartID },

            { 0x000004B8u, PartKeyType.Key },
            { 0x00194031u, PartKeyType.Key },
            { 0x00194032u, PartKeyType.Key },
            { 0x00194033u, PartKeyType.Key },
            { 0x00194034u, PartKeyType.Key },
            { 0x00194035u, PartKeyType.Key },
            { 0x00194036u, PartKeyType.Key },
            { 0x00194037u, PartKeyType.Key },
            { 0x00194038u, PartKeyType.Key },
            { 0x0019CBC0u, PartKeyType.Key },
            { 0x001CAD5Au, PartKeyType.Key },
            { 0x03B16390u, PartKeyType.Key },
            { 0x7AED5629u, PartKeyType.Key },
            { 0xF073C523u, PartKeyType.Key },
            { 0xF073C524u, PartKeyType.Key },
            { 0x0D4B85C7u, PartKeyType.Key },
            { 0xEBB03E66u, PartKeyType.Key },
            { 0xEDB20048u, PartKeyType.Key },
            { 0xBCADE4C3u, PartKeyType.Key },
            { 0x8C185134u, PartKeyType.Key },
            { 0xE80A3B62u, PartKeyType.Key },
            { 0x4732DA07u, PartKeyType.Key },
            { 0xD68A7BABu, PartKeyType.Key },
            { 0x10C98090u, PartKeyType.Key },
            { 0xEDBF864Eu, PartKeyType.Key },
            { 0x8E73B5DCu, PartKeyType.Key },
            { 0x931FF82Eu, PartKeyType.Key },
            { 0x29008B14u, PartKeyType.Key },
            { 0x6223C6F9u, PartKeyType.Key },
            { 0x65F58556u, PartKeyType.Key },
            { 0xB5548ED7u, PartKeyType.Key },
            { 0x04B39858u, PartKeyType.Key },
            { 0x5412A1D9u, PartKeyType.Key },
            { 0x6BA02C05u, PartKeyType.Key },
            { 0x900449D3u, PartKeyType.Key },
            { 0x956326AFu, PartKeyType.Key },

            { 0x0000D99Au, PartKeyType.Integer },
            { 0x001C0D0Cu, PartKeyType.Integer },
            { 0x00136707u, PartKeyType.Integer },
            { 0x026E1AC5u, PartKeyType.Integer },
            { 0x02DDC8F0u, PartKeyType.Integer },
            { 0x02DAAB07u, PartKeyType.Integer },
            { 0x02804819u, PartKeyType.Integer },
            { 0x50317397u, PartKeyType.Integer },
            { 0x5E96E722u, PartKeyType.Integer },
            { 0xD90F9423u, PartKeyType.Integer },
            { 0x368A1A6Au, PartKeyType.Integer },
            { 0x07C4C1D7u, PartKeyType.Integer },
            { 0x311151F8u, PartKeyType.Integer },
            { 0x38A30E75u, PartKeyType.Integer },
            { 0x00BA7DC0u, PartKeyType.Integer },
            { 0x796C0CB0u, PartKeyType.Integer },
            { 0x564B8CB6u, PartKeyType.Integer },
            { 0xA77BDCFAu, PartKeyType.Integer },
            { 0x7D29CF3Eu, PartKeyType.Integer },
            { 0x48620C16u, PartKeyType.Integer },
            { 0x1B0EA1A9u, PartKeyType.Integer },
            { 0xEB0101E2u, PartKeyType.Integer },
            { 0xCE7D8DB5u, PartKeyType.Integer },
            { 0xC9818DFCu, PartKeyType.Integer },
            { 0x6212682Bu, PartKeyType.Integer },
            { 0x2850A03Bu, PartKeyType.Integer },
            { 0x927097F6u, PartKeyType.Integer },
            { 0x643DABEBu, PartKeyType.Integer },
        };

        static readonly Regex UrlRegex = new Regex(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase);

        static readonly string[] ExecutableExtensions =
        {
            ".exe", ".bat", ".cmd", ".com", ".msi", ".scr", ".vbs", ".ps1",
        };

        // Where new mods should be written.
        // Windows: %LOCALAPPDATA%\OpenProStreet\MODS (matches OpenProStreetClient.asi and needs no admin rights).
        // Linux: <GameDir>/MODS (works regardless of which Proton prefix runs the game), or the launcher prefix if chosen.
        public static string DefaultInstallDir(string gameDir)
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenProStreet", "MODS");
            if (Game.IsGameDir(gameDir))
                return Path.Combine(gameDir, "MODS");
            string prefix = PrefixModsDir(LauncherSettings.PrefixDir);
            if (prefix != null) return prefix;
            return null;
        }

        public static List<string> SearchDirs(string gameDir)
        {
            var dirs = new List<string>();
            void Add(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                string full;
                try { full = Path.GetFullPath(p); }
                catch (Exception) { return; }
                if (!dirs.Any(d => string.Equals(d, full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                    dirs.Add(full);
            }

            Add(DefaultInstallDir(gameDir));
            if (Game.IsGameDir(gameDir)) Add(Path.Combine(gameDir, "MODS"));
            if (OperatingSystem.IsWindows())
                Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenProStreet", "MODS"));
            else
                Add(PrefixModsDir(LauncherSettings.PrefixDir));
            return dirs;
        }

        static string PrefixModsDir(string prefix)
        {
            if (string.IsNullOrEmpty(prefix) || !Directory.Exists(prefix)) return null;
            string driveC = WinePrefix.DriveC(prefix);
            if (!Directory.Exists(driveC)) return null;
            return Path.Combine(driveC, "users", "steamuser", "AppData", "Local", "OpenProStreet", "MODS");
        }

        public static ModInstallStatus StatusOf(ModPack mod, string gameDir)
        {
            List<string> roots = SearchDirs(gameDir);
            int installed = 0;
            long totalBytes = 0;
            string foundRoot = null;

            foreach (string folder in mod.Folders)
            {
                foreach (string root in roots)
                {
                    string dir = Path.Combine(root, folder);
                    if (!IsValidFolder(mod.Kind, dir)) continue;
                    installed++;
                    foundRoot ??= root;
                    totalBytes += DirBytes(dir);
                    break;
                }
            }

            return new ModInstallStatus
            {
                InstalledIn = foundRoot ?? DefaultInstallDir(gameDir),
                InstalledCount = installed,
                TotalCount = mod.Folders.Length,
                Bytes = totalBytes,
            };
        }

        public static void Remove(ModPack mod, string gameDir)
        {
            foreach (string root in SearchDirs(gameDir))
            {
                if (!Directory.Exists(root)) continue;
                foreach (string folder in mod.Folders)
                {
                    string dir = Path.Combine(root, folder);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                }
            }
        }

        static bool IsValidFolder(ModKind kind, string dir)
        {
            if (!Directory.Exists(dir)) return false;
            if (kind == ModKind.RimPack)
            {
                return File.Exists(Path.Combine(dir, "GLOBALB", "GROUP01.parts"))
                    && File.Exists(Path.Combine(dir, "GLOBALB", "GROUP02.parts"))
                    && File.Exists(Path.Combine(dir, "GLOBALB", "AS_RIMS_PACK.tpk"))
                    && File.Exists(Path.Combine(dir, "FILES", "CARS", "GROUP01", "GEOMETRY.BIN"))
                    && File.Exists(Path.Combine(dir, "FILES", "CARS", "GROUP01", "TEXTURES.BIN"))
                    && File.Exists(Path.Combine(dir, "FILES", "CARS", "GROUP02", "GEOMETRY.BIN"))
                    && File.Exists(Path.Combine(dir, "FILES", "CARS", "GROUP02", "TEXTURES.BIN"));
            }
            return File.Exists(Path.Combine(dir, "car.ini"))
                && File.Exists(Path.Combine(dir, "attributes.nfsms"))
                && File.Exists(Path.Combine(dir, "GEOMETRY.BIN"));
        }

        static long DirBytes(string dir)
        {
            long sum = 0;
            foreach (FileInfo f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
                sum += f.Length;
            return sum;
        }

        // Extracts a downloaded mod archive (.zip, .rar, .7z) or already-unpacked folder
        // into targetModsDir. Writes atomically via a sibling staging folder so partial errors
        // leave existing installed mods intact.
        public static void Install(ModPack mod, string sourcePath, string targetModsDir, Action<string> progress = null)
        {
            if (string.IsNullOrEmpty(targetModsDir))
                throw new InvalidOperationException("No target MODS folder could be determined. Choose or install the game first.");
            if (string.IsNullOrEmpty(sourcePath) || (!File.Exists(sourcePath) && !Directory.Exists(sourcePath)))
                throw new FileNotFoundException("Mod source not found.", sourcePath);

            string unpackTemp = null;
            string sourceDir = sourcePath;
            Directory.CreateDirectory(targetModsDir);
            string stagingDir = Path.Combine(targetModsDir, ".staging-" + mod.Id + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stagingDir);

            try
            {
                if (File.Exists(sourcePath))
                {
                    progress?.Invoke("Unpacking archive...");
                    unpackTemp = Path.Combine(Path.GetTempPath(), "ops-mod-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(unpackTemp);
                    UnpackArchiveSafely(sourcePath, unpackTemp);
                    sourceDir = unpackTemp;
                }

                progress?.Invoke("Converting assets for OpenProStreet...");
                try
                {
                    if (mod.Kind == ModKind.RimPack)
                        ExtractRimPack(sourceDir, stagingDir);
                    else
                        ExtractJdm(mod.Kind == ModKind.JdmWave1 ? 1 : 2, sourceDir, stagingDir);
                }
                catch (Exception ex) when (ex is not ModLinkException)
                {
                    string externalUrl = FindExternalDownloadUrl(sourceDir);
                    if (externalUrl != null)
                        throw new ModLinkException(
                            "This archive only contains a download link instead of the mod files themselves. Open the link below to download the full package, then select that downloaded archive.",
                            externalUrl);
                    throw;
                }

                progress?.Invoke("Installing into MODS folder...");
                foreach (string folder in mod.Folders)
                {
                    string srcSub = Path.Combine(stagingDir, folder);
                    string dstSub = Path.Combine(targetModsDir, folder);
                    if (Directory.Exists(dstSub)) Directory.Delete(dstSub, true);
                    Directory.Move(srcSub, dstSub);
                }
            }
            finally
            {
                if (unpackTemp != null)
                {
                    try { Directory.Delete(unpackTemp, true); } catch (Exception) { }
                }
                if (Directory.Exists(stagingDir))
                {
                    try { Directory.Delete(stagingDir, true); } catch (Exception) { }
                }
            }
        }

        static void UnpackArchiveSafely(string archivePath, string destDir)
        {
            // Community .7z / .rar / LZMA-.zip mod packs (such as JDM Legends) commonly use >64 MB dictionaries.
            if (DictionarySizeLimits.Lzma < 1024L * 1024 * 1024) DictionarySizeLimits.Lzma = 1024L * 1024 * 1024;
            if (DictionarySizeLimits.Lzma2 < 1024L * 1024 * 1024) DictionarySizeLimits.Lzma2 = 1024L * 1024 * 1024;
            if (DictionarySizeLimits.Rar5 < 1024L * 1024 * 1024) DictionarySizeLimits.Rar5 = 1024L * 1024 * 1024;

            string destFull = Path.GetFullPath(destDir);
            if (!destFull.EndsWith(Path.DirectorySeparatorChar)) destFull += Path.DirectorySeparatorChar;

            string ResolveSafePath(string key)
            {
                if (string.IsNullOrEmpty(key)) return null;
                string rel = key.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                if (string.IsNullOrEmpty(rel)) return null;
                string ext = Path.GetExtension(rel);
                if (ExecutableExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) return null;
                string outPath = Path.GetFullPath(Path.Combine(destFull, rel));
                if (!outPath.StartsWith(destFull, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    return null;
                return outPath;
            }

            using IArchive archive = ArchiveFactory.OpenArchive(archivePath);
            if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
            {
                using IReader reader = archive.ExtractAllEntries();
                while (reader.MoveToNextEntry())
                {
                    if (reader.Entry.IsDirectory) continue;
                    string outPath = ResolveSafePath(reader.Entry.Key);
                    if (outPath == null) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                    using FileStream fs = File.Create(outPath);
                    reader.WriteEntryTo(fs);
                }
                return;
            }

            foreach (IArchiveEntry entry in archive.Entries)
            {
                if (entry.IsDirectory) continue;
                string outPath = ResolveSafePath(entry.Key);
                if (outPath == null) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                using Stream src = entry.OpenEntryStream();
                using FileStream dst = File.Create(outPath);
                src.CopyTo(dst);
            }
        }

        static string FindExternalDownloadUrl(string rootDir)
        {
            foreach (string file in Directory.EnumerateFiles(rootDir, "*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".txt" && ext != ".url" && ext != ".htm" && ext != ".html") continue;
                try
                {
                    if (new FileInfo(file).Length > 64 * 1024) continue;
                    string text = File.ReadAllText(file);
                    Match m = UrlRegex.Match(text);
                    if (m.Success) return m.Value.TrimEnd('.', ',', ')', ']');
                }
                catch (Exception) { }
            }
            return null;
        }

        public static void ExtractJdm(int wave, string sourceDir, string outDir)
        {
            ModPack mod = wave == 1 ? Catalog[0] : Catalog[1];
            string[] cars = mod.Folders;
            var carSet = new HashSet<string>(cars, StringComparer.Ordinal);

            var allFiles = new List<(string Rel, string Full)>();
            foreach (string full in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(sourceDir, full).Replace('\\', '/');
                allFiles.Add((rel, full));
            }
            allFiles.Sort((a, b) => string.CompareOrdinal(a.Rel, b.Rel));

            var nfsmsCandidates = new List<string>();
            foreach (var (rel, full) in allFiles)
            {
                string low = rel.ToLowerInvariant();
                if (low.EndsWith(".nfsms", StringComparison.Ordinal)
                    && !low.Contains("uninstall", StringComparison.Ordinal)
                    && !low.Contains("remove", StringComparison.Ordinal))
                {
                    nfsmsCandidates.Add(full);
                }
            }

            if (nfsmsCandidates.Count == 0)
                throw new InvalidDataException("Could not find a ModScript (.nfsms) file inside " + sourceDir + ".");

            string nfsmsPath = nfsmsCandidates[0];
            foreach (string cand in nfsmsCandidates)
            {
                string b = Path.GetFileName(cand).ToLowerInvariant();
                if (wave == 1 && (b.Contains("1st", StringComparison.Ordinal) || b.Contains("wave1", StringComparison.Ordinal)))
                {
                    nfsmsPath = cand;
                    break;
                }
                if (wave == 2 && (b.Contains("pack_install", StringComparison.Ordinal) || b.Contains("2nd", StringComparison.Ordinal) || b.Contains("wave2", StringComparison.Ordinal)))
                {
                    nfsmsPath = cand;
                    break;
                }
            }

            Dictionary<string, List<string>> scriptsByCar = SplitNfsms(nfsmsPath, cars);
            Directory.CreateDirectory(outDir);

            foreach (var (rel, full) in allFiles)
            {
                string[] parts = rel.Split('/');
                string[] upperParts = parts.Select(p => p.ToUpperInvariant()).ToArray();

                int carsIdx = Array.LastIndexOf(upperParts, "CARS");
                if (carsIdx >= 0 && carsIdx + 2 < parts.Length)
                {
                    string sub = upperParts[carsIdx + 1];
                    if (carSet.Contains(sub))
                    {
                        string destRel = Path.Combine(parts.Skip(carsIdx + 2).ToArray());
                        CopyFileAtomic(full, Path.Combine(outDir, sub, destRel));
                        continue;
                    }
                    if (sub == "DAMAGE" && parts[^1].EndsWith(".damage", StringComparison.OrdinalIgnoreCase))
                    {
                        string stem = Path.GetFileNameWithoutExtension(parts[^1]).ToUpperInvariant();
                        if (carSet.Contains(stem))
                        {
                            CopyFileAtomic(full, Path.Combine(outDir, stem, parts[^1].ToLowerInvariant()));
                            continue;
                        }
                    }
                }

                if (parts[^1].EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                {
                    string stem = Path.GetFileNameWithoutExtension(parts[^1]).ToUpperInvariant();
                    if (carSet.Contains(stem))
                    {
                        CopyFileAtomic(full, Path.Combine(outDir, stem, "car.ini"));
                        continue;
                    }
                }

                if (wave == 2)
                {
                    string lowerName = parts[^1].ToLowerInvariant();
                    if (lowerName.StartsWith("car_205-", StringComparison.Ordinal) && lowerName.EndsWith(".tmx", StringComparison.Ordinal))
                    {
                        CopyFileAtomic(full, Path.Combine(outDir, "787B", "SOUND", "ENGINE", parts[^1]));
                        continue;
                    }
                    if (string.Equals(parts[^1], "CARSELECT_MANUFACTURER_ISUZU.DDS", StringComparison.OrdinalIgnoreCase))
                    {
                        CopyFileAtomic(full, Path.Combine(outDir, "4200R", "FRONTEND", "CARSELECT_MANUFACTURER_ISUZU.dds"));
                        continue;
                    }
                }
            }

            var missing = new List<string>();
            foreach (string car in cars)
            {
                string carDir = Path.Combine(outDir, car);
                if (!File.Exists(Path.Combine(carDir, "GEOMETRY.BIN"))) missing.Add(car + "/GEOMETRY.BIN");
                if (!File.Exists(Path.Combine(carDir, "car.ini"))) missing.Add(car + "/car.ini");
                List<string> lines = scriptsByCar[car.ToLowerInvariant()];
                if (lines.Count == 0) missing.Add(car + "/attributes.nfsms");
                string content = string.Join("\n", lines) + "\n";
                WriteBytesAtomic(Path.Combine(carDir, "attributes.nfsms"), new UTF8Encoding(false).GetBytes(content));
            }

            if (missing.Count > 0)
                throw new InvalidDataException("Missing required Wave " + wave + " assets after extraction: " + string.Join(", ", missing.Take(8)));
        }

        public static Dictionary<string, List<string>> SplitNfsms(string scriptPath, IReadOnlyList<string> carsUpper)
        {
            string[] carsLower = carsUpper.Select(c => c.ToLowerInvariant()).ToArray();
            var owned = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var outLines = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string c in carsLower)
            {
                owned[c] = new HashSet<string>(StringComparer.Ordinal) { c };
                outLines[c] = new List<string>();
            }
            foreach (var (alias, owner) in JdmAliases)
            {
                if (owned.TryGetValue(owner, out HashSet<string> nodes))
                    nodes.Add(alias);
            }

            var pendingCarList = new Dictionary<(string ListCol, string FieldIdx), Dictionary<string, string>>();
            string curCar = null;

            string FindOwnerByToken(string tok)
            {
                int bracket = tok.IndexOf('[');
                string baseTok = (bracket >= 0 ? tok.Substring(0, bracket) : tok).ToLowerInvariant();
                foreach (string owner in carsLower)
                {
                    if (owned[owner].Contains(baseTok)) return owner;
                }
                foreach (string owner in carsLower)
                {
                    if (baseTok.Contains(owner, StringComparison.Ordinal)) return owner;
                }
                foreach (var (alias, owner) in JdmAliases)
                {
                    if (owned.ContainsKey(owner) && baseTok.Contains(alias, StringComparison.Ordinal)) return owner;
                }
                return null;
            }

            string[] rawLines = File.ReadAllLines(scriptPath, Encoding.UTF8);
            for (int i = 0; i < rawLines.Length; i++)
            {
                int lineNum = i + 1;
                string line = rawLines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith("//", StringComparison.Ordinal))
                    continue;

                string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                string cmd = parts[0];

                if (parts.Length >= 2 && parts[1] == "car_list")
                {
                    if (cmd == "resize_field") continue;
                    if (cmd == "update_field" && parts.Length >= 6)
                    {
                        string listCol = parts[2];
                        string fieldIdx = parts[3];
                        string sub = parts[4];
                        string val = parts[5];
                        var key = (listCol, fieldIdx);
                        if (!pendingCarList.TryGetValue(key, out Dictionary<string, string> entry))
                        {
                            entry = new Dictionary<string, string>(StringComparer.Ordinal);
                            pendingCarList[key] = entry;
                        }
                        entry[sub] = val;
                        if (entry.TryGetValue("Class", out string refCls) && entry.TryGetValue("Collection", out string refCol))
                        {
                            string targetCar = refCol.ToLowerInvariant();
                            if (!outLines.TryGetValue(targetCar, out List<string> targetList))
                                throw new InvalidDataException($"Unknown car in car_list L{lineNum}: {line}");
                            int br = fieldIdx.IndexOf('[');
                            string fieldName = br >= 0 ? fieldIdx.Substring(0, br) : fieldIdx;
                            targetList.Add($"append_field car_list {listCol} {fieldName} {refCls} {refCol}");
                            pendingCarList.Remove(key);
                        }
                        continue;
                    }
                    throw new InvalidDataException($"Unhandled car_list command at L{lineNum}: {line}");
                }

                if (cmd == "copy_node" && parts.Length >= 4)
                {
                    string dst = parts.Length >= 5 ? parts[4] : parts[3];
                    string owner = FindOwnerByToken(dst);
                    if (owner == null && parts.Length >= 5) owner = FindOwnerByToken(parts[3]);
                    owner ??= curCar;
                    if (owner == null) throw new InvalidDataException($"No owner for copy_node L{lineNum}: {line}");
                    owned[owner].Add(dst.ToLowerInvariant());
                    curCar = owner;
                    outLines[owner].Add(line);
                    continue;
                }

                if (cmd == "add_node" && parts.Length >= 3)
                {
                    string dst = parts.Length >= 4 ? parts[3] : parts[2];
                    string owner = FindOwnerByToken(dst) ?? curCar;
                    if (owner == null) throw new InvalidDataException($"No owner for add_node L{lineNum}: {line}");
                    owned[owner].Add(dst.ToLowerInvariant());
                    curCar = owner;
                    outLines[owner].Add(line);
                    continue;
                }

                string lineOwner = null;
                if (cmd == "copy_fields" && parts.Length >= 4)
                    lineOwner = FindOwnerByToken(parts[3]);
                else if (parts.Length >= 3)
                    lineOwner = FindOwnerByToken(parts[2]);

                if (lineOwner == null) lineOwner = curCar;
                else curCar = lineOwner;
                if (lineOwner == null) throw new InvalidDataException($"No owner at L{lineNum}: {line}");
                outLines[lineOwner].Add(line);
            }

            if (pendingCarList.Count > 0)
                throw new InvalidDataException("Unpaired car_list entries in ModScript.");
            return outLines;
        }

        public static void ExtractRimPack(string sourceDir, string outDir)
        {
            string packRoot = Path.Combine(outDir, "RimPack");
            string[] targetSuffixes =
            {
                "group01/geometry.bin",
                "group01/textures.bin",
                "group02/geometry.bin",
                "group02/textures.bin",
                "parts/group01.bin",
                "parts/group02.bin",
                "parts/as_rims_pack.bin",
            };
            var found = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (string full in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(sourceDir, full).Replace('\\', '/').ToLowerInvariant();
                foreach (string suffix in targetSuffixes)
                {
                    if (rel.Equals(suffix, StringComparison.Ordinal) || rel.EndsWith("/" + suffix, StringComparison.Ordinal))
                        found[suffix] = full;
                }
            }

            string[] missing = targetSuffixes.Where(k => !found.ContainsKey(k)).ToArray();
            if (missing.Length > 0)
                throw new InvalidDataException("Missing RimPack asset(s): " + string.Join(", ", missing));

            foreach (string grp in new[] { "GROUP01", "GROUP02" })
            {
                string grpLow = grp.ToLowerInvariant();
                foreach (string fname in new[] { "GEOMETRY.BIN", "TEXTURES.BIN" })
                {
                    string src = found[grpLow + "/" + fname.ToLowerInvariant()];
                    CopyFileAtomic(src, Path.Combine(packRoot, "FILES", "CARS", grp, fname));
                }

                byte[] partsBin = File.ReadAllBytes(found["parts/" + grpLow + ".bin"]);
                byte[] opsp = ConvertDbModelPartToOpsp(partsBin);
                WriteBytesAtomic(Path.Combine(packRoot, "GLOBALB", grp + ".parts"), opsp);
            }

            byte[] asRimsBin = File.ReadAllBytes(found["parts/as_rims_pack.bin"]);
            byte[] tpk = ConvertTpkBlockToRaw(asRimsBin);
            WriteBytesAtomic(Path.Combine(packRoot, "GLOBALB", "AS_RIMS_PACK.tpk"), tpk);
        }

        public static uint BinHash(string s)
        {
            uint h = 0xFFFFFFFFu;
            foreach (byte b in Encoding.ASCII.GetBytes(s))
                h = unchecked(h * 33u + b);
            return h;
        }

        public static byte[] DecompEa(ReadOnlySpan<byte> inp)
        {
            if (inp.Length >= 16 && inp[0] == 'R' && inp[1] == 'A' && inp[2] == 'W' && inp[3] == 'W')
            {
                int sz = BinaryPrimitives.ReadInt32LittleEndian(inp.Slice(8, 4));
                return inp.Slice(16, sz).ToArray();
            }
            if (inp.Length >= 16 && inp[0] == 'J' && inp[1] == 'D' && inp[2] == 'L' && inp[3] == 'Z' && inp[4] == 2)
            {
                int expected = BinaryPrimitives.ReadInt32LittleEndian(inp.Slice(8, 4));
                byte[] outBuf = new byte[expected];
                int inPos = 16, outPos = 0, f1 = 1, f2 = 1;
                while (inPos < inp.Length && outPos < expected)
                {
                    if (f1 == 1) f1 = inp[inPos++] | 0x100;
                    if (f2 == 1) f2 = inp[inPos++] | 0x100;
                    if ((f1 & 1) != 0)
                    {
                        int length, dist;
                        if ((f2 & 1) != 0)
                        {
                            length = (inp[inPos + 1] | ((inp[inPos] & 0xF0) << 4)) + 3;
                            dist = (inp[inPos] & 0x0F) + 1;
                        }
                        else
                        {
                            dist = (inp[inPos + 1] | ((inp[inPos] & 0xE0) << 3)) + 17;
                            length = (inp[inPos] & 0x1F) + 3;
                        }
                        inPos += 2;
                        for (int i = 0; i < length; i++)
                        {
                            if (outPos + i < expected)
                                outBuf[outPos + i] = outBuf[outPos + i - dist];
                        }
                        outPos += length;
                        f2 >>= 1;
                    }
                    else
                    {
                        outBuf[outPos++] = inp[inPos++];
                    }
                    f1 >>= 1;
                }
                if (outPos == outBuf.Length) return outBuf;
                byte[] trimmed = new byte[outPos];
                Buffer.BlockCopy(outBuf, 0, trimmed, 0, outPos);
                return trimmed;
            }
            throw new InvalidDataException("Unsupported EA compression container.");
        }

        static (string Text, int NextPos) ReadCString(ReadOnlySpan<byte> buf, int pos)
        {
            int relEnd = buf.Slice(pos).IndexOf((byte)0);
            if (relEnd < 0) throw new InvalidDataException("Unterminated string in binary payload.");
            return (Encoding.UTF8.GetString(buf.Slice(pos, relEnd)), pos + relEnd + 1);
        }

        public static byte[] ConvertDbModelPartToOpsp(byte[] raw)
        {
            ReadOnlySpan<byte> span = raw;
            if (span.Length < 20 || span[0] != 'g' || span[1] != 'M' || span[2] != 'p' || span[3] != 'B')
                throw new InvalidDataException("Invalid DBModelParts gMpB header.");
            int sz = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(16, 4));
            byte[] dec = DecompEa(span.Slice(20, sz));
            ReadOnlySpan<byte> d = dec;

            int pos = 0;
            string cname;
            (cname, pos) = ReadCString(d, pos);
            uint pcount = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(pos, 4));
            pos += 4;

            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms);
            bw.Write(Encoding.ASCII.GetBytes("OPSP"));
            bw.Write(1u);
            bw.Write(BinHash(cname));
            bw.Write(pcount);

            for (uint p = 0; p < pcount; p++)
            {
                uint ac = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(pos, 4));
                pos += 4;
                bw.Write((ushort)ac);
                for (uint a = 0; a < ac; a++)
                {
                    uint key = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(pos, 4));
                    pos += 4;
                    if (!CarPartKeys.TryGetValue(key, out PartKeyType t))
                        throw new InvalidDataException($"Unsupported DBCarParts key 0x{key:X8}");

                    switch (t)
                    {
                        case PartKeyType.Boolean:
                        {
                            uint val = d[pos++] != 0 ? 1u : 0u;
                            bw.Write(key);
                            bw.Write((byte)0);
                            bw.Write(val);
                            break;
                        }
                        case PartKeyType.Color:
                        case PartKeyType.Integer:
                        case PartKeyType.Floating:
                        {
                            uint val = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(pos, 4));
                            pos += 4;
                            bw.Write(key);
                            bw.Write((byte)0);
                            bw.Write(val);
                            break;
                        }
                        case PartKeyType.CarPartID:
                        {
                            byte lvl = d[pos];
                            byte pid = d[pos + 1];
                            pos += 2;
                            bw.Write(key);
                            bw.Write((byte)0);
                            bw.Write((uint)(lvl | (pid << 8)));
                            break;
                        }
                        case PartKeyType.Key:
                        {
                            string s;
                            (s, pos) = ReadCString(d, pos);
                            uint val = s.Length == 0 ? 0xFFFFFFFFu : BinHash(s);
                            bw.Write(key);
                            bw.Write((byte)0);
                            bw.Write(val);
                            break;
                        }
                        case PartKeyType.String:
                        {
                            byte ex = d[pos++] != 0 ? (byte)1 : (byte)0;
                            string s = "";
                            if (ex != 0) (s, pos) = ReadCString(d, pos);
                            byte[] sb = Encoding.ASCII.GetBytes(s);
                            bw.Write(key);
                            bw.Write((byte)1);
                            bw.Write(ex);
                            if (ex != 0)
                            {
                                bw.Write((ushort)sb.Length);
                                bw.Write(sb);
                            }
                            break;
                        }
                        case PartKeyType.TwoString:
                        {
                            byte ex1 = d[pos] != 0 ? (byte)1 : (byte)0;
                            byte ex2 = d[pos + 1] != 0 ? (byte)1 : (byte)0;
                            pos += 2;
                            string s1 = "", s2 = "";
                            if (ex1 != 0) (s1, pos) = ReadCString(d, pos);
                            if (ex2 != 0) (s2, pos) = ReadCString(d, pos);
                            byte[] sb1 = Encoding.ASCII.GetBytes(s1);
                            byte[] sb2 = Encoding.ASCII.GetBytes(s2);
                            bw.Write(key);
                            bw.Write((byte)2);
                            bw.Write(ex1);
                            if (ex1 != 0)
                            {
                                bw.Write((ushort)sb1.Length);
                                bw.Write(sb1);
                            }
                            bw.Write(ex2);
                            if (ex2 != 0)
                            {
                                bw.Write((ushort)sb2.Length);
                                bw.Write(sb2);
                            }
                            break;
                        }
                    }
                }
            }

            if (pos != d.Length)
                throw new InvalidDataException($"Trailing bytes in DBModelParts payload: {pos}/{d.Length}");
            return ms.ToArray();
        }

        sealed class TpkTexture
        {
            public string Name;
            public uint BinKey, CubeEnv, ClassKey, Size, PalSize, Area;
            public short Width, Height;
            public byte CompType, PalComp, Mips, Tileable, Bias, RenderOrd, ScrollT, UsedFlag, AlphaSort, AlphaUsage, AlphaBlend, Flags, MipBias;
            public short NumPal, ScrollTs, ScrollSs, ScrollSt, OffS, OffT, ScaleS, ScaleT;
            public byte[] Pix;
            public uint PalOff, Off;
        }

        public static byte[] ConvertTpkBlockToRaw(byte[] raw)
        {
            ReadOnlySpan<byte> span = raw;
            if (span.Length < 24 || span[0] != 'g' || span[1] != 'M' || span[2] != 'p' || span[3] != 'B')
                throw new InvalidDataException("Invalid TPKBlock gMpB header.");
            int hdrSz = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(20, 4));
            byte[] tpkMeta = DecompEa(span.Slice(24, hdrSz));
            int pos = 24 + hdrSz;

            ReadOnlySpan<byte> metaSpan = tpkMeta;
            (string cname, int mpMeta) = ReadCString(metaSpan, 0);
            uint animCnt = BinaryPrimitives.ReadUInt32LittleEndian(metaSpan.Slice(mpMeta + 4, 4));
            uint pageCnt = BinaryPrimitives.ReadUInt32LittleEndian(metaSpan.Slice(mpMeta + 8, 4));
            uint texCnt = BinaryPrimitives.ReadUInt32LittleEndian(metaSpan.Slice(mpMeta + 12, 4));
            if (animCnt != 0 || pageCnt != 0)
                throw new InvalidDataException("TPK animations/texture pages are not supported.");

            var textures = new List<TpkTexture>((int)texCnt);
            for (uint ti = 0; ti < texCnt; ti++)
            {
                if (pos + 24 > span.Length || span[pos] != 'g' || span[pos + 1] != 'M' || span[pos + 2] != 'p' || span[pos + 3] != 'B')
                    throw new InvalidDataException("Truncated TEXTURE block in TPK.");
                int metaCompSz = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(pos + 20, 4));
                byte[] meta = DecompEa(span.Slice(pos + 24, metaCompSz));
                int rpos = pos + 24 + metaCompSz;
                ReadOnlySpan<byte> m = meta;

                int mp = 0;
                (string tname, mp) = ReadCString(m, mp);
                uint binkey = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp, 4));
                uint cubeEnv = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp + 4, 4));
                uint classKey = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp + 8, 4));
                uint tsize = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp + 12, 4));
                uint palsize = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp + 16, 4));
                uint area = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp + 20, 4));
                short width = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 24, 2));
                short height = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 26, 2));
                mp += 28;

                byte compType = m[mp++];
                byte palComp = m[mp++];
                short numPal = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp, 2)); mp += 2;
                byte mips = m[mp++];
                byte tileable = m[mp++];
                byte bias = m[mp++];
                byte renderOrd = m[mp++];
                byte scrollT = m[mp++];
                byte usedFlag = m[mp++];
                byte alphaSort = m[mp++];
                byte alphaUsage = m[mp++];
                byte alphaBlend = m[mp++];
                byte flags = m[mp++];
                byte mipBias = m[mp++];

                short scrollTs = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp, 2));
                short scrollSs = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 2, 2));
                short scrollSt = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 4, 2));
                short offS = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 6, 2));
                short offT = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 8, 2));
                short scaleS = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 10, 2));
                short scaleT = BinaryPrimitives.ReadInt16LittleEndian(m.Slice(mp + 12, 2));
                mp += 14 + 0x20;
                uint chunkCnt = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(mp, 4));

                byte[] pix = new byte[checked((int)(tsize + palsize))];
                for (uint loop = 0; loop < chunkCnt; loop++)
                {
                    int csz = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(rpos, 4));
                    rpos += 4;
                    byte[] dec = DecompEa(span.Slice(rpos, csz));
                    rpos += csz;
                    Buffer.BlockCopy(dec, 0, pix, (int)(loop << 15), dec.Length);
                }
                pos = rpos;

                textures.Add(new TpkTexture
                {
                    Name = tname,
                    BinKey = binkey,
                    CubeEnv = cubeEnv,
                    ClassKey = classKey,
                    Size = tsize,
                    PalSize = palsize,
                    Area = area,
                    Width = width,
                    Height = height,
                    CompType = compType,
                    PalComp = palComp,
                    NumPal = numPal,
                    Mips = mips,
                    Tileable = tileable,
                    Bias = bias,
                    RenderOrd = renderOrd,
                    ScrollT = scrollT,
                    UsedFlag = usedFlag,
                    AlphaSort = alphaSort,
                    AlphaUsage = alphaUsage,
                    AlphaBlend = alphaBlend,
                    Flags = flags,
                    MipBias = mipBias,
                    ScrollTs = scrollTs,
                    ScrollSs = scrollSs,
                    ScrollSt = scrollSt,
                    OffS = offS,
                    OffT = offT,
                    ScaleS = scaleS,
                    ScaleT = scaleT,
                    Pix = pix,
                });
            }

            string fname = cname + ".xml";
            uint fhash = BinHash(fname);

            byte[] infoBytes;
            using (var infoMs = new MemoryStream())
            using (var iw = new BinaryWriter(infoMs))
            {
                // Chunk 0x33310001
                byte[] p1 = new byte[4 + 0x1C + 0x40 + 4 + 0x18];
                BinaryPrimitives.WriteUInt32LittleEndian(p1.AsSpan(0, 4), 8u);
                byte[] cnameBytes = Encoding.ASCII.GetBytes(cname);
                Buffer.BlockCopy(cnameBytes, 0, p1, 4, Math.Min(cnameBytes.Length, 0x1B));
                byte[] fnameBytes = Encoding.ASCII.GetBytes(fname);
                Buffer.BlockCopy(fnameBytes, 0, p1, 4 + 0x1C, Math.Min(fnameBytes.Length, 0x3F));
                BinaryPrimitives.WriteUInt32LittleEndian(p1.AsSpan(4 + 0x1C + 0x40, 4), fhash);
                iw.Write(0x33310001u);
                iw.Write((uint)p1.Length);
                iw.Write(p1);

                // Chunk 0x33310002
                using (var p2Ms = new MemoryStream())
                using (var p2w = new BinaryWriter(p2Ms))
                {
                    foreach (TpkTexture t in textures)
                    {
                        p2w.Write(t.BinKey);
                        p2w.Write(0);
                    }
                    byte[] p2 = p2Ms.ToArray();
                    iw.Write(0x33310002u);
                    iw.Write((uint)p2.Length);
                    iw.Write(p2);
                }

                // Chunk 0x33310004
                using (var p4Ms = new MemoryStream())
                using (var p4w = new BinaryWriter(p4Ms))
                {
                    uint curOff = 0;
                    foreach (TpkTexture t in textures)
                    {
                        t.PalOff = curOff;
                        t.Off = curOff + t.PalSize;
                        byte[] nb = Encoding.ASCII.GetBytes(t.Name);
                        int a1 = Math.Min(nb.Length, 0x22);
                        int a2 = 0x5D + a1 - ((1 + a1) % 4);
                        byte l2w = t.Width > 0 ? (byte)BitOperations.Log2((uint)t.Width) : (byte)0;
                        byte l2h = t.Height > 0 ? (byte)BitOperations.Log2((uint)t.Height) : (byte)0;

                        p4w.Write(t.CubeEnv);
                        p4w.Write(0UL);
                        p4w.Write(t.BinKey);
                        p4w.Write(t.ClassKey);
                        p4w.Write(t.Off);
                        p4w.Write(t.PalSize == 0 ? -1 : (int)t.PalOff);
                        p4w.Write((int)t.Size);
                        p4w.Write((int)t.PalSize);
                        p4w.Write((int)t.Area);
                        p4w.Write(t.Width);
                        p4w.Write(t.Height);
                        p4w.Write(l2w);
                        p4w.Write(l2h);
                        p4w.Write(t.CompType);
                        p4w.Write(t.PalComp);
                        p4w.Write(t.NumPal);
                        p4w.Write(t.Mips);
                        p4w.Write(t.Tileable);
                        p4w.Write(t.Bias);
                        p4w.Write(t.RenderOrd);
                        p4w.Write(t.ScrollT);
                        p4w.Write(t.UsedFlag);
                        p4w.Write(t.AlphaSort);
                        p4w.Write(t.AlphaUsage);
                        p4w.Write(t.AlphaBlend);
                        p4w.Write(t.Flags);
                        p4w.Write(t.MipBias);
                        p4w.Write((byte)0);
                        p4w.Write(t.ScrollTs);
                        p4w.Write(t.ScrollSs);
                        p4w.Write(t.ScrollSt);
                        p4w.Write(t.OffS);
                        p4w.Write(t.OffT);
                        p4w.Write(t.ScaleS);
                        p4w.Write(t.ScaleT);
                        p4w.Write(0u);
                        p4w.Write(0u);
                        p4w.Write(0u);
                        p4w.Write((byte)(a2 - 0x59));
                        p4w.Write(nb, 0, a1);
                        p4w.Write((byte)0);
                        while ((p4Ms.Length % 4) != 0) p4w.Write((byte)0);

                        curOff += t.PalSize + t.Size;
                        uint pad = 0x80u - (curOff % 0x80u);
                        if (pad != 0x80u) curOff += pad;
                    }
                    byte[] p4 = p4Ms.ToArray();
                    iw.Write(0x33310004u);
                    iw.Write((uint)p4.Length);
                    iw.Write(p4);
                }

                // Chunk 0x33310005
                using (var p5Ms = new MemoryStream())
                using (var p5w = new BinaryWriter(p5Ms))
                {
                    foreach (TpkTexture t in textures)
                    {
                        uint fourcc = t.CompType switch
                        {
                            32 => 0x15u,
                            34 => 0x31545844u,
                            36 => 0x33545844u,
                            38 => 0x35545844u,
                            _ => throw new InvalidDataException($"Unsupported texture compression type {t.CompType} on {t.Name}"),
                        };
                        p5w.Write(0u);
                        p5w.Write(0UL);
                        p5w.Write(fourcc);
                        p5w.Write(0UL);
                    }
                    byte[] p5 = p5Ms.ToArray();
                    iw.Write(0x33310005u);
                    iw.Write((uint)p5.Length);
                    iw.Write(p5);
                }

                infoBytes = infoMs.ToArray();
            }

            byte[] bodyBytes;
            using (var bodyMs = new MemoryStream())
            using (var bw = new BinaryWriter(bodyMs))
            {
                bw.Write(0u);
                bw.Write(0x30u);
                bw.Write(new byte[0x30]);

                bw.Write(0xB3310000u);
                bw.Write((uint)infoBytes.Length);
                bw.Write(infoBytes);

                long curPos = 8 + bodyMs.Length;
                int padLen = (int)((0x80 - (curPos % 0x80)) % 0x80);
                if (padLen < 8) padLen += 0x80;
                bw.Write(0u);
                bw.Write((uint)(padLen - 8));
                bw.Write(new byte[padLen - 8]);

                byte[] dataBytes;
                using (var dataMs = new MemoryStream())
                using (var dw = new BinaryWriter(dataMs))
                {
                    dw.Write(0x33320001u);
                    dw.Write(0x18u);
                    dw.Write(0UL);
                    dw.Write(1u);
                    dw.Write(fhash);
                    dw.Write(0UL);
                    dw.Write(0u);
                    dw.Write(0x50u);
                    dw.Write(new byte[0x20 + 0x30]);

                    using (var d2Ms = new MemoryStream())
                    using (var d2w = new BinaryWriter(d2Ms))
                    {
                        byte[] hdr = new byte[0x78];
                        Array.Fill(hdr, (byte)0x11);
                        d2w.Write(hdr);
                        foreach (TpkTexture t in textures)
                        {
                            d2w.Write(t.Pix);
                            long p = d2Ms.Length - 0x78;
                            if (p % 0x80 != 0)
                                d2w.Write(new byte[0x80 - (int)(p % 0x80)]);
                        }
                        byte[] d2 = d2Ms.ToArray();
                        dw.Write(0x33320002u);
                        dw.Write((uint)d2.Length);
                        dw.Write(d2);
                    }
                    dataBytes = dataMs.ToArray();
                }

                bw.Write(0xB3320000u);
                bw.Write((uint)dataBytes.Length);
                bw.Write(dataBytes);
                bodyBytes = bodyMs.ToArray();
            }

            using var finalMs = new MemoryStream();
            using var fw = new BinaryWriter(finalMs);
            fw.Write(0xB3300000u);
            fw.Write((uint)bodyBytes.Length);
            fw.Write(bodyBytes);
            return finalMs.ToArray();
        }

        static void WriteBytesAtomic(string dst, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            string tmp = dst + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, dst, true);
        }

        static void CopyFileAtomic(string src, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            string tmp = dst + ".tmp";
            File.Copy(src, tmp, true);
            File.Move(tmp, dst, true);
        }
    }
}
