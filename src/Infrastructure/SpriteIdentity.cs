using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    internal sealed class SpriteIdentity
    {
        private readonly Dictionary<Sprite, string> cache = new Dictionary<Sprite, string>();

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

        public void Clear() { cache.Clear(); }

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
