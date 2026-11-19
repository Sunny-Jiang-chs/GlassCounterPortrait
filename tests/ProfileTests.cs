using System;
using System.Collections.Generic;
using System.Globalization;
using GlassCounterPortrait;
using Newtonsoft.Json.Linq;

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
            TestResetAll();
            TestModProfiles();
            TestRevisionValidation();
            TestModPreferencePersistence();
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

    private static void TestResetAll()
    {
        var store = new ProfileStore();
        store.Set("image", 2f, .1f, -.2f);
        store.ApplyToMod("mod-a", 1.8f, -.3f, .4f);
        store.UseAutomatic("image-auto");
        Check(store.ResetAll(), "reset-all reports that saved portrait choices were removed");
        Check(store.Count == 0 && !store.TryResolve("image", "mod-a", out _) &&
            !store.TryResolve("image-auto", "mod-a", out _),
            "reset-all removes single-image, automatic-exception, and mod-wide preferences");
        JObject emptyDocument = JObject.Parse(store.ToJson());
        Check((int)emptyDocument["version"] == 1 &&
            ((JObject)emptyDocument["profiles"]).Count == 0 &&
            emptyDocument["modProfiles"] == null && emptyDocument["automaticPortraits"] == null,
            "reset-all leaves a valid empty preference document");
        Check(!store.ResetAll(), "reset-all is idempotent once no choices remain");

        const string main = "portrait-profiles.json";
        const string backup = "portrait-profiles.backup.json";
        var saved = new ProfileStore();
        saved.Set("old-image", 2f, 0f, -.4f);
        saved.ApplyToMod("old-mod", 2.5f, .2f, -.1f);
        saved.UseAutomatic("old-auto");
        string oldDocument = saved.ToJson();
        ModHelper.Reset();
        ModHelper.Files[main] = oldDocument;
        ModHelper.Files[backup] = oldDocument;
        var persistence = new ProfilePersistence(message => { });
        persistence.Load();
        Check(persistence.ResetAll() && !persistence.Dirty,
            "reset-all writes and clears the pending flag on success");
        var restarted = new ProfilePersistence(message => { });
        restarted.Load();
        Check(restarted.Store.Count == 0 && !restarted.Store.TryGetModProfile("old-mod", out _)
            && !restarted.Store.TryResolve("old-auto", "old-mod", out _),
            "neither the primary file nor its backup restores old adjustments after reset");
        Check(ModHelper.Files[main] == ModHelper.Files[backup],
            "reset writes the same empty document to primary and backup");

        ModHelper.Reset();
        ModHelper.Files[main] = store.ToJson();
        ModHelper.Files[backup] = oldDocument;
        persistence = new ProfilePersistence(message => { });
        persistence.Load();
        Check(persistence.ResetAll() && ModHelper.Files[main] == ModHelper.Files[backup],
            "an old backup is cleared even when the primary file was already empty");

        ModHelper.Reset();
        ModHelper.Files[main] = oldDocument;
        ModHelper.Files[backup] = oldDocument;
        persistence = new ProfilePersistence(message => { });
        persistence.Load();
        ModHelper.FailWriteName = main;
        Check(!persistence.ResetAll() && persistence.Dirty,
            "a failed reset save remains dirty for retry");
        Check(ModHelper.Files[backup] != oldDocument,
            "reset retry does not leave the old backup as an automatic fallback");
        ModHelper.FailWriteName = null;
        Check(persistence.Flush() && !persistence.Dirty,
            "a later flush completes a failed reset");
        restarted = new ProfilePersistence(message => { });
        restarted.Load();
        Check(restarted.Store.Count == 0 && ModHelper.Files[main] == ModHelper.Files[backup],
            "the retried reset survives reload in both persistence files");

        ModHelper.Reset();
        ModHelper.Files[main] = oldDocument;
        ModHelper.Files[backup] = oldDocument;
        ModHelper.FailReads = true;
        persistence = new ProfilePersistence(message => { });
        persistence.Load();
        Check(!persistence.ResetAll() && ModHelper.WriteCount == 0 &&
            ModHelper.Files[main] == oldDocument && ModHelper.Files[backup] == oldDocument,
            "reset refuses to overwrite files when the existing preferences could not be read");
    }

    private static void TestModProfiles()
    {
        string[] oldKeys =
        {
            "mod:source:portrait-a",
            "paper:source:portrait-b",
            "image:640x960:unknown-old-hash",
            "layout:17:extension:foreign:11:variant:mod:mod:source:asset:with:colons",
            "historical-never-shown"
        };
        var entries = new JObject();
        foreach (string key in oldKeys)
            entries[key] = ProfileJson(2f, .25f, -.5f);
        var store = new ProfileStore();
        Check(store.LoadJson(new JObject { ["version"] = 1, ["profiles"] = entries }.ToString()),
            "legacy manual records load without revision metadata");
        Check(!store.ToJson().Contains("modProfiles") && !store.ToJson().Contains("profileRevisions"),
            "unchanged legacy records retain the old version-one document shape");
        PortraitProfile profile;
        Check(store.TryResolve(oldKeys[0], "source", out profile), "legacy manual choice resolves before any bulk operation");
        Equal(profile, 2f, .25f, -.5f, "legacy profile retains its absolute normalized offsets");

        Equal(store.ApplyToMod("source", 1.6f, -.15f, -.3f), 1.6f, -.15f, -.3f,
            "bulk profile stores the same absolute values as a manual choice");
        Check((long)JObject.Parse(store.ToJson())["modProfiles"]["source"]["revision"] == 1,
            "the first bulk operation is newer than every unversioned legacy record");
        foreach (string key in oldKeys)
        {
            Check(store.TryResolve(key, "source", out profile), "bulk profile resolves historical opaque identity " + key);
            Equal(profile, 1.6f, -.15f, -.3f, "bulk operation supersedes an old record without parsing identity " + key);
            Equal(store.Get(key), 2f, .25f, -.5f, "raw manual history remains available " + key);
            Check(store.TryResolve(key, "source-extra", out profile), "another source mod can still resolve its own old record " + key);
            Equal(profile, 2f, .25f, -.5f, "similar mod IDs do not inherit another mod's bulk profile " + key);
        }
        Check(store.Count == oldKeys.Length, "bulk application does not enumerate, delete, or create manual records");
        Check(store.TryResolve("future-image", "source", out profile), "future portraits inherit their actual source mod profile");
        Equal(profile, 1.6f, -.15f, -.3f, "future portrait receives the complete bulk values");
        Check(!store.TryResolve("mod:source:misleading", "different", out profile) && profile == null,
            "a key that names another mod cannot override the actual supplied source identity");
        Check(!store.TryResolve("future-image", "SOURCE", out profile), "source mod comparisons are ordinal");
        Check(store.TryResolve(oldKeys[0], null, out profile), "missing source identity preserves a manual choice");
        Equal(profile, 2f, .25f, -.5f, "missing source identity never guesses ownership from a key");
        Check(!store.TryResolve(null, "source", out profile) && profile == null,
            "a missing portrait identity does not resolve a bulk choice");

        store.Set(oldKeys[0], 2.2f, .4f, -.1f);
        Check(store.TryResolve(oldKeys[0], "source", out profile), "a later individual adjustment supersedes the bulk profile");
        Equal(profile, 2.2f, .4f, -.1f, "later manual values apply only to the adjusted image");
        Check(store.TryResolve(oldKeys[1], "source", out profile), "other images continue to resolve after a single adjustment");
        Equal(profile, 1.6f, -.15f, -.3f, "single adjustment leaves the rest of the mod at its bulk values");
        Check(store.UseAutomatic(oldKeys[0]) && store.UsesAutomatic(oldKeys[0])
            && !store.TryGet(oldKeys[0], out profile), "restoring automatic removes only the current manual record");
        Check(!store.TryResolve(oldKeys[0], "source", out profile) && profile == null,
            "a newer explicit automatic choice bypasses the mod profile");
        Check(JObject.Parse(store.ToJson())["profileRevisions"] == null,
            "automatic selection removes the superseded manual revision metadata");

        store.ApplyToMod("source-extra", 1.3f, .2f, -.4f);
        store.ApplyToMod("source", 1.8f, -.2f, -.6f);
        Check(store.UsesAutomatic(oldKeys[0]) && store.TryResolve(oldKeys[0], "source", out profile),
            "a repeated bulk operation supersedes even an existing automatic marker");
        Equal(profile, 1.8f, -.2f, -.6f, "repeated bulk applies its new values");
        Check(store.TryResolve(oldKeys[1], "source-extra", out profile), "a similar source mod keeps its separate bulk profile");
        Equal(profile, 1.3f, .2f, -.4f, "bulk changes never alter another mod profile");
        Check(store.UseAutomatic(oldKeys[0]) && !store.TryResolve(oldKeys[0], "source", out profile),
            "choosing automatic again after bulk records a new opt-out");
        store.Set(oldKeys[0], 1f, 0f, 0f);
        Check(!store.UsesAutomatic(oldKeys[0]) && store.TryResolve(oldKeys[0], "source", out profile),
            "manual original-size selection clears the automatic marker");
        Equal(profile, 1f, 0f, 0f, "explicit original size can supersede the current bulk value");
        Check(store.Reset(oldKeys[0]) && store.TryResolve(oldKeys[0], "source", out profile),
            "resetting local overrides restores mod inheritance");
        Equal(profile, 1.8f, -.2f, -.6f, "inheritance restores the current bulk profile");
        store.UseAutomatic(oldKeys[0]);
        Check(store.Reset(oldKeys[0]) && !store.UsesAutomatic(oldKeys[0]),
            "reset removes a local automatic exception");
        Check(!store.Reset(oldKeys[0]) && !store.Reset(null), "reset without local records is idempotent");
        Check(store.TryGetModProfile("source", out profile), "raw source mod profile can be inspected");
        Equal(profile, 1.8f, -.2f, -.6f, "inspection returns the current complete mod profile");
        Check(!store.TryGetModProfile(null, out profile) && !store.TryGetModProfile("unknown", out profile),
            "unknown source mod lookups have no implicit profile");

        string beforeLookup = store.ToJson();
        store.TryResolve("unseen", "source", out profile);
        store.TryResolve("unknown", "unconfigured", out profile);
        Check(store.ToJson() == beforeLookup, "resolving either inherited or automatic portraits does not persist new records");
        bool invalidModRejected = false, invalidKeyRejected = false;
        try { store.ApplyToMod(" ", 2f, 0f, 0f); }
        catch (ArgumentException) { invalidModRejected = true; }
        try { store.UseAutomatic(null); }
        catch (ArgumentException) { invalidKeyRejected = true; }
        Check(invalidModRejected && invalidKeyRejected && store.ToJson() == beforeLookup,
            "invalid source and image identities cannot mutate preferences");

        store.Set("图集/访客\"\\\n", 2.3f, .125f, -.625f);
        store.UseAutomatic("图集/自动\"\\\n");
        store.ApplyToMod("其他:mod", 1.75f, -.375f, .25f);
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            string json = store.ToJson();
            var restarted = new ProfileStore();
            Check(restarted.LoadJson(json) && restarted.ToJson() == json,
                "mod profiles, opaque identities, and revisions round-trip independently of locale");
            Check(restarted.TryResolve("图集/访客\"\\\n", "source", out profile),
                "a newer Unicode manual record remains newer after restart");
            Equal(profile, 2.3f, .125f, -.625f, "manual values survive restart beside earlier bulk choices");
            Check(!restarted.TryResolve("图集/自动\"\\\n", "source", out profile),
                "an explicit automatic revision remains newer after restart");
            Check(restarted.TryResolve("future", "其他:mod", out profile), "source IDs with colons are stored exactly");
            Equal(profile, 1.75f, -.375f, .25f, "colon-containing source identity retrieves only its own profile");
            Check(restarted.TryResolve(oldKeys[2], "source", out profile),
                "a historical hash record stays overridden after restart");
            Equal(profile, 1.8f, -.2f, -.6f, "bulk supersession survives restart without rewriting historical records");
            restarted.ApplyToMod("source", 2.1f, .15f, -.45f);
            Check(restarted.TryResolve("图集/自动\"\\\n", "source", out profile),
                "loaded automatic revisions contribute to the next bulk revision");
            Equal(profile, 2.1f, .15f, -.45f, "a post-restart bulk operation supersedes every prior exception");

            JObject reversed = JObject.Parse(json);
            foreach (string name in new[] { "profiles", "modProfiles", "profileRevisions", "automaticPortraits" })
            {
                var properties = new List<JProperty>(((JObject)reversed[name]).Properties());
                var reordered = new JObject();
                for (int i = properties.Count - 1; i >= 0; i--)
                    reordered.Add(properties[i].Name, properties[i].Value.DeepClone());
                reversed[name] = reordered;
            }
            var sorted = new ProfileStore();
            Check(sorted.LoadJson(reversed.ToString()) && sorted.ToJson() == json,
                "every persisted dictionary serializes deterministically regardless of input property order");
        }
        finally { CultureInfo.CurrentCulture = previousCulture; }

        Check(store.LoadJson("{\"version\":1,\"profiles\":{\"legacy\":{\"scale\":2}}}")
            && !store.TryGetModProfile("source", out profile) && !store.UsesAutomatic("图集/自动\"\\\n"),
            "loading a legacy document clears all extensions from the previous document");
        store.ApplyToMod("fresh", 2f, 0f, 0f);
        Check((long)JObject.Parse(store.ToJson())["modProfiles"]["fresh"]["revision"] == 1,
            "loading a legacy document resets the revision counter to its actual stored maximum");
        Check(store.LoadJson(null) && store.Count == 0 && !store.TryGetModProfile("fresh", out profile),
            "missing data clears manual and mod preferences");
        store.UseAutomatic("automatic");
        Check(store.LoadJson(" \n\t") && !store.UsesAutomatic("automatic"),
            "blank data clears explicit automatic preferences");
    }

    private static void TestRevisionValidation()
    {
        var store = new ProfileStore();
        store.Set("retained-manual", 2f, .3f, -.7f);
        store.ApplyToMod("source", 1.6f, -.1f, .2f);
        store.UseAutomatic("retained-automatic");
        string original = store.ToJson();
        var invalidFields = new List<string>
        {
            "\"modProfiles\":null",
            "\"modProfiles\":[]",
            "\"modProfiles\":{\" \":{\"scale\":2,\"offsetX\":0,\"offsetY\":0,\"revision\":1}}",
            "\"modProfiles\":{\"source\":null}",
            "\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":0,\"revision\":1}}",
            "\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":0,\"offsetY\":0}}",
            "\"modProfiles\":{\"source\":{\"scale\":\"2\",\"offsetX\":0,\"offsetY\":0,\"revision\":1}}",
            "\"modProfiles\":{\"source\":{\"scale\":NaN,\"offsetX\":0,\"offsetY\":0,\"revision\":1}}",
            "\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":Infinity,\"offsetY\":0,\"revision\":1}}",
            "\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":0,\"offsetY\":1e99,\"revision\":1}}",
            "\"profileRevisions\":null",
            "\"profileRevisions\":[]",
            "\"profileRevisions\":{\"missing-manual\":1}",
            "\"profileRevisions\":{\" \":1}",
            "\"automaticPortraits\":null",
            "\"automaticPortraits\":\"image\"",
            "\"automaticPortraits\":{\" \":1}",
            "\"automaticPortraits\":[\"valid\",null]",
            "\"automaticPortraits\":[\"valid\",1]",
            "\"automaticPortraits\":[\"valid\",false]",
            "\"automaticPortraits\":[\"valid\",{}]",
            "\"automaticPortraits\":[\"valid\",\" \"]"
        };
        foreach (string value in new[] { "-1", "1.5", "1.0", "\"1\"", "null", "true", "[]", "{}", "9223372036854775808", "1e99" })
        {
            invalidFields.Add("\"profileRevisions\":{\"replacement\":" + value + "}");
            invalidFields.Add("\"automaticPortraits\":{\"automatic\":" + value + "}");
            invalidFields.Add("\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":0,\"offsetY\":0,\"revision\":" + value + "}}");
        }
        foreach (string fields in invalidFields)
        {
            string json = "{\"version\":1,\"profiles\":{\"replacement\":{\"scale\":3}}," + fields + "}";
            Check(!store.LoadJson(json), "malformed revision extension rejects the document: " + fields);
            Check(store.ToJson() == original, "rejected document preserves every preference and revision: " + fields);
        }

        Check(store.LoadJson("{\"version\":1,\"profiles\":{\"manual\":{\"scale\":2}},\"modProfiles\":{\"source\":{\"scale\":9,\"offsetX\":0.25,\"offsetY\":-0.5,\"revision\":0}},\"automaticPortraits\":[\"automatic\",\"automatic\",\"manual\"],\"userDefault\":{\"corrupt\":true}}"),
            "legacy automatic arrays load at revision zero while abandoned shared defaults are ignored");
        PortraitProfile profile;
        Check(store.TryResolve("manual", "source", out profile), "manual choice takes precedence at an equal revision");
        Equal(profile, 2f, 0f, 0f, "legacy manual values remain explicit beside equal-revision mod values");
        Check(!store.TryResolve("automatic", "source", out profile),
            "explicit automatic choice takes precedence at an equal revision");
        Check(store.TryResolve("future", "source", out profile), "mod revision zero still applies when there is no local choice");
        Equal(profile, 4f, .25f, -.5f, "finite mod values use the normal profile scale bounds");
        Check(JObject.Parse(store.ToJson())["automaticPortraits"] is JObject
            && (long)JObject.Parse(store.ToJson())["automaticPortraits"]["automatic"] == 0
            && !store.ToJson().Contains("userDefault"), "legacy arrays normalize to revision maps and shared defaults are not emitted");
        store.ApplyToMod("source", 1.8f, 0f, -.2f);
        Check(store.TryResolve("manual", "source", out profile) && profile.Scale == 1.8f
            && store.TryResolve("automatic", "source", out profile) && profile.Scale == 1.8f,
            "the first revision-aware bulk operation supersedes legacy manual and automatic records");

        Check(store.LoadJson("{\"version\":1,\"profiles\":{},\"modProfiles\":{},\"profileRevisions\":{},\"automaticPortraits\":{}}")
            && !store.ToJson().Contains("modProfiles") && !store.ToJson().Contains("profileRevisions")
            && !store.ToJson().Contains("automaticPortraits"), "empty optional dictionaries normalize to absent fields");

        foreach (string fields in new[]
        {
            "\"profileRevisions\":{\"manual\":10}",
            "\"automaticPortraits\":{\"automatic\":10}",
            "\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":0,\"offsetY\":0,\"revision\":10}}"
        })
        {
            Check(store.LoadJson("{\"version\":1,\"profiles\":{\"manual\":{\"scale\":2}}," + fields + "}"),
                "valid revision metadata loads: " + fields);
            store.Set("new", 1f, 0f, 0f);
            Check((long)JObject.Parse(store.ToJson())["profileRevisions"]["new"] == 11,
                "each revision dictionary contributes to the maximum for the next operation");
        }

        foreach (string fields in new[]
        {
            "\"profileRevisions\":{\"manual\":9223372036854775807}",
            "\"automaticPortraits\":{\"automatic\":9223372036854775807}",
            "\"modProfiles\":{\"source\":{\"scale\":2,\"offsetX\":0,\"offsetY\":0,\"revision\":9223372036854775807}}"
        })
        {
            Check(store.LoadJson("{\"version\":1,\"profiles\":{\"manual\":{\"scale\":2}}," + fields + "}"),
                "the maximum nonnegative Int64 revision remains readable");
            string saturated = store.ToJson();
            bool manualOverflow = false, automaticOverflow = false, modOverflow = false;
            try { store.Set("manual", 3f, 0f, 0f); } catch (OverflowException) { manualOverflow = true; }
            try { store.UseAutomatic("manual"); } catch (OverflowException) { automaticOverflow = true; }
            try { store.ApplyToMod("source", 3f, 0f, 0f); } catch (OverflowException) { modOverflow = true; }
            Check(manualOverflow && automaticOverflow && modOverflow && store.ToJson() == saturated,
                "all revision-creating operations reject overflow before changing any preference");
        }
    }

    private static void TestModPreferencePersistence()
    {
        const string main = "portrait-profiles.json";
        const string backup = "portrait-profiles.backup.json";
        const string recovered = "portrait-profiles.recovered-original.json";
        ModHelper.Reset();
        var storage = new ProfilePersistence(message => { });
        storage.Load();
        storage.Store.Set("history", 2f, .25f, -.5f);
        storage.Store.ApplyToMod("source", 1.8f, .15f, -.3f);
        storage.Store.Set("manual", 1f, 0f, 0f);
        storage.Store.UseAutomatic("automatic");
        storage.MarkDirty();
        Check(storage.Flush(), "manual, bulk, and automatic revisions save through the existing persistence coordinator");
        string goodJson = ModHelper.Files[main];
        storage = new ProfilePersistence(message => { });
        storage.Load();
        Check(storage.Store.ToJson() == goodJson, "official persistence restores every revision and value together");
        int writesBeforeLookup = ModHelper.WriteCount;
        PortraitProfile profile;
        Check(storage.Store.TryResolve("unseen", "source", out profile) && profile.Scale == 1.8f
            && storage.Flush() && ModHelper.WriteCount == writesBeforeLookup,
            "inheriting a source mod profile never dirties or writes a preference file");
        Check(storage.Store.TryResolve("history", "source", out profile) && profile.Scale == 1.8f
            && storage.Store.TryResolve("manual", "source", out profile) && profile.Scale == 1f
            && !storage.Store.TryResolve("automatic", "source", out profile),
            "full persistence reload preserves the order of historical, bulk, manual, and automatic choices");

        string[] damagedDocuments =
        {
            "{\"version\":1,\"profiles\":{\"wrong\":{\"scale\":3}},\"modProfiles\":{\"source\":{\"scale\":2}}}",
            "{\"version\":1,\"profiles\":{\"wrong\":{\"scale\":3}},\"profileRevisions\":{\"wrong\":-1}}",
            "{\"version\":1,\"profiles\":{\"wrong\":{\"scale\":3}},\"automaticPortraits\":{\"automatic\":9223372036854775808}}"
        };
        foreach (string damaged in damagedDocuments)
        {
            ModHelper.Reset();
            ModHelper.Files[main] = damaged;
            ModHelper.Files[backup] = goodJson;
            storage = new ProfilePersistence(message => { });
            storage.Load();
            Check(storage.Store.ToJson() == goodJson && ModHelper.WriteCount == 0,
                "a malformed extension restores all categories and revisions from backup without load-time writes");
            storage.Store.ApplyToMod("source", 2f, -.2f, .4f);
            storage.MarkDirty();
            Check(storage.Flush() && ModHelper.Files[recovered] == damaged && ModHelper.Files[backup] == goodJson,
                "saving after revision recovery preserves the damaged original and complete known-good backup");
            var restarted = new ProfilePersistence(message => { });
            restarted.Load();
            foreach (string key in new[] { "history", "manual", "automatic", "future" })
            {
                Check(restarted.Store.TryResolve(key, "source", out profile),
                    "a new bulk revision after recovery supersedes every previous local choice " + key);
                Equal(profile, 2f, -.2f, .4f, "recovered bulk values survive another full reload " + key);
            }
            Check(!restarted.Store.TryGet("wrong", out profile), "recovery never imports damaged primary records");
            restarted.Store.UseAutomatic("automatic");
            restarted.MarkDirty();
            Check(restarted.Flush(), "a new per-image automatic exception saves after recovery");
            var automatic = new ProfilePersistence(message => { });
            automatic.Load();
            Check(!automatic.Store.TryResolve("automatic", "source", out profile)
                && automatic.Store.TryResolve("manual", "source", out profile) && profile.Scale == 2f,
                "the later automatic exception survives reload without affecting other mod portraits");
        }
    }

    private static JObject ProfileJson(float scale, float x, float y)
    {
        return new JObject { ["scale"] = scale, ["offsetX"] = x, ["offsetY"] = y };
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
