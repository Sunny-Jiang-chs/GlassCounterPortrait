using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace GlassCounterPortrait
{
    internal sealed class PortraitFileCatalog
    {
        private sealed class Entry
        {
            public string ModId, Path, Hash;
        }

        private readonly Dictionary<string, List<Entry>> byFingerprint =
            new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
        // A loaded mod's files are stable until reload. Keep digests, never the PNG bytes.
        private readonly ConditionalWeakTable<LoadedMod, Dictionary<string, string>> fileHashes =
            new ConditionalWeakTable<LoadedMod, Dictionary<string, string>>();

        internal static readonly PortraitFileCatalog Bundled = LoadBundled();

        internal PortraitFileCatalog(TextReader rows)
        {
            string line;
            while ((line = rows.ReadLine()) != null)
            {
                string[] fields = line.Split('\t');
                if (fields.Length != 4) continue;
                List<Entry> entries;
                if (!byFingerprint.TryGetValue(fields[1], out entries))
                {
                    entries = new List<Entry>();
                    byFingerprint.Add(fields[1], entries);
                }
                entries.Add(new Entry { ModId = fields[0], Path = fields[2], Hash = fields[3] });
            }
        }

        private static PortraitFileCatalog LoadBundled()
        {
            using (var stream = typeof(PortraitFileCatalog).Assembly.GetManifestResourceStream("GlassCounterPortrait.PortraitCatalog.tsv"))
            {
                if (stream == null) return new PortraitFileCatalog(TextReader.Null);
                using (var reader = new StreamReader(stream))
                    return new PortraitFileCatalog(reader);
            }
        }

        internal bool Claims(LoadedMod mod, string fingerprint)
        {
            List<Entry> entries;
            if (mod == null || !mod.IsEnabled || mod.Manifest == null || fingerprint == null ||
                !byFingerprint.TryGetValue(fingerprint, out entries)) return false;
            foreach (Entry entry in entries)
            {
                if (entry.ModId != mod.Manifest.ID) continue;
                var hashes = fileHashes.GetOrCreateValue(mod);
                string actual;
                if (!hashes.TryGetValue(entry.Path, out actual))
                {
                    actual = ReadHash(entry.ModId, entry.Path);
                    if (actual == null) continue;
                    hashes.Add(entry.Path, actual);
                }
                if (string.Equals(actual, entry.Hash, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string ReadHash(string modId, string path)
        {
            try
            {
                byte[] file = ModHelper.ReadModFileBytes(modId, path);
                if (file == null) return null;
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is ArgumentException || error is InvalidOperationException || error is UnityEngine.UnityException)
            {
                return null;
            }
        }
    }
}
