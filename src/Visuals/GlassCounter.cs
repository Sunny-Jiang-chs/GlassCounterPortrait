using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Converts only the guest's small front counter into pixel glass.
    /// The game has no counter-appearance registration API. This deliberately
    /// touches only the known scene renderers, not inventory, colliders or materials.
    /// </summary>
    internal sealed class GlassCounter : IDisposable
    {
        private const int ArtWidth = 960;
        private const int ArtHeight = 540;
        private readonly Action<string> warn;
        private readonly List<Replacement> replacements = new List<Replacement>();
        private readonly HashSet<string> attempted = new HashSet<string>();
        private readonly HashSet<string> missingWarnings = new HashSet<string>();
        private int sceneHandle = -1;
        private bool disposed;

        public GlassCounter(Action<string> warn = null)
        {
            this.warn = warn;
        }

        /// <summary>Call on the Unity main thread after the store scene is ready.</summary>
        public void Apply()
        {
            if (disposed || StoreUIManager.Instance == null)
                return;

            Scene scene = StoreUIManager.Instance.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
                return;

            if (scene.handle != sceneHandle)
            {
                ReleaseReplacements();
                attempted.Clear();
                missingWarnings.Clear();
                sceneHandle = scene.handle;
            }

            // A completed scene needs no searches or GPU work on later calls.
            if (attempted.Count == 1)
                return;

            var renderers = new List<SpriteRenderer>();
            foreach (GameObject root in scene.GetRootGameObjects())
                renderers.AddRange(root.GetComponentsInChildren<SpriteRenderer>(true));

            ApplySurface(renderers, "front_counter", "front_counter");
        }

        private void ApplySurface(List<SpriteRenderer> renderers, string objectName,
            string spriteName)
        {
            if (attempted.Contains(objectName))
                return;

            SpriteRenderer target = null;
            int candidates = 0;
            foreach (SpriteRenderer renderer in renderers)
            {
                if (renderer != null && renderer.gameObject.name == objectName)
                {
                    target = renderer;
                    candidates++;
                }
            }

            if (candidates == 0)
            {
                // A lifecycle callback can precede scene initialization. Permit a
                // later Apply without logging the same missing surface repeatedly.
                if (missingWarnings.Add(objectName))
                    Warn("尚未找到柜台图层 " + objectName + "，本次保留原显示。");
                return;
            }

            attempted.Add(objectName);
            if (candidates != 1 || target.sprite == null || target.sprite.name != spriteName)
            {
                Warn("柜台图层 " + objectName + " 的结构或贴图已变化，保留当前显示。");
                return;
            }

            Sprite source = target.sprite;
            if (source.rect.width != ArtWidth || source.rect.height != ArtHeight || source.packed)
            {
                Warn("柜台贴图 " + spriteName + " 与已核对的 960×540 原版布局不同，保留当前显示。");
                return;
            }

            Texture2D generatedTexture = null;
            Sprite generatedSprite = null;
            try
            {
                generatedTexture = CreateGlassTexture(source);
                Vector2 pivot = new Vector2(source.pivot.x / source.rect.width,
                    source.pivot.y / source.rect.height);
                generatedSprite = Sprite.Create(generatedTexture,
                    new Rect(0, 0, ArtWidth, ArtHeight), pivot,
                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect, source.border, false);
                generatedSprite.name = "glass_counter_portrait." + spriteName;
                generatedSprite.hideFlags = HideFlags.DontSave;

                var replacement = new Replacement(target, source, target.color,
                    generatedSprite, generatedTexture);
                target.sprite = generatedSprite;
                // Keep renderer tint, sorting, transform, material and all scene
                // interactions unchanged. Opacity lives only in our new texture.
                replacements.Add(replacement);
            }
            catch (Exception ex)
            {
                if (target != null && target.sprite == generatedSprite)
                    target.sprite = source;
                if (generatedSprite != null)
                    Object.Destroy(generatedSprite);
                if (generatedTexture != null)
                    Object.Destroy(generatedTexture);
                Warn("玻璃柜台 " + spriteName + " 未能生成，已保留原显示：" + ex.Message);
            }
        }

        private static Texture2D CreateGlassTexture(Sprite source)
        {
            Rect textureRect = source.textureRect;
            if (textureRect.width != ArtWidth || textureRect.height != ArtHeight ||
                source.textureRectOffset != Vector2.zero)
                throw new InvalidOperationException("不支持已裁边的柜台贴图。");

            // The shipped textures need not be CPU-readable. Make a private GPU
            // copy, then read back only this sprite's rectangle; never alter the
            // source texture or shared renderer material.
            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D result = null;
            try
            {
                Texture2D sourceTexture = source.texture;
                temporary = RenderTexture.GetTemporary(sourceTexture.width,
                    sourceTexture.height, 0, RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.Default);
                temporary.filterMode = FilterMode.Point;
                Graphics.Blit(sourceTexture, temporary);
                RenderTexture.active = temporary;
                result = new Texture2D(ArtWidth, ArtHeight, TextureFormat.RGBA32, false);
                result.name = "glass_counter_portrait.runtime_glass";
                result.hideFlags = HideFlags.DontSave;
                result.filterMode = FilterMode.Point;
                result.wrapMode = TextureWrapMode.Clamp;
                result.ReadPixels(textureRect, 0, 0, false);

                Color32[] original = result.GetPixels32();
                Color32[] pixels = (Color32[])original.Clone();
                for (int y = 0; y < ArtHeight; y++)
                {
                    // Unity pixels start at the bottom; the art coordinates below
                    // are measured from the top of the verified source image.
                    int artY = ArtHeight - 1 - y;
                    for (int x = 0; x < ArtWidth; x++)
                    {
                        int index = y * ArtWidth + x;
                        Color32 pixel = original[index];
                        if (pixel.a == 0)
                            continue;

                        // Muted green glass, with a separate cut edge and lower
                        // thickness band. Geometry comes from the original alpha,
                        // so the counter keeps its exact footprint and occlusion.
                        Color32 converted = new Color32(91, 119, 113, 36);
                        bool top = IsBoundary(original, x, y + 1);
                        bool bottom = IsBoundary(original, x, y - 1);
                        bool side = IsBoundary(original, x - 1, y) ||
                            IsBoundary(original, x + 1, y);
                        if (top)
                        {
                            converted = new Color32(159, 172, 153, 196);
                        }
                        else if (bottom)
                        {
                            converted = new Color32(67, 85, 80, 174);
                        }
                        else if (IsBoundary(original, x, y - 4))
                        {
                            // Four native pixels of laminated edge, visible even
                            // against a dark floor without hiding the customer.
                            converted = !IsBoundary(original, x, y - 3)
                                ? new Color32(146, 165, 150, 136)
                                : new Color32(100, 132, 122, 110);
                        }
                        else if (side || IsBoundary(original, x, y + 2))
                        {
                            converted = new Color32(116, 143, 131, 136);
                        }
                        else
                        {
                            int diagonal = x + artY * 2;
                            if (Math.Abs(diagonal - 836) <= 5 ||
                                Math.Abs(diagonal - 1030) <= 2)
                            {
                                converted = new Color32(174, 185, 169, 64);
                            }
                        }
                        converted.a = (byte)((pixel.a * converted.a + 127) / 255);
                        pixels[index] = converted;
                    }
                }
                result.SetPixels32(pixels);
                result.Apply(false, true);
                return result;
            }
            catch
            {
                if (result != null)
                    Object.Destroy(result);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary != null)
                    RenderTexture.ReleaseTemporary(temporary);
            }
        }

        private static bool IsBoundary(Color32[] pixels, int x, int y)
        {
            return x < 0 || x >= ArtWidth || y < 0 || y >= ArtHeight ||
                pixels[y * ArtWidth + x].a < 16;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            ReleaseReplacements();
            attempted.Clear();
            missingWarnings.Clear();
        }

        private void ReleaseReplacements()
        {
            foreach (Replacement replacement in replacements)
            {
                SpriteRenderer renderer = replacement.Renderer;
                if (renderer != null && renderer.sprite == replacement.GlassSprite)
                {
                    renderer.sprite = replacement.OriginalSprite;
                    // The module never retints a renderer. Restore the captured
                    // color only while it still equals the value we left there.
                    if (renderer.color.Equals(replacement.AppliedColor))
                        renderer.color = replacement.OriginalColor;
                }
                if (replacement.GlassSprite != null)
                    Object.Destroy(replacement.GlassSprite);
                if (replacement.Texture != null)
                    Object.Destroy(replacement.Texture);
            }
            replacements.Clear();
        }

        private void Warn(string message)
        {
            warn?.Invoke(message);
        }

        private sealed class Replacement
        {
            public readonly SpriteRenderer Renderer;
            public readonly Sprite OriginalSprite;
            public readonly Color OriginalColor;
            public readonly Color AppliedColor;
            public readonly Sprite GlassSprite;
            public readonly Texture2D Texture;

            public Replacement(SpriteRenderer renderer, Sprite originalSprite,
                Color originalColor, Sprite glassSprite, Texture2D texture)
            {
                Renderer = renderer;
                OriginalSprite = originalSprite;
                OriginalColor = originalColor;
                AppliedColor = originalColor;
                GlassSprite = glassSprite;
                Texture = texture;
            }
        }
    }
}
