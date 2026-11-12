using System;
using GlassCounterPortrait;
using UnityEngine;

internal static class AlphaTests
{
    private static int assertions;
    private static void Check(bool value,string message){assertions++;if(!value)throw new Exception("FAIL: "+message);}
    private static void Near(float expected,float actual,string message){Check(Math.Abs(expected-actual)<.0001f,message+" expected="+expected+" actual="+actual);}
    private static void Fill(byte[] data,int width,int left,int bottom,int right,int top,byte value=255)
    { for(int y=bottom;y<top;y++)for(int x=left;x<right;x++)data[y*width+x]=value; }
    private static Bounds Box(float left,float bottom,float width,float height)
    { return new Bounds(new Vector3(left+width/2,bottom+height/2,0),new Vector3(width,height,0)); }
    private static Sprite SpriteFor(byte[] alpha,int width,int height,Bounds bounds)
    {
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
        for(int i=0;i<alpha.Length;i++)texture.Pixels[i]=new Color32(0,0,0,alpha[i]);
        return new Sprite { texture=texture,bounds=bounds,pixelsPerUnit=width/bounds.size.x,
            vertices=new[]{new Vector2(bounds.min.x,bounds.min.y),new Vector2(bounds.max.x,bounds.min.y),new Vector2(bounds.max.x,bounds.max.y),new Vector2(bounds.min.x,bounds.max.y)},
            uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)},triangles=new ushort[]{0,1,2,0,2,3}};
    }
    public static int Main()
    {
        try
        {
            Bounds result;
            var canvas=Box(-5,-5,10,10);
            var body=new byte[100*100]; Fill(body,100,30,40,70,90);
            Check(PortraitContentBounds.TryMeasure(body,100,100,canvas,out result),"padded half-body measured");
            Near(-1,result.min.y,"transparent lower canvas excluded");Near(4,result.max.y,"transparent upper canvas excluded");
            Near(-2,result.min.x,"left padding excluded");Near(2,result.max.x,"right padding excluded");
            var noisy=(byte[])body.Clone();Fill(noisy,100,10,2,85,7);noisy[0]=255;
            Check(PortraitContentBounds.TryMeasure(noisy,100,100,canvas,out result),"separate watermark measured");Near(-1,result.min.y,"detached bottom watermark excluded");
            var shadow=(byte[])body.Clone();Fill(shadow,100,15,5,85,40,40);
            Check(PortraitContentBounds.TryMeasure(shadow,100,100,canvas,out result),"faint shadow measured");Near(-1,result.min.y,"low alpha shadow excluded");
            var trail=(byte[])body.Clone();Fill(trail,100,50,0,51,40);
            Check(PortraitContentBounds.TryMeasure(trail,100,100,canvas,out result),"attached single-pixel trail measured");Near(-1,result.min.y,"attached single-pixel trail excluded");
            var hairTail=new byte[100*100];Fill(hairTail,100,20,40,80,90);Fill(hairTail,100,20,0,25,40);
            Check(PortraitContentBounds.TryMeasure(hairTail,100,100,canvas,out result),"connected wide hair tail measured");
            Near(-1,result.min.y,"five-pixel hair tail below sixty-pixel torso excluded");
            var narrowToe=(byte[])body.Clone();Fill(narrowToe,100,42,20,50,40);Fill(narrowToe,100,44,10,47,20);
            Check(PortraitContentBounds.TryMeasure(narrowToe,100,100,canvas,out result),"narrow toe measured");
            Near(-3,result.min.y,"thin toe conservatively hidden below wider leg edge");
            var full=new byte[100*100];Array.Fill(full,(byte)255);
            Check(PortraitContentBounds.TryMeasure(full,100,100,canvas,out result),"opaque art accepted");Near(-5,result.min.y,"opaque art uses canvas bottom");
            var small=new byte[100*100];small[500]=255;
            Check(!PortraitContentBounds.TryMeasure(small,100,100,canvas,out result),"dust-only image rejected");
            Check(!PortraitContentBounds.TryMeasure(new byte[100*100],100,100,canvas,out result),"transparent image rejected");
            Check(!PortraitContentBounds.TryMeasure(body,99,100,canvas,out result),"invalid buffer dimensions rejected");
            Check(!PortraitContentBounds.TryMeasure(body,100,100,Box(0,0,0,10),out result),"degenerate bounds rejected");
            Check(PortraitContentBounds.TryMeasure(body,100,100,Box(2,4,10,20),out result),"off-center pivot measured");
            Near(12,result.min.y,"off-center local bottom preserved");Near(22,result.max.y,"off-center local top preserved");

            // Rotated atlas mapping: local x maps to decreasing texture y,
            // local y to increasing texture x. Opaque neighbors must not leak.
            var atlas=new Color32[64];
            for(int y=2;y<4;y++)for(int x=4;x<7;x++)atlas[y*8+x]=new Color32(0,0,0,255);
            atlas[7*8]=new Color32(0,0,0,255);
            var vertices=new[]{new Vector2(0,0),new Vector2(4,0),new Vector2(4,6),new Vector2(0,6)};
            var uv=new[]{new Vector2(2f/8,5f/8),new Vector2(2f/8,1f/8),new Vector2(8f/8,1f/8),new Vector2(8f/8,5f/8)};
            var mapped=PortraitContentBounds.Rasterize(atlas,8,8,new Rect(0,0,1,1),vertices,uv,new ushort[]{0,1,2,0,2,3},Box(0,0,4,6),4,6,false);
            Check(PortraitContentBounds.TryMeasure(mapped,4,6,Box(0,0,4,6),out result),"rotated atlas measured");
            Near(1,result.min.x,"rotated atlas left");Near(3,result.max.x,"rotated atlas right");Near(2,result.min.y,"rotated atlas bottom");Near(5,result.max.y,"rotated atlas top");

            // Triangle-shaped tight mesh: a neighboring atlas pixel inside the
            // UV envelope but outside the mesh must stay transparent.
            var tightPixels=new Color32[16];Array.Fill(tightPixels,new Color32(0,0,0,255));
            var tight=PortraitContentBounds.Rasterize(tightPixels,4,4,new Rect(0,0,1,1),
                new[]{new Vector2(0,0),new Vector2(4,0),new Vector2(0,4)},
                new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(0,1)},new ushort[]{0,1,2},Box(0,0,4,4),4,4,false);
            Check(tight[3*4+3]==0,"tight atlas neighbor excluded");Check(tight[0]==255,"tight mesh body retained");

            var reader=new PortraitContentBounds();var sprite=SpriteFor(body,100,100,canvas);
            int blits=Graphics.Blits;
            Check(reader.TryGet(sprite,out result),"full reader measured");Near(-1,result.min.y,"full reader uses content bottom");
            Check(Graphics.Blits==blits+1,"single initial GPU read");
            Check(reader.TryGet(sprite,out result)&&Graphics.Blits==blits+1,"successful measurement cached");
            reader.Clear();Check(reader.TryGet(sprite,out result)&&Graphics.Blits==blits+2,"clear permits fresh measurement");
            var sentinel=new RenderTexture();RenderTexture.active=sentinel;
            var broken=SpriteFor(body,100,100,canvas);Texture2D.FailRead=true;
            int releases=RenderTexture.Released,destroyed=UnityEngine.Object.DestroyCount;
            Check(!reader.TryGet(broken,out result),"GPU read failure is isolated");
            Check(ReferenceEquals(RenderTexture.active,sentinel),"previous active render texture restored on failure");
            Check(RenderTexture.Released==releases+1,"temporary GPU texture released on failure");
            Check(UnityEngine.Object.DestroyCount==destroyed+1,"temporary CPU texture destroyed on failure");
            Near(-5,result.min.y,"failure returns original canvas fallback");
            Texture2D.FailRead=false;blits=Graphics.Blits;
            Check(!reader.TryGet(broken,out result)&&Graphics.Blits==blits,"failure cached without repeated GPU attempts");
            var splitSprite=SpriteFor(new byte[100*100],100,100,canvas);
            var splitTexture=new Texture2D(100,100,TextureFormat.RGBA32,false,true);
            for(int i=0;i<body.Length;i++)splitTexture.Pixels[i]=new Color32(body[i],0,0,255);
            splitSprite.associatedAlphaSplitTexture=splitTexture;
            Check(reader.TryGet(splitSprite,out result),"ETC1 split alpha read from red channel");Near(-1,result.min.y,"split alpha silhouette bottom");
            Check(!sprite.texture.Destroyed&&!splitTexture.Destroyed,"shared source textures remain owned by game");
            Console.WriteLine("PASS: "+assertions+" alpha bounds assertions (actual module, controlled Unity boundaries; no Unity rendering).");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
