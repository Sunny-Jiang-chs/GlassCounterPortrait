using System;
using GlassCounterPortrait;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class AutoPlacementTests
{
    private static int assertions;

    private static int Main()
    {
        try
        {
            TestPlans();
            TestProvider();
            TestConfiguredScale();
            TestExtensionPlacement();
            Console.WriteLine("PASS: " + assertions + " automatic-placement assertions (actual placement source; controlled Unity/Game boundaries).");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static Bounds Box(float low, float high)
    {
        return new Bounds(new Vector3(.2f, (low + high) * .5f, 0f), new Vector3(2f, high - low, 0f));
    }

    private static Bounds Box(float width, float low, float high)
    {
        return new Bounds(new Vector3(.2f, (low + high) * .5f, 0f), new Vector3(width, high - low, 0f));
    }

    private static void TestPlans()
    {
        Bounds canvas = Box(-2f, 2f);
        Bounds halfBody = Box(-.1f, 1.2f); // Most of the canvas below it is transparent.
        PortraitProfile p;
        Check(!PortraitAutoPlacement.IsLongPortrait(canvas, halfBody) &&
            PortraitAutoPlacement.IsLongPortrait(canvas, Box(2f, -1f, 1f)),
            "visible silhouette length separates short and long portraits");
        Bounds artCanvas = Box(1152f, 0f, 844f);
        Bounds originalNarrow = Box(404f, 188f, 844f);
        Check(!PortraitAutoPlacement.IsLongPortrait(artCanvas, originalNarrow),
            "measured narrow upper_b half-body is not mistaken for a long portrait");
        Check(!PortraitAutoPlacement.IsLongPortrait(Box(1152f, 0f, 1728f), originalNarrow),
            "adding transparent rows does not turn a half-body picture into a long portrait");
        Check(PortraitAutoPlacement.IsLongPortrait(Box(1152f, 0f, 1216f), Box(658f, 188f, 1216f)) &&
            PortraitAutoPlacement.IsLongPortrait(Box(1152f, 0f, 1728f), Box(654f, 188f, 1680f)),
            "measured thigh extension and full-body assets are both long portraits");
        Check(PortraitAutoPlacement.TryPlan(artCanvas, originalNarrow, false, 0f, .001f,
            -.03f, 2.64f, 1.4f, out p), "narrow half-body still uses the crop-hiding policy");
        Range(artCanvas, originalNarrow, false, 0f, .001f, p, out float narrowBottom, out float narrowTop);
        Check(Near(narrowBottom, -.03f) && narrowTop <= 2.64001f,
            "narrow half-body cut edge cannot float above the counter");
        Bounds nativeCanvas = new Bounds(new Vector3(0f, 0f, 0f), new Vector3(2.88f, 2.11f, 0f));
        Bounds nativeWanted = new Bounds(new Vector3(0f, -.295f, 0f), new Vector3(1.28f, 1.52f, 0f));
        Check(!PortraitAutoPlacement.IsLongPortrait(nativeCanvas, nativeWanted),
            "native wanted5 half-body is short despite a tall narrow silhouette");
        Check(PortraitAutoPlacement.TryPlan(nativeCanvas, nativeWanted, false, 1.582904f, 1f,
            -.03f, 2.64f, 1.4f, out p), "native half-body has a safe 140 percent plan");
        Range(nativeCanvas, nativeWanted, false, 1.582904f, 1f, p, out narrowBottom, out narrowTop);
        Check(Near(narrowBottom, -.03f) && narrowTop <= 2.64001f,
            "native wanted5 cut edge remains hidden below the actual Desk y269 boundary");
        Check(PortraitAutoPlacement.TryPlan(canvas, halfBody, false, .6f, 1f, -.03f, 2.64f, 1.4f, out p)
            && Near(PortraitAutoPlacement.DefaultScale, 1.4f),
            "half-body portrait with transparent bottom can be planned");
        Check(Near(p.Scale, 1.4f) && Near(p.OffsetX, 0f), "automatic plan enlarges to 140 percent without horizontal motion");
        Range(canvas, halfBody, false, .6f, 1f, p, out float bottom, out float top);
        Check(Near(bottom, -.03f), "actual half-body edge reaches beneath the opaque desk instead of using the transparent canvas edge");
        Check(top <= 2.64001f && p.OffsetY <= 0f, "half-body head remains inside opening and displacement is downward");

        Bounds tall = Box(-.8f, 3f);
        Check(PortraitAutoPlacement.TryPlan(canvas, tall, false, 0f, 1f, -.03f, 2.64f, 1.4f, out p),
            "a tall enlarged portrait can be placed");
        Range(canvas, tall, false, 0f, 1f, p, out bottom, out top);
        Check(Near(top, 2.64f) && bottom <= -.03f, "head ceiling takes precedence while body cutoff remains hidden");

        Bounds fullBody = Box(-3f, 1.5f);
        Check(PortraitAutoPlacement.TryPlan(Box(-4f, 3f), fullBody, false, 0f, 1f, -.03f, 2.64f, 1.4f, out p),
            "already grounded full-body portrait can be placed");
        Check(Near(p.OffsetY, 0f) && Near(p.Scale, 1.4f), "an already low full-body picture is never pulled upward to the desk");

        Bounds longAboveCounter = Box(2f, -.5f, 2.5f);
        Check(PortraitAutoPlacement.TryPlan(Box(-2f, 3f), longAboveCounter, false,
            0f, 1f, -.03f, 2.64f, 1.4f, out p),
            "long portrait remains anchored to the outside counter scene");
        Range(Box(-2f, 3f), longAboveCounter, false, 0f, 1f, p, out bottom, out top);
        Check(top <= 2.64001f && bottom < -.03f,
            "long portrait protects the head without pulling its legs up to the counter edge");

        Bounds pivotCanvas = Box(-1f, 5f);
        Bounds pivotVisible = Box(1f, 3f);
        Check(PortraitAutoPlacement.TryPlan(pivotCanvas, pivotVisible, false, 0f, 1f, -.03f, 2.64f, 1.4f, out p),
            "non-centered sprite pivot is supported through actual local coordinates");
        Range(pivotCanvas, pivotVisible, false, 0f, 1f, p, out bottom, out top);
        Check(bottom <= -.03f && Near(top, 2.64f), "off-center pivot still grounds the visible body and protects its head");

        Bounds flippedVisible = Box(-2f, -.4f);
        Check(PortraitAutoPlacement.TryPlan(canvas, flippedVisible, true, 0f, 1f, -.03f, 2.64f, 1.4f, out p),
            "vertically flipped content is supported");
        Range(canvas, flippedVisible, true, 0f, 1f, p, out bottom, out top);
        Check(Near(bottom, -.03f) && top <= 2.64001f, "flipY uses the visible post-flip bottom");

        Check(PortraitAutoPlacement.TryPlan(canvas, Box(-1f, 1f), false, 1.2f, -2f, -.03f, 2.64f, 1.4f, out p),
            "negative parent vertical scale is supported");
        Range(canvas, Box(-1f, 1f), false, 1.2f, -2f, p, out bottom, out top);
        Check(p.OffsetY > 0f && bottom <= -.03f && Near(top, 2.64f),
            "negative scale uses positive local offset to move downward in world space");

        Check(PortraitAutoPlacement.TryPlan(canvas, halfBody, true, .6f, -2f, -.03f, 2.64f, 1.4f, out p),
            "flipY and negative parent scale combine correctly");
        Range(canvas, halfBody, true, .6f, -2f, p, out bottom, out top);
        Check(bottom <= -.03f && top <= 2.64001f && p.OffsetY >= 0f,
            "combined flips preserve world-space down-only and coverage constraints");

        Check(!PortraitAutoPlacement.TryPlan(Box(0, 0), halfBody, false, 0, 1, -.03f, 2.64f, 1.4f, out p)
            && p.IsDefault, "zero-height canvas safely declines placement");
        Check(!PortraitAutoPlacement.TryPlan(canvas, Box(1, 1), false, 0, 1, -.03f, 2.64f, 1.4f, out p),
            "empty visible content safely declines placement");
        Check(!PortraitAutoPlacement.TryPlan(canvas, halfBody, false, 0, 0, -.03f, 2.64f, 1.4f, out p),
            "zero vertical world scale cannot divide into an offset");
        Check(!PortraitAutoPlacement.TryPlan(canvas, halfBody, false, float.NaN, 1, -.03f, 2.64f, 1.4f, out p)
            && !PortraitAutoPlacement.TryPlan(canvas, halfBody, false, 0, 1, -.03f, 2.64f, float.PositiveInfinity, out p),
            "non-finite resting pose or zoom is rejected");
        Check(!PortraitAutoPlacement.TryPlan(canvas, halfBody, false, 0, 1, 1, 1, 1.4f, out p)
            && !PortraitAutoPlacement.TryPlan(canvas, halfBody, false, 0, 1, -.03f, 2.64f, 5f, out p),
            "inverted opening or unsupported zoom is rejected");
    }

    private static void TestProvider()
    {
        var f = new Fixture();
        PortraitProfile initial, moved;
        Check(f.Placer.TryCreate(f.Source, 1.4f, out initial), "native-layout provider produces a placement");
        Range(f.Source.sprite.bounds, f.Content.Visible, false, .6f, 1f, initial, out float bottom, out float top);
        Check(Near(bottom, -.03f), "native desk y269 means world y0.01 minus 0.04 overlap, not the lower wall opening");
        f.Source.transform.localPosition = new Vector3(9f, -7f, 0f);
        Check(f.Placer.TryCreate(f.Source, 1.4f, out moved) && Same(initial, moved),
            "current portrait movement is not baked into its automatic profile");
        f.Path.transform.localPosition = new Vector3(13f, 8f, 0f);
        Check(f.Placer.TryCreate(f.Source, 1.4f, out moved) && Same(initial, moved),
            "RightLeave movement still uses its lastSrcPosition dock point");
        f.Path.lastSrcPosition = new Vector3(0f, 1f, 0f);
        Check(f.Placer.TryCreate(f.Source, 1.4f, out moved) && moved.OffsetY < initial.OffsetY,
            "a changed canonical dock pose is respected rather than ignored");

        f = new Fixture(); f.Path.transform.localScale = new Vector3(1, -2, 1); f.Source.flipY = true;
        bool reversedPlan = f.Placer.TryCreate(f.Source, 1.4f, out moved);
        Range(f.Source.sprite.bounds, f.Content.Visible, true, .6f, -2f, moved, out bottom, out top);
        Check(reversedPlan && moved.OffsetY > 0f && bottom <= -.03f && top <= 2.64001f,
            "provider passes flipY and the actual negative parent scale into world-space placement");

        f = new Fixture();
        f.Source.transform.SetParent(f.Root.transform, false);
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "unexpected portrait parent does not guess native path semantics");
        f = new Fixture(); f.Path.relative = true;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "relative path mode is safely rejected");
        f = new Fixture(); f.Path.isLocal = true;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "local path mode is safely rejected");
        f = new Fixture(); f.Desk.sprite.name = "Azusa.bound.desk";
        Check(f.Placer.TryCreate(f.Source, 1.4f, out moved) && Near(moved.Scale,1.4f),
            "renamed compatible Azusa desk still allows automatic 140 percent placement");
        f.Desk.sprite.name = "another_skin_any_name";
        Check(f.Placer.TryCreate(f.Source, 1.4f, out moved), "compatible artwork is accepted by geometry independent of skin prefix");
        f.Desk.sprite.GeometryValid=false;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "a desk without the verified covering alpha is rejected");
        int searches=f.Root.scene.RootQueries;
        f.Desk.sprite.GeometryValid=true;
        Check(f.Placer.TryCreate(f.Source, 1.4f, out moved), "corrected skin geometry recovers without recreating the provider");
        Check(f.Root.scene.RootQueries==searches, "geometry recovery does not repeat scene traversal");
        f = new Fixture(); f.Desk.sprite.pivot = new Vector2(400, 270);
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "desk pivot mismatch is safely rejected");
        f.Desk.sprite.pivot=new Vector2(480,270);
        Check(f.Placer.TryCreate(f.Source,1.4f,out moved), "corrected desk metadata recovers without permanent rejection");
        f = new Fixture(); f.Desk.sortingOrder = 1;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "desk behind the portrait cannot be used as the covering surface");
        f = new Fixture(); f.Source.transform.localRotation = Quaternion.Euler(0, 0, 30);
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "non-axis-aligned source rotation is safely rejected");
        f = new Fixture(); f.Desk.transform.localRotation = Quaternion.Euler(0, 0, 15);
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "sloping desk edge is not replaced with an unsafe horizontal anchor");
        f = new Fixture(); f.Content.Available = false;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "unavailable silhouette does not silently use transparent canvas bounds");
        f = new Fixture(); f.Opening.Available = false;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "unknown window opening safely declines placement");
        f = new Fixture(); f.Desk.enabled = false;
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "hidden desk cannot promise to hide a half-body cut edge");
        f = new Fixture(); f.AddDesk();
        Check(!f.Placer.TryCreate(f.Source, 1.4f, out moved), "ambiguous duplicate desks are rejected");
        searches=f.Root.scene.RootQueries;
        f.Placer.TryCreate(f.Source,1.4f,out moved);
        Check(f.Root.scene.RootQueries==searches,"ambiguous desk discovery retries are throttled");
        f = new Fixture();
        Sprite lateDeskArt = f.Desk.sprite;
        f.Desk.sprite = null;
        bool waitingForDesk = !f.Placer.TryCreate(f.Source, 1.4f, out moved);
        f.Desk.sprite = lateDeskArt;
        Check(waitingForDesk && f.Placer.TryCreate(f.Source, 1.4f, out moved),
            "a desk whose sprite loads late recovers instead of being permanently rejected");
        f = new Fixture();
        Check(f.Placer.TryCreate(f.Source,1.4f,out initial),"original desk is initially usable before replacement");
        UnityEngine.Object.Destroy(f.Desk);
        f.AddDesk().sprite.name="Azusa.bound.desk";
        Time.unscaledTime=1f;
        Check(f.Placer.TryCreate(f.Source,1.4f,out moved) && Same(initial,moved),
            "destroyed desk reference is reacquired and replacement keeps the same placement");
    }

    private static void TestConfiguredScale()
    {
        var f = new Fixture();
        PortraitProfile profile;
        Check(f.Placer.TryCreate(f.Source, 1.25f, out profile), "provider accepts a configured 125 percent target for a half-body image");
        Range(f.Source.sprite.bounds, f.Content.Visible, false, .6f, 1f, profile, out float bottom, out float top);
        Check(Near(profile.Scale, 1.25f) && Near(bottom, -.03f) && top <= 2.64001f && profile.OffsetY <= 0f,
            "125 percent half-body fitting retains the requested scale and hides its cut edge below the native desk");

        f = new Fixture();
        f.Source.sprite.bounds = Box(-4f, 3f);
        f.Content.Visible = Box(-3f, 1.5f);
        Check(f.Placer.TryCreate(f.Source, 1.25f, out profile), "provider accepts a configured 125 percent target for a grounded full-body image");
        Range(f.Source.sprite.bounds, f.Content.Visible, false, .6f, 1f, profile, out bottom, out top);
        Check(Near(profile.Scale, 1.25f) && Near(profile.OffsetY, 0f) && bottom <= -.03f && top <= 2.64001f,
            "125 percent grounded full-body image keeps its native resting position and safe headroom");
        f.Content.Visible = Box(-3f, 3f);
        Check(f.Placer.TryCreate(f.Source, 1.25f, out profile), "125 percent full-body image exceeding the opening can still be planned");
        Range(f.Source.sprite.bounds, f.Content.Visible, false, .6f, 1f, profile, out bottom, out top);
        Check(Near(profile.Scale, 1.25f) && profile.OffsetY < 0f && Near(top, 2.64f) && bottom <= -.03f,
            "125 percent tall image moves downward to protect its head without changing the target scale");
    }

    private static void Range(Bounds canvas, Bounds visible, bool flipY, float rest, float units,
        PortraitProfile profile, out float bottom, out float top)
    {
        float first = visible.min.y, second = visible.max.y;
        if (flipY) { first = -first; second = -second; }
        float a = rest + (first * profile.Scale + profile.OffsetY * canvas.size.y) * units;
        float b = rest + (second * profile.Scale + profile.OffsetY * canvas.size.y) * units;
        bottom = Math.Min(a, b); top = Math.Max(a, b);
    }

    private static void TestExtensionPlacement()
    {
        var f = new Fixture();
        var extended = new Sprite { name="extended", bounds=Box(-4f,2f) };
        var request = new PortraitPresentation(extended,"long-art",new Rect(-1.56f,-.54f,3.15f,3.24f));
        PortraitProfile p;
        Check(f.Placer.TryCreate(f.Source,1.4f,request.Sprite,out p),"extension image uses the native stable portrait path");
        Check(f.Content.LastSprite==extended,"extension measures the actual presented sprite instead of the native cropped image");
        Range(extended.bounds,f.Content.Visible,false,.6f,1f,p,out float bottom,out float top);
        Check(Near(bottom,-.03f),"extension window cutoff does not move the portrait below the outside counter edge");
        Check(top<=2.64001f && Near(p.Scale,1.4f),"extension keeps 140 percent and native head-room constraint");
        Check(f.Placer.TryCreate(f.Source,1f,request.Sprite,out p),"original-size action can use the same extension image");
        Range(extended.bounds,f.Content.Visible,false,.6f,1f,p,out bottom,out top);
        Check(Near(bottom,-.03f) && Near(p.Scale,1f),"100 percent extension action still aligns with the outside counter");
        f.Desk.sprite.GeometryValid=false;
        Check(!f.Placer.TryCreate(f.Source,1.4f,request.Sprite,out p),"extension cannot bypass the outside counter geometry check");
        Check(!f.Placer.TryCreate(f.Source,1.4f,out p),"base-only placement still rejects an unverified desk skin");
        f.Desk.sortingOrder=42;
        f.Desk.sprite=null;
        f.Desk.enabled=false;
        f.Opening.Available=false;
        Check(!f.Placer.TryCreate(f.Source,1.4f,request.Sprite,out p),"extension cannot replace the outside wall observer bounds");
        f.Path.relative=true;
        Check(!f.Placer.TryCreate(f.Source,1.4f,request.Sprite,out p),"extension cannot bypass native stable-path safety");
        f=new Fixture();
        f.Desk.sprite.GeometryValid=true;
        f.Placer.TryCreate(f.Source,1.4f,out p);
        Range(f.Source.sprite.bounds,f.Content.Visible,false,.6f,1f,p,out bottom,out top);
        Check(Near(bottom,-.03f) && f.Content.LastSprite==f.Source.sprite,"base-only fitting uses the outside counter and source measurement");
    }
    private static bool Same(PortraitProfile a, PortraitProfile b)
    { return Near(a.Scale, b.Scale) && Near(a.OffsetX, b.OffsetX) && Near(a.OffsetY, b.OffsetY); }
    private static bool Near(float a, float b) { return Math.Abs(a - b) < .00001f; }
    private static void Check(bool value, string message)
    { assertions++; if (!value) throw new Exception("FAIL: " + message); }

    private sealed class Fixture
    {
        public readonly GameObject Root = new GameObject("StoreRoot");
        public readonly StoreUIManager Store;
        public readonly SpriteRenderer Source;
        public readonly SpriteRenderer Desk;
        public readonly GoToTransform Path;
        public readonly PortraitContentBounds Content;
        public readonly PortraitViewBounds Opening;
        public readonly PortraitAutoPlacement Placer;
        public Fixture()
        {
            Time.unscaledTime = 0;
            Root.scene = new Scene(new[] { Root });
            Store = Root.AddComponent<StoreUIManager>();
            var pathHost = new GameObject("RightLeave"); pathHost.transform.SetParent(Root.transform, false);
            Path = pathHost.AddComponent<GoToTransform>(); Path.lastSrcPosition = new Vector3(0, .6f, 0);
            var imageHost = new GameObject("ClientImage"); imageHost.transform.SetParent(pathHost.transform, false);
            Source = imageHost.AddComponent<SpriteRenderer>();
            Source.sprite = new Sprite { bounds = Box(-2, 2) };
            StoreClientMono.Instance = new StoreClientMono { image = Source, pathRight = Path };
            Desk = AddDesk();
            Content = new PortraitContentBounds { Visible = Box(-.1f, 1.2f) };
            Opening = new PortraitViewBounds { Opening = new Rect(-1.56f, -.59f, 3.15f, 3.29f) };
            Placer = new PortraitAutoPlacement(Store, Content, Opening);
        }
        public SpriteRenderer AddDesk()
        {
            var host = new GameObject("Desk"); host.transform.SetParent(Root.transform, false);
            var result = host.AddComponent<SpriteRenderer>();
            result.sortingOrder = 5;
            result.sprite = new Sprite { name = "desk", rect = new Rect(0, 0, 960, 540),
                pivot = new Vector2(480, 270), pixelsPerUnit = 100, bounds = Box(-2.7f, 2.7f) };
            return result;
        }
    }
}
