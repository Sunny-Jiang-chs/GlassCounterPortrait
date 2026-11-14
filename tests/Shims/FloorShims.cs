using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.SceneManagement;

// API boundary shims only. FloorBackdrop itself is compiled from src/Visuals.
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public HideFlags hideFlags;
        public bool Destroyed;
        public static readonly List<Object> DestroyCalls = new List<Object>();
        public static Texture2D Instantiate(Texture2D value)
        {
            return new Texture2D(value.width, value.height)
                { filterMode = value.filterMode, wrapMode = value.wrapMode };
        }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null) || value.Destroyed) return;
            DestroyCalls.Add(value);
            value.Destroyed = true;
            if (value is GameObject go)
            {
                foreach (Component component in go.Components) component.Destroyed = true;
                foreach (Transform child in go.transform.Children.ToArray()) Destroy(child.gameObject);
            }
        }
        private static bool IsNull(Object value) => ReferenceEquals(value, null) || value.Destroyed;
        public static bool operator ==(Object a, Object b) => IsNull(a) && IsNull(b) || ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object value) => ReferenceEquals(this, value);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
    }
    public sealed class GameObject : Object
    {
        public int layer;
        public readonly Transform transform;
        public readonly Scene scene;
        public readonly List<Component> Components = new List<Component>();
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf && !Destroyed &&
            (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public GameObject(string name)
        {
            this.name = name;
            scene = Scene.Current;
            transform = new Transform { gameObject = this };
            Components.Add(transform);
            scene?.Objects.Add(this);
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            Components.Add(component);
            return component;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            var result = new List<T>();
            foreach (Component component in Components)
                if (component is T wanted && !wanted.Destroyed) result.Add(wanted);
            foreach (Transform child in transform.Children)
                if (!child.gameObject.Destroyed)
                    result.AddRange(child.gameObject.GetComponentsInChildren<T>(includeInactive));
            return result.ToArray();
        }
        public void SetActive(bool active) { activeSelf = active; }
    }
    public sealed class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> Children = new List<Transform>();
        public Vector3 localPosition;
        public Vector3 localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.identity;
        public void SetParent(Transform target, bool keepWorld)
        {
            parent?.Children.Remove(this);
            parent = target;
            parent?.Children.Add(this);
        }
    }
    public sealed class Texture2D : Object
    {
        public readonly int width, height;
        public FilterMode filterMode = FilterMode.Bilinear;
        public TextureWrapMode wrapMode = TextureWrapMode.Repeat;
        public Texture2D(int width, int height) { this.width = width; this.height = height; }
    }
    public sealed class Sprite : Object
    {
        public Texture2D texture;
        public Rect rect;
        public Vector2 pivot;
        public float pixelsPerUnit;
        public bool packed;
        public bool OpeningCompatible = true;
        public static bool ThrowOnCreate;
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 normalizedPivot,
            float ppu, uint extrude, SpriteMeshType mesh)
        {
            if (ThrowOnCreate) throw new InvalidOperationException("Injected Sprite.Create failure");
            return new Sprite { texture = texture, rect = rect, pixelsPerUnit = ppu,
                pivot = new Vector2(normalizedPivot.x * rect.width, normalizedPivot.y * rect.height) };
        }
    }
    public sealed class Shader : Object
    {
        public static bool Missing;
        public static Shader Find(string name) => Missing ? null : new Shader { name = name };
    }
    public sealed class Material : Object
    {
        public readonly Shader shader;
        public Material() { }
        public Material(Shader shader) { this.shader = shader; }
    }
    public sealed class SpriteRenderer : Component
    {
        private Sprite currentSprite;
        private Material currentMaterial;
        private Color currentColor = new Color(1, 1, 1, 1);
        public bool ForbidAppearanceReads;
        private void CheckAppearance()
        {
            if (ForbidAppearanceReads) throw new InvalidOperationException("Foreign artwork must not be read");
        }
        public Sprite sprite { get { CheckAppearance(); return currentSprite; } set { currentSprite = value; } }
        public Material sharedMaterial { get { CheckAppearance(); return currentMaterial; } set { currentMaterial = value; } }
        public Color color { get { CheckAppearance(); return currentColor; } set { currentColor = value; } }
        public bool enabled = true, flipX, flipY;
        public int sortingLayerID, sortingOrder;
        public SpriteDrawMode drawMode;
        public SpriteMaskInteraction maskInteraction;
    }
    public struct Vector2 : IEquatable<Vector2>
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public bool Equals(Vector2 other) => x == other.x && y == other.y;
        public override bool Equals(object value) => value is Vector2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(x, y);
        public static bool operator ==(Vector2 a, Vector2 b) => a.Equals(b);
        public static bool operator !=(Vector2 a, Vector2 b) => !a.Equals(b);
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => new Vector3(0, 0, 0);
        public static Vector3 one => new Vector3(1, 1, 1);
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion identity => new Quaternion { w = 1 };
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height)
            { this.x = x; this.y = y; this.width = width; this.height = height; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1, 1, 1, 1);
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static bool Approximately(float a, float b) => Math.Abs(a - b) < .0001f; }
    public enum FilterMode { Point, Bilinear }
    public enum TextureWrapMode { Clamp, Repeat }
    public enum HideFlags { None, DontSave }
    public enum SpriteMeshType { FullRect }
    public enum SpriteDrawMode { Simple, Sliced }
    public enum SpriteMaskInteraction { None }
}
namespace UnityEngine.SceneManagement
{
    public sealed class Scene
    {
        public static Scene Current;
        public int handle;
        public bool isLoaded = true;
        public bool Valid = true;
        public int RootQueries;
        public readonly List<UnityEngine.GameObject> Objects = new List<UnityEngine.GameObject>();
        public bool IsValid() => Valid;
        public UnityEngine.GameObject[] GetRootGameObjects()
        {
            RootQueries++;
            return Objects.Where(go => !go.Destroyed && go.transform.parent == null).ToArray();
        }
    }
}
public sealed class ModManifest { public string ID; }
public sealed class LoadedMod
{
    public bool IsEnabled = true;
    public ModManifest Manifest;
    public Dictionary<string, UnityEngine.Texture2D> Textures = new Dictionary<string, UnityEngine.Texture2D>();
}
public static class ModLoader
{
    public static int Reads;
    public static List<LoadedMod> Values = new List<LoadedMod>();
    public static List<LoadedMod> Mods { get { Reads++; return new List<LoadedMod>(Values); } }
}
public static class ModHook
{
    private static Action<LoadedMod> handlers;
    public static int SubscriberCount => handlers?.GetInvocationList().Length ?? 0;
    public static event Action<LoadedMod> OnModAssetsLoaded { add { handlers += value; } remove { handlers -= value; } }
    public static void Fire(LoadedMod mod) { handlers?.Invoke(mod); }
}
public sealed class StoreUIManager
{
    public static StoreUIManager Instance;
    public UnityEngine.GameObject gameObject;
}
namespace GlassCounterPortrait
{
    internal static class Core { public const string Id = "glass_counter_portrait"; }
}
