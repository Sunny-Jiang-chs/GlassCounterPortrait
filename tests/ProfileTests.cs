using System;
using System.Collections.Generic;
using System.Globalization;
using GlassCounterPortrait;

internal static class ProfileTests
{
    private static int assertions;

    private static int Main()
    {
        try
        {
            var store = new ProfileStore();
            Equal(store.Get("unseen"), 1f, 0f, 0f, "legacy Get lookup keeps a safe original-transform fallback");
            Check(store.Count == 0, "reading an unseen portrait does not create a preference");
            PortraitProfile explicitProfile;
            Check(!store.TryGet("unseen", out explicitProfile) && explicitProfile == null,
                "unseen images have no manual preference and can use automatic placement");
            Check(!store.TryGet(null, out explicitProfile) && explicitProfile == null,
                "missing identities do not create a manual preference");
            Check(!store.TryGet("  ", out explicitProfile) && explicitProfile == null,
                "blank identities do not create a manual preference");

            store.Set("sprite/shared", 2f, 0.25f, -0.7f);
            Check(store.TryGet("sprite/shared", out explicitProfile), "manual preferences are distinguished from absence");
            Equal(explicitProfile, 2f, 0.25f, -0.7f, "TryGet returns the actual manual transform");
            Equal(store.Get(new string("sprite/shared".ToCharArray())), 2f, 0.25f, -0.7f,
                "separate users of the same stable sprite key share preferences");
            store.Set("sprite/other", 3f, -0.5f, 0.8f);
            Equal(store.Get("sprite/shared"), 2f, 0.25f, -0.7f, "another portrait remains independent");
            Equal(store.Get("SPRITE/shared"), 1f, 0f, 0f, "identity comparisons are ordinal");
            Check(store.Reset("sprite/shared"), "reset removes the selected portrait");
            Equal(store.Get("sprite/shared"), 1f, 0f, 0f, "reset leaves the legacy lookup fallback");
            Check(!store.TryGet("sprite/shared", out explicitProfile), "reset returns the image to automatic placement");
            Equal(store.Get("sprite/other"), 3f, -0.5f, 0.8f, "reset does not affect another portrait");
            Check(!store.Reset("missing"), "reset is idempotent for missing entries");

            Equal(store.Set("bounds", -100f, 1f, 2f), 0.35f, 1f, 2f, "lower zoom bound");
            Equal(store.Set("bounds", 100f, 1f, 2f), 4f, 1f, 2f, "upper zoom bound");
            Equal(store.Set("bounds", float.NaN, float.PositiveInfinity, float.NegativeInfinity),
                1f, 0f, 0f, "nonfinite values revert to defaults");
            Equal(store.Set("bounds", float.PositiveInfinity, float.NaN, 1f),
                1f, 0f, 1f, "nonfinite fields do not poison valid fields");
            Equal(store.Set("bounds", float.NegativeInfinity, -2f, 0f),
                1f, -2f, 0f, "negative infinite zoom reverts to normal");
            store.Set("bounds", 1f, 0f, 0f);
            Check(store.Count == 2, "an explicit original transform remains stored beside other preferences");
            bool invalidKeyRejected = false;
            try { store.Set(" ", 2f, 0f, 0f); }
            catch (ArgumentException) { invalidKeyRejected = true; }
            Check(invalidKeyRejected, "empty identities cannot merge unrelated images");
            Equal(store.Get(null), 1f, 0f, 0f, "missing identity safely reads default");

            string saved = store.ToJson();
            Check(!store.LoadJson("{broken"), "broken JSON is reported");
            Check(store.ToJson() == saved, "broken JSON preserves existing preferences");
            Check(!store.LoadJson("{\"version\":2,\"profiles\":{}}"), "future versions are rejected");
            Check(store.ToJson() == saved, "future schema preserves existing preferences");
            Check(!store.LoadJson("{\"version\":1,\"profiles\":[]}"), "wrong root shape is rejected");
            Check(!store.LoadJson("{\"version\":\"1\",\"profiles\":{}}"), "version must be an integer");
            Check(!store.LoadJson("null"), "JSON null is not a document");
            Check(!store.LoadJson("[]"), "JSON arrays are not documents");

            Check(store.LoadJson("{\"version\":1,\"profiles\":{\"ok\":{\"scale\":2,\"offsetX\":0.4,\"offsetY\":-0.2},\"bad\":{\"scale\":\"large\",\"offsetX\":false,\"offsetY\":[]},\"part\":{\"scale\":9},\"skip\":null,\" \":{\"scale\":2},\"huge\":{\"scale\":1e99,\"offsetX\":1e99,\"offsetY\":-1e99},\"nonfinite\":{\"scale\":NaN,\"offsetX\":Infinity,\"offsetY\":-Infinity}}}"),
                "valid document recovers unaffected profiles and sanitizes bad fields");
            Equal(store.Get("ok"), 2f, 0.4f, -0.2f, "valid fields survive mixed data");
            Equal(store.Get("bad"), 1f, 0f, 0f, "wrong field types use defaults");
            Equal(store.Get("part"), 4f, 0f, 0f, "missing fields use defaults and zoom is bounded");
            Equal(store.Get("huge"), 1f, 0f, 0f, "out-of-float-range numbers are safe");
            Equal(store.Get("nonfinite"), 1f, 0f, 0f, "nonfinite JSON values are safe");
            Check(store.Count == 2, "invalid and default-only entries are not retained");

            store.Set("图集/访客\"\\\n", 1.2345f, -0.12345f, 0.87654f);
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                saved = store.ToJson();
                var restartedStore = new ProfileStore();
                Check(restartedStore.LoadJson(saved), "fresh process store can restore persisted JSON");
                Equal(restartedStore.Get("图集/访客\"\\\n"), 1.2345f, -0.12345f, 0.87654f,
                    "Unicode and escaped identities round-trip independently of locale");
                Equal(restartedStore.Get("ok"), 2f, 0.4f, -0.2f, "restored profile is shared across consumers");
                Check(restartedStore.ToJson() == saved, "round-trip output is stable");
                Check(restartedStore.Reset("ok"), "restored preference can be reset");
                var afterReset = new ProfileStore();
                Check(afterReset.LoadJson(restartedStore.ToJson()), "reset state can be persisted");
                Equal(afterReset.Get("ok"), 1f, 0f, 0f, "reset survives restart");
                Equal(afterReset.Get("part"), 4f, 0f, 0f, "other settings survive reset and restart");
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }

            Check(store.LoadJson(null) && store.Count == 0, "missing data starts with defaults");
            store.Set("x", 2f, 0f, 0f);
            Check(store.LoadJson(" \n\t") && store.Count == 0, "empty data starts with defaults");
            TestExplicitOverrides();
            TestPersistenceFailures();
            Console.WriteLine("PASS: " + assertions + " profile assertions.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void TestExplicitOverrides()
    {
        var store = new ProfileStore();
        store.Set("original", 1f, 0f, 0f);
        store.Set("adjusted", 1.8f, .1f, -.6f);
        PortraitProfile profile;
        Check(store.TryGet("original", out profile), "choosing original size opts out of automatic enlargement");
        Equal(profile, 1f, 0f, 0f, "explicit original-size preference retains zero offsets");

        string json = store.ToJson();
        Check(json.Contains("\"version\": 1"), "manual-original support keeps the existing format version");
        var restarted = new ProfileStore();
        Check(restarted.LoadJson(json), "manual-original preference loads in a fresh store");
        Check(restarted.TryGet("original", out profile), "original-size opt-out survives restart");
        Equal(profile, 1f, 0f, 0f, "original-size values survive serialization");
        Check(restarted.Count == 2 && restarted.ToJson() == json, "manual originals round-trip without dropping entries");
        Check(!restarted.TryGet("another", out profile), "one original-size opt-out does not affect unseen images");
        Check(restarted.Reset("original") && !restarted.TryGet("original", out profile),
            "reset removes original-size opt-out so automatic fitting can resume");
        var afterReset = new ProfileStore();
        Check(afterReset.LoadJson(restarted.ToJson()) && !afterReset.TryGet("original", out profile),
            "returning to automatic fitting survives restart");
        Equal(afterReset.Get("adjusted"), 1.8f, .1f, -.6f, "reset keeps existing manual framing for other images");

        Check(store.LoadJson("{\"version\":1,\"profiles\":{\"legacy\":{\"scale\":2,\"offsetY\":-0.7},\"exact\":{\"scale\":1,\"offsetX\":0,\"offsetY\":0},\"empty\":{},\"partialDefault\":{\"scale\":1},\"corrupt\":{\"scale\":\"bad\",\"offsetX\":0,\"offsetY\":0}}}"),
            "existing version-one records load together with new explicit originals");
        Equal(store.Get("legacy"), 2f, 0f, -.7f, "old partial non-default preference stays compatible");
        Check(store.TryGet("exact", out profile), "a fully specified numeric original transform is intentional");
        Check(!store.TryGet("empty", out profile) && !store.TryGet("partialDefault", out profile)
            && !store.TryGet("corrupt", out profile), "empty, incomplete-default and corrupt records do not disable automatic fitting");
        Check(store.Count == 2, "only valid old framing and explicit originals are retained");

        // Exercise the production persistence layer, not just JSON conversion.
        ModHelper.Reset();
        var persistence = new ProfilePersistence(message => { });
        persistence.Load();
        Check(!persistence.Store.TryGet("never-seen", out profile) && !persistence.Dirty
            && persistence.Flush() && ModHelper.WriteCount == 0, "automatic lookup does not write a preference file");
        persistence.Store.Set("original", 1f, 0f, 0f);
        persistence.MarkDirty();
        Check(persistence.Flush(), "explicit original-size choice can be saved through official persistence");
        persistence = new ProfilePersistence(message => { });
        persistence.Load();
        Check(persistence.Store.TryGet("original", out profile), "persisted original-size opt-out survives a full reload");
        Equal(profile, 1f, 0f, 0f, "persisted original transform remains exact");
        persistence.Store.Reset("original");
        persistence.MarkDirty();
        Check(persistence.Flush(), "return to automatic fitting can be persisted");
        persistence = new ProfilePersistence(message => { });
        persistence.Load();
        Check(!persistence.Store.TryGet("original", out profile), "reload after reset no longer claims a manual preference");
    }

    // Exercise the production persistence coordinator against a memory-only stand-in
    // for official mod-file IO. These tests do not load Unity, the game, or any save.
    private static void TestPersistenceFailures()
    {
        const string main = "portrait-profiles.json";
        const string backup = "portrait-profiles.backup.json";
        const string recovered = "portrait-profiles.recovered-original.json";
        var savedProfiles = new ProfileStore();
        savedProfiles.Set("visitor", 2f, 0.25f, -0.5f);
        string goodJson = savedProfiles.ToJson();

        ModHelper.Reset();
        var storage = new ProfilePersistence(message => { });
        storage.Load();
        Equal(storage.Store.Get("visitor"), 1f, 0f, 0f, "fresh installation uses default profiles");
        Check(storage.Flush() && ModHelper.WriteCount == 0, "reading a fresh installation does not write files");

        ModHelper.Reset();
        ModHelper.Files[main] = goodJson;
        ModHelper.Files[backup] = "{bad backup";
        storage = new ProfilePersistence(message => { });
        storage.Load();
        Equal(storage.Store.Get("visitor"), 2f, 0.25f, -0.5f, "valid primary wins over damaged backup");

        ModHelper.Reset();
        ModHelper.Files[main] = "{damaged primary";
        ModHelper.Files[backup] = goodJson;
        storage = new ProfilePersistence(message => { });
        storage.Load();
        Equal(storage.Store.Get("visitor"), 2f, 0.25f, -0.5f, "damaged primary restores backup");
        Check(ModHelper.WriteCount == 0, "recovery does not silently rewrite files during load");
        storage.Store.Set("visitor", 3f, 0.4f, -0.6f);
        storage.MarkDirty();
        Check(storage.Flush(), "a new adjustment after recovery can be saved");
        Check(ModHelper.Files[recovered] == "{damaged primary", "recovered original is preserved before overwrite");
        Check(ModHelper.Files[backup] == goodJson, "backup retains the previous known-good profiles");
        var reloaded = new ProfileStore();
        Check(reloaded.LoadJson(ModHelper.Files[main]), "saved primary remains parseable");
        Equal(reloaded.Get("visitor"), 3f, 0.4f, -0.6f, "new adjustment survives recovery save");

        foreach (string empty in new[] { "", " \n\t" })
        {
            ModHelper.Reset();
            ModHelper.Files[main] = empty;
            ModHelper.Files[backup] = goodJson;
            storage = new ProfilePersistence(message => { });
            storage.Load();
            Equal(storage.Store.Get("visitor"), 2f, 0.25f, -0.5f,
                "empty or truncated primary restores a valid backup");
        }
        ModHelper.Reset();
        ModHelper.Files[backup] = goodJson;
        storage = new ProfilePersistence(message => { });
        storage.Load();
        Equal(storage.Store.Get("visitor"), 2f, 0.25f, -0.5f, "missing primary restores a valid backup");

        ModHelper.Reset();
        ModHelper.Files[main] = goodJson;
        ModHelper.FailReads = true;
        storage = new ProfilePersistence(message => { });
        storage.Load();
        storage.Store.Set("visitor", 3f, 0f, 0f);
        storage.MarkDirty();
        Check(!storage.Flush(), "read failure prevents writes based on incomplete data");
        Check(ModHelper.WriteCount == 0 && ModHelper.Files[main] == goodJson,
            "unreadable originals are not overwritten");

        ModHelper.Reset();
        ModHelper.Files[main] = goodJson;
        storage = new ProfilePersistence(message => { });
        storage.Load();
        storage.Store.Set("visitor", 3f, 0f, 0f);
        storage.MarkDirty();
        ModHelper.FailWriteName = main;
        Check(!storage.Flush() && storage.Dirty, "failed primary write retains pending changes");
        Check(ModHelper.Files[backup] == goodJson, "failed primary write leaves a usable backup");
        var afterInterruptedWrite = new ProfilePersistence(message => { });
        afterInterruptedWrite.Load();
        Equal(afterInterruptedWrite.Store.Get("visitor"), 2f, 0.25f, -0.5f,
            "restart after a truncated write restores the last committed profiles");
        ModHelper.FailWriteName = null;
        Check(storage.Flush() && !storage.Dirty, "a later flush retries and clears dirty state");
        Check(ModHelper.Files[backup] == goodJson, "retry does not replace backup with truncated primary");
        reloaded = new ProfileStore();
        Check(reloaded.LoadJson(ModHelper.Files[main]), "retry writes a valid document");
        Equal(reloaded.Get("visitor"), 3f, 0f, 0f, "retry saves the pending adjustment");
        int writesBeforeCleanFlush = ModHelper.WriteCount;
        Check(storage.Flush() && ModHelper.WriteCount == writesBeforeCleanFlush,
            "clean shutdown does not rewrite identical profiles");
    }

    private static void Equal(PortraitProfile profile, float scale, float x, float y, string message)
    {
        Check(profile.Scale == scale && profile.OffsetX == x && profile.OffsetY == y, message);
    }

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition)
            throw new InvalidOperationException("FAIL: " + message);
    }
}

internal static class ModHelper
{
    internal static readonly Dictionary<string, string> Files = new Dictionary<string, string>();
    internal static int WriteCount;
    internal static bool FailReads;
    internal static string FailWriteName;

    internal static void Reset()
    {
        Files.Clear();
        WriteCount = 0;
        FailReads = false;
        FailWriteName = null;
    }

    public static string ReadModDataFileText(string modId, string name)
    {
        if (FailReads) throw new InvalidOperationException("Simulated unreadable mod file.");
        string value;
        return Files.TryGetValue(name, out value) ? value : null;
    }

    public static void WriteModDataFileText(string modId, string name, string value)
    {
        WriteCount++;
        if (name == FailWriteName)
        {
            Files[name] = ""; // File.WriteAllText may truncate before a write fails.
            throw new InvalidOperationException("Simulated interrupted mod-file write.");
        }
        Files[name] = value;
    }
}

namespace GlassCounterPortrait
{
    internal static class Core
    {
        internal const string Id = "glass_counter_portrait";
    }
}
