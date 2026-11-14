// Controlled API boundaries only; never included in the mod package.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static void Destroy(Object value) { if (ReferenceEquals(value, null)) return; value.Destroyed = true; if (value is GameObject go) foreach (var c in go.components) c.Destroyed = true; }
        private static bool Null(Object value) => ReferenceEquals(value, null) || value.Destroyed;
        public static bool operator ==(Object a, Object b) => Null(a) ? Null(b) : !Null(b) && ReferenceEquals(a,b);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object obj) => ReferenceEquals(this,obj);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public class Component : Object { public GameObject gameObject; public Transform transform => gameObject.transform; }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public string name;
        public bool activeSelf = true;
        public bool activeInHierarchy => !Destroyed && activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public Transform transform;
        public SceneManagement.Scene scene;
        internal readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component, new() { var c = new T { gameObject = this }; components.Add(c); return c; }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            var found = new List<T>();
            if (includeInactive || activeInHierarchy)
            {
                foreach (var c in components) if (c is T typed) found.Add(typed);
                foreach (var child in transform.children) found.AddRange(child.gameObject.GetComponentsInChildren<T>(includeInactive));
            }
            return found.ToArray();
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 localPosition;
        public Vector3 localScale = new Vector3(1, 1, 1);
        public Quaternion localRotation = Quaternion.Euler(0, 0, 0);
        public void SetParent(Transform next, bool worldPositionStays)
        { if (parent != null) parent.children.Remove(this); parent = next; if (parent != null) { parent.children.Add(this); gameObject.scene=parent.gameObject.scene; } }
        private Vector3 LocalVector(Vector3 p) => localRotation * new Vector3(p.x * localScale.x, p.y * localScale.y, p.z * localScale.z);
        public Vector3 TransformVector(Vector3 p) { var transformed = LocalVector(p); return parent == null ? transformed : parent.TransformVector(transformed); }
        public Vector3 TransformPoint(Vector3 p)
        {
            var transformed = LocalVector(p) + localPosition;
            return parent == null ? transformed : parent.TransformPoint(transformed);
        }
    }
    public struct Quaternion
    {
        private double radians;
        public static Quaternion Euler(float x, float y, float z) => new Quaternion { radians = z * Math.PI / 180.0 };
        public static Vector3 operator *(Quaternion q, Vector3 v) => new Vector3(
            (float)(v.x * Math.Cos(q.radians) - v.y * Math.Sin(q.radians)),
            (float)(v.x * Math.Sin(q.radians) + v.y * Math.Cos(q.radians)), v.z);
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static bool operator ==(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public override bool Equals(object obj) => obj is Vector2 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode();
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
    }
    public struct Bounds
    {
        public Vector3 center, size;
        public Bounds(Vector3 center, Vector3 size) { this.center = center; this.size = size; }
        public Vector3 min => new Vector3(center.x-size.x/2, center.y-size.y/2, center.z-size.z/2);
        public Vector3 max => new Vector3(center.x+size.x/2, center.y+size.y/2, center.z+size.z/2);
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x=x; this.y=y; this.width=width; this.height=height; }
        public float yMax => y + height;
        public float xMin => x;
        public float xMax => x + width;
        public float yMin => y;
        public static Rect MinMaxRect(float left, float bottom, float right, float top) => new Rect(left,bottom,right-left,top-bottom);
    }
    public class Sprite : Object { public string name; public Bounds bounds; public Rect rect; public Vector2 pivot; public float pixelsPerUnit; public bool packed; public bool GeometryValid=true; }
    public enum SpriteDrawMode { Simple, Sliced }
    public class SpriteRenderer : Component
    { public Sprite sprite; public bool flipX, flipY, forceRenderingOff; public bool enabled = true; public SpriteDrawMode drawMode; public int sortingOrder; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) => Math.Abs(value);
        public static float Min(float a,float b) => Math.Min(a,b);
        public static float Max(float a,float b) => Math.Max(a,b);
        public static bool Approximately(float a, float b) => Math.Abs(a-b) < .000001f;
    }
}
namespace UnityEngine.SceneManagement
{
    public class Scene
    {
        private static int nextHandle;
        public readonly int handle=++nextHandle;
        public int RootQueries;
        private readonly UnityEngine.GameObject[] roots;
        public bool isLoaded;
        public Scene(UnityEngine.GameObject[] roots) { this.roots=roots; isLoaded=true; }
        public bool IsValid() => roots != null;
        public UnityEngine.GameObject[] GetRootGameObjects() { RootQueries++; return roots; }
    }
}
public class StoreUIManager : UnityEngine.MonoBehaviour { public UnityEngine.SpriteRenderer wallRenderer; }
public class GoToTransform : UnityEngine.MonoBehaviour { public bool relative, isLocal; public UnityEngine.Vector3 lastSrcPosition; }
public class StoreClientMono { public static StoreClientMono Instance; public UnityEngine.SpriteRenderer image; public GoToTransform pathRight; }
namespace GlassCounterPortrait
{
    internal sealed class PortraitContentBounds
    {
        public bool Available = true;
        public UnityEngine.Bounds Visible;
        public UnityEngine.Sprite LastSprite;
        public bool TryGet(UnityEngine.Sprite sprite, out UnityEngine.Bounds bounds) { LastSprite=sprite; bounds=Visible; return Available; }
    }
#if !REAL_VIEW_BOUNDS
    internal sealed class PortraitViewBounds
    {
        public bool Available = true;
        public UnityEngine.Rect Opening;
        public bool TryGetWorldRect(out UnityEngine.Rect rect) { rect=Opening; return Available; }
    }
#endif
    public sealed class StoreArtGeometry
    {
        public static bool MatchesCanvas(UnityEngine.SpriteRenderer target)
        {
            var s=target?.sprite;
            return s != null && !s.packed && s.rect.width==960 && s.rect.height==540 &&
                Math.Abs(s.pixelsPerUnit-100)<.00001 && s.pivot==new UnityEngine.Vector2(480,270) &&
                !target.flipX && !target.flipY && target.drawMode==UnityEngine.SpriteDrawMode.Simple;
        }
        public bool HasWallOpening(UnityEngine.SpriteRenderer target) => MatchesCanvas(target) && target.sprite.GeometryValid;
        public bool HasDeskEdge(UnityEngine.SpriteRenderer target) => MatchesCanvas(target) && target.sprite.GeometryValid;
        public string DescribeDesk(UnityEngine.SpriteRenderer target) => "controlled geometry fixture";
    }
}
