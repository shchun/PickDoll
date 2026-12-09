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
        [Serializable] sealed class OwnerSave
        {
            public string owner;
            public List<Receipt> receipts = new List<Receipt>();
            public string guestChoice;
            public int confirmedGuestCount;
        }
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
        public string BackupWarning { get; private set; }
#if UNITY_EDITOR
        internal Action BeforePrimaryCommitForCheck { get; set; }
#endif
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
                if (WeekSeventeenCheckIsolation.Requested) return System.IO.Path.Combine(WeekSeventeenCheckIsolation.Root, "collection-v2.json");
                if (WeekSixteenSoak.Requested) return System.IO.Path.Combine(Application.temporaryCachePath, testDirectory, "collection-v2.json");
                var args = Environment.GetCommandLineArgs();
                if (args.Contains("--pickdoll-week11-test") || args.Contains("--pickdoll-week11-ui") || args.Contains("--pickdoll-week10-test") || args.Contains("--pickdoll-week10-ui") || args.Contains("--pickdoll-week07-test") || args.Contains("--pickdoll-week07-ui") || args.Contains("--pickdoll-week08-test") || args.Contains("--pickdoll-week08-ui") || args.Contains("--pickdoll-week09-test") || args.Contains("--pickdoll-week09-ui"))
                    return System.IO.Path.Combine(System.IO.Path.GetTempPath(), testDirectory, "collection-v2.json");
                return System.IO.Path.Combine(Application.persistentDataPath, "collection-v2.json");
            }
        }

        public CollectionStore(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            WeekSeventeenCheckIsolation.RequireIsolatedPath(Path, "collection save");
            LegacyPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path) ?? "", "collection-v1.json");
            RestoreOrMigrate();
        }

        static bool IsValidOwner(string owner) => owner == GuestOwner ||
            (owner != null && owner.Length == 64 && owner.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f'));

        // A one-way digest namespaces local files without persisting/logging the provider's player ID.
        public static string AccountOwnerKey(string playerId) => GameServicesSession.AccountOwnerKey(playerId);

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

        public bool TryRestoreAccountChoice(string ownerKey, out bool connectedGuest)
        {
            connectedGuest = false;
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner || readOnly) return false;
            var owner = data.owners.FirstOrDefault(item => item.owner == ownerKey);
            if (owner == null || owner.confirmedGuestCount != GuestTotal ||
                (owner.guestChoice != "merge" && owner.guestChoice != "separate")) return false;
            connectedGuest = owner.guestChoice == "merge";
            return SetActiveOwner(ownerKey);
        }

        // Save the explicit choice and any copied receipts together before activating the account.
        public bool ConfirmAccountChoice(string ownerKey, bool connectGuest, out int added)
        {
            added = 0;
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner || readOnly) return false;
            var next = Clone(data);
            var owner = GetOrCreate(next, ownerKey);
            var guest = ReceiptsFor(GuestOwner);
            int previousCount = owner.receipts.Count;
            if (connectGuest)
            {
                if (!TryUnionReceipts(owner.receipts, guest, out var merged)) return false;
                owner.receipts = merged;
            }
            owner.guestChoice = connectGuest ? "merge" : "separate";
            owner.confirmedGuestCount = guest.Count;
            if (!Persist(next)) return false;
            data = next;
            activeOwner = ownerKey;
            added = owner.receipts.Count - previousCount;
            return true;
        }

        public int CountFor(string species) => ActiveReceipts.Count(r => r.species == species);
        internal int CountDistinctSpecies(ISet<string> catalogSpecies) => ActiveReceipts
            .Select(receipt => receipt.species).Where(catalogSpecies.Contains).Distinct(StringComparer.Ordinal).Count();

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
                string directory = ConflictDirectory(ownerKey);
                Directory.CreateDirectory(directory);
                string stem = System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N"));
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
            string directory = ConflictDirectory(ownerKey);
            try
            {
                return Directory.GetFiles(directory, "*.json")
                    .OrderByDescending(File.GetLastWriteTimeUtc).ThenByDescending(p => p, StringComparer.Ordinal).FirstOrDefault()
                    ?? (File.Exists(System.IO.Path.Combine(directory, ".blocked")) ? System.IO.Path.Combine(directory, ".blocked") : "");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return ""; }
        }

        public bool HasUnreviewedCloudConflict(string ownerKey)
        {
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner) return false;
            string directory = ConflictDirectory(ownerKey);
            string marker = System.IO.Path.Combine(directory, ".reviewed");
            try
            {
                if (File.Exists(System.IO.Path.Combine(directory, ".blocked"))) return true;
                var archives = Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal).ToArray();
                if (archives.Length == 0) return false;
                string current = ConflictSetFingerprint(archives);
                return !File.Exists(marker) || !string.Equals(File.ReadAllText(marker), current, StringComparison.Ordinal);
            }
            catch (DirectoryNotFoundException)
            {
                // The owner directory may have appeared after enumeration failed. Recheck it
                // once; if a reappeared path cannot be read, keep the operation fail-closed.
                if (File.Exists(directory)) return true;
                if (!Directory.Exists(directory)) return false;
                try
                {
                    if (File.Exists(System.IO.Path.Combine(directory, ".blocked"))) return true;
                    var appearedArchives = Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal).ToArray();
                    if (appearedArchives.Length == 0) return false;
                    string appearedSet = ConflictSetFingerprint(appearedArchives);
                    return !File.Exists(marker) || !string.Equals(File.ReadAllText(marker), appearedSet, StringComparison.Ordinal);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return true; }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return true; }
        }

        public bool CanAcknowledgeCloudConflictReview(string ownerKey)
        {
            if (!HasUnreviewedCloudConflict(ownerKey)) return false;
            string directory = ConflictDirectory(ownerKey);
            try { return !File.Exists(System.IO.Path.Combine(directory, ".blocked")) && Directory.GetFiles(directory, "*.json").Length > 0; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return false; }
        }

        // Acknowledgement is tied to the exact set of preserved archives. A later conflict
        // creates a new archive and requires a fresh acknowledgement; archives are retained.
        public bool AcknowledgeCloudConflictReview(string ownerKey)
        {
            if (!CanAcknowledgeCloudConflictReview(ownerKey)) return false;
            string directory = ConflictDirectory(ownerKey);
            string marker = System.IO.Path.Combine(directory, ".reviewed");
            string temp = marker + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var archives = Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal).ToArray();
                if (archives.Length == 0 || File.Exists(System.IO.Path.Combine(directory, ".blocked"))) return false;
                string fingerprint = ConflictSetFingerprint(archives);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = Encoding.UTF8.GetBytes(fingerprint);
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                if (File.Exists(marker)) File.Replace(temp, marker, null); else File.Move(temp, marker);
                return !HasUnreviewedCloudConflict(ownerKey);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { Error = "Cloud conflict review could not be recorded: " + e.Message; return false; }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } }
        }

        static string ConflictSetFingerprint(IEnumerable<string> archives)
        {
            using (var stream = new MemoryStream())
            {
                foreach (var archive in archives)
                {
                    var name = Encoding.UTF8.GetBytes(System.IO.Path.GetFileName(archive));
                    var bytes = File.ReadAllBytes(archive);
                    var lengths = BitConverter.GetBytes(name.Length).Concat(BitConverter.GetBytes(bytes.Length)).ToArray();
                    stream.Write(lengths, 0, lengths.Length);
                    stream.Write(name, 0, name.Length);
                    stream.Write(bytes, 0, bytes.Length);
                }
                return Hash(stream.ToArray());
            }
        }

        public string BlockCloudOwnerForReview(string ownerKey)
        {
            if (!IsValidOwner(ownerKey) || ownerKey == GuestOwner) return "";
            string directory = ConflictDirectory(ownerKey);
            string marker = System.IO.Path.Combine(directory, ".blocked");
            string temp = marker + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(directory);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = Encoding.UTF8.GetBytes("Cloud conflict recovery could not be saved; automatic retries are blocked. " + Guid.NewGuid().ToString("N") + "\n");
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                if (File.Exists(marker)) File.Replace(temp, marker, null); else File.Move(temp, marker);
                return marker;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { Error = "Cloud conflict review marker could not be saved: " + e.Message; return ""; }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } }
        }

        string ConflictDirectory(string ownerKey) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path) ?? "", "conflicts", ownerKey);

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
            var active = ActiveReceipts;
            if (!TryUnionReceipts(active, incoming, out var merged)) return false;
            added = merged.Count - active.Count;
            if (added == 0) return true;
            var next = Clone(data);
            GetOrCreate(next, activeOwner).receipts = merged;
            if (!Persist(next)) { added = 0; return false; }
            data = next; Error = null; return true;
        }

        static bool TryUnionReceipts(IEnumerable<Receipt> local, IEnumerable<Receipt> incoming, out List<Receipt> merged)
        {
            merged = null;
            var current = local.ToDictionary(r => r.ticket, r => r.species, StringComparer.Ordinal);
            foreach (var receipt in incoming)
            {
                if (receipt == null || string.IsNullOrWhiteSpace(receipt.ticket) || string.IsNullOrWhiteSpace(receipt.species)) return false;
                if (current.TryGetValue(receipt.ticket, out var species) && species != receipt.species) return false;
                current[receipt.ticket] = receipt.species;
            }
            merged = current.Select(pair => new Receipt { ticket = pair.Key, species = pair.Value })
                .OrderBy(r => r.ticket, StringComparer.Ordinal).ToList();
            return true;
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
            string backup = Path + ".bak";
            string stagedBackup = backup + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool previousPrimaryStaged = false;
            try
            {
                var directory = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(next, true));
                if (bytes.Length > MaxSaveBytes) { Error = "Collection save exceeds the supported size."; return false; }
                using (var stream = new FileStream(Path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None)) { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (TryReadCurrent(Path, out _))
                {
                    File.Copy(Path, stagedBackup);
                    previousPrimaryStaged = true;
                }
#if UNITY_EDITOR
                BeforePrimaryCommitForCheck?.Invoke();
#endif
                if (File.Exists(Path)) File.Replace(Path + ".tmp", Path, null); else File.Move(Path + ".tmp", Path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                RemoveStagedBackup(stagedBackup);
                Error = "Collection save failed: " + e.Message;
                Debug.LogError(Error);
                return false;
            }

            // The primary is committed. A seed backup failure must not roll back in-memory state.
            Error = null;
            BackupWarning = null;
            try
            {
                if (previousPrimaryStaged)
                {
                    if (File.Exists(backup)) File.Replace(stagedBackup, backup, null);
                    else File.Move(stagedBackup, backup);
                }
                else if (!File.Exists(backup))
                {
                    File.Copy(Path, stagedBackup);
                    File.Move(stagedBackup, backup);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                BackupWarning = "Collection saved locally. Backup could not be updated.";
                Debug.LogWarning(BackupWarning);
            }
            finally { RemoveStagedBackup(stagedBackup); }
            return true;
        }

        static void RemoveStagedBackup(string stagedBackup)
        {
            try { if (File.Exists(stagedBackup)) File.Delete(stagedBackup); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        List<Receipt> ReceiptsFor(string owner) => data.owners.FirstOrDefault(x => x.owner == owner)?.receipts ?? new List<Receipt>();
        static OwnerSave GetOrCreate(Save save, string owner)
        {
            var existing = save.owners.FirstOrDefault(x => x.owner == owner);
            if (existing != null) return existing;
            existing = new OwnerSave { owner = owner, receipts = new List<Receipt>() }; save.owners.Add(existing); return existing;
        }
        static List<Receipt> Clone(IEnumerable<Receipt> source) => source.Select(r => new Receipt { ticket = r.ticket, species = r.species }).ToList();
        static Save Clone(Save source) => new Save
        {
            version = source.version,
            owners = source.owners.Select(owner => new OwnerSave
            {
                owner = owner.owner, receipts = Clone(owner.receipts),
                guestChoice = owner.guestChoice, confirmedGuestCount = owner.confirmedGuestCount
            }).ToList()
        };
    }
}
