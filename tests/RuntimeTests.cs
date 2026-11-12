using System;
using System.Reflection;
using GlassCounterPortrait;
using UnityEngine;

// Compiles the actual PortraitRuntime against controlled API boundary shims.
// This verifies control flow and ownership, not Unity/GPU drawing or real input.
internal static class RuntimeTests
{
    private static int count;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Check(bool value, string message)
    {
        count++;
        if (!value) throw new Exception("FAIL: " + message);
    }

    private static void Near(float actual, float expected, string message)
    {
        Check(Math.Abs(actual - expected) < .0001f, message + " (got " + actual + ", expected " + expected + ")");
    }

    private static T Field<T>(PortraitRuntime runtime, string name)
    {
        return (T)typeof(PortraitRuntime).GetField(name, Private).GetValue(runtime);
    }

    private static void Call(PortraitRuntime runtime, string method, params object[] args)
    {
        typeof(PortraitRuntime).GetMethod(method, Private).Invoke(runtime, args);
    }

    private static void Frame(PortraitRuntime runtime)
    {
        Time.unscaledTime += .1f;
        Call(runtime, "LateUpdate");
        Input.NextFrame();
        KeyBindHelper.SecondaryDown = false;
    }

    private static SpriteRenderer Display(PortraitRuntime runtime)
    {
        return Field<SpriteRenderer>(runtime, "display");
    }

    private static StoreUIManager NewStore()
    {
        var store = new StoreUIManager();
        store.gameObject = new GameObject("store");
        store.shootingCamera = new GameObject("observerCamera");
        store.shootingCamera.AddComponent<Camera>();
        store.zoomUI = new GameObject("nativeZoomHints");
        store.blackscreen = new Behaviour { gameObject = new GameObject("black") };
        store.blackscreen.gameObject.SetActive(false);
        store.escapeUIManager = new EscapeUIManager { menuPanel = new GameObject("escape") };
        store.escapeUIManager.menuPanel.SetActive(false);
        store.gameOptionUIManager = new GameOptionUIManager();
        store.magnifyPanFactor = .08f;
        store.magnifyBreathAmplitudeX = .02f;
        store.magnifyBreathAmplitudeY = .035f;
        StoreUIManager.Instance = store;
        return store;
    }

    private static SpriteRenderer NewSource(string key)
    {
        var go = new GameObject("nativeCustomer");
        var source = go.AddComponent<SpriteRenderer>();
        source.sprite = new Sprite { name = key, bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
        source.sortingOrder = 2;
        source.sortingLayerID = 7;
        source.sharedMaterial = new object();
        StoreClientMono.Instance = new StoreClientMono { image = source };
        return source;
    }

    private static int Main(string[] args)
    {
        try
        {
            ProfilePersistence.Seed = new ProfileStore();
            ProfilePersistence.Seed.Set("A", 2f, .1f, .2f);
            ProfilePersistence.Seed.Set("B", 1.3f, -.2f, .15f);
            PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
            CustomUIManager.Instance = new CustomUIManager();
            StoreUIManager store = NewStore();
            SpriteRenderer source = NewSource("A");
            var log = new ModLog();
            var runtime = new PortraitRuntime();
            runtime.Initialize(log);

            Frame(runtime);
            if (Array.IndexOf(args, "--exit-regression") < 0)
            {
                Check(Display(runtime) != null, "saved portrait applies in normal gameplay without opening observer");
                Near(Display(runtime).transform.localScale.x, 2f, "normal gameplay uses saved per-image zoom");
                Near(Display(runtime).transform.localPosition.x, .2f, "normal gameplay uses saved offset normalized to image width");
                Check(source.forceRenderingOff, "private display owns rendering while native renderer is suppressed");
                Near(source.transform.localScale.x, 1f, "native scale remains unchanged");
                Near(source.transform.localPosition.x, 0f, "native position remains unchanged");
                Check(Field<PortraitToolbar>(runtime, "toolbar") == null, "normal mode does not create editing toolbar");
            }

            store.isMagnifyingMode = true;
            Frame(runtime);
            Check(Field<PortraitToolbar>(runtime, "toolbar") != null, "observer creates editing toolbar");
            Near(store.magnifyPanFactor, 0f, "observer suspends decorative camera drift");
            Check(!store.zoomUI.activeSelf, "observer suppresses obsolete native two-step hint");
            Call(runtime, "ChangeProfile", 1.8f, .12f, .15f);
            Near(Display(runtime).transform.localScale.x, 1.8f, "editing changes displayed zoom");
            Near(Display(runtime).transform.localPosition.x, .24f, "editing changes displayed position");
            var editedDisplay = Display(runtime);

            KeyBindHelper.SecondaryDown = true;
            Frame(runtime);
            Check(store.ExitCalls == 1, "right click requests exactly one native exit");
            Check(ReferenceEquals(Display(runtime), editedDisplay), "exit request retains adjusted visual through asynchronous transition");
            Check(!editedDisplay.Destroyed && source.forceRenderingOff, "exit does not restore unadjusted source");
            Check(Field<PortraitToolbar>(runtime, "toolbar") == null, "exit removes editing controls");
            Near(store.magnifyPanFactor, .08f, "exit restores original camera drift");
            Near(store.magnifyBreathAmplitudeY, .035f, "exit restores camera breathing");
            Frame(runtime);
            Check(store.ExitCalls == 1, "pending native exit does not repeatedly trigger");
            store.isMagnifyingMode = false;
            Frame(runtime);
            Check(ReferenceEquals(Display(runtime), editedDisplay), "completed exit keeps same adjusted display in normal gameplay");
            Near(Display(runtime).transform.localScale.x, 1.8f, "normal gameplay retains just-edited scale");
            Near(Display(runtime).transform.localPosition.x, .24f, "normal gameplay retains just-edited horizontal offset");
            Near(Display(runtime).transform.localPosition.y, .6f, "normal gameplay retains just-edited vertical offset");

            source.color = new Color(.2f, .3f, .4f, .5f);
            source.transform.localPosition = new Vector3(2, 1, 0);
            Frame(runtime);
            Check(Display(runtime).color.Equals(source.color), "native arrival/leaving tint still propagates");
            Check(Display(runtime).transform.parent == source.transform, "display follows original walking/idle transform");
            Near(source.transform.localPosition.x, 2f, "runtime does not overwrite native walking position");
            source.transform.localPosition = Vector3.zero;

            source.sprite = new Sprite { name = "B", bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
            Frame(runtime);
            Check(editedDisplay.Destroyed || editedDisplay.gameObject.Destroyed, "switching actual sprite releases obsolete display");
            Near(Display(runtime).transform.localScale.x, 1.3f, "different portrait uses its own zoom");
            Near(Display(runtime).transform.localPosition.x, -.4f, "different portrait uses its own offset");
            source.sprite = new Sprite { name = "A", bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
            Frame(runtime);
            Near(Display(runtime).transform.localScale.x, 1.8f, "another customer reusing same image receives last edit");

            var beforeShooting = Display(runtime);
            store.isShootingMode = true;
            Frame(runtime);
            Check(Display(runtime) == null, "shooting releases presentation override");
            Check(!source.forceRenderingOff, "shooting restores original renderer visibility");
            Check(beforeShooting.Destroyed || beforeShooting.gameObject.Destroyed, "shooting destroys only private visual");
            store.isShootingMode = false;
            Frame(runtime);
            Near(Display(runtime).transform.localScale.x, 1.8f, "return from shooting reapplies per-image preference");

            source.gameObject.SetActive(false);
            Frame(runtime);
            Check(Display(runtime) == null && !source.forceRenderingOff, "inactive customer releases private renderer");
            source.gameObject.SetActive(true);
            Frame(runtime);
            Near(Display(runtime).transform.localScale.x, 1.8f, "customer reactivation reapplies preference");

            PlayerStore.Instance.currentClientInstance = null;
            Frame(runtime);
            Check(Display(runtime) != null && source.forceRenderingOff, "departing visible customer retains preference after current-client pointer is cleared");
            Near(Display(runtime).transform.localScale.x, 1.8f, "departure does not snap portrait back to default scale");
            source.gameObject.SetActive(false);
            Frame(runtime);
            Check(Display(runtime) == null && !source.forceRenderingOff, "fully hidden departed customer releases private renderer");
            source.gameObject.SetActive(true);
            PlayerStore.Instance.currentClientInstance = new object();
            Frame(runtime);
            store.isMagnifyingMode = true;
            Frame(runtime);
            Call(runtime, "ResetCurrent");
            Near(Display(runtime).transform.localScale.x, 1.4f, "single-image reset returns to automatic preview");
            store.isMagnifyingMode = false;
            Frame(runtime);
            Near(Display(runtime).transform.localScale.x, 1.4f, "automatic reset also applies to normal gameplay");
            var data = Field<ProfilePersistence>(runtime, "persistence");
            Near(data.Store.Get("B").Scale, 1.3f, "reset preserves other portrait preferences");

            store.isMagnifyingMode = true;
            Frame(runtime);
            store.gameOptionUIManager.IsOpen = true;
            KeyBindHelper.SecondaryDown = true;
            Frame(runtime);
            Check(store.ExitCalls == 1, "right click while settings open does not exit observer");
            store.gameOptionUIManager.IsOpen = false;
            store.blackscreen.gameObject.SetActive(true);
            KeyBindHelper.SecondaryDown = true;
            Frame(runtime);
            Check(store.ExitCalls == 1, "black-screen transition blocks reentrant exit");
            store.blackscreen.gameObject.SetActive(false);

            store.isMagnifyingMode = false;
            store.isShot = true;
            Frame(runtime);
            Check(Display(runtime) == null && !source.forceRenderingOff, "post-shot state restores native outcome rendering outside shooting mode");
            store.isShot = false;
            store.isMagnifyingMode = true;
            Frame(runtime);

            var beforeSceneChange = Display(runtime);
            UnityEngine.Object.Destroy(store);
            // Instance still contains the managed reference, emulating Unity fake null.
            Frame(runtime);
            Check(Display(runtime) == null, "destroyed scene manager clears private visual");
            Check(Field<PortraitToolbar>(runtime, "toolbar") == null, "destroyed scene clears persistent overlay controls");
            Check(!source.forceRenderingOff, "scene cleanup restores source if it still exists");
            Check(beforeSceneChange.Destroyed || beforeSceneChange.gameObject.Destroyed, "scene cleanup destroys owned child");

            store = NewStore();
            source = NewSource("B");
            Frame(runtime);
            Near(Display(runtime).transform.localScale.x, 1.3f, "new scene reload applies existing preference without opening observer");
            var beforeDisable = Display(runtime);
            runtime.Shutdown();
            Check(Display(runtime) == null && !source.forceRenderingOff, "disable restores original renderer");
            Check(beforeDisable.Destroyed || beforeDisable.gameObject.Destroyed, "disable disposes private renderer");
            Check(log.Errors.Count == 0, "actual runtime ran all simulated frames without logged exceptions");

            store = NewStore();
            source = NewSource("A");
            source.forceRenderingOff = true;
            var hiddenRuntime = new PortraitRuntime();
            hiddenRuntime.Initialize(new ModLog());
            Frame(hiddenRuntime);
            Check(Display(hiddenRuntime) != null && !Display(hiddenRuntime).enabled, "pre-hidden source does not become visible through clone");
            hiddenRuntime.Shutdown();
            Check(source.forceRenderingOff, "disable preserves pre-existing hidden state");

            source = NewSource("A");
            var faultLog = new ModLog();
            var failedRuntime = new PortraitRuntime();
            failedRuntime.Initialize(faultLog);
            Frame(failedRuntime);
            store.isMagnifyingMode = true;
            PortraitToolbar.FailCreate = true;
            Frame(failedRuntime);
            Check(Display(failedRuntime) == null && !source.forceRenderingOff, "observer-control construction failure releases owned display and original hide flag");
            Near(store.magnifyPanFactor, .08f, "observer-control failure restores camera drift");
            Check(!failedRuntime.OwnsObserverInput, "failed editor gives input back to native observer");
            Check(faultLog.Errors.Count == 1, "failed editor records diagnostic once");
            Frame(failedRuntime);
            Check(faultLog.Errors.Count == 1, "failed editor does not retry and log on every frame");
            failedRuntime.Shutdown();
            PortraitToolbar.FailCreate = false;
            TestAutomaticDefaults();
            Console.WriteLine("PASS: " + count + " runtime lifecycle assertions (controlled API shims, no Unity engine).");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    private static void TestAutomaticDefaults()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("manualOriginal", 1f, 0f, 0f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        StoreUIManager store = NewStore();
        SpriteRenderer source = NewSource("manualOriginal");
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        runtime.Initialize(log);
        PortraitAutoPlacement.Calls = 0;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x, 1f, "explicit original size is not replaced with automatic zoom");
        Near(Display(runtime).transform.localPosition.y, 0f, "explicit manual position stays exact");
        Check(PortraitAutoPlacement.Calls == 0, "saved preferences bypass automatic fitting entirely");

        source.sprite = new Sprite { name = "newImage", bounds = new Bounds(Vector3.zero, new Vector3(2,4,0)) };
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x, 1.4f, "unseen image gets automatic 140 percent without opening editor");
        Near(Display(runtime).transform.localPosition.y, -1f, "automatic placement is applied to normal display");
        var data = Field<ProfilePersistence>(runtime,"persistence");
        Check(data.Store.Count == 1 && !data.Dirty, "automatic defaults do not create manual entries or write preferences");
        source.transform.localPosition = new Vector3(3f,.2f,0f);
        Frame(runtime);
        Near(source.transform.localPosition.y,.2f,"automatic fitting leaves native animation transform untouched");
        Near(Display(runtime).transform.localPosition.y,-1f,"automatic local placement remains stable during native motion");
        source.transform.localPosition = Vector3.zero;

        store.isMagnifyingMode=true;
        Frame(runtime);
        Call(runtime,"ChangeProfile",1.15f,.1f,-.35f);
        int afterEdit=PortraitAutoPlacement.Calls;
        Frame(runtime);
        Check(PortraitAutoPlacement.Calls==afterEdit,"manual editing stops the automatic fitting policy");
        store.isMagnifyingMode=false;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.15f,"new manual choice remains after exiting observer");
        Near(Display(runtime).transform.localPosition.y,-1.4f,"new manual downward offset remains after exit");

        store.isMagnifyingMode=true;
        Frame(runtime);
        Call(runtime,"ResetCurrent");
        Near(Display(runtime).transform.localScale.x,1.4f,"restore auto returns to 140 percent");
        PortraitProfile ignored;
        Check(!data.Store.TryGet("newImage",out ignored),"restore auto removes only the current manual override");
        Call(runtime,"UseOriginalSize");
        Near(Display(runtime).transform.localScale.x,1f,"original-size control selects 100 percent in one action");
        Near(Display(runtime).transform.localPosition.y,-1f,"original-size control still uses safe lowered placement");
        Check(data.Store.TryGet("newImage",out ignored) && ignored.Scale==1f,"original-size choice is explicitly retained");
        store.isMagnifyingMode=false;
        Frame(runtime);

        source.sprite=new Sprite {name="anotherNewImage",bounds=new Bounds(Vector3.zero,new Vector3(2,4,0))};
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.4f,"other unconfigured images still receive defaults");
        source.sprite=new Sprite {name="newImage",bounds=new Bounds(Vector3.zero,new Vector3(2,4,0))};
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1f,"reused image preserves its explicit original-size choice");

        PortraitAutoPlacement.Fail=true;
        source.sprite=new Sprite {name="waitingForGeometry",bounds=new Bounds(Vector3.zero,new Vector3(2,4,0))};
        store.isMagnifyingMode=true;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1f,"unavailable geometry keeps native presentation until ready");
        Near(Field<PortraitToolbar>(runtime,"toolbar").ShownScale,1f,"toolbar starts at native scale while geometry is unavailable");
        Check(!Field<bool>(runtime,"faulted"),"automatic-fit boundary failure does not disable portrait editing");
        PortraitAutoPlacement.Fail=false;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.4f,"late geometry readiness applies defaults without user action");
        Near(Field<PortraitToolbar>(runtime,"toolbar").ShownScale,1.4f,"toolbar follows late automatic placement without reopening editor");
        PortraitAutoPlacement.Fail=true;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1f,"incompatible replacement after automatic placement returns to native scale");
        Near(Display(runtime).transform.localPosition.y,0f,"incompatible replacement clears only the computed automatic offset");
        Near(Field<PortraitToolbar>(runtime,"toolbar").ShownScale,1f,"toolbar follows automatic fallback after replacement");
        PortraitAutoPlacement.Fail=false;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.4f,"compatible replacement restores automatic placement without user action");
        runtime.Shutdown();
        Check(Field<StoreArtGeometry>(runtime,"storeGeometry").Clears==2,"shared scene geometry cache clears on scene bind and shutdown");
        Check(!source.forceRenderingOff,"automatic display is released on shutdown");
        Check(log.Errors.Count==0,"automatic lifecycle scenarios produced no runtime exceptions");
    }
}
