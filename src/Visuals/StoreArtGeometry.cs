using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Recognizes the native store geometry independently of an artwork name.
    /// A skin may replace or repaint the sprite while retaining the opening and
    /// opaque desk. Only read shared assets; own and release every readback.
    /// </summary>
    public sealed class StoreArtGeometry
    {
        private const int Width = 960, Height = 540;
        private readonly Dictionary<Sprite, Measurement> cache = new Dictionary<Sprite, Measurement>();

        public static bool MatchesCanvas(SpriteRenderer target)
        {
            if (target == null || target.sprite == null || target.flipX || target.flipY ||
                target.drawMode != SpriteDrawMode.Simple) return false;
            Sprite sprite = target.sprite;
            Bounds bounds = sprite.bounds;
            return !sprite.packed && sprite.rect.width == Width && sprite.rect.height == Height &&
                Mathf.Approximately(sprite.pixelsPerUnit, 100f) &&
                sprite.pivot == new Vector2(Width * .5f, Height * .5f) &&
                Mathf.Approximately(bounds.size.x, Width / 100f) &&
                Mathf.Approximately(bounds.size.y, Height / 100f) &&
                Mathf.Approximately(bounds.center.x, 0f) && Mathf.Approximately(bounds.center.y, 0f);
        }

        public bool HasWallOpening(SpriteRenderer target)
        {
            return MatchesCanvas(target) && Measure(target.sprite).Wall;
        }

        public bool HasDeskEdge(SpriteRenderer target)
        {
            return MatchesCanvas(target) && Measure(target.sprite).Desk;
        }

        /// <summary>
        /// Describes the current canvas gate and an already cached desk measurement.
        /// Call after HasDeskEdge; this method never measures or reads the GPU.
        /// </summary>
        public string DescribeDesk(SpriteRenderer target)
        {
            if (target == null) return "MatchesCanvas: renderer is null";
            Sprite sprite = target.sprite;
            if (sprite == null) return "MatchesCanvas: sprite is null";
            if (!MatchesCanvas(target))
            {
                Bounds bounds = sprite.bounds;
                return "MatchesCanvas: rejected; flipX=" + target.flipX + ", flipY=" + target.flipY +
                    ", drawMode=" + target.drawMode + ", packed=" + sprite.packed +
                    ", rect=" + sprite.rect.width + "x" + sprite.rect.height +
                    ", ppu=" + sprite.pixelsPerUnit + ", pivot=" + sprite.pivot.x + "," + sprite.pivot.y +
                    ", bounds.size=" + bounds.size.x + "," + bounds.size.y +
                    ", bounds.center=" + bounds.center.x + "," + bounds.center.y;
            }
            Texture2D source = sprite.texture;
            Texture2D split = sprite.associatedAlphaSplitTexture;
            if (source == null) return "readback: source texture is null; measurement stopped before mesh";
            Measurement remembered;
            if (!cache.TryGetValue(sprite, out remembered) || remembered.Texture != source ||
                remembered.Alpha != split || remembered.Version != source.updateCount ||
                remembered.AlphaVersion != (split == null ? 0u : split.updateCount))
                return "Measure: no current cached result; diagnostic performed no readback";
            return "MatchesCanvas: accepted; " + remembered.DeskDiagnostic;
        }

        public void Clear() { cache.Clear(); }

        private Measurement Measure(Sprite sprite)
        {
            Texture2D source = sprite.texture;
            Texture2D split = sprite.associatedAlphaSplitTexture;
            if (source == null) return new Measurement();
            uint version = source.updateCount;
            uint alphaVersion = split == null ? 0u : split.updateCount;
            Measurement remembered;
            if (cache.TryGetValue(sprite, out remembered) && remembered.Texture == source &&
                remembered.Alpha == split && remembered.Version == version &&
                remembered.AlphaVersion == alphaVersion)
                return remembered;

            var result = new Measurement { Texture = source, Alpha = split,
                Version = version, AlphaVersion = alphaVersion };
            string stage = "mesh";
            try
            {
                Color32[] pixels;
                if (!HasFullCanvasMesh(sprite))
                    result.DeskDiagnostic = "mesh: rejected; not a complete four-corner canvas mesh";
                else
                {
                    stage = "readback";
                    if (!TryRead(sprite, source, split, out pixels))
                        result.DeskDiagnostic = "readback: rejected textureRect/split dimensions or pixel count";
                    else
                    {
                        stage = "Inspect";
                        Inspect(pixels, split != null, out result.Wall, out result.Desk);
                        result.DeskDiagnostic = result.Desk ? "Inspect: desk accepted (cached)" :
                            DescribeDeskPixels(pixels, split != null);
                    }
                }
            }
            catch (Exception error)
            {
                // Unknown/custom assets decline this layout only. A new sprite
                // or texture content update is measured again automatically.
                result.DeskDiagnostic = "exception at " + stage + ": " + error.Message;
            }
            cache[sprite] = result;
            return result;
        }

        private static bool HasFullCanvasMesh(Sprite sprite)
        {
            Vector2[] vertices = sprite.vertices;
            ushort[] triangles = sprite.triangles;
            if (vertices == null || vertices.Length != 4 || triangles == null || triangles.Length != 6)
                return false;
            int[] corners = new int[4];
            int seen = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector2 v = vertices[i];
                if (!(Mathf.Abs(Mathf.Abs(v.x) - 4.8f) <= .0001f) ||
                    !(Mathf.Abs(Mathf.Abs(v.y) - 2.7f) <= .0001f)) return false;
                int corner = (v.x > 0f ? 1 : 0) | (v.y > 0f ? 2 : 0);
                corners[i] = 1 << corner;
                seen |= corners[i];
            }
            if (seen != 15) return false;
            int first = 0, second = 0;
            for (int i = 0; i < triangles.Length; i++)
            {
                if (triangles[i] >= 4) return false;
                if (i < 3) first |= corners[triangles[i]];
                else second |= corners[triangles[i]];
            }
            int shared = first & second;
            // Two triangles must cover all four corners and share a diagonal.
            return (first | second) == 15 && (shared == 9 || shared == 6) &&
                first != shared && second != shared;
        }

        private static bool TryRead(Sprite sprite, Texture2D source, Texture2D split, out Color32[] pixels)
        {
            pixels = null;
            Rect rect = sprite.textureRect;
            if (rect.width != Width || rect.height != Height || rect.x < 0f || rect.y < 0f ||
                rect.xMax > source.width || rect.yMax > source.height ||
                (split != null && (split.width != source.width || split.height != source.height)))
                return false;
            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D readable = null;
            try
            {
                temporary = RenderTexture.GetTemporary(Width, Height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                temporary.filterMode = FilterMode.Point;
                Graphics.Blit(split != null ? split : source, temporary,
                    new Vector2(rect.width / source.width, rect.height / source.height),
                    new Vector2(rect.x / source.width, rect.y / source.height));
                RenderTexture.active = temporary;
                readable = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true);
                readable.hideFlags = HideFlags.DontSave;
                readable.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                pixels = readable.GetPixels32();
                return pixels != null && pixels.Length == Width * Height;
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
                if (readable != null) Object.Destroy(readable);
            }
        }

        /// <summary>Pixels use Unity's bottom-up ordering; measurements use native top-origin rows.</summary>
        internal static void Inspect(Color32[] pixels, bool splitAlpha, out bool wall, out bool desk)
        {
            wall = desk = false;
            if (pixels == null || pixels.Length != Width * Height) return;
            wall = true;
            // The opening must be clear, bounded by both opaque jambs and its
            // bottom sill. An entirely transparent replacement is not a wall.
            for (int y = 0; y < 329 && wall; y++)
            {
                int row = (Height - 1 - y) * Width;
                if (Alpha(pixels[row + 323], splitAlpha) < 240 ||
                    Alpha(pixels[row + 639], splitAlpha) < 240) { wall = false; break; }
                for (int x = 324; x < 639; x++)
                    if (Alpha(pixels[row + x], splitAlpha) > 16) { wall = false; break; }
            }
            for (int x = 324; x < 639 && wall; x++)
                if (Alpha(pixels[(Height - 1 - 329) * Width + x], splitAlpha) < 240) wall = false;

            // The default cut edge lands at native row273. Require continuous
            // opaque cover from row270 through the window sill, across its width.
            // This tolerates recoloring while rejecting lowered/transparent desks.
            desk = true;
            for (int y = 270; y < 329 && desk; y++)
                for (int x = 324; x < 639; x++)
                    if (Alpha(pixels[(Height - 1 - y) * Width + x], splitAlpha) < 240)
                    { desk = false; break; }
        }

        private static byte Alpha(Color32 pixel, bool split) { return split ? pixel.r : pixel.a; }

        private static string DescribeDeskPixels(Color32[] pixels, bool split)
        {
            if (pixels == null || pixels.Length != Width * Height)
                return "Inspect: rejected pixel count";
            for (int y = 270; y < 329; y++)
                for (int x = 324; x < 639; x++)
                {
                    byte value = Alpha(pixels[(Height - 1 - y) * Width + x], split);
                    if (value < 240)
                        return "Inspect: desk alpha=" + value + " below 240 at x=" + x + ", top-y=" + y +
                            "; channel=" + (split ? "split.r" : "source.a");
                }
            return "Inspect: rejected; no failing desk pixel found";
        }

        private sealed class Measurement
        {
            public Texture2D Texture, Alpha;
            public uint Version, AlphaVersion;
            public bool Wall, Desk;
            public string DeskDiagnostic;
        }
    }
}
