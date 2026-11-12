using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using GlassCounterPortrait;

internal static class ViewTests
{
    private static int assertions;
    private static void Check(bool value,string text) { assertions++; if(!value) throw new Exception("FAIL: "+text); }
    private static bool Near(float a,float b) => Math.Abs(a-b)<.00001f;

    private static int Main()
    {
        try
        {
            var f=new Fixture();
            Check(f.View.TryGetWorldRect(out Rect r),"native wall produces a usable opening");
            Check(Near(r.xMin,-1.56f)&&Near(r.xMax,1.59f)&&Near(r.yMin,-.59f)&&Near(r.yMax,2.7f),
                "opening pixel edges map to native world coordinates");
            Check(f.Root.scene.RootQueries==0,"direct game wall reference avoids fallback traversal");
            f.Wall.sprite.name="Azusa.bound.wall";
            Check(f.View.TryGetWorldRect(out r),"Azusa renamed wall preserves the usable opening");
            f.Wall.sprite.name="Azusa.bound.wall2";
            Check(f.View.TryGetWorldRect(out r),"Azusa faucet wall preserves the usable opening");
            f.Wall.sprite.name="unrelated_skin_name";
            Check(f.View.TryGetWorldRect(out r),"geometry support does not depend on a skin prefix");
            f.Wall.sprite.GeometryValid=false;
            Check(!f.View.TryGetWorldRect(out r),"covered or shifted opening is not trusted");
            f.Wall.sprite.GeometryValid=true;
            Check(f.View.TryGetWorldRect(out r),"corrected alpha geometry recovers on same provider");
            f.Wall.sprite.pivot=new Vector2(300,200);
            Check(!f.View.TryGetWorldRect(out r),"reframed skin with wrong pivot is rejected");
            f.Wall.sprite.pivot=new Vector2(480,270);
            Check(f.View.TryGetWorldRect(out r),"corrected metadata restores usability");
            Sprite art=f.Wall.sprite;
            f.Wall.sprite=null;
            Check(!f.View.TryGetWorldRect(out r),"late sprite temporarily declines opening");
            f.Wall.sprite=art;
            Check(f.View.TryGetWorldRect(out r),"late sprite arrival restores opening");
            f.Wall.enabled=false;
            Check(!f.View.TryGetWorldRect(out r),"hidden wall does not expose an opening constraint");
            f.Wall.enabled=true;
            f.Wall.transform.localRotation=Quaternion.Euler(0,0,15);
            Check(!f.View.TryGetWorldRect(out r),"slanted replacement is not treated as a rectangular opening");
            f.Wall.transform.localRotation=Quaternion.Euler(0,0,0);
            f.Wall.transform.localPosition=new Vector3(2,1,0);
            Check(f.View.TryGetWorldRect(out r)&&Near(r.xMin,.44f)&&Near(r.yMin,.41f),
                "window follows current axis-aligned world transform");

            f=new Fixture(false);
            Check(!f.View.TryGetWorldRect(out r)&&f.Root.scene.RootQueries==1,
                "missing wall attempts one fallback discovery");
            f.AddWall();
            Time.unscaledTime=.5f;
            Check(!f.View.TryGetWorldRect(out r)&&f.Root.scene.RootQueries==1,
                "fallback discovery is throttled while waiting");
            Time.unscaledTime=1f;
            Check(f.View.TryGetWorldRect(out r)&&f.Root.scene.RootQueries==2,
                "late wall is discovered on next allowed probe");
            int queries=f.Root.scene.RootQueries;
            for(int i=0;i<10;i++) f.View.TryGetWorldRect(out r);
            Check(f.Root.scene.RootQueries==queries,"bound wall avoids subsequent traversals");

            f=new Fixture(false);
            Check(!f.View.TryGetWorldRect(out r),"no wall at initial check");
            f.Store.wallRenderer=f.AddWall();
            Check(f.View.TryGetWorldRect(out r),"late direct reference can recover before next fallback probe");
            var old=f.Store.wallRenderer;
            var replacement=f.AddWall();
            replacement.transform.localPosition=new Vector3(0,1,0);
            f.Store.wallRenderer=replacement;
            Check(f.View.TryGetWorldRect(out r)&&Near(r.yMax,3.7f),
                "new direct reference replaces a still-live old wall");
            UnityEngine.Object.Destroy(old);
            UnityEngine.Object.Destroy(replacement);
            f.AddWall();
            Time.unscaledTime=1f;
            Check(f.View.TryGetWorldRect(out r)&&Near(r.yMax,2.7f),
                "destroyed direct reference falls back to replacement scene wall");

            f=new Fixture(false);
            var first=f.AddWall();
            var extra=f.AddWall();
            Check(!f.View.TryGetWorldRect(out r),"ambiguous scene-only wall anchors are rejected");
            UnityEngine.Object.Destroy(extra);
            Time.unscaledTime=1f;
            Check(f.View.TryGetWorldRect(out r),"ambiguous scene can recover when only one wall remains");
            Check(!first.Destroyed,"window lookup never edits or destroys a skin wall");
            Console.WriteLine("PASS: "+assertions+" portrait-window compatibility assertions (actual ViewBounds; controlled Unity/geometry boundaries).");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e);return 1; }
    }

    private sealed class Fixture
    {
        public readonly GameObject Root=new GameObject("root");
        public readonly StoreUIManager Store;
        public readonly PortraitViewBounds View;
        public SpriteRenderer Wall;
        public Fixture(bool initialWall=true)
        {
            Time.unscaledTime=0;
            Root.scene=new Scene(new[]{Root});
            Store=Root.AddComponent<StoreUIManager>();
            if(initialWall) Store.wallRenderer=AddWall();
            View=new PortraitViewBounds(Store);
        }
        public SpriteRenderer AddWall()
        {
            var host=new GameObject("EmporiumWall");host.transform.SetParent(Root.transform,false);
            Wall=host.AddComponent<SpriteRenderer>();
            Wall.sprite=new Sprite {name="wall",rect=new Rect(0,0,960,540),pivot=new Vector2(480,270),pixelsPerUnit=100,
                bounds=new Bounds(new Vector3(0,0,0),new Vector3(9.6f,5.4f,0))};
            return Wall;
        }
    }
}
