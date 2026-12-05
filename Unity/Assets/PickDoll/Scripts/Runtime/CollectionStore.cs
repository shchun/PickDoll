using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace PickDoll
{
    // Local progress is partitioned by owner. Version 1 files remain immutable migration sources.
    public sealed class CollectionStore
    {
        [Serializable] public sealed class Receipt { public string ticket, species; }
        [Serializable] sealed class LegacySave { public int version; public List<Receipt> receipts = new List<Receipt>(); }
        [Serializable] sealed class OwnerSave { public string owner; public List<Receipt> receipts = new List<Receipt>(); }
        [Serializable] sealed class Save { public int version; public List<OwnerSave> owners = new List<OwnerSave>(); }
        [Serializable] sealed class CloudSave { public int schema; public List<Receipt> receipts = new List<Receipt>(); }
        [Serializable] sealed class ConflictArchive { public int version; public string owner, originalBase64, unmergedBase64, originalSha256, unmergedSha256; }

        const int LegacyVersion = 1, CurrentVersion = 2, CloudSchema = 1;
        const long MaxSaveBytes = 8 * 1024 * 1024, MaxCloudBytes = 1024 * 1024;
        const string GuestOwner = "guest";
        Save data = new Save { version = CurrentVersion };
        string activeOwner = GuestOwner;
        bool readOnly;
        public string Path { get; }
        public string LegacyPath { get; }
        public string Error { get; private set; }
        public bool RecoveredBackup { get; private set; }
        public int Total => ActiveReceipts.Count;
        public int GuestTotal => ReceiptsFor(GuestOwner).Count;
        public bool IsGuestActive => activeOwner == GuestOwner;
        public string ActiveOwner => activeOwner;

        private List<Receipt> ActiveReceipts => ReceiptsFor(activeOwner);
        private static readonly string testDirectory = "PickDoll-Week07-" + Guid.NewGuid().ToString("N");

        public static string DefaultPath
        {
            get
            {
                if (WeekSixteenSoak.Requested) return System.IO.Path.Combine(Application.temporaryCachePath, testDirectory, "collection-v2.json");
                if (WeekEighteenSavedGamesProbe.TryGetRequest(out _, out _, out var probeNonce)) return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PickDoll-Week18-Probe-" + probeNonce, "collection-v2.json");
                if (WeekSeventeenCheckIsolation.Requested) return System.IO.Path.Combine(WeekSeventeenCheckIsolation.Root, "collection-v2.json");
                var args = Environment.GetCommandLineArgs();
                if (args.Contains("--pickdoll-week11-test") || args.Contains("--pickdoll-week11-ui") || args.Contains("--pickdoll-week10-test") || args.Contains("--pickdoll-week10-ui") || args.Contains("--pickdoll-week07-test") || args.Contains("--pickdoll-week07-ui") || args.Contains("--pickdoll-week08-test") || args.Contains("--pickdoll-week08-ui") || args.Contains("--pickdoll-week09-test") || args.Contains("--pickdoll-week09-ui"))
                    return System.IO.Path.Combine(System.IO.Path.GetTempPath(), testDirectory, "collection-v2.json");
                return System.IO.Path.Combine(Application.persistentDataPath, "collection-v2.json");
            }
        }

        public CollectionStore(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            LegacyPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path) ?? "", "collection-v1.json");
            RestoreOrMigrate();
        }

        static bool IsValidOwner(string owner) => owner == GuestOwner ||
            (owner != null && owner.Length == 64 && owner.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f'));

        // A one-way digest namespaces local files without persisting/logging the provider's player ID.
        public static string AccountOwnerKey(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId)) return "";
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(playerId.Trim())).Select(b => b.ToString("x2")));
        }

        public bool SetActiveAccount(string playerId)
        {
            return SetActiveOwner(AccountOwnerKey(playerId));
        }

        public bool SetActiveOwner(string ownerKey)
        {
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner || readOnly) return false;
            activeOwner = ownerKey; return true;
        }

        public void SetGuestActive() { activeOwner = GuestOwner; }

        public int CountFor(string species) => ActiveReceipts.Count(r => r.species == species);
        public IReadOnlyList<Receipt> GetActiveReceipts() => Clone(ActiveReceipts);
        public IReadOnlyList<Receipt> GetGuestReceipts() => Clone(ReceiptsFor(GuestOwner));

        public IReadOnlyList<Receipt> GetAccountReceipts(string playerId)
        {
            var owner = AccountOwnerKey(playerId);
            return owner.Length == 0 ? Array.Empty<Receipt>() : Clone(ReceiptsFor(owner));
        }

        public int CountForOwner(string ownerKey) => IsValidOwner(ownerKey) ? ReceiptsFor(ownerKey).Count : 0;

        public bool TryPreviewGuestMerge(string ownerKey, out int total)
        {
            total = 0;
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner) return false;
            var receipts = ReceiptsFor(ownerKey).ToDictionary(r => r.ticket, r => r.species, StringComparer.Ordinal);
            foreach (var guest in ReceiptsFor(GuestOwner))
            {
                if (receipts.TryGetValue(guest.ticket, out var species) && species != guest.species) return false;
                receipts[guest.ticket] = guest.species;
            }
            total = receipts.Count; return true;
        }

        public bool Commit(string ticket, string species, out bool added)
        {
            added = false;
            if (readOnly || string.IsNullOrWhiteSpace(ticket) || string.IsNullOrWhiteSpace(species)) return false;
            var current = ActiveReceipts;
            var existing = current.FirstOrDefault(r => r.ticket == ticket);
            if (existing != null) return existing.species == species;
            var next = Clone(data);
            GetOrCreate(next, activeOwner).receipts.Add(new Receipt { ticket = ticket, species = species });
            if (!Persist(next)) return false;
            data = next; Error = null; added = true; return true;
        }

        // Explicit guest connection is additive; guest data is never removed by linking.
        public bool MergeGuestIntoActive(out int added)
        {
            added = 0;
            if (readOnly || IsGuestActive) return false;
            return MergeIntoActive(ReceiptsFor(GuestOwner), out added);
        }

        // Merges a decoded cloud snapshot into the active account. A ticket/species mismatch fails closed.
        public bool MergeCloudSnapshot(string json, out int added)
        {
            added = 0;
            if (readOnly || IsGuestActive || string.IsNullOrEmpty(json) || Encoding.UTF8.GetByteCount(json) > MaxCloudBytes) return false;
            return TryReadCloudSnapshot(Encoding.UTF8.GetBytes(json), out var receipts) && MergeIntoActive(receipts, out added);
        }

        public string ExportActiveCloudSnapshot()
        {
            if (readOnly || IsGuestActive) return "";
            return JsonUtility.ToJson(new CloudSave { schema = CloudSchema, receipts = Clone(ActiveReceipts) }, false);
        }

        public string PreserveCloudConflict(string ownerKey, byte[] original, byte[] unmerged)
        {
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner || original == null || unmerged == null ||
                original.Length > MaxCloudBytes || unmerged.Length > MaxCloudBytes) return "";
            string temp = null;
            try
            {
                var directory = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                string stem = Path + ".conflict-" + ownerKey + "-" + Guid.NewGuid().ToString("N");
                temp = stem + ".tmp";
                var archive = new ConflictArchive
                {
                    version = 1, owner = ownerKey,
                    originalBase64 = Convert.ToBase64String(original), unmergedBase64 = Convert.ToBase64String(unmerged),
                    originalSha256 = Hash(original), unmergedSha256 = Hash(unmerged)
                };
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(archive, false));
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                string archivePath = stem + ".json";
                File.Move(temp, archivePath); return archivePath;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { Error = "Cloud conflict recovery copy could not be saved: " + e.Message; return ""; }
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        public string CloudConflictArchivePath(string ownerKey)
        {
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner) return "";
            string directory = System.IO.Path.GetDirectoryName(Path) ?? "";
            string prefix = System.IO.Path.GetFileName(Path) + ".conflict-" + ownerKey;
            try
            {
                return Directory.GetFiles(directory, prefix + "-*.json").Concat(Directory.GetFiles(directory, prefix + ".blocked"))
                    .OrderBy(p => p, StringComparer.Ordinal).FirstOrDefault() ?? "";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return ""; }
        }

        public string BlockCloudOwnerForReview(string ownerKey)
        {
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner) return "";
            var existing = CloudConflictArchivePath(ownerKey);
            if (!string.IsNullOrEmpty(existing)) return existing;
            string directory = System.IO.Path.GetDirectoryName(Path) ?? "";
            string marker = Path + ".conflict-" + ownerKey + ".blocked";
            string temp = marker + ".tmp";
            try
            {
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = Encoding.UTF8.GetBytes("Cloud conflict requires local review; automatic retries are blocked.\n");
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                File.Move(temp, marker); return marker;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { Error = "Cloud conflict review marker could not be saved: " + e.Message; return ""; }
        }

        public static string EmptyCloudSnapshot() => JsonUtility.ToJson(new CloudSave { schema = CloudSchema, receipts = new List<Receipt>() }, false);

        public static string CreateProbeCloudSnapshot(string nonce) => JsonUtility.ToJson(new CloudSave
        {
            schema = CloudSchema,
            receipts = new List<Receipt> { new Receipt { ticket = "week18-probe-" + nonce, species = "week18-probe" } }
        }, false);

        public static bool ProbeCloudSnapshotMatches(byte[] bytes, string nonce)
        {
            if (!TryReadCloudSnapshot(bytes, out var receipts) || receipts.Count != 1) return false;
            return receipts[0].ticket == "week18-probe-" + nonce && receipts[0].species == "week18-probe";
        }

        public static int CloudReceiptCount(string json) => !string.IsNullOrEmpty(json) && TryReadCloudSnapshot(Encoding.UTF8.GetBytes(json), out var receipts) ? receipts.Count : -1;

        // SDK conflicts can contain writes from devices other than this one. Merge only those
        // two callback payloads; callers must not substitute a device-local snapshot here.
        public static bool TryMergeCloudSnapshots(byte[] original, byte[] unmerged, out byte[] merged)
        {
            merged = null;
            if (!TryReadCloudSnapshot(original, out var left) || !TryReadCloudSnapshot(unmerged, out var right)) return false;
            var byTicket = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var receipt in left.Concat(right))
            {
                if (byTicket.TryGetValue(receipt.ticket, out var species) && species != receipt.species) return false;
                byTicket[receipt.ticket] = receipt.species;
            }
            var json = JsonUtility.ToJson(new CloudSave { schema = CloudSchema, receipts = byTicket.Select(pair => new Receipt { ticket = pair.Key, species = pair.Value }).OrderBy(r => r.ticket, StringComparer.Ordinal).ToList() }, false);
            merged = Encoding.UTF8.GetBytes(json);
            return merged.Length <= MaxCloudBytes;
        }

        public static bool CloudSnapshotIncludes(string supersetJson, string subsetJson)
        {
            if (string.IsNullOrEmpty(supersetJson) || string.IsNullOrEmpty(subsetJson)) return false;
            var superset = Encoding.UTF8.GetBytes(supersetJson); var subset = Encoding.UTF8.GetBytes(subsetJson);
            if (!TryMergeCloudSnapshots(superset, subset, out var combined) || !TryMergeCloudSnapshots(superset, superset, out var normalized)) return false;
            return combined.SequenceEqual(normalized);
        }

        static bool TryReadCloudSnapshot(byte[] bytes, out List<Receipt> receipts)
        {
            receipts = null;
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxCloudBytes) return false;
            try
            {
                var cloud = JsonUtility.FromJson<CloudSave>(Encoding.UTF8.GetString(bytes));
                if (cloud == null || cloud.schema != CloudSchema || !ValidReceipts(cloud.receipts)) return false;
                receipts = cloud.receipts; return true;
            }
            catch (ArgumentException) { return false; }
        }

        bool MergeIntoActive(IEnumerable<Receipt> incoming, out int added)
        {
            added = 0;
            var current = ActiveReceipts.ToDictionary(r => r.ticket, r => r.species, StringComparer.Ordinal);
            foreach (var receipt in incoming)
            {
                if (receipt == null || string.IsNullOrWhiteSpace(receipt.ticket) || string.IsNullOrWhiteSpace(receipt.species)) return false;
                if (current.TryGetValue(receipt.ticket, out var species) && species != receipt.species) return false;
                current[receipt.ticket] = receipt.species;
            }
            added = current.Count - ActiveReceipts.Count;
            if (added == 0) return true;
            var next = Clone(data);
            GetOrCreate(next, activeOwner).receipts = current.Select(pair => new Receipt { ticket = pair.Key, species = pair.Value }).OrderBy(r => r.ticket, StringComparer.Ordinal).ToList();
            if (!Persist(next)) { added = 0; return false; }
            data = next; Error = null; return true;
        }

        void RestoreOrMigrate()
        {
            if (File.Exists(Path) || File.Exists(Path + ".bak"))
            {
                if (TryReadCurrent(Path, out data)) return;
                if (TryReadCurrent(Path + ".bak", out data)) { RecoveredBackup = true; return; }
                data = new Save { version = CurrentVersion }; readOnly = true; Error = "Cannot read collection save. Existing files were preserved."; return;
            }

            bool hasLegacy = File.Exists(LegacyPath) || File.Exists(LegacyPath + ".bak");
            if (!hasLegacy) return;
            if (!TryReadLegacy(LegacyPath, out var legacy))
            {
                if (TryReadLegacy(LegacyPath + ".bak", out legacy)) RecoveredBackup = true;
                else { readOnly = true; Error = "Cannot read version 1 collection. Original and backup were preserved."; return; }
            }
            var migrated = new Save { version = CurrentVersion, owners = new List<OwnerSave> { new OwnerSave { owner = GuestOwner, receipts = Clone(legacy.receipts) } } };
            data = migrated;
            if (!Persist(migrated)) Error = "Version 1 collection is intact, but migration could not be saved.";
        }

        static bool TryReadLegacy(string path, out LegacySave save)
        {
            save = null;
            if (!File.Exists(path)) return false;
            try
            {
                var info = new FileInfo(path); if (info.Length <= 0 || info.Length > MaxSaveBytes) return false;
                var candidate = JsonUtility.FromJson<LegacySave>(File.ReadAllText(path));
                if (candidate == null || candidate.version != LegacyVersion || !ValidReceipts(candidate.receipts)) return false;
                save = candidate; return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return false; }
        }

        static bool TryReadCurrent(string path, out Save save)
        {
            save = null;
            if (!File.Exists(path)) return false;
            try
            {
                var info = new FileInfo(path); if (info.Length <= 0 || info.Length > MaxSaveBytes) return false;
                var candidate = JsonUtility.FromJson<Save>(File.ReadAllText(path));
                if (candidate == null || candidate.version != CurrentVersion || candidate.owners == null) return false;
                var owners = new HashSet<string>(StringComparer.Ordinal);
                foreach (var owner in candidate.owners)
                    if (owner == null || !IsValidOwner(owner.owner) || !owners.Add(owner.owner) || !ValidReceipts(owner.receipts)) return false;
                save = candidate; return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return false; }
        }

        static bool ValidReceipts(List<Receipt> receipts)
        {
            if (receipts == null) return false;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (var receipt in receipts)
                if (receipt == null || string.IsNullOrWhiteSpace(receipt.ticket) || string.IsNullOrWhiteSpace(receipt.species) || !unique.Add(receipt.ticket)) return false;
            return true;
        }

        bool Persist(Save next)
        {
            try
            {
                var directory = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(next, true));
                if (bytes.Length > MaxSaveBytes) { Error = "Collection save exceeds the supported size."; return false; }
                using (var stream = new FileStream(Path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None)) { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (TryReadCurrent(Path, out _)) File.Copy(Path, Path + ".bak", true);
                if (File.Exists(Path)) File.Replace(Path + ".tmp", Path, null); else File.Move(Path + ".tmp", Path);
                try { if (!File.Exists(Path + ".bak")) File.Copy(Path, Path + ".bak"); } catch (IOException) { }
                Error = null; return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { Error = "Collection save failed: " + e.Message; Debug.LogError(Error); return false; }
        }

        List<Receipt> ReceiptsFor(string owner) => data.owners.FirstOrDefault(x => x.owner == owner)?.receipts ?? new List<Receipt>();
        static OwnerSave GetOrCreate(Save save, string owner)
        {
            var existing = save.owners.FirstOrDefault(x => x.owner == owner);
            if (existing != null) return existing;
            existing = new OwnerSave { owner = owner, receipts = new List<Receipt>() }; save.owners.Add(existing); return existing;
        }
        static List<Receipt> Clone(IEnumerable<Receipt> source) => source.Select(r => new Receipt { ticket = r.ticket, species = r.species }).ToList();
        static Save Clone(Save source) => new Save { version = source.version, owners = source.owners.Select(o => new OwnerSave { owner = o.owner, receipts = Clone(o.receipts) }).ToList() };
    }
}
