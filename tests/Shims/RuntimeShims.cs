// Test boundary implementation only. These shims are never compiled into the mod.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.Destroyed = true;
            if (value is GameObject go) foreach (var c in go.Components) c.Destroyed = true;
        }
        private static bool Null(Object value) { return ReferenceEquals(value, null) || value.Destroyed; }
        public static bool operator ==(Object a, Object b) { return Null(a) ? Null(b) : !Null(b) && ReferenceEquals(a,b); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object obj) { return ReferenceEquals(this,obj); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
    }
    [AttributeUsage(AttributeTargets.Class)] public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int order) {} }
    public enum HideFlags { DontSave }
    public class Component : Object { public GameObject gameObject; public Transform transform => gameObject.transform; }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour {}
    public class GameObject : Object
    {
        public string name;
        public int layer;
        public HideFlags hideFlags;
        public bool activeSelf = true;
        public bool activeInHierarchy => !Destroyed && activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public readonly Transform transform;
        public readonly List<Component> Components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; Components.Add(transform); }
        public void SetActive(bool active) { activeSelf = active; }
        public T AddComponent<T>() where T : Component, new() { var c = new T { gameObject = this }; Components.Add(c); return c; }
        public T GetComponent<T>() where T : class { foreach(var c in Components) if(c is T t) return t; return null; }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 localPosition;
        public Vector3 localScale = Vector3.one;
        public Vector3 position => parent == null ? localPosition : parent.TransformPoint(localPosition);
        public void SetParent(Transform parent, bool worldPositionStays) { this.parent = parent; }
        public Vector3 TransformPoint(Vector3 p) { var value = new Vector3(p.x*localScale.x,p.y*localScale.y,p.z*localScale.z)+localPosition; return parent == null ? value : parent.TransformPoint(value); }
        public Vector3 InverseTransformPoint(Vector3 p) { if(parent != null) p = parent.InverseTransformPoint(p); p -= localPosition; return new Vector3(p.x/localScale.x,p.y/localScale.y,p.z/localScale.z); }
        public Vector3 InverseTransformVector(Vector3 p) { if(parent != null) p = parent.InverseTransformVector(p); return new Vector3(p.x/localScale.x,p.y/localScale.y,p.z/localScale.z); }
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) {this.x=x;this.y=y;}
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x,v.y);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x,v.y,0);
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 zero => new Vector3(0,0,0);
        public static Vector3 one => new Vector3(1,1,1);
        public float sqrMagnitude => x*x+y*y+z*z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a){this.r=r;this.g=g;this.b=b;this.a=a;}
    }
    public struct Bounds
    {
        public Vector3 center,size;
        public Bounds(Vector3 center,Vector3 size){this.center=center;this.size=size;}
        public Vector3 min=>new Vector3(center.x-size.x/2,center.y-size.y/2,center.z-size.z/2);
        public Vector3 max=>new Vector3(center.x+size.x/2,center.y+size.y/2,center.z+size.z/2);
    }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h){this.x=x;this.y=y;width=w;height=h;}
        public float xMin=>x; public float yMin=>y; public float xMax=>x+width; public float yMax=>y+height;
        public bool Contains(Vector2 p)=>p.x>=x && p.x<xMax && p.y>=y && p.y<yMax;
    }
    public class Sprite : Object { public string name; public Bounds bounds; }
    public class MaterialPropertyBlock {}
    public class SpriteRenderer : Behaviour
    {
        public Sprite sprite;
        public object sharedMaterial;
        public Color color = new Color(1,1,1,1);
        public bool flipX,flipY,forceRenderingOff;
        public int sortingLayerID,sortingOrder,maskInteraction;
        public Bounds bounds
        {
            get
            {
                var min=transform.TransformPoint(sprite.bounds.min); var max=transform.TransformPoint(sprite.bounds.max);
                return new Bounds(new Vector3((min.x+max.x)/2,(min.y+max.y)/2,0),new Vector3(Math.Abs(max.x-min.x),Math.Abs(max.y-min.y),0));
            }
        }
        public void GetPropertyBlock(MaterialPropertyBlock b){} public void SetPropertyBlock(MaterialPropertyBlock b){}
    }
    public class Camera : Behaviour
    {
        public Vector3 WorldToScreenPoint(Vector3 p)=>new Vector3((p.x+5)*100,(p.y+5)*100,10);
        public Vector3 ScreenToWorldPoint(Vector3 p)=>new Vector3(p.x/100-5,p.y/100-5,0);
    }
    public static class Application { public static bool isFocused=true; }
    public static class Screen { public static int width=1000,height=1000; }
    public static class Time { public static float unscaledTime; }
    public static class Input
    {
        public static Vector3 mousePosition = new Vector3(500,500,0);
        public static Vector2 mouseScrollDelta;
        public static bool Down,Held;
        public static bool GetMouseButton(int button)=>Held;
        public static bool GetMouseButtonDown(int button)=>Down;
        public static void NextFrame(){Down=false;mouseScrollDelta=new Vector2(0,0);}
    }
    public static class Mathf
    {
        public static float Abs(float x)=>Math.Abs(x);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Clamp(float v,float min,float max)=>Math.Max(min,Math.Min(max,v));
        public static float Pow(float a,float b)=>(float)Math.Pow(a,b);
        public static bool Approximately(float a,float b)=>Math.Abs(a-b)<.000001f;
    }
}
public class ModLog
{
    public readonly List<object> Errors=new List<object>();
    public void Warning(object message){} public void Error(object message){Errors.Add(message);}
}
public class StoreUIManager : UnityEngine.MonoBehaviour
{
    public static StoreUIManager Instance;
    public bool isMagnifyingMode,isShootingMode,isShot,hoveringStoreUI;
    public UnityEngine.GameObject shootingCamera,zoomUI;
    public UnityEngine.Behaviour blackscreen;
    public GameOptionUIManager gameOptionUIManager;
    public EscapeUIManager escapeUIManager;
    public float magnifyPanFactor,magnifyBreathAmplitudeX,magnifyBreathAmplitudeY;
    public int ExitCalls;
    public static bool Typing;
    public static bool IsAnyTyping()=>Typing;
    public void ExitMagnifyingMode(){ExitCalls++;} // Deliberately asynchronous: test completes mode change later.
}
public class StoreClientMono { public static StoreClientMono Instance; public UnityEngine.SpriteRenderer image; }
public class PlayerStore { public static PlayerStore Instance; public object currentClientInstance; }
public class CustomUIManager { public static CustomUIManager Instance; }
public class GameOptionUIManager { public bool IsOpen; }
public class EscapeUIManager { public UnityEngine.GameObject menuPanel; }
public static class KeyBindHelper { public static bool SuppressHotkeys,SecondaryDown; public static bool GetKeyDown(string key)=>SecondaryDown; }
public static class UIDragHandler { public static bool isDraggingAnyUI; }
public static class LetterboxManager { public static int GameAreaX=0,GameAreaY=0,GameAreaWidth=1000,GameAreaHeight=1000; }
namespace GlassCounterPortrait
{
    public static class Core { public const string Id="glass_counter_portrait"; public const bool IncludeLargeCounter=false; }
    internal class ProfilePersistence
    {
        public static ProfileStore Seed;
        public ProfileStore Store=new ProfileStore();
        public bool Dirty;
        public ProfilePersistence(Action<string> warn){}
        public void Load(){Store.LoadJson(Seed.ToJson());}
        public void MarkDirty(){Dirty=true;}
        public bool Flush(){Dirty=false;return true;}
    }
    internal class SpriteIdentity { public string Get(UnityEngine.Sprite sprite)=>sprite.name; public void Clear(){} }
    internal class PortraitContentBounds { public void Clear(){} }
    internal class StoreArtGeometry { public int Clears; public void Clear(){Clears++;} }
    internal class PortraitAutoPlacement
    {
        public const float DefaultScale=1.4f;
        public static bool Fail;
        public static int Calls;
        public PortraitAutoPlacement(StoreUIManager store,PortraitContentBounds content,PortraitViewBounds view,StoreArtGeometry geometry=null){}
        public bool TryCreate(UnityEngine.SpriteRenderer source,float scale,out PortraitProfile profile)
        { Calls++; profile=new PortraitProfile(scale,0f,-.25f); return !Fail; }
    }
    internal class GlassCounter : IDisposable { public GlassCounter(Action<string> warn){} public void Apply(){} public void Dispose(){} }
    internal class FloorBackdrop : IDisposable { public FloorBackdrop(Action<string> warn,StoreArtGeometry geometry=null){} public void Apply(){} public void Dispose(){} }
    internal class PortraitViewBounds
    {
        public PortraitViewBounds(StoreUIManager store,StoreArtGeometry geometry=null){}
        public bool TryGetWorldRect(out UnityEngine.Rect rect){rect=default;return false;}
    }
    internal class PortraitToolbar : IDisposable
    {
        public static bool FailCreate;
        public bool Visible,Disposed;
        public float ShownScale;
        public bool IsAlive=>!Disposed;
        public bool Create(Action reset,Action original){return !FailCreate;}
        public void Position(){} public void SetScale(float scale){ShownScale=scale;}
        public bool Contains(UnityEngine.Vector2 mouse)=>false;
        public void SetVisible(bool visible){Visible=visible;}
        public void Dispose(){Disposed=true;}
    }
}
