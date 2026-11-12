using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Per-sprite preferences. The caller supplies stable identities and handles official mod-file IO.
    /// Profiles contain no run, customer-instance, or Unity object identity.
    /// </summary>
    public sealed class ProfileStore
    {
        private const int FormatVersion = 1;
        private Dictionary<string, PortraitProfile> profiles =
            new Dictionary<string, PortraitProfile>(StringComparer.Ordinal);

        public int Count { get { return profiles.Count; } }

        public PortraitProfile Get(string key)
        {
            PortraitProfile profile;
            return TryGet(key, out profile) ? profile : PortraitProfile.Default;
        }

        /// <summary>
        /// Distinguishes an explicit preference (including original size) from
        /// an image that should receive the runtime's automatic placement.
        /// Looking up an image never creates or persists a preference.
        /// </summary>
        public bool TryGet(string key, out PortraitProfile profile)
        {
            profile = null;
            return !string.IsNullOrWhiteSpace(key) && profiles.TryGetValue(key, out profile);
        }

        public PortraitProfile Set(string key, float scale, float offsetX, float offsetY)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A stable portrait identity is required.", "key");

            var profile = new PortraitProfile(scale, offsetX, offsetY);
            // 100% at the original position can be an intentional opt-out of
            // automatic framing. Only Reset removes the manual preference.
            profiles[key] = profile;
            return profile;
        }

        public bool Reset(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && profiles.Remove(key);
        }

        /// <summary>
        /// Replaces memory only after a supported document has parsed. Missing data means defaults;
        /// malformed JSON or an unsupported schema leaves the previous memory intact and returns false.
        /// Invalid individual values fall back to their defaults; invalid entries are skipped.
        /// </summary>
        public bool LoadJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                profiles.Clear();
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

            profiles = loaded;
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
                entries.Add(key, new JObject
                {
                    ["scale"] = profile.Scale,
                    ["offsetX"] = profile.OffsetX,
                    ["offsetY"] = profile.OffsetY
                });
            }

            return new JObject
            {
                ["version"] = FormatVersion,
                ["profiles"] = entries
            }.ToString(Formatting.Indented);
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
