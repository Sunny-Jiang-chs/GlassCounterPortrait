using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Measures the visible main silhouette in sprite-local coordinates, before
    /// renderer flips or transforms. Transparent canvas margins, atlas neighbors
    /// and small detached marks must not decide a portrait's resting height.
    /// </summary>
    internal sealed class PortraitContentBounds
    {
        private const int ReadbackLimit = 1024;
        private const int AnalysisLimit = 512;
        private const byte SolidAlpha = 64;
        private readonly Dictionary<Sprite, Measurement> cache = new Dictionary<Sprite, Measurement>();

        public bool TryGet(Sprite sprite, out Bounds bounds)
        {
            bounds = default(Bounds);
            if (sprite == null) return false;
            Measurement remembered;
            if (cache.TryGetValue(sprite, out remembered))
            {
                bounds = remembered.Bounds;
                return remembered.Success;
            }

            bool success = false;
            try
            {
                bounds = sprite.bounds;
                Bounds measured;
                if (TryRead(sprite, out measured))
                {
                    bounds = measured;
                    success = true;
                }
            }
            catch (Exception)
            {
                // An unreadable/custom/replaced asset must not disable portrait
                // editing. The caller can choose a conservative canvas fallback.
            }
            cache[sprite] = new Measurement(success, bounds);
            return success;
        }

        public void Clear() { cache.Clear(); }

        private static bool TryRead(Sprite sprite, out Bounds content)
        {
            content = sprite.bounds;
            Bounds canvas = sprite.bounds;
            Texture2D sourceTexture = sprite.texture;
            Vector2[] vertices = sprite.vertices;
            Vector2[] uv = sprite.uv;
            ushort[] triangles = sprite.triangles;
            if (sourceTexture == null || !ValidCanvas(canvas) || vertices == null || uv == null ||
                triangles == null || vertices.Length < 3 || vertices.Length != uv.Length ||
                triangles.Length < 3 || triangles.Length % 3 != 0 ||
                !Finite(sprite.pixelsPerUnit) || sprite.pixelsPerUnit <= 0f)
                return false;

            float minU = 1f, minV = 1f, maxU = 0f, maxV = 0f;
            for (int i = 0; i < uv.Length; i++)
            {
                if (!Finite(uv[i].x) || !Finite(uv[i].y) || !Finite(vertices[i].x) || !Finite(vertices[i].y) ||
                    uv[i].x < 0f || uv[i].x > 1f || uv[i].y < 0f || uv[i].y > 1f)
                    return false;
                minU = Math.Min(minU, uv[i].x); minV = Math.Min(minV, uv[i].y);
                maxU = Math.Max(maxU, uv[i].x); maxV = Math.Max(maxV, uv[i].y);
            }
            if (maxU <= minU || maxV <= minV) return false;
            for (int i = 0; i < triangles.Length; i++)
                if (triangles[i] >= vertices.Length) return false;

            // Use the UV envelope rather than textureRect, which throws for a
            // tight-packed sprite and cannot describe a rotated atlas mapping.
            int left = Math.Max(0, (int)Math.Floor(minU * sourceTexture.width));
            int bottom = Math.Max(0, (int)Math.Floor(minV * sourceTexture.height));
            int right = Math.Min(sourceTexture.width, (int)Math.Ceiling(maxU * sourceTexture.width));
            int top = Math.Min(sourceTexture.height, (int)Math.Ceiling(maxV * sourceTexture.height));
            if (right <= left || top <= bottom) return false;
            var uvRect = new Rect((float)left / sourceTexture.width, (float)bottom / sourceTexture.height,
                (float)(right - left) / sourceTexture.width, (float)(top - bottom) / sourceTexture.height);
            int readWidth, readHeight, analysisWidth, analysisHeight;
            LimitedSize(right - left, top - bottom, ReadbackLimit, out readWidth, out readHeight);
            LimitedSize(canvas.size.x * sprite.pixelsPerUnit, canvas.size.y * sprite.pixelsPerUnit,
                AnalysisLimit, out analysisWidth, out analysisHeight);

            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = null;
            Texture2D readable = null;
            try
            {
                // ETC1 split-alpha sprites put alpha in the red channel of a
                // parallel atlas. Other formats use the normal alpha channel.
                Texture2D split = sprite.associatedAlphaSplitTexture;
                bool splitAlpha = split != null;
                if (splitAlpha && (split.width != sourceTexture.width || split.height != sourceTexture.height))
                    return false;
                temporary = RenderTexture.GetTemporary(readWidth, readHeight, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                temporary.filterMode = FilterMode.Point;
                Graphics.Blit(splitAlpha ? split : sourceTexture, temporary,
                    new Vector2(uvRect.width, uvRect.height), new Vector2(uvRect.x, uvRect.y));
                RenderTexture.active = temporary;
                readable = new Texture2D(readWidth, readHeight, TextureFormat.RGBA32, false, true);
                readable.hideFlags = HideFlags.DontSave;
                readable.ReadPixels(new Rect(0, 0, readWidth, readHeight), 0, 0, false);
                Color32[] pixels = readable.GetPixels32();
                byte[] alpha = Rasterize(pixels, readWidth, readHeight, uvRect,
                    vertices, uv, triangles, canvas, analysisWidth, analysisHeight, splitAlpha);
                return TryMeasure(alpha, analysisWidth, analysisHeight, canvas, out content);
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
                if (readable != null) Object.Destroy(readable);
            }
        }

        private static void LimitedSize(float width, float height, int limit, out int x, out int y)
        {
            float divisor = Math.Max(1f, Math.Max(width, height) / limit);
            x = Math.Max(1, Math.Min(limit, (int)Math.Ceiling(width / divisor)));
            y = Math.Max(1, Math.Min(limit, (int)Math.Ceiling(height / divisor)));
        }

        /// <summary>Rasterize only this sprite's triangles, using their actual UV mapping.</summary>
        internal static byte[] Rasterize(Color32[] pixels, int readWidth, int readHeight, Rect uvRect,
            Vector2[] vertices, Vector2[] uv, ushort[] triangles, Bounds canvas,
            int width, int height, bool splitAlpha)
        {
            var result = new byte[width * height];
            Vector3 low = canvas.min;
            Vector3 size = canvas.size;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Vector2 va = vertices[a], vb = vertices[b], vc = vertices[c];
                double denominator = (vb.y - vc.y) * (double)(va.x - vc.x) +
                    (vc.x - vb.x) * (double)(va.y - vc.y);
                if (Math.Abs(denominator) < 1e-12) continue;
                int x0 = Clamp((int)Math.Floor((Math.Min(va.x, Math.Min(vb.x, vc.x)) - low.x) / size.x * width), 0, width - 1);
                int x1 = Clamp((int)Math.Ceiling((Math.Max(va.x, Math.Max(vb.x, vc.x)) - low.x) / size.x * width), 0, width);
                int y0 = Clamp((int)Math.Floor((Math.Min(va.y, Math.Min(vb.y, vc.y)) - low.y) / size.y * height), 0, height - 1);
                int y1 = Clamp((int)Math.Ceiling((Math.Max(va.y, Math.Max(vb.y, vc.y)) - low.y) / size.y * height), 0, height);
                for (int y = y0; y < y1; y++)
                {
                    double localY = low.y + (y + .5) / height * size.y;
                    for (int x = x0; x < x1; x++)
                    {
                        double localX = low.x + (x + .5) / width * size.x;
                        double wa = ((vb.y - vc.y) * (localX - vc.x) + (vc.x - vb.x) * (localY - vc.y)) / denominator;
                        double wb = ((vc.y - va.y) * (localX - vc.x) + (va.x - vc.x) * (localY - vc.y)) / denominator;
                        double wc = 1.0 - wa - wb;
                        if (wa < -1e-6 || wb < -1e-6 || wc < -1e-6) continue;
                        double u = uv[a].x * wa + uv[b].x * wb + uv[c].x * wc;
                        double v = uv[a].y * wa + uv[b].y * wb + uv[c].y * wc;
                        int tx = Clamp((int)Math.Floor((u - uvRect.x) / uvRect.width * readWidth), 0, readWidth - 1);
                        int ty = Clamp((int)Math.Floor((v - uvRect.y) / uvRect.height * readHeight), 0, readHeight - 1);
                        Color32 pixel = pixels[ty * readWidth + tx];
                        byte value = splitAlpha ? pixel.r : pixel.a;
                        int index = y * width + x;
                        if (value > result[index]) result[index] = value;
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// Pure alpha measurement. Take the largest connected silhouette, then
        /// require a few sustained occupied rows so an isolated watermark or a
        /// narrow attached hair/decoration tail cannot decide the resting edge.
        /// </summary>
        internal static bool TryMeasure(byte[] alpha, int width, int height, Bounds canvas, out Bounds content)
        {
            content = canvas;
            if (alpha == null || width < 1 || height < 1 || width > AnalysisLimit || height > AnalysisLimit ||
                alpha.Length != width * height || !ValidCanvas(canvas)) return false;
            var labels = new int[alpha.Length];
            var queue = new int[alpha.Length];
            int component = 0, largest = 0, largestCount = 0;
            for (int start = 0; start < alpha.Length; start++)
            {
                if (alpha[start] < SolidAlpha || labels[start] != 0) continue;
                component++;
                int head = 0, tail = 1;
                queue[0] = start;
                labels[start] = component;
                while (head < tail)
                {
                    int index = queue[head++], x = index % width, y = index / width;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= height) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx;
                            if (nx < 0 || nx >= width || (dx == 0 && dy == 0)) continue;
                            int next = ny * width + nx;
                            if (labels[next] != 0 || alpha[next] < SolidAlpha) continue;
                            labels[next] = component;
                            queue[tail++] = next;
                        }
                    }
                }
                if (tail > largestCount) { largest = component; largestCount = tail; }
            }
            // A handful of opaque dust pixels in an otherwise empty canvas is
            // not enough evidence to reposition a portrait.
            if (largestCount < Math.Max(4, alpha.Length / 10000)) return false;
            var rows = new int[height];
            int rowPeak = 0, rawBottom = height, rawTop = -1;
            for (int index = 0; index < labels.Length; index++)
            {
                if (labels[index] != largest) continue;
                int y = index / width;
                rows[y]++;
                rowPeak = Math.Max(rowPeak, rows[y]);
                rawBottom = Math.Min(rawBottom, y); rawTop = Math.Max(rawTop, y);
            }
            // Prefer hiding a narrow toe below the counter over anchoring a
            // cropped torso to a long thin hair/decoration tail below its cut.
            int rowMinimum = Math.Max(rowPeak >= 8 ? 2 : 1, (int)Math.Ceiling(rowPeak * .10));
            int sustained = rawTop - rawBottom + 1 >= 12 ? 3 : 1;
            int lower = -1, upper = -1;
            for (int y = rawBottom; y <= rawTop - sustained + 1; y++)
            {
                bool occupied = true;
                for (int next = 0; next < sustained; next++)
                    if (rows[y + next] < rowMinimum) { occupied = false; break; }
                if (!occupied) continue;
                if (lower < 0) lower = y;
                upper = y + sustained - 1;
            }
            if (lower < 0 || upper < lower) return false;
            int left = width, right = -1;
            for (int y = lower; y <= upper; y++)
                for (int x = 0; x < width; x++)
                    if (labels[y * width + x] == largest) { left = Math.Min(left, x); right = Math.Max(right, x); }
            if (right < left) return false;
            Vector3 min = canvas.min;
            Vector3 size = canvas.size;
            float minX = min.x + (float)left / width * size.x;
            float maxX = min.x + (float)(right + 1) / width * size.x;
            float minY = min.y + (float)lower / height * size.y;
            float maxY = min.y + (float)(upper + 1) / height * size.y;
            content = new Bounds(new Vector3((minX + maxX) * .5f, (minY + maxY) * .5f, canvas.center.z),
                new Vector3(maxX - minX, maxY - minY, canvas.size.z));
            return true;
        }

        private static bool ValidCanvas(Bounds bounds)
        {
            return Finite(bounds.center.x) && Finite(bounds.center.y) &&
                Finite(bounds.size.x) && Finite(bounds.size.y) && bounds.size.x > 0f && bounds.size.y > 0f;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }

        private sealed class Measurement
        {
            public readonly bool Success;
            public readonly Bounds Bounds;
            public Measurement(bool success, Bounds bounds) { Success = success; Bounds = bounds; }
        }
    }
}
