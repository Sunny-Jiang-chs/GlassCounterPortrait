using System;
using System.IO;
using GlassCounterPortrait;
using UnityEngine;

internal static class StoreArtGeometryTests
{
    private const int W=960,H=540;
    private static int count;
    private static void Check(bool condition,string message){count++;if(!condition)throw new Exception("FAIL: "+message);}
    private static Color32[] Opaque()
    {var p=new Color32[W*H];Array.Fill(p,new Color32(11,22,33,255));return p;}
    private static void SetTop(Color32[] p,int x,int y,byte alpha){p[(H-1-y)*W+x].a=alpha;}
    private static Color32[] Wall()
    {
        var p=Opaque();for(int y=0;y<329;y++)for(int x=324;x<639;x++)SetTop(p,x,y,0);return p;
    }
    private static Color32[] Desk()
    {
        var p=new Color32[W*H];for(int y=269;y<H;y++)for(int x=200;x<W;x++)SetTop(p,x,y,255);return p;
    }
    private static Texture2D Texture(Color32[] p,int w=W,int h=H)
    {return new Texture2D(w,h,TextureFormat.RGBA32,false,true){Pixels=p};}
    private static SpriteRenderer Renderer(Color32[] p,string name="other.skin.wall")
    {return new SpriteRenderer{sprite=new Sprite{name=name,texture=Texture(p),rect=new Rect(0,0,W,H),textureRect=new Rect(0,0,W,H),pivot=new Vector2(480,270),pixelsPerUnit=100,bounds=new Bounds(new Vector3(0,0,0),new Vector3(9.6f,5.4f,0))}};}
    private static void Flags(Color32[] p,bool expectedWall,bool expectedDesk,string label,bool split=false)
    {bool wall,desk;StoreArtGeometry.Inspect(p,split,out wall,out desk);Check(wall==expectedWall,label+" wall");Check(desk==expectedDesk,label+" desk");}

    public static int Main(string[] args)
    {
        try
        {
            TestInspect();TestCanvas();TestMesh();TestCache();TestReadback();TestDeskDiagnostics();
            if(args.Length>0)TestNative(args[0]);
            Console.WriteLine("PASS: "+count+" store-art geometry assertions (actual production class; controlled Unity readback; synthetic fixtures"+(args.Length>0?" and six local alpha samples":"")+").");return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    private static void TestInspect()
    {
        Flags(Wall(),true,false,"window geometry");Flags(Desk(),false,true,"desk geometry");
        Flags(null,false,false,"null data");Flags(new Color32[1],false,false,"wrong size");
        Flags(new Color32[W*H],false,false,"empty replacement");Flags(Opaque(),false,true,"solid surface");
        var p=Wall();SetTop(p,324,0,17);Flags(p,false,false,"top opening blocked");
        p=Wall();SetTop(p,638,328,17);Flags(p,false,false,"opposite opening edge blocked");
        p=Wall();SetTop(p,500,50,16);Flags(p,true,false,"faint opening pixel threshold");
        p=Wall();SetTop(p,323,70,239);Flags(p,false,false,"missing left jamb");
        p=Wall();SetTop(p,639,70,239);Flags(p,false,false,"missing right jamb");
        p=Wall();SetTop(p,470,329,239);Flags(p,false,false,"missing sill");
        p=Wall();SetTop(p,470,329,240);Flags(p,true,false,"opaque sill threshold");
        p=Desk();SetTop(p,324,270,239);Flags(p,false,false,"missing upper-left cover");
        p=Desk();SetTop(p,638,328,239);Flags(p,false,false,"missing lower-right cover");
        p=Desk();SetTop(p,480,273,239);Flags(p,false,false,"hole at cut-edge target");
        p=Desk();SetTop(p,480,273,240);Flags(p,false,true,"cover threshold");
        p=Wall();for(int i=0;i<p.Length;i++){p[i].r=p[i].a;p[i].a=255;}Flags(p,true,false,"split-alpha reads red",true);
        Flags(p,false,true,"same channels without split use alpha");
    }
    private static void TestCanvas()
    {
        Check(!StoreArtGeometry.MatchesCanvas(null),"null renderer");
        Check(!StoreArtGeometry.MatchesCanvas(new SpriteRenderer()),"missing sprite");
        var target=Renderer(Wall());var original=target.sprite;
        Check(StoreArtGeometry.MatchesCanvas(target),"arbitrary sprite name accepts valid mapping");
        foreach(string name in new[]{"Azusa.bound.wall","wall2","completely-unrelated-label"})
        {original.name=name;Check(new StoreArtGeometry().HasWallOpening(target),"names do not block compatible wall "+name);}
        var alterations=new Action<SpriteRenderer>[] {
            r=>r.sprite.rect=new Rect(0,0,959,H),r=>r.sprite.rect=new Rect(0,0,W,539),
            r=>r.sprite.pivot=new Vector2(479,270),r=>r.sprite.pivot=new Vector2(480,269),
            r=>r.sprite.pixelsPerUnit=99,r=>r.flipX=true,r=>r.flipY=true,
            r=>r.drawMode=SpriteDrawMode.Sliced,r=>r.drawMode=SpriteDrawMode.Tiled,r=>r.sprite.packed=true,
            r=>r.sprite.bounds=new Bounds(new Vector3(0,0,0),new Vector3(9.5f,5.4f,0)),
            r=>r.sprite.bounds=new Bounds(new Vector3(0,0,0),new Vector3(9.6f,5.3f,0)),
            r=>r.sprite.bounds=new Bounds(new Vector3(.1f,0,0),new Vector3(9.6f,5.4f,0)),
            r=>r.sprite.bounds=new Bounds(new Vector3(0,.1f,0),new Vector3(9.6f,5.4f,0))};
        int i=0;foreach(var alter in alterations){var r=Renderer(Wall());alter(r);int calls=Graphics.Blits;Check(!StoreArtGeometry.MatchesCanvas(r),"invalid canvas "+i);Check(!new StoreArtGeometry().HasWallOpening(r)&&Graphics.Blits==calls,"invalid mapping skipped before GPU "+i);i++;}
        Check(new StoreArtGeometry().HasDeskEdge(Renderer(Desk(),"another.skin.desk")),"arbitrary desk name accepts cover");
    }
    private static void TestMesh()
    {
        var cases=new Action<Sprite>[] {
            s=>s.vertices=null,s=>s.triangles=null,
            s=>s.vertices=new[]{new Vector2(-4.8f,-2.7f),new Vector2(4.8f,-2.7f),new Vector2(-4.8f,2.7f)},
            s=>s.triangles=new ushort[]{0,2,1},
            s=>s.triangles=new ushort[]{0,2,1,0,2,1},
            s=>s.vertices[3]=s.vertices[0],
            s=>s.triangles=new ushort[]{0,2,1,2,4,1},
            s=>s.triangles=new ushort[]{0,2,1,2,65535,1},
            s=>s.triangles=new ushort[]{0,0,1,2,3,1},
            s=>s.triangles=new ushort[]{0,2,1,0,2,3},
            s=>s.vertices[0]=new Vector2(-4.8f+.0002f,-2.7f),
            s=>s.vertices[0]=new Vector2(-4.8f,-2.7f+.0002f),
            s=>s.vertices[0]=new Vector2(float.NaN,-2.7f),
            s=>s.vertices[0]=new Vector2(-4.8f,float.NegativeInfinity)};
        int i=0;foreach(var alter in cases)
        {
            var target=Renderer(Wall());alter(target.sprite);int before=Graphics.Blits;
            Check(!new StoreArtGeometry().HasWallOpening(target),"invalid mesh rejected "+i);
            Check(Graphics.Blits==before,"invalid mesh avoids GPU "+i);i++;
        }
        var valid=Renderer(Wall());valid.sprite.vertices[0]=new Vector2(-4.8f+.00005f,-2.7f+.00005f);
        Check(new StoreArtGeometry().HasWallOpening(valid),"within corner tolerance accepted");
        valid=Renderer(Wall());valid.sprite.triangles=new ushort[]{0,2,3,0,3,1};
        Check(new StoreArtGeometry().HasWallOpening(valid),"alternate diagonal accepted");
        valid=Renderer(Wall());valid.sprite.triangles=new ushort[]{1,2,0,1,3,2};
        Check(new StoreArtGeometry().HasWallOpening(valid),"opposite winding accepted");
    }
    private static void TestCache()
    {
        var geometry=new StoreArtGeometry();var target=Renderer(Wall());int start=Graphics.Blits;
        Check(geometry.HasWallOpening(target),"first successful wall read");
        Check(Graphics.Blits==start+1,"first call reads exactly once");
        Check(geometry.HasWallOpening(target)&&!geometry.HasDeskEdge(target)&&Graphics.Blits==start+1,"one cached read answers both roles");
        target.sprite.texture.Pixels=Opaque();target.sprite.texture.updateCount++;
        Check(!geometry.HasWallOpening(target)&&geometry.HasDeskEdge(target)&&Graphics.Blits==start+2,"in-place source update invalidates success cache");
        Check(!geometry.HasWallOpening(target)&&Graphics.Blits==start+2,"rejection cache prevents repeated GPU reads");
        target.sprite.texture.Pixels=Wall();target.sprite.texture.updateCount++;
        Check(geometry.HasWallOpening(target)&&Graphics.Blits==start+3,"in-place update recovers cached failure");
        target.sprite.texture=Texture(Opaque());
        Check(!geometry.HasWallOpening(target)&&Graphics.Blits==start+4,"texture reference replacement invalidates cache");
        target.sprite.texture=Texture(Wall());
        Check(geometry.HasWallOpening(target)&&Graphics.Blits==start+5,"second replacement recovers");
        geometry.Clear();Check(geometry.HasWallOpening(target)&&Graphics.Blits==start+6,"clear discards successful cache");
        target=Renderer(Wall());target.sprite.texture=null;
        Check(!geometry.HasWallOpening(target),"missing texture declines");target.sprite.texture=Texture(Wall());
        Check(geometry.HasWallOpening(target),"missing texture later arrives");
    }
    private static void TestReadback()
    {
        var geometry=new StoreArtGeometry();var target=Renderer(Wall());
        var previous=new RenderTexture();RenderTexture.active=previous;
        int acquired=RenderTexture.Acquired,released=RenderTexture.Released;
        Check(geometry.HasWallOpening(target),"successful readback");
        Check(RenderTexture.Acquired==acquired+1&&RenderTexture.Released==released+1,"successful temporary render texture released");
        Check(RenderTexture.active==previous&&Texture2D.LastReadback.Destroyed&&!target.sprite.texture.Destroyed,"success restores active and destroys only owned texture");
        foreach(bool failPixels in new[]{false,true})
        {
            geometry=new StoreArtGeometry();target=Renderer(Wall());Texture2D.FailRead=!failPixels;Texture2D.FailPixels=failPixels;
            acquired=RenderTexture.Acquired;released=RenderTexture.Released;int before=Graphics.Blits;
            Check(!geometry.HasWallOpening(target),"injected readback exception declines "+failPixels);
            Check(RenderTexture.Acquired==acquired+1&&RenderTexture.Released==released+1&&Texture2D.LastReadback.Destroyed&&RenderTexture.active==previous,"exception cleans owned resources "+failPixels);
            Texture2D.FailRead=Texture2D.FailPixels=false;
            Check(!geometry.HasWallOpening(target)&&Graphics.Blits==before+1,"failed read is cached "+failPixels);
            target.sprite.texture.updateCount++;
            Check(geometry.HasWallOpening(target)&&Graphics.Blits==before+2,"new contents retry exception result "+failPixels);
        }
        target=Renderer(Wall());var large=new Color32[1000*600];Array.Fill(large,new Color32(255,255,255,255));
        for(int y=0;y<H;y++)Array.Copy(target.sprite.texture.Pixels,y*W,large,(y+20)*1000+10,W);
        target.sprite.texture=Texture(large,1000,600);target.sprite.textureRect=new Rect(10,20,W,H);
        Check(new StoreArtGeometry().HasWallOpening(target),"textureRect crop excludes opaque atlas neighbors");
        foreach(Rect rect in new[]{new Rect(-1,0,W,H),new Rect(0,-1,W,H),new Rect(41,0,W,H),new Rect(0,61,W,H),new Rect(0,0,959,H)})
        {target.sprite.textureRect=rect;Check(!new StoreArtGeometry().HasWallOpening(target),"invalid texture crop rejected");}
        target=Renderer(Opaque());var redWall=Wall();for(int i=0;i<redWall.Length;i++){redWall[i].r=redWall[i].a;redWall[i].a=255;}
        target.sprite.associatedAlphaSplitTexture=Texture(redWall);geometry=new StoreArtGeometry();int calls=Graphics.Blits;
        Check(geometry.HasWallOpening(target),"split-alpha wall accepts red channel");
        Check(!geometry.HasDeskEdge(target)&&Graphics.Blits==calls+1,"split-alpha cached across role probes");
        target.sprite.associatedAlphaSplitTexture.Pixels=Opaque();target.sprite.associatedAlphaSplitTexture.updateCount++;
        Check(!geometry.HasWallOpening(target)&&Graphics.Blits==calls+2,"alpha updateCount invalidates cache");
        target.sprite.associatedAlphaSplitTexture=Texture(redWall);
        Check(geometry.HasWallOpening(target)&&Graphics.Blits==calls+3,"alpha texture reference invalidates failure");
        target.sprite.associatedAlphaSplitTexture=Texture(new Color32[2],2,1);
        Check(!geometry.HasWallOpening(target)&&Graphics.Blits==calls+3,"mismatched split texture rejected before GPU");
    }
    private static void TestDeskDiagnostics()
    {
        var geometry=new StoreArtGeometry();int start=Graphics.Blits;
        Check(geometry.DescribeDesk(null).Contains("MatchesCanvas: renderer is null"),"diagnostic null gate");
        Check(geometry.DescribeDesk(new SpriteRenderer()).Contains("MatchesCanvas: sprite is null"),"diagnostic missing sprite gate");
        var target=Renderer(Desk());target.flipX=true;
        Check(geometry.DescribeDesk(target).Contains("MatchesCanvas: rejected; flipX=True"),"diagnostic reports canvas mismatch");
        target.flipX=false;
        Check(geometry.DescribeDesk(target).Contains("no current cached result")&&Graphics.Blits==start,"diagnostic does not initiate measurement");
        target.sprite.vertices=null;
        Check(!geometry.HasDeskEdge(target)&&geometry.DescribeDesk(target).Contains("mesh: rejected")&&Graphics.Blits==start,"diagnostic identifies mesh rejection without GPU");
        target=Renderer(Desk());target.sprite.textureRect=new Rect(-1,0,W,H);
        Check(!geometry.HasDeskEdge(target)&&geometry.DescribeDesk(target).Contains("readback: rejected")&&Graphics.Blits==start,"diagnostic identifies readback validation rejection");
        var pixels=Desk();SetTop(pixels,480,300,239);target=Renderer(pixels);
        Check(!geometry.HasDeskEdge(target),"diagnostic fixture fails alpha inspection");
        string reason=geometry.DescribeDesk(target);
        Check(reason.Contains("Inspect: desk alpha=239")&&reason.Contains("x=480, top-y=300")&&reason.Contains("channel=source.a"),"diagnostic retains actual failing pixel and channel");
        Check(geometry.DescribeDesk(target)==reason&&Graphics.Blits==start+1,"repeated diagnostic never rereads GPU");
        foreach(bool failPixels in new[]{false,true})
        {
            target=Renderer(Desk());Texture2D.FailRead=!failPixels;Texture2D.FailPixels=failPixels;
            try { Check(!geometry.HasDeskEdge(target),"diagnostic read exception fixture "+failPixels); }
            finally { Texture2D.FailRead=Texture2D.FailPixels=false; }
            int calls=Graphics.Blits;reason=geometry.DescribeDesk(target);
            Check(reason.Contains("exception at readback")&&reason.Contains(failPixels?"GetPixels32 failure":"ReadPixels failure"),"diagnostic retains exception stage and message "+failPixels);
            Check(!geometry.HasDeskEdge(target)&&geometry.DescribeDesk(target)==reason&&Graphics.Blits==calls,"diagnostic preserves cached exception behavior "+failPixels);
            target.sprite.texture.updateCount++;
            Check(geometry.DescribeDesk(target).Contains("no current cached result")&&Graphics.Blits==calls,"diagnostic refuses stale texture-version reason "+failPixels);
            Check(geometry.HasDeskEdge(target)&&geometry.DescribeDesk(target).Contains("Inspect: desk accepted")&&Graphics.Blits==calls+1,"normal measurement refreshes diagnostic after update "+failPixels);
        }
        geometry.Clear();int after=Graphics.Blits;
        Check(geometry.DescribeDesk(target).Contains("no current cached result")&&Graphics.Blits==after,"diagnostic honors cache clear without reading");
        target.sprite.texture=null;
        Check(geometry.DescribeDesk(target).Contains("readback: source texture is null")&&Graphics.Blits==after,"diagnostic identifies absent source without reading");
    }

    private static void TestNative(string folder)
    {
        foreach(string variant in new[]{"Originals","Skin"})foreach(string role in new[]{"wall","wall2","desk"})
        {
            string label=variant+"-"+role;byte[] a=File.ReadAllBytes(Path.Combine(folder,label+".alpha"));
            Check(a.Length==W*H,"actual sample byte length "+label);var pixels=new Color32[a.Length];
            for(int i=0;i<a.Length;i++)pixels[i]=new Color32(0,0,0,a[i]);
            bool isWall=role!="desk";Flags(pixels,isWall,!isWall,"actual Inspect "+label);
            var target=Renderer(pixels,variant=="Skin"?"Azusa.bound."+role:role);var geometry=new StoreArtGeometry();
            Check(geometry.HasWallOpening(target)==isWall,"actual HasWallOpening "+label);
            Check(geometry.HasDeskEdge(target)==!isWall,"actual HasDeskEdge "+label);
        }
    }
}
