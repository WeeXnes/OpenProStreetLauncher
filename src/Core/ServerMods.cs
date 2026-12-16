using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenProStreetLauncher
{
    sealed class ServerModEntry
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("modId")] public string ModId { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = "sdk";
        [JsonPropertyName("hash")] public string Hash { get; set; } = "";
        [JsonPropertyName("repo")] public string Repo { get; set; } = "";
        [JsonPropertyName("version")] public string Version { get; set; } = "";
        [JsonPropertyName("folder")] public string Folder { get; set; } = "";
        [JsonPropertyName("downloadUrl")] public string DownloadUrl { get; set; } = "";
        [JsonPropertyName("zipSha256")] public string ZipSha256 { get; set; } = "";
        [JsonPropertyName("autoInstall")] public bool AutoInstall { get; set; }
    }

    sealed class ServerModManifest
    {
        [JsonPropertyName("mods")] public List<ServerModEntry> Mods { get; set; } = new List<ServerModEntry>();
    }

    sealed class ManagedModReceipt
    {
        [JsonPropertyName("folder")] public string Folder { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("version")] public string Version { get; set; } = "";
        [JsonPropertyName("hash")] public string Hash { get; set; } = "";
        [JsonPropertyName("zipSha256")] public string ZipSha256 { get; set; } = "";
    }

    sealed class ManagedModsState
    {
        [JsonPropertyName("mods")] public Dictionary<string, ManagedModReceipt> Mods { get; set; } =
            new Dictionary<string, ManagedModReceipt>(StringComparer.OrdinalIgnoreCase);
    }

    sealed class InstalledSdkMod
    {
        public string Folder = "";
        public string Name = "";
        public string Version = "";
        public bool IsManaged;
    }

    sealed class ServerModSyncResult
    {
        public int Installed;
        public int Updated;
        public int Removed;
        public int Unchanged;
        public string Summary =>
            $"Server mods synced: {Installed} installed, {Updated} updated, {Removed} removed, {Unchanged} up to date.";
    }

    // Synchronizes server-mandated auto-install SDK mods from the configured OpenProStreet server
    // (/mods.json) into <GameDir>/OpenProStreetMods/<Folder>/ while storing receipts in
    // <GameDir>/OpenProStreetMods/.ops_managed.json so per-mod BLAKE2b-256 directory hashes match CI.
    static class ServerMods
    {
        const string ReceiptFileName = ".ops_managed.json";

        static readonly HttpClient ManifestHttp = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(4),
        };

        static ServerMods()
        {
            ManifestHttp.DefaultRequestHeaders.UserAgent.ParseAdd("OpenProStreetLauncher/" + AppInfo.Version);
        }

        public static string ManifestUrlFor(ClientSettings settings)
        {
            if (settings == null) return null;
            string host = (settings.EaNationHost ?? "").Trim();
            if (host.Length == 0) host = (settings.Address ?? "").Trim();
            if (host.Length == 0)
            {
                if (!settings.UseEaNation) return null;
                host = ClientSettings.DefaultAddress;
            }
            int colon = host.IndexOf(':');
            if (colon >= 0) host = host.Substring(0, colon);
            if (string.Equals(host, ClientSettings.DefaultAddress, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(host, "ops." + ClientSettings.DefaultAddress, StringComparison.OrdinalIgnoreCase))
            {
                return "https://ops.weexnes.dev/mods.json";
            }
            int port = settings.EaNationHttpPort > 0 ? settings.EaNationHttpPort : ClientSettings.DefaultEaNationHttpPort;
            return $"http://{host}:{port}/mods.json";
        }

        public static bool IsSafeFolderName(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || folder == "." || folder == "..") return false;
            return folder.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) < 0;
        }

        public static string SdkModsDir(string gameDir) =>
            string.IsNullOrWhiteSpace(gameDir) ? null : Path.Combine(gameDir, "OpenProStreetMods");

        public static List<InstalledSdkMod> InstalledSdkMods(string gameDir)
        {
            List<InstalledSdkMod> list = new List<InstalledSdkMod>();
            string modsRoot = SdkModsDir(gameDir);
            if (string.IsNullOrEmpty(modsRoot) || !Directory.Exists(modsRoot)) return list;

            ManagedModsState state = ReadState(Path.Combine(modsRoot, ReceiptFileName));
            foreach (string dir in Directory.GetDirectories(modsRoot).OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
            {
                string folder = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(folder) || folder.StartsWith('.')) continue;
                if (Directory.GetFiles(dir, "*.opsmod", SearchOption.TopDirectoryOnly).Length == 0) continue;

                state.Mods.TryGetValue(folder, out ManagedModReceipt receipt);
                list.Add(new InstalledSdkMod
                {
                    Folder = folder,
                    Name = !string.IsNullOrWhiteSpace(receipt?.Name) ? receipt.Name : folder,
                    Version = receipt?.Version ?? "",
                    IsManaged = receipt != null,
                });
            }
            return list;
        }

        public static ServerModSyncResult Sync(string gameDir, ClientSettings settings, Action<string> log = null, Action<double> onProgress = null)
        {
            ServerModSyncResult result = new ServerModSyncResult();
            string url = ManifestUrlFor(settings);
            string modsRoot = SdkModsDir(gameDir);
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(modsRoot)) return result;

            ServerModManifest manifest;
            using (HttpResponseMessage response = ManifestHttp.GetAsync(url).GetAwaiter().GetResult())
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return result;
                response.EnsureSuccessStatusCode();
                using Stream body = response.Content.ReadAsStream();
                manifest = JsonSerializer.Deserialize<ServerModManifest>(body) ?? new ServerModManifest();
            }

            List<ServerModEntry> desired = (manifest.Mods ?? new List<ServerModEntry>())
                .Where(m => m.AutoInstall &&
                            IsSafeFolderName(m.Folder) &&
                            !string.IsNullOrWhiteSpace(m.DownloadUrl) &&
                            (m.DownloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                             m.DownloadUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            Directory.CreateDirectory(modsRoot);
            string statePath = Path.Combine(modsRoot, ReceiptFileName);
            ManagedModsState state = ReadState(statePath);
            bool stateDirty = false;

            // Migrate & clean up legacy per-folder .ops_managed.json receipts so they don't alter directory hashes.
            foreach (string dir in Directory.GetDirectories(modsRoot))
            {
                string legacyPath = Path.Combine(dir, ReceiptFileName);
                if (!File.Exists(legacyPath)) continue;
                string folder = Path.GetFileName(dir);
                ManagedModReceipt legacy = ReadReceipt(legacyPath);
                if (legacy != null && !state.Mods.ContainsKey(folder))
                {
                    if (string.IsNullOrWhiteSpace(legacy.Folder)) legacy.Folder = folder;
                    state.Mods[folder] = legacy;
                }
                File.Delete(legacyPath);
                stateDirty = true;
            }

            try
            {
                HashSet<string> desiredFolders = new HashSet<string>(desired.Select(m => m.Folder), StringComparer.OrdinalIgnoreCase);

                // Clean up previously auto-installed mods that were removed or unchecked in the panel.
                foreach (string folder in state.Mods.Keys.ToList())
                {
                    if (desiredFolders.Contains(folder)) continue;
                    string targetDir = Path.Combine(modsRoot, folder);
                    if (IsSafeFolderName(folder) && Directory.Exists(targetDir))
                    {
                        log?.Invoke($"Removing server mod {folder}...");
                        Directory.Delete(targetDir, true);
                        result.Removed++;
                    }
                    state.Mods.Remove(folder);
                    stateDirty = true;
                }

                foreach (ServerModEntry mod in desired)
                {
                    string targetDir = Path.Combine(modsRoot, mod.Folder);
                    state.Mods.TryGetValue(mod.Folder, out ManagedModReceipt existing);
                    bool hasOpsmod = Directory.Exists(targetDir) &&
                                     Directory.GetFiles(targetDir, "*.opsmod", SearchOption.TopDirectoryOnly).Length > 0;

                    if (existing != null && hasOpsmod &&
                        string.Equals(existing.Hash, mod.Hash ?? "", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.ZipSha256, mod.ZipSha256 ?? "", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.Version, mod.Version ?? "", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(existing.Name) && !string.IsNullOrWhiteSpace(mod.Name))
                        {
                            existing.Name = mod.Name;
                            stateDirty = true;
                        }
                        result.Unchanged++;
                        continue;
                    }

                    bool isUpdate = Directory.Exists(targetDir) && existing != null;
                    log?.Invoke($"{(isUpdate ? "Updating" : "Installing")} {mod.Name} v{mod.Version}...");

                    string tempZip = Path.Combine(modsRoot, $".{mod.Folder}.download.zip");
                    string stagingDir = Path.Combine(modsRoot, $".{mod.Folder}.staging");
                    try
                    {
                        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
                        Downloads.SaveUrl(mod.DownloadUrl, tempZip, onProgress);

                        if (!string.IsNullOrWhiteSpace(mod.ZipSha256))
                        {
                            string actualSha = Sha256Hex(tempZip);
                            if (!string.Equals(actualSha, mod.ZipSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                                throw new Exception($"SHA-256 mismatch for {mod.Name} (expected {mod.ZipSha256}, got {actualSha}).");
                        }

                        ExtractModZip(tempZip, mod.Folder, stagingDir);

                        if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
                        Directory.Move(stagingDir, targetDir);

                        state.Mods[mod.Folder] = new ManagedModReceipt
                        {
                            Folder = mod.Folder,
                            Name = mod.Name ?? mod.Folder,
                            Version = mod.Version ?? "",
                            Hash = mod.Hash ?? "",
                            ZipSha256 = mod.ZipSha256 ?? "",
                        };
                        stateDirty = true;

                        if (isUpdate) result.Updated++;
                        else result.Installed++;
                    }
                    finally
                    {
                        if (File.Exists(tempZip)) File.Delete(tempZip);
                        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
                    }
                }
            }
            finally
            {
                if (stateDirty) SaveState(statePath, state);
            }

            return result;
        }

        static ManagedModsState ReadState(string path)
        {
            ManagedModsState normalized = new ManagedModsState();
            try
            {
                if (!File.Exists(path)) return normalized;
                ManagedModsState parsed = JsonSerializer.Deserialize<ManagedModsState>(File.ReadAllText(path));
                if (parsed?.Mods != null)
                {
                    foreach (var kv in parsed.Mods)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null)
                            normalized.Mods[kv.Key] = kv.Value;
                    }
                }
            }
            catch (Exception)
            {
            }
            return normalized;
        }

        static void SaveState(string path, ManagedModsState state)
        {
            if (state.Mods.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            string json = JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path, true);
        }

        static ManagedModReceipt ReadReceipt(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                return JsonSerializer.Deserialize<ManagedModReceipt>(File.ReadAllText(path));
            }
            catch (Exception)
            {
                return null;
            }
        }

        static string Sha256Hex(string filePath)
        {
            using FileStream fs = File.OpenRead(filePath);
            byte[] hash = SHA256.HashData(fs);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        static void ExtractModZip(string zipPath, string folderName, string destDir)
        {
            Directory.CreateDirectory(destDir);
            string fullDest = Path.GetFullPath(destDir) + Path.DirectorySeparatorChar;
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            List<ZipArchiveEntry> entries = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
            string prefix = folderName + "/";
            bool hasFolderPrefix = entries.Count > 0 && entries.All(e =>
                e.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

            foreach (ZipArchiveEntry entry in entries)
            {
                string rel = entry.FullName.Replace('\\', '/');
                if (hasFolderPrefix) rel = rel.Substring(prefix.Length);
                if (string.IsNullOrEmpty(rel) || rel.StartsWith("/") || rel.Contains(".."))
                    throw new Exception("Unsafe archive path: " + entry.FullName);

                string outPath = Path.GetFullPath(Path.Combine(destDir, rel));
                if (!outPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Archive entry escapes destination: " + entry.FullName);

                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                entry.ExtractToFile(outPath, true);
            }
        }
    }
}
