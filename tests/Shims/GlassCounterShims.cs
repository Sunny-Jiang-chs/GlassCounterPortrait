// Controlled engine boundaries; never part of the mod assembly.
using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool Destroyed;
        public HideFlags hideFlags;
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.Destroyed = true;
            if (value is GameObject host) host.DestroyChildren();
        }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.Destroyed;
            bool bn = ReferenceEquals(b, null) || b.Destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public enum HideFlags { DontSave }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static float Dot(Vector3 a, Vector3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity { get { return new Quaternion(0, 0, 0, 1); } }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public override bool Equals(object other) { return other is Color b && r == b.r && g == b.g && this.b == b.b && a == b.a; }
        public override int GetHashCode() { return HashCode.Combine(r, g, b, a); }
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
    }
    public static class Mathf
    {
        public static float Abs(float v) { return Math.Abs(v); }
 public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);} public static float Sqrt(float v){return (float)Math.Sqrt(v);}
        public static float Clamp01(float v) { return Math.Max(0f, Math.Min(1f, v)); }
    }
    public struct SortingLayer
    {
        public int id, value;
        public static SortingLayer[] Values = new[] { new SortingLayer { id = 0, value = 0 } };
        public static int Reads;
        public static SortingLayer[] layers { get { Reads++; return (SortingLayer[])Values.Clone(); } }
    }
    public static class Time { public static float unscaledTime; }
    public enum TextureFormat { RGBA32 }
    public enum FilterMode { Point }
    public enum TextureWrapMode { Clamp }
    public enum SpriteMeshType { FullRect }
    public enum SpriteMaskInteraction { None, VisibleInsideMask, VisibleOutsideMask }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } } public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Transform parent; public Transform Find(string n){foreach(var c in gameObject.children) if(c.name==n) return c.transform; return null;}
        public Vector3 localPosition, localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 position
        {
            get
            {
                if (parent == null) return localPosition;
                Vector3 p = parent.position, s = parent.lossyScale;
                return new Vector3(p.x + localPosition.x * s.x, p.y + localPosition.y * s.y, p.z + localPosition.z * s.z);
            }
            set
            {
                if (parent == null) { localPosition = value; return; }
                Vector3 p = parent.position, s = parent.lossyScale;
                localPosition = new Vector3((value.x - p.x) / s.x, (value.y - p.y) / s.y, (value.z - p.z) / s.z);
            }
        }
        public Quaternion rotation { get { return localRotation; } set { localRotation = value; } }
        public Vector3 TransformPoint(Vector3 point)
        {
            Vector3 p = position, s = lossyScale;
            return new Vector3(p.x + point.x * s.x, p.y + point.y * s.y, p.z + point.z * s.z);
        }
        public Vector3 lossyScale
        {
            get
            {
                if (parent == null) return localScale;
                Vector3 p = parent.lossyScale;
                return new Vector3(p.x * localScale.x, p.y * localScale.y, p.z * localScale.z);
            }
        }
        public void SetParent(Transform parent, bool worldPositionStays)
        {
            if (this.parent != null) this.parent.gameObject.children.Remove(gameObject);
            this.parent = parent;
            if (parent != null)
            {
                parent.gameObject.children.Add(gameObject);
                gameObject.scene = parent.gameObject.scene;
            }
        }
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> All = new List<GameObject>();
        public readonly List<GameObject> children = new List<GameObject>();
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public SceneManagement.Scene scene = new SceneManagement.Scene { handle = 1, isLoaded = true };
        public int layer;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return !Destroyed && activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string name)
        {
            this.name = name;
            transform = new Transform { gameObject = this };
            components.Add(transform);
            All.Add(this);
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : Component { return components.OfType<T>().FirstOrDefault(); }
        public void SetActive(bool active) { activeSelf = active; }
        public void DestroyChildren()
        {
            foreach (Component c in components) c.Destroyed = true;
            foreach (GameObject child in children) Object.Destroy(child);
        }
    }
    public class Shader : Object
    {
        public static bool Available = true;
        public static Shader Find(string name) { return Available ? new Shader { name = name } : null; }
        public static int PropertyToID(string name) { return name.GetHashCode(); }
    }
    public class Material : Object
    {
        public Shader shader;
        public Material(Shader shader) { this.shader = shader; }
    }
    public class Texture : Object { }
    public class Texture2D : Texture
    {
        public int width, height;
        public Color32[] Pixels;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public static readonly Texture2D whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        public Texture2D(int width, int height, TextureFormat format, bool mipmap)
        { this.width = width; this.height = height; Pixels = new Color32[width * height]; }
        public void SetPixels32(Color32[] pixels) { Pixels = (Color32[])pixels.Clone(); }
        bool locked; public int Uploads; public void Apply(bool updateMipmaps, bool noLongerReadable) { if(locked) throw new Exception("texture is not readable"); locked=noLongerReadable; Uploads++; }
    }
    public class Sprite : Object
    {
        public Texture2D texture, associatedAlphaSplitTexture;
        public Rect rect;
        public Vector2 pivot;
        public float pixelsPerUnit;
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 normalizedPivot, float ppu, uint extrude, SpriteMeshType mesh)
        {
            return new Sprite { texture = texture, rect = rect, pivot = new Vector2(rect.width * normalizedPivot.x, rect.height * normalizedPivot.y), pixelsPerUnit = ppu };
        }
    }
    public sealed class MaterialPropertyBlock
    {
        private readonly Dictionary<int, object> values = new Dictionary<int, object>();
        public void SetTexture(int id, Texture texture) { values[id] = texture; }
        public void SetFloat(int id, float value) { values[id] = value; }
        public Texture GetTexture(int id) { return values.TryGetValue(id, out object value) ? value as Texture : null; }
        public float GetFloat(int id) { return values.TryGetValue(id, out object value) && value is float f ? f : 0; }
        public void CopyTo(MaterialPropertyBlock target)
        {
            target.values.Clear();
            foreach (var pair in values) target.values.Add(pair.Key, pair.Value);
        }
    }
    public class SpriteRenderer : Component
    {
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        public Sprite sprite;
        public Material sharedMaterial;
        public Color color = new Color(1, 1, 1, 1);
        public bool enabled = true, forceRenderingOff, flipX, flipY;
        public int sortingLayerID, sortingOrder;
        public SpriteMaskInteraction maskInteraction;
        public static int PropertyReads;
        public void GetPropertyBlock(MaterialPropertyBlock target) { PropertyReads++; properties.CopyTo(target); }
        public void SetPropertyBlock(MaterialPropertyBlock source) { source.CopyTo(properties); }
    }
    public class SpriteMask : Component
    {
        public Sprite sprite;
        public float alphaCutoff;
        public bool isCustomRangeActive;
        public int backSortingLayerID, frontSortingLayerID, backSortingOrder, frontSortingOrder;
    }
}
namespace UnityEngine.SceneManagement
{
    public class Scene
    {
        public int handle;
        public bool isLoaded;
        public bool IsValid() { return handle >= 0; }
    }
}
namespace UnityEngine.Rendering
{
    public class SortingGroup : UnityEngine.Component
    {
        public int sortingLayerID, sortingOrder;
    }
}
public class StoreShutterButton : UnityEngine.Component
{
    public static StoreShutterButton Instance;
    public UnityEngine.GameObject blockerGameObject;
    public UnityEngine.Vector3 blockerStartPosition, blockerEndPosition;
}
