using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    internal sealed class SpriteIdentity
    {
        private const int SampleCount = 64;
        private const int BlockPixelLimit = 4096;
        private const int FramePixelLimit = 16384;
        private const int FrameCandidateLimit = 64;
        private readonly PortraitFileCatalog catalog;
        private readonly Dictionary<Sprite, ImageIdentity> cache = new Dictionary<Sprite, ImageIdentity>();
        private ConditionalWeakTable<Texture2D, TextureSignature> textureSignatures =
            new ConditionalWeakTable<Texture2D, TextureSignature>();
        private ConditionalWeakTable<Texture2D, SignatureOwner> completedOwners =
            new ConditionalWeakTable<Texture2D, SignatureOwner>();
        private List<OwnerSnapshot> signatureSnapshot;
        private OwnerLookup lookup;
        private int budgetFrame = int.MinValue, framePixels, frameCandidates;
        private long frameStarted;
        private float nextRegistrationProbe;

        internal bool IsOwnerLookupPending { get; private set; }

        public SpriteIdentity() { }

        internal SpriteIdentity(PortraitFileCatalog catalog) { this.catalog = catalog; }

        public bool TryGetOwner(Sprite sprite, out string modId, out string modName, bool forceRefresh = false)
        {
            try { return TryGetOwnerCore(sprite, out modId, out modName, forceRefresh); }
            catch (UnityException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            // Optional ownership must never disable portrait display or editing.
            CancelLookup();
            modId = modName = "";
            return false;
        }

        private bool TryGetOwnerCore(Sprite sprite, out string modId, out string modName, bool forceRefresh)
        {
            modId = "";
            modName = "";
            IsOwnerLookupPending = false;
            if (sprite == null) { CancelLookup(); return false; }
            // Continuing one bounded pixel job does not need a fresh full-library
            // snapshot every frame. Recheck periodically, before publishing its
            // result, and when the user explicitly applies a mod-wide choice.
            if (!forceRefresh && lookup != null && lookup.Sprite == sprite &&
                lookup.Target == sprite.texture && Time.unscaledTime < nextRegistrationProbe)
            {
                BeginFrameBudget();
                AdvanceLookup();
                if (lookup != null) { IsOwnerLookupPending = true; return false; }
                return TryGetOwnerCore(sprite, out modId, out modName, true);
            }
            nextRegistrationProbe = Time.unscaledTime + 1f;
            List<LoadedMod> mods = ModLoader.Mods;
            if (mods == null) { CancelLookup(); return false; }

            // Exact registered objects need no pixel work and remain authoritative.
            var owner = new SignatureOwner();
            foreach (LoadedMod mod in mods)
            {
                if (!CanOwnImages(mod)) continue;
                if (!ContainsSprite(mod.Sprites, sprite) && !ContainsSprite(mod.PaperSprites, sprite)) continue;
                if (!AddOwner(mod.Manifest.ID, DisplayName(mod), owner)) { CancelLookup(); return false; }
            }
            if (owner.OwnerId != null)
            {
                CancelLookup();
                return ReturnOwner(owner, out modId, out modName);
            }
            Texture2D texture = sprite.texture;
            if (texture == null) { CancelLookup(); return false; }
            foreach (LoadedMod mod in mods)
            {
                if (!CanOwnImages(mod)) continue;
                if (!ContainsTexture(mod.Textures, texture)
                    && !ContainsSpriteTexture(mod.Sprites, texture)
                    && !ContainsSpriteTexture(mod.PaperSprites, texture)) continue;
                if (!AddOwner(mod.Manifest.ID, DisplayName(mod), owner)) { CancelLookup(); return false; }
            }
            if (owner.OwnerId != null)
            {
                CancelLookup();
                return ReturnOwner(owner, out modId, out modName);
            }

            if (!texture.isReadable)
            {
                CancelLookup();
                ImageIdentity image;
                if (!cache.TryGetValue(sprite, out image) || !image.HasCurrentFingerprint(texture)) return false;
                var files = catalog ?? PortraitFileCatalog.Bundled;
                foreach (LoadedMod mod in mods)
                    if (files.Claims(mod, image.Fingerprint) &&
                        !AddOwner(mod.Manifest.ID, DisplayName(mod), owner)) return false;
                return ReturnOwner(owner, out modId, out modName);
            }

            // Keep registration changes visible even when the number of assets is unchanged.
            List<OwnerSnapshot> current = CaptureOwnerSnapshot(mods);
            if (signatureSnapshot == null || !SnapshotMatches(signatureSnapshot, current))
            {
                CancelLookup();
                signatureSnapshot = current;
                completedOwners = new ConditionalWeakTable<Texture2D, SignatureOwner>();
            }
            SignatureOwner completed;
            if (completedOwners.TryGetValue(texture, out completed) && completed.Stamp.Matches(texture))
            {
                CancelLookup();
                return ReturnOwner(completed, out modId, out modName);
            }
            if (lookup == null || lookup.Target != texture || !lookup.Stamp.Matches(texture))
            {
                CancelLookup();
                lookup = new OwnerLookup(sprite, texture);
            }

            BeginFrameBudget();
            AdvanceLookup();
            if (lookup != null)
            {
                IsOwnerLookupPending = true;
                return false;
            }
            return completedOwners.TryGetValue(texture, out completed)
                && ReturnOwner(completed, out modId, out modName);
        }

        private void BeginFrameBudget()
        {
            if (budgetFrame == Time.frameCount) return;
            budgetFrame = Time.frameCount;
            framePixels = frameCandidates = 0;
            frameStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        private bool HasBudget()
        {
            return framePixels < FramePixelLimit && frameCandidates < FrameCandidateLimit &&
                (System.Diagnostics.Stopwatch.GetTimestamp() - frameStarted) /
                (double)System.Diagnostics.Stopwatch.Frequency < .002;
        }

        private void AdvanceLookup()
        {
            OwnerLookup work = lookup;
            if (work.Target == null) { CancelLookup(); return; }
            if (!work.Stamp.Matches(work.Target))
            {
                CancelLookup();
                lookup = work = new OwnerLookup(work.Sprite, work.Target);
            }
            TextureSignature target = StateFor(work.Target);
            if (!ReadSample(work.Target, target)) return;
            if (target.Sample == null) { CompleteLookup(new SignatureOwner()); return; }

            while (HasBudget())
            {
                if (work.Candidate == null)
                {
                    if (work.Hash != null) { work.Hash.Dispose(); work.Hash = null; }
                    if (!SelectCandidate(work)) return;
                    if (lookup == null) return;
                }
                TextureSignature candidate = StateFor(work.Candidate);
                if (!ReadSample(work.Candidate, candidate)) return;
                // A sparse sample can only reject. Never establish ownership from it.
                if (!SameSample(target.Sample, candidate.Sample))
                {
                    work.Candidate = null;
                    continue;
                }
                if (!ReadSignature(work.Target, target, work)) return;
                if (target.Value == null) { CompleteLookup(new SignatureOwner()); return; }
                if (!ReadSignature(work.Candidate, candidate, work)) return;
                if (candidate.Value != null && target.Value == candidate.Value &&
                    !AddOwner(work.CandidateOwner.ModId, work.CandidateOwner.ModName, work.Owner))
                {
                    CompleteLookup(new SignatureOwner()); // Two different owners are sufficient to reject.
                    return;
                }
                work.Candidate = null;
            }
        }

        private bool SelectCandidate(OwnerLookup work)
        {
            while (work.OwnerIndex < signatureSnapshot.Count)
            {
                OwnerSnapshot owner = signatureSnapshot[work.OwnerIndex];
                if (work.TextureIndex >= owner.Textures.Count)
                {
                    work.OwnerIndex++;
                    work.TextureIndex = 0;
                    continue;
                }
                if (!HasBudget()) return false;
                frameCandidates++;
                Texture2D candidate = owner.Textures[work.TextureIndex++];
                if (candidate == null || candidate.width != work.Target.width ||
                    candidate.height != work.Target.height) continue;
                work.Candidate = candidate;
                work.CandidateOwner = owner;
                return true;
            }
            CompleteLookup(work.Owner);
            return true;
        }

        private bool ReadSample(Texture2D texture, TextureSignature state)
        {
            if (state.SampleReady) return true;
            if (!HasBudget() || FramePixelLimit - framePixels < SampleCount) return false;
            framePixels += SampleCount;
            state.SampleReady = true;
            try
            {
                if (texture == null || !texture.isReadable || texture.width <= 0 || texture.height <= 0) return true;
                byte[] sample = new byte[SampleCount * 4];
                for (int i = 0; i < SampleCount; i++)
                {
                    int x = (int)((long)(i % 8) * (texture.width - 1) / 7);
                    int y = (int)((long)(i / 8) * (texture.height - 1) / 7);
                    Color32 pixel = texture.GetPixel(x, y, 0);
                    WritePixel(sample, i * 4, pixel);
                }
                if (!state.Stamp.Matches(texture)) throw new InvalidOperationException();
                state.Sample = sample;
            }
            catch (UnityException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return true;
        }

        private bool ReadSignature(Texture2D texture, TextureSignature state, OwnerLookup work)
        {
            if (state.SignatureReady) return true;
            if (!HasBudget()) return false;
            try
            {
                if (texture == null || !texture.isReadable) throw new InvalidOperationException();
                if (work.Hash != null && (work.Hash.Texture != texture || !work.Hash.Stamp.Matches(texture)))
                {
                    work.Hash.Dispose();
                    work.Hash = null;
                }
                if (work.Hash == null) work.Hash = new TextureHash(texture);
                TextureHash hash = work.Hash;
                while (HasBudget() && hash.Offset < hash.PixelCount)
                {
                    int x = hash.Offset % hash.Width, y = hash.Offset / hash.Width;
                    int remaining = Math.Min(BlockPixelLimit, FramePixelLimit - framePixels);
                    int width = Math.Min(hash.Width - x, remaining);
                    int height = x == 0 && width == hash.Width
                        ? Math.Min(hash.Height - y, remaining / width) : 1;
                    int count = width * height;
                    framePixels += count;
                    Color[] pixels = texture.GetPixels(x, y, width, height, 0);
                    if (pixels == null || pixels.Length != count) throw new InvalidOperationException();
                    if (!state.Stamp.Matches(texture)) throw new InvalidOperationException();
                    for (int i = 0; i < count; i++) WritePixel(hash.Bytes, i * 4, (Color32)pixels[i]);
                    hash.Algorithm.TransformBlock(hash.Bytes, 0, count * 4, hash.Bytes, 0);
                    hash.Offset += count;
                }
                if (hash.Offset < hash.PixelCount) return false;
                hash.Algorithm.TransformFinalBlock(hash.Bytes, 0, 0);
                state.Value = hash.Width.ToString(CultureInfo.InvariantCulture) + "x" +
                    hash.Height.ToString(CultureInfo.InvariantCulture) + ":" +
                    Convert.ToBase64String(hash.Algorithm.Hash);
            }
            catch (UnityException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (OverflowException) { }
            state.SignatureReady = true;
            if (work.Hash != null) work.Hash.Dispose();
            work.Hash = null;
            return true;
        }

        private TextureSignature StateFor(Texture2D texture)
        {
            TextureSignature state;
            if (!textureSignatures.TryGetValue(texture, out state) || !state.Stamp.Matches(texture))
            {
                textureSignatures.Remove(texture);
                state = new TextureSignature(texture);
                textureSignatures.Add(texture, state);
            }
            return state;
        }

        private static void WritePixel(byte[] bytes, int offset, Color32 pixel)
        {
            bytes[offset] = pixel.r; bytes[offset + 1] = pixel.g;
            bytes[offset + 2] = pixel.b; bytes[offset + 3] = pixel.a;
        }

        private static bool SameSample(byte[] first, byte[] second)
        {
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++)
                if (first[i] != second[i]) return false;
            return true;
        }

        private void CompleteLookup(SignatureOwner owner)
        {
            Texture2D target = lookup.Target;
            owner.Stamp = lookup.Stamp;
            CancelLookup();
            if (target != null)
            {
                completedOwners.Remove(target);
                completedOwners.Add(target, owner);
            }
        }

        internal void CancelLookup()
        {
            if (lookup != null && lookup.Hash != null) lookup.Hash.Dispose();
            lookup = null;
            IsOwnerLookupPending = false;
        }

        private static bool ReturnOwner(SignatureOwner owner, out string id, out string name)
        {
            id = owner.OwnerId ?? ""; name = owner.OwnerName ?? "";
            return owner.OwnerId != null;
        }

        private static bool CanOwnImages(LoadedMod mod)
        {
            return mod != null && mod.IsEnabled && mod.Manifest != null
                && !string.IsNullOrWhiteSpace(mod.Manifest.ID);
        }

        private static string DisplayName(LoadedMod mod)
        {
            return string.IsNullOrWhiteSpace(mod.Manifest.Name) ? mod.Manifest.ID : mod.Manifest.Name;
        }

        private static bool AddOwner(string id, string name, SignatureOwner owner)
        {
            if (owner.OwnerId != null && !string.Equals(owner.OwnerId, id, StringComparison.Ordinal)) return false;
            if (owner.OwnerId == null || owner.OwnerName == owner.OwnerId) owner.OwnerName = name;
            owner.OwnerId = id;
            return true;
        }

        private static bool ContainsSprite(Dictionary<string, Sprite> sprites, Sprite sprite)
        {
            if (sprites == null) return false;
            foreach (Sprite candidate in sprites.Values) if (candidate == sprite) return true;
            return false;
        }

        private static bool ContainsTexture(Dictionary<string, Texture2D> textures, Texture2D texture)
        {
            if (textures == null) return false;
            foreach (Texture2D candidate in textures.Values) if (candidate == texture) return true;
            return false;
        }

        private static bool ContainsSpriteTexture(Dictionary<string, Sprite> sprites, Texture2D texture)
        {
            if (sprites == null) return false;
            foreach (Sprite candidate in sprites.Values)
                if (candidate != null && candidate.texture == texture) return true;
            return false;
        }

        private static List<OwnerSnapshot> CaptureOwnerSnapshot(List<LoadedMod> mods)
        {
            var byId = new Dictionary<string, OwnerSnapshot>(StringComparer.Ordinal);
            foreach (LoadedMod mod in mods)
            {
                if (!CanOwnImages(mod)) continue;
                string id = mod.Manifest.ID;
                OwnerSnapshot owner;
                if (!byId.TryGetValue(id, out owner))
                {
                    owner = new OwnerSnapshot(id, DisplayName(mod));
                    byId.Add(id, owner);
                }
                else if (owner.ModName == id) owner.ModName = DisplayName(mod);
                if (mod.Textures != null)
                    foreach (Texture2D texture in mod.Textures.Values) AddTexture(owner, texture);
                AddSpriteTextures(owner, mod.Sprites);
                AddSpriteTextures(owner, mod.PaperSprites);
            }
            return new List<OwnerSnapshot>(byId.Values);
        }

        private static void AddSpriteTextures(OwnerSnapshot owner, Dictionary<string, Sprite> sprites)
        {
            if (sprites == null) return;
            foreach (Sprite sprite in sprites.Values)
                if (sprite != null) AddTexture(owner, sprite.texture);
        }

        private static void AddTexture(OwnerSnapshot owner, Texture2D texture)
        {
            if (texture != null && !owner.TextureStamps.ContainsKey(texture))
            {
                owner.TextureStamps.Add(texture, new TextureStamp(texture));
                owner.Textures.Add(texture);
            }
        }

        private static bool SnapshotMatches(List<OwnerSnapshot> previous, List<OwnerSnapshot> current)
        {
            if (previous.Count != current.Count) return false;
            var previousById = new Dictionary<string, OwnerSnapshot>(StringComparer.Ordinal);
            foreach (OwnerSnapshot owner in previous) previousById[owner.ModId] = owner;
            foreach (OwnerSnapshot owner in current)
            {
                OwnerSnapshot old;
                if (!previousById.TryGetValue(owner.ModId, out old) ||
                    !string.Equals(old.ModName, owner.ModName, StringComparison.Ordinal) ||
                    old.TextureStamps.Count != owner.TextureStamps.Count) return false;
                foreach (var entry in owner.TextureStamps)
                {
                    TextureStamp previousStamp;
                    if (!old.TextureStamps.TryGetValue(entry.Key, out previousStamp) ||
                        !previousStamp.Equals(entry.Value)) return false;
                }
            }
            return true;
        }

        private sealed class SignatureOwner
        {
            public string OwnerId, OwnerName;
            public TextureStamp Stamp;
        }

        private sealed class OwnerSnapshot
        {
            public readonly string ModId;
            public string ModName;
            public readonly List<Texture2D> Textures = new List<Texture2D>();
            public readonly Dictionary<Texture2D, TextureStamp> TextureStamps = new Dictionary<Texture2D, TextureStamp>();
            public OwnerSnapshot(string id, string name) { ModId = id; ModName = name; }
        }

        private sealed class TextureSignature
        {
            public readonly TextureStamp Stamp;
            public bool SampleReady, SignatureReady;
            public byte[] Sample;
            public string Value;
            public TextureSignature(Texture2D texture) { Stamp = new TextureStamp(texture); }
        }

        private sealed class ImageIdentity
        {
            public string Key, Fingerprint;
            public Texture2D Texture;
            public TextureStamp Stamp;
            public bool HasCurrentFingerprint(Texture2D texture)
            {
                return Fingerprint != null && Texture == texture && Stamp.Matches(texture);
            }
        }

        private struct TextureStamp : IEquatable<TextureStamp>
        {
            private readonly uint version;
            private readonly bool readable;
            private readonly int width, height;
            public TextureStamp(Texture2D texture)
            { version = texture.updateCount; readable = texture.isReadable; width = texture.width; height = texture.height; }
            public bool Matches(Texture2D texture)
            { return texture != null && Equals(new TextureStamp(texture)); }
            public bool Equals(TextureStamp other)
            { return version == other.version && readable == other.readable && width == other.width && height == other.height; }
        }

        private sealed class OwnerLookup
        {
            public readonly Sprite Sprite;
            public readonly Texture2D Target;
            public readonly TextureStamp Stamp;
            public readonly SignatureOwner Owner = new SignatureOwner();
            public int OwnerIndex, TextureIndex;
            public Texture2D Candidate;
            public OwnerSnapshot CandidateOwner;
            public TextureHash Hash;
            public OwnerLookup(Sprite sprite, Texture2D target) { Sprite = sprite; Target = target; Stamp = new TextureStamp(target); }
        }

        private sealed class TextureHash : IDisposable
        {
            public readonly Texture2D Texture;
            public readonly TextureStamp Stamp;
            public readonly int Width, Height, PixelCount;
            public readonly SHA256 Algorithm;
            public readonly byte[] Bytes = new byte[BlockPixelLimit * 4];
            public int Offset;
            public TextureHash(Texture2D texture)
            {
                Texture = texture;
                Stamp = new TextureStamp(texture);
                Width = texture.width; Height = texture.height;
                PixelCount = checked(Width * Height);
                if (Width <= 0 || Height <= 0) throw new InvalidOperationException();
                Algorithm = SHA256.Create();
            }
            public void Dispose() { Algorithm.Dispose(); }
        }

        public string Get(Sprite sprite)
        {
            ImageIdentity cached;
            if (cache.TryGetValue(sprite, out cached) &&
                (cached.Fingerprint == null || cached.HasCurrentFingerprint(sprite.texture))) return cached.Key;
            // Match the actual rendered object, never the customer's name or ID.
            foreach (LoadedMod mod in ModLoader.Mods)
            {
                if (!mod.IsEnabled || mod.Manifest == null) continue;
                foreach (var entry in mod.Sprites)
                    if (entry.Value == sprite)
                        return Remember(sprite, "mod:" + mod.Manifest.ID + ":" + entry.Key);
                foreach (var entry in mod.PaperSprites)
                    if (entry.Value == sprite)
                        return Remember(sprite, "paper:" + mod.Manifest.ID + ":" + entry.Key);
            }
            // Unregistered replacements can reuse generic sprite/texture names.
            // A one-time content hash separates those images and survives restart.
            return RememberFingerprint(sprite, Fingerprint(sprite));
        }

        internal string RememberFingerprint(Sprite sprite, string fingerprint)
        {
            var image = new ImageIdentity { Key = "image:" + fingerprint };
            var texture = sprite.texture;
            if (texture != null && !texture.isReadable)
            {
                image.Fingerprint = fingerprint;
                image.Texture = texture;
                image.Stamp = new TextureStamp(texture);
            }
            cache[sprite] = image;
            return image.Key;
        }

        private string Remember(Sprite sprite, string key)
        {
            cache[sprite] = new ImageIdentity { Key = key };
            return key;
        }

        public void Clear()
        {
            CancelLookup();
            cache.Clear();
            textureSignatures = new ConditionalWeakTable<Texture2D, TextureSignature>();
            completedOwners = new ConditionalWeakTable<Texture2D, SignatureOwner>();
            signatureSnapshot = null;
            nextRegistrationProbe = 0f;
        }

        private static string Fingerprint(Sprite sprite)
        {
            Rect rect;
            string geometry = "";
            try { rect = sprite.textureRect; }
            catch (UnityException)
            {
                // Tight-packed atlas sprites have no rectangular textureRect.
                // Crop their own UV envelope and include UV/mesh identity instead
                // of collapsing every portrait in the atlas into one profile.
                Vector2[] uvs = sprite.uv;
                if (uvs.Length == 0) throw new InvalidOperationException("The portrait has no recognisable texture area.");
                float minX = 1f, minY = 1f, maxX = 0f, maxY = 0f;
                var identity = new StringBuilder();
                foreach (Vector2 uv in uvs)
                {
                    minX = Mathf.Min(minX, uv.x); minY = Mathf.Min(minY, uv.y);
                    maxX = Mathf.Max(maxX, uv.x); maxY = Mathf.Max(maxY, uv.y);
                    identity.Append(uv.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                        .Append(uv.y.ToString("R", CultureInfo.InvariantCulture)).Append(';');
                }
                foreach (Vector2 vertex in sprite.vertices)
                    identity.Append(vertex.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                        .Append(vertex.y.ToString("R", CultureInfo.InvariantCulture)).Append(';');
                using (SHA256 hash = SHA256.Create())
                    geometry = ":mesh:" + Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(identity.ToString())));
                int left = Mathf.Clamp(Mathf.FloorToInt(minX * sprite.texture.width), 0, sprite.texture.width - 1);
                int bottom = Mathf.Clamp(Mathf.FloorToInt(minY * sprite.texture.height), 0, sprite.texture.height - 1);
                int right = Mathf.Clamp(Mathf.CeilToInt(maxX * sprite.texture.width), left + 1, sprite.texture.width);
                int top = Mathf.Clamp(Mathf.CeilToInt(maxY * sprite.texture.height), bottom + 1, sprite.texture.height);
                rect = new Rect(left, bottom, right - left, top - bottom);
            }
            int width = Mathf.Max(1, Mathf.RoundToInt(rect.width));
            int height = Mathf.Max(1, Mathf.RoundToInt(rect.height));
            RenderTexture old = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D readable = null;
            try
            {
                temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                temporary.filterMode = FilterMode.Point;
                Graphics.Blit(sprite.texture, temporary,
                    new Vector2(rect.width / sprite.texture.width, rect.height / sprite.texture.height),
                    new Vector2(rect.x / sprite.texture.width, rect.y / sprite.texture.height));
                RenderTexture.active = temporary;
                readable = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
                readable.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                // This RGBA32 texture has one mip. Its raw bytes have the saved key's RGBA row order.
                byte[] bytes = readable.GetRawTextureData();
                using (SHA256 hash = SHA256.Create())
                    return width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture)
                        + ":" + Convert.ToBase64String(hash.ComputeHash(bytes)) + geometry;
            }
            finally
            {
                RenderTexture.active = old;
                if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
                if (readable != null) Object.Destroy(readable);
            }
        }
    }
}
