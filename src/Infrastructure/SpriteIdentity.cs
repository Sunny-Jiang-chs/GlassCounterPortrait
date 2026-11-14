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
        private readonly Dictionary<Sprite, string> cache = new Dictionary<Sprite, string>();
        private ConditionalWeakTable<Texture2D, TextureSignature> textureSignatures =
            new ConditionalWeakTable<Texture2D, TextureSignature>();
        private List<OwnerSnapshot> signatureSnapshot;
        private Dictionary<string, Dictionary<string, SignatureOwner>> signatureIndexes =
            new Dictionary<string, Dictionary<string, SignatureOwner>>(StringComparer.Ordinal);

        public bool TryGetOwner(Sprite sprite, out string modId, out string modName)
        {
            modId = "";
            modName = "";
            if (sprite == null) return false;

            // Registration and enabled state can change after an image first appears.
            List<LoadedMod> mods = ModLoader.Mods;
            if (mods == null) return false;
            var owner = new SignatureOwner();
            foreach (LoadedMod mod in mods)
            {
                if (!CanOwnImages(mod)) continue;
                if (!ContainsSprite(mod.Sprites, sprite) && !ContainsSprite(mod.PaperSprites, sprite)) continue;
                if (!AddOwner(mod, owner)) return false;
            }
            if (owner.OwnerId != null)
            {
                modId = owner.OwnerId;
                modName = owner.OwnerName;
                return true;
            }

            // A replacement may create a new Sprite while retaining its source texture.
            Texture2D texture = sprite.texture;
            if (texture == null) return false;
            foreach (LoadedMod mod in mods)
            {
                if (!CanOwnImages(mod)) continue;
                if (!ContainsTexture(mod.Textures, texture)
                    && !ContainsSpriteTexture(mod.Sprites, texture)
                    && !ContainsSpriteTexture(mod.PaperSprites, texture)) continue;
                if (!AddOwner(mod, owner)) return false;
            }
            if (owner.OwnerId != null)
            {
                modId = owner.OwnerId;
                modName = owner.OwnerName;
                return true;
            }

            // Some portrait mods copy registered texture pixels into a new texture.
            // Only an unambiguous exact mip-zero content match establishes ownership.
            string dimensionKey = DimensionKey(texture);
            if (dimensionKey == null) return false;
            EnsureSignatureIndex(mods, dimensionKey, texture.width, texture.height);
            string signature = GetTextureSignature(texture);
            SignatureOwner match;
            Dictionary<string, SignatureOwner> index;
            if (!signatureIndexes.TryGetValue(dimensionKey, out index) ||
                signature == null || !index.TryGetValue(signature, out match) || match.Ambiguous)
                return false;
            modId = match.OwnerId;
            modName = match.OwnerName;
            return true;
        }

        private static bool CanOwnImages(LoadedMod mod)
        {
            return mod != null && mod.IsEnabled && mod.Manifest != null
                && !string.IsNullOrWhiteSpace(mod.Manifest.ID);
        }

        private static bool AddOwner(LoadedMod mod, SignatureOwner owner)
        {
            string id = mod.Manifest.ID;
            if (owner.OwnerId != null && !string.Equals(owner.OwnerId, id, StringComparison.Ordinal)) return false;
            if (owner.OwnerId == null || (owner.OwnerName == owner.OwnerId && !string.IsNullOrWhiteSpace(mod.Manifest.Name)))
                owner.OwnerName = string.IsNullOrWhiteSpace(mod.Manifest.Name) ? id : mod.Manifest.Name;
            owner.OwnerId = id;
            return true;
        }

        private static bool ContainsSprite(Dictionary<string, Sprite> sprites, Sprite sprite)
        {
            if (sprites == null) return false;
            foreach (Sprite candidate in sprites.Values)
                if (candidate == sprite) return true;
            return false;
        }

        private static bool ContainsTexture(Dictionary<string, Texture2D> textures, Texture2D texture)
        {
            if (textures == null) return false;
            foreach (Texture2D candidate in textures.Values)
                if (candidate == texture) return true;
            return false;
        }

        private static bool ContainsSpriteTexture(Dictionary<string, Sprite> sprites, Texture2D texture)
        {
            if (sprites == null) return false;
            foreach (Sprite candidate in sprites.Values)
                if (candidate != null && candidate.texture == texture) return true;
            return false;
        }

        private void EnsureSignatureIndex(List<LoadedMod> mods, string dimensionKey, int width, int height)
        {
            List<OwnerSnapshot> current = CaptureOwnerSnapshot(mods);
            if (signatureSnapshot == null || !SnapshotMatches(signatureSnapshot, current))
            {
                signatureSnapshot = current;
                signatureIndexes.Clear();
            }
            if (signatureIndexes.ContainsKey(dimensionKey)) return;

            var index = new Dictionary<string, SignatureOwner>(StringComparer.Ordinal);
            foreach (OwnerSnapshot owner in current)
            {
                foreach (Texture2D texture in owner.Textures)
                {
                    try
                    {
                        if (texture.width != width || texture.height != height) continue;
                    }
                    catch (UnityException)
                    {
                        continue;
                    }
                    string signature = GetTextureSignature(texture);
                    if (signature == null) continue;

                    SignatureOwner match;
                    if (!index.TryGetValue(signature, out match))
                    {
                        match = new SignatureOwner();
                        match.OwnerId = owner.ModId;
                        match.OwnerName = owner.ModName;
                        index.Add(signature, match);
                    }
                    else if (!string.Equals(match.OwnerId, owner.ModId, StringComparison.Ordinal))
                    {
                        match.Ambiguous = true;
                    }
                    else if (match.OwnerName == match.OwnerId && owner.ModName != owner.ModId)
                    {
                        match.OwnerName = owner.ModName;
                    }
                }
            }

            signatureIndexes[dimensionKey] = index;
        }

        private static string DimensionKey(Texture2D texture)
        {
            try
            {
                if (texture == null || texture.width <= 0 || texture.height <= 0) return null;
                return texture.width.ToString(CultureInfo.InvariantCulture) + ":" +
                    texture.height.ToString(CultureInfo.InvariantCulture);
            }
            catch (UnityException)
            {
                return null;
            }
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
                    owner = new OwnerSnapshot(id,
                        string.IsNullOrWhiteSpace(mod.Manifest.Name) ? id : mod.Manifest.Name);
                    byId.Add(id, owner);
                }
                else if (owner.ModName == id && !string.IsNullOrWhiteSpace(mod.Manifest.Name))
                {
                    owner.ModName = mod.Manifest.Name;
                }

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
            if (texture == null) return;
            if (owner.TextureSet.Add(texture)) owner.Textures.Add(texture);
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
                    !old.TextureSet.SetEquals(owner.TextureSet)) return false;
            }
            return true;
        }

        private string GetTextureSignature(Texture2D texture)
        {
            if (texture == null) return null;
            TextureSignature cached;
            if (textureSignatures.TryGetValue(texture, out cached)) return cached.Value;
            try
            {
                Color32[] pixels = texture.GetPixels32(); // Unity returns mip zero.
                if (texture.width <= 0 || texture.height <= 0 ||
                    pixels == null || (long)pixels.Length != (long)texture.width * texture.height)
                    return null;

                byte[] bytes = new byte[checked(pixels.Length * 4)];
                for (int i = 0; i < pixels.Length; i++)
                {
                    int offset = i * 4;
                    bytes[offset] = pixels[i].r;
                    bytes[offset + 1] = pixels[i].g;
                    bytes[offset + 2] = pixels[i].b;
                    bytes[offset + 3] = pixels[i].a;
                }
                string value;
                using (SHA256 hash = SHA256.Create())
                    value = texture.width.ToString(CultureInfo.InvariantCulture) + "x" +
                        texture.height.ToString(CultureInfo.InvariantCulture) + ":" +
                        Convert.ToBase64String(hash.ComputeHash(bytes));
                textureSignatures.Add(texture, new TextureSignature(value));
                return value;
            }
            catch (UnityException)
            {
                textureSignatures.Add(texture, new TextureSignature(null));
                return null;
            }
            catch (InvalidOperationException)
            {
                textureSignatures.Add(texture, new TextureSignature(null));
                return null;
            }
            catch (OverflowException)
            {
                textureSignatures.Add(texture, new TextureSignature(null));
                return null;
            }
        }

        private sealed class SignatureOwner
        {
            public string OwnerId;
            public string OwnerName;
            public bool Ambiguous;
        }

        private sealed class OwnerSnapshot
        {
            public readonly string ModId;
            public string ModName;
            public readonly List<Texture2D> Textures = new List<Texture2D>();
            public readonly HashSet<Texture2D> TextureSet = new HashSet<Texture2D>();

            public OwnerSnapshot(string modId, string modName)
            {
                ModId = modId;
                ModName = modName;
            }
        }

        private sealed class TextureSignature
        {
            public readonly string Value;
            public TextureSignature(string value) { Value = value; }
        }

        public string Get(Sprite sprite)
        {
            string key;
            if (cache.TryGetValue(sprite, out key)) return key;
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
            key = "image:" + Fingerprint(sprite);
            return Remember(sprite, key);
        }

        private string Remember(Sprite sprite, string key)
        {
            cache[sprite] = key;
            return key;
        }

        public void Clear()
        {
            cache.Clear();
            textureSignatures = new ConditionalWeakTable<Texture2D, TextureSignature>();
            signatureSnapshot = null;
            signatureIndexes.Clear();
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
                if (uvs.Length == 0) throw new InvalidOperationException("立绘缺少可识别的纹理区域。");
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
                Color32[] pixels = readable.GetPixels32();
                byte[] bytes = new byte[pixels.Length * 4];
                for (int i = 0; i < pixels.Length; i++)
                {
                    bytes[i * 4] = pixels[i].r;
                    bytes[i * 4 + 1] = pixels[i].g;
                    bytes[i * 4 + 2] = pixels[i].b;
                    bytes[i * 4 + 3] = pixels[i].a;
                }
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
