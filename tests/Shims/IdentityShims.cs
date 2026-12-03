using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public sealed class ModManifest
{
    public string ID;
    public string Name;
}

public sealed class LoadedMod
{
    public ModManifest Manifest;
    public bool IsEnabled = true;
    public Dictionary<string, UnityEngine.Texture2D> Textures = new Dictionary<string, UnityEngine.Texture2D>();
    public Dictionary<string, UnityEngine.Sprite> Sprites = new Dictionary<string, UnityEngine.Sprite>();
    public Dictionary<string, UnityEngine.Sprite> PaperSprites = new Dictionary<string, UnityEngine.Sprite>();
}

public static class ModLoader
{
    public static readonly List<LoadedMod> RegisteredMods = new List<LoadedMod>();
    public static int Reads;
    public static List<LoadedMod> Mods { get { Reads++; return new List<LoadedMod>(RegisteredMods); } }
}

public static class ModHelper
{
    public static readonly Dictionary<(string, string), byte[]> Files = new Dictionary<(string, string), byte[]>();
    public static readonly List<(string, string)> Reads = new List<(string, string)>();

    public static byte[] ReadModFileBytes(string modId, string relativePath)
    {
        Reads.Add((modId, relativePath));
        return Files.TryGetValue((modId, relativePath), out var content) ? content : null;
    }
}

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool Destroyed;
        private static bool IsNull(Object value) { return ReferenceEquals(value, null) || value.Destroyed; }
        public static bool operator ==(Object a, Object b) { return IsNull(a) && IsNull(b) || ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value) { value.Destroyed = true; }
    }

    public sealed class Sprite : Object
    {
        public Texture2D texture;
        public bool AllowFullRectReadback;
        public Rect textureRect => AllowFullRectReadback
            ? new Rect(0, 0, texture.width, texture.height)
            : throw new InvalidOperationException("Ownership must not inspect image pixels or geometry.");
        public Vector2[] uv { get { throw new NotSupportedException(); } }
        public Vector2[] vertices { get { throw new NotSupportedException(); } }
    }

    public sealed class Texture2D : Object
    {
        private static int nextPixelSeed;
        public int width, height;
        private readonly bool mipmapped;
        public Color32[] Pixels;
        public bool Unreadable;
        public bool isReadable { get { return !Unreadable; } }
        public uint updateCount;
        public bool ThrowSampleArgument, ThrowBlockArgument;
        public int PixelReads;
        public int SampleReads, WholeReads, LargestBlock;
        public long BlockPixels;
        public static int FrameReadPixels;
        public static void BeginFrame() { Time.frameCount++; Time.unscaledTime += 1f / 60f; FrameReadPixels = 0; }
        public Texture2D(int width = 16, int height = 16, TextureFormat format = TextureFormat.RGBA32,
            bool mipmap = false, bool linear = true)
        {
            this.width = width;
            this.height = height;
            mipmapped = mipmap;
            Pixels = new Color32[width * height];
            if (Pixels.Length > 0) Pixels[0].r = (byte)++nextPixelSeed;
        }
        public void ReadPixels(Rect rect, int x, int y, bool recalculate)
        {
            var current = RenderTexture.active;
            if (current?.Pixels == null || x != 0 || y != 0 || rect.x != 0 || rect.y != 0 ||
                rect.width != width || rect.height != height || current.Pixels.Length != Pixels.Length)
                throw new NotSupportedException();
            Array.Copy(current.Pixels, Pixels, Pixels.Length);
        }
        public byte[] GetRawTextureData()
        {
            WholeReads++;
            PixelReads++;
            if (Unreadable || Destroyed) throw new UnityException();
            if (mipmapped) throw new NotSupportedException("The portrait readback expects a single mip level.");
            return MemoryMarshal.AsBytes(Pixels.AsSpan()).ToArray();
        }
        public Color GetPixel(int x, int y, int mip)
        {
            SampleReads++;
            FrameReadPixels++;
            if (ThrowSampleArgument) throw new ArgumentException("Texture is not readable.");
            if (Unreadable || Destroyed) throw new UnityException();
            return Pixels[y * width + x];
        }
        public Color[] GetPixels(int x, int y, int blockWidth, int blockHeight, int mip)
        {
            PixelReads++;
            int count = blockWidth * blockHeight;
            FrameReadPixels += count;
            BlockPixels += count;
            LargestBlock = Math.Max(LargestBlock, count);
            if (ThrowBlockArgument) throw new ArgumentException("Texture is not readable.");
            if (Unreadable || Destroyed) throw new UnityException();
            var result = new Color[count];
            for (int row = 0; row < blockHeight; row++)
                for (int col = 0; col < blockWidth; col++)
                    result[row * blockWidth + col] = Pixels[(y + row) * width + x + col];
            return result;
        }
    }

    public sealed class RenderTexture : Object
    {
        public static RenderTexture active;
        public Color32[] Pixels;
        public FilterMode filterMode;
        public static RenderTexture GetTemporary(int width, int height, int depth, RenderTextureFormat format,
            RenderTextureReadWrite readWrite) => new RenderTexture { Pixels = new Color32[width * height] };
        public static void ReleaseTemporary(RenderTexture value) { value.Pixels = null; }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height)
        { this.x = x; this.y = y; this.width = width; this.height = height; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public static implicit operator Color(Color32 value)
        { return new Color { r = value.r / 255f, g = value.g / 255f, b = value.b / 255f, a = value.a / 255f }; }
        public static implicit operator Color32(Color value)
        { return new Color32 { r = Byte(value.r), g = Byte(value.g), b = Byte(value.b), a = Byte(value.a) }; }
        private static byte Byte(float value) { return (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255f); }
    }
    public struct Color { public float r, g, b, a; }
    public static class Time { public static int frameCount; public static float unscaledTime; }
    public enum TextureFormat { RGBA32 }
    public enum RenderTextureFormat { ARGB32 }
    public enum RenderTextureReadWrite { Linear }
    public enum FilterMode { Point }
    public sealed class UnityException : Exception { }
    public static class Graphics
    {
        public static int BlitCount;
        public static void Blit(Texture2D source, RenderTexture target, Vector2 scale, Vector2 offset)
        {
            if (scale.x != 1 || scale.y != 1 || offset.x != 0 || offset.y != 0 ||
                source.Pixels.Length != target.Pixels.Length) throw new NotSupportedException();
            Array.Copy(source.Pixels, target.Pixels, source.Pixels.Length);
            BlitCount++;
        }
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
        public static int Clamp(int value, int min, int max) { return Math.Clamp(value, min, max); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}
