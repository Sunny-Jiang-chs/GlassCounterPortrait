using System;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static int DestroyCount;
        public static void Destroy(Object value) { if (value == null) return; value.Destroyed = true; DestroyCount++; }
    }
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public struct Color32 { public byte r,g,b,a; public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;} }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float width,float height){this.x=x;this.y=y;this.width=width;this.height=height;}
    }
    public struct Bounds
    {
        public Vector3 center,size;
        public Bounds(Vector3 center,Vector3 size){this.center=center;this.size=size;}
        public Vector3 min => new Vector3(center.x-size.x/2,center.y-size.y/2,center.z-size.z/2);
        public Vector3 max => new Vector3(center.x+size.x/2,center.y+size.y/2,center.z+size.z/2);
    }
    public enum HideFlags { DontSave }
    public enum TextureFormat { RGBA32 }
    public enum RenderTextureFormat { ARGB32 }
    public enum RenderTextureReadWrite { Linear }
    public enum FilterMode { Point }
    public class Texture2D : Object
    {
        public int width,height;
        public Color32[] Pixels;
        public HideFlags hideFlags;
        public static bool FailRead;
        public Texture2D(int width,int height,TextureFormat format,bool mipmap,bool linear)
        { this.width=width;this.height=height;Pixels=new Color32[width*height]; }
        public void ReadPixels(Rect rect,int x,int y,bool mipmap)
        { if(FailRead)throw new InvalidOperationException("injected readback failure"); Pixels=(Color32[])RenderTexture.active.Pixels.Clone(); }
        public Color32[] GetPixels32()=>Pixels;
    }
    public class RenderTexture : Object
    {
        public static RenderTexture active;
        public static int Acquired,Released;
        public int width,height;
        public Color32[] Pixels;
        public FilterMode filterMode;
        public static RenderTexture GetTemporary(int width,int height,int depth,RenderTextureFormat format,RenderTextureReadWrite rw)
        { Acquired++; return new RenderTexture{width=width,height=height,Pixels=new Color32[width*height]}; }
        public static void ReleaseTemporary(RenderTexture value){ Released++; value.Destroyed=true; }
    }
    public static class Graphics
    {
        public static int Blits;
        public static void Blit(Texture2D source,RenderTexture target,Vector2 scale,Vector2 offset)
        {
            Blits++;
            for(int y=0;y<target.height;y++)for(int x=0;x<target.width;x++)
            {
                int sx=Math.Clamp((int)Math.Floor(((x+.5)/target.width*scale.x+offset.x)*source.width),0,source.width-1);
                int sy=Math.Clamp((int)Math.Floor(((y+.5)/target.height*scale.y+offset.y)*source.height),0,source.height-1);
                target.Pixels[y*target.width+x]=source.Pixels[sy*source.width+sx];
            }
        }
    }
    public class Sprite : Object
    {
        public Bounds bounds;
        public Texture2D texture,associatedAlphaSplitTexture;
        public Vector2[] vertices,uv;
        public ushort[] triangles;
        public float pixelsPerUnit=1;
    }
}
