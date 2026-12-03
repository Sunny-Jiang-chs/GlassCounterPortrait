using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Per-sprite and source-mod preferences. The caller supplies stable identities and handles official mod-file IO.
    /// Profiles contain no run, customer-instance, or Unity object identity.
    /// </summary>
    public sealed class ProfileStore
    {
        private const int FormatVersion = 1;
        private Dictionary<string, PortraitProfile> profiles =
            new Dictionary<string, PortraitProfile>(StringComparer.Ordinal);
        private Dictionary<string, long> profileRevisions = new Dictionary<string, long>(StringComparer.Ordinal);
        private Dictionary<string, long> automaticPortraits = new Dictionary<string, long>(StringComparer.Ordinal);
        private Dictionary<string, ModProfile> modProfiles = new Dictionary<string, ModProfile>(StringComparer.Ordinal);
        private long lastRevision;

        public int Count { get { return profiles.Count; } }
        internal bool HasModProfiles { get { return modProfiles.Count != 0; } }

        public PortraitProfile Get(string key)
        {
            PortraitProfile profile;
            return TryGet(key, out profile) ? profile : PortraitProfile.Default;
        }

        /// <summary>
        /// Returns the raw per-image preference, including one superseded by a
        /// later mod-wide choice. Runtime placement should use TryResolve.
        /// </summary>
        public bool TryGet(string key, out PortraitProfile profile)
        {
            profile = null;
            return !string.IsNullOrWhiteSpace(key) && profiles.TryGetValue(key, out profile);
        }

        /// <summary>
        /// Resolves the latest per-image or source-mod choice. Keys are opaque:
        /// the caller supplies the real source mod, even for old hash/layout keys.
        /// False means follow the current global automatic settings.
        /// </summary>
        public bool TryResolve(string key, string modId, out PortraitProfile profile)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(key)) return false;

            PortraitProfile manual;
            bool hasManual = profiles.TryGetValue(key, out manual);
            long manualRevision, automaticRevision;
            profileRevisions.TryGetValue(key, out manualRevision);
            bool hasAutomatic = automaticPortraits.TryGetValue(key, out automaticRevision);
            ModProfile mod;
            if (!string.IsNullOrWhiteSpace(modId) && modProfiles.TryGetValue(modId, out mod) &&
                ((!hasManual && !hasAutomatic) || mod.Revision > Math.Max(manualRevision, automaticRevision)))
            {
                profile = mod.Profile;
                return true;
            }

            if (hasManual)
            {
                profile = manual;
                return true;
            }
            return false;
        }

        public bool TryGetModProfile(string modId, out PortraitProfile profile)
        {
            profile = null;
            ModProfile mod;
            if (string.IsNullOrWhiteSpace(modId) || !modProfiles.TryGetValue(modId, out mod)) return false;
            profile = mod.Profile;
            return true;
        }

        public PortraitProfile Set(string key, float scale, float offsetX, float offsetY)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A stable portrait identity is required.", "key");

            var profile = new PortraitProfile(scale, offsetX, offsetY);
            long revision = NextRevision();
            // An explicit original transform is also a newer per-image choice.
            profiles[key] = profile;
            profileRevisions[key] = revision;
            automaticPortraits.Remove(key);
            return profile;
        }

        /// <summary>
        /// Stores an absolute profile with the same canvas-normalized offsets as
        /// a manual adjustment. Its revision supersedes earlier image choices
        /// when their actual source mod is resolved, without parsing old keys.
        /// </summary>
        public PortraitProfile ApplyToMod(string modId, float scale, float offsetX, float offsetY)
        {
            if (string.IsNullOrWhiteSpace(modId))
                throw new ArgumentException("A source mod identity is required.", "modId");

            var profile = new PortraitProfile(scale, offsetX, offsetY);
            long revision = NextRevision();
            modProfiles[modId] = new ModProfile(profile, revision);
            return profile;
        }

        /// <summary>Reports the raw marker; a later mod-wide choice may supersede it.</summary>
        public bool UsesAutomatic(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && automaticPortraits.ContainsKey(key);
        }

        /// <summary>Records a new per-image choice to follow global automatic settings.</summary>
        public bool UseAutomatic(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A stable portrait identity is required.", "key");

            long revision = NextRevision();
            profiles.Remove(key);
            profileRevisions.Remove(key);
            automaticPortraits[key] = revision;
            return true;
        }

        /// <summary>Removes local choices so the image inherits its source mod's profile.</summary>
        public bool Reset(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            bool removedProfile = profiles.Remove(key);
            profileRevisions.Remove(key);
            bool removedAutomatic = automaticPortraits.Remove(key);
            return removedProfile || removedAutomatic;
        }

        /// <summary>Clears every local image and source-mod choice, restoring automatic placement.</summary>
        public bool ResetAll()
        {
            bool changed = profiles.Count > 0 || profileRevisions.Count > 0 ||
                automaticPortraits.Count > 0 || modProfiles.Count > 0 || lastRevision != 0;
            profiles.Clear();
            profileRevisions.Clear();
            automaticPortraits.Clear();
            modProfiles.Clear();
            lastRevision = 0;
            return changed;
        }

        /// <summary>
        /// Replaces memory only after a supported document has parsed. Missing data means defaults;
        /// malformed JSON or an unsupported schema leaves the previous memory intact and returns false.
        /// Legacy per-image values retain their tolerant loading rules. Malformed mod
        /// profiles or revision metadata reject the document for backup recovery.
        /// </summary>
        public bool LoadJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                profiles.Clear();
                profileRevisions.Clear();
                automaticPortraits.Clear();
                modProfiles.Clear();
                lastRevision = 0;
                return true;
            }

            JObject document;
            try
            {
                document = JObject.Parse(json);
            }
            catch (JsonException)
            {
                return false;
            }

            JToken version = document["version"];
            JObject entries = document["profiles"] as JObject;
            if (version == null || version.Type != JTokenType.Integer ||
                version.ToString(Formatting.None) != FormatVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                entries == null)
                return false;

            var loaded = new Dictionary<string, PortraitProfile>(StringComparer.Ordinal);
            foreach (JProperty entry in entries.Properties())
            {
                if (string.IsNullOrWhiteSpace(entry.Name))
                    continue;
                JObject values = entry.Value as JObject;
                if (values == null)
                    continue;

                float scale, offsetX, offsetY;
                bool validScale = TryReadNumber(values["scale"], out scale);
                bool validX = TryReadNumber(values["offsetX"], out offsetX);
                bool validY = TryReadNumber(values["offsetY"], out offsetY);
                var profile = new PortraitProfile(validScale ? scale : 1f,
                    validX ? offsetX : 0f, validY ? offsetY : 0f);
                // Preserve old partial non-default records, but do not let an
                // empty/corrupt object manufacture an opt-out from auto framing.
                // Our writer always emits all three finite numeric fields.
                if (!profile.IsDefault || (validScale && validX && validY))
                    loaded[entry.Name] = profile;
            }

            var loadedRevisions = new Dictionary<string, long>(StringComparer.Ordinal);
            JToken revisionToken = document["profileRevisions"];
            if (revisionToken != null && !TryReadRevisions(revisionToken, loadedRevisions))
                return false;
            foreach (string key in loadedRevisions.Keys)
                if (!loaded.ContainsKey(key)) return false;

            var loadedMods = new Dictionary<string, ModProfile>(StringComparer.Ordinal);
            JToken modsToken = document["modProfiles"];
            if (modsToken != null)
            {
                JObject mods = modsToken as JObject;
                if (mods == null) return false;
                foreach (JProperty entry in mods.Properties())
                {
                    JObject values = entry.Value as JObject;
                    float scale, offsetX, offsetY;
                    long revision;
                    if (string.IsNullOrWhiteSpace(entry.Name) || values == null ||
                        !TryReadNumber(values["scale"], out scale) ||
                        !TryReadNumber(values["offsetX"], out offsetX) ||
                        !TryReadNumber(values["offsetY"], out offsetY) ||
                        !TryReadRevision(values["revision"], out revision))
                        return false;
                    loadedMods.Add(entry.Name, new ModProfile(new PortraitProfile(scale, offsetX, offsetY), revision));
                }
            }

            var loadedAutomatic = new Dictionary<string, long>(StringComparer.Ordinal);
            JToken automaticToken = document["automaticPortraits"];
            if (automaticToken != null)
            {
                JArray keys = automaticToken as JArray;
                if (keys != null)
                {
                    // The abandoned shared-default build stored an array. Its
                    // automatic choices predate all revision-aware operations.
                    foreach (JToken token in keys)
                    {
                        if (token.Type != JTokenType.String || string.IsNullOrWhiteSpace(token.Value<string>()))
                            return false;
                        loadedAutomatic[token.Value<string>()] = 0;
                    }
                }
                else if (!TryReadRevisions(automaticToken, loadedAutomatic))
                    return false;
            }

            long loadedRevision = 0;
            foreach (long revision in loadedRevisions.Values) loadedRevision = Math.Max(loadedRevision, revision);
            foreach (long revision in loadedAutomatic.Values) loadedRevision = Math.Max(loadedRevision, revision);
            foreach (ModProfile mod in loadedMods.Values) loadedRevision = Math.Max(loadedRevision, mod.Revision);
            profiles = loaded;
            profileRevisions = loadedRevisions;
            automaticPortraits = loadedAutomatic;
            modProfiles = loadedMods;
            lastRevision = loadedRevision;
            return true;
        }

        public string ToJson()
        {
            var entries = new JObject();
            var keys = new List<string>(profiles.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                PortraitProfile profile = profiles[key];
                entries.Add(key, WriteProfile(profile));
            }

            var document = new JObject
            {
                ["version"] = FormatVersion,
                ["profiles"] = entries
            };
            if (modProfiles.Count > 0)
            {
                var mods = new JObject();
                var modKeys = new List<string>(modProfiles.Keys);
                modKeys.Sort(StringComparer.Ordinal);
                foreach (string key in modKeys)
                {
                    ModProfile mod = modProfiles[key];
                    JObject values = WriteProfile(mod.Profile);
                    values["revision"] = mod.Revision;
                    mods.Add(key, values);
                }
                document["modProfiles"] = mods;
            }
            if (profileRevisions.Count > 0) document["profileRevisions"] = WriteRevisions(profileRevisions);
            if (automaticPortraits.Count > 0) document["automaticPortraits"] = WriteRevisions(automaticPortraits);
            return document.ToString(Formatting.Indented);
        }

        private long NextRevision()
        {
            if (lastRevision == long.MaxValue)
                throw new OverflowException("Portrait preference revision limit reached.");
            return ++lastRevision;
        }

        private static bool TryReadRevisions(JToken token, Dictionary<string, long> revisions)
        {
            JObject entries = token as JObject;
            if (entries == null) return false;
            foreach (JProperty entry in entries.Properties())
            {
                long revision;
                if (string.IsNullOrWhiteSpace(entry.Name) || !TryReadRevision(entry.Value, out revision)) return false;
                revisions.Add(entry.Name, revision);
            }
            return true;
        }

        private static bool TryReadRevision(JToken token, out long revision)
        {
            revision = 0;
            return token != null && token.Type == JTokenType.Integer &&
                long.TryParse(token.ToString(Formatting.None), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out revision);
        }

        private static JObject WriteRevisions(Dictionary<string, long> revisions)
        {
            var entries = new JObject();
            var keys = new List<string>(revisions.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys) entries.Add(key, revisions[key]);
            return entries;
        }

        private sealed class ModProfile
        {
            public readonly PortraitProfile Profile;
            public readonly long Revision;
            public ModProfile(PortraitProfile profile, long revision)
            {
                Profile = profile;
                Revision = revision;
            }
        }

        private static JObject WriteProfile(PortraitProfile profile)
        {
            return new JObject
            {
                ["scale"] = profile.Scale,
                ["offsetX"] = profile.OffsetX,
                ["offsetY"] = profile.OffsetY
            };
        }

        private static bool TryReadNumber(JToken token, out float value)
        {
            value = 0f;
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer))
                return false;
            try
            {
                value = token.Value<float>();
                return PortraitProfile.IsFinite(value);
            }
            catch (OverflowException)
            {
                return false;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (InvalidCastException)
            {
                return false;
            }
        }
    }
}
