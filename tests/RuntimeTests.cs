using System;
using System.Collections.Generic;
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

    private static T Field<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(target);
    }

    private static void Call(PortraitRuntime runtime, string method, params object[] args)
    {
        typeof(PortraitRuntime).GetMethod(method, Private).Invoke(runtime, args);
    }

    private static void Frame(PortraitRuntime runtime)
    {
        Time.unscaledTime += .1f;
        Time.frameCount++;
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

    private static GenericClientMono NewSecurityActor(string name, string spriteName)
    {
        var actor = new GameObject(name).AddComponent<GenericClientMono>();
        actor.image = actor.gameObject.AddComponent<SpriteRenderer>();
        actor.image.sprite = new Sprite { name = spriteName, bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
        actor.image.sortingOrder = 1;
        return actor;
    }

    private static SpriteRenderer SecurityDisplay(PortraitRuntime runtime, string field)
    {
        return Field<SpriteRenderer>(Field<object>(runtime, field), "display");
    }

    private static int Main(string[] args)
    {
        try
        {
            Check(!Core.PerformanceMode && Core.ModAdjustmentsEnabled,
                "performance mode defaults off and mod presets are available without changing a setting");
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

            GenericClientMono firstOfficer = NewSecurityActor("police-one", "police_one_idle");
            GenericClientMono secondOfficer = NewSecurityActor("police-two", "police_two_idle");
            store.secGameObject = firstOfficer;
            store.secGameObject2 = secondOfficer;
            Frame(runtime);
            SpriteRenderer firstOfficerDisplay = SecurityDisplay(runtime, "securityOne");
            SpriteRenderer secondOfficerDisplay = SecurityDisplay(runtime, "securityTwo");
            Check(firstOfficerDisplay != null && secondOfficerDisplay != null &&
                firstOfficer.image.forceRenderingOff && secondOfficer.image.forceRenderingOff,
                "both police sources are hidden behind independent private displays");
            Check(firstOfficerDisplay.sprite == firstOfficer.image.sprite && secondOfficerDisplay.sprite == secondOfficer.image.sprite &&
                Field<GlassCounter>(runtime, "glass").LastSecurityOne == firstOfficerDisplay &&
                Field<GlassCounter>(runtime, "glass").LastSecurityTwo == secondOfficerDisplay,
                "both police displays reach the counter without replacing the customer portrait");
            Near(firstOfficerDisplay.transform.localScale.x, 1.4f, "police display follows the shared automatic 140% scale");
            Near(firstOfficerDisplay.transform.localPosition.y, -.26f, "police display uses the shared normalized downward offset");
            Sprite officerBlink = new Sprite { name = "police_one_blink", bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
            firstOfficer.image.sprite = officerBlink;
            firstOfficer.image.color = new Color(.3f, .4f, .5f, .6f);
            Frame(runtime);
            Check(firstOfficerDisplay.sprite == officerBlink && firstOfficerDisplay.color.Equals(firstOfficer.image.color),
                "police sprite animation and arrival tint follow the native renderer");
            firstOfficer.gameObject.SetActive(false);
            Frame(runtime);
            Check(!firstOfficer.image.forceRenderingOff && SecurityDisplay(runtime, "securityOne") == null &&
                Field<GlassCounter>(runtime, "glass").LastSecurityOne == null &&
                SecurityDisplay(runtime, "securityTwo") == secondOfficerDisplay,
                "one officer leaving restores only its own source and display");
            firstOfficer.gameObject.SetActive(true);
            Frame(runtime);
            Check(SecurityDisplay(runtime, "securityOne") != null && firstOfficer.image.forceRenderingOff,
                "a later police arrival can be adapted again");
            store.secGameObject = store.secGameObject2 = null;
            Frame(runtime);
            Check(!firstOfficer.image.forceRenderingOff && !secondOfficer.image.forceRenderingOff,
                "clearing the police actors restores both native renderers");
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
            Check(Display(runtime) == beforeShooting, "shooting retains the same adjusted private display");
            Check(source.forceRenderingOff, "shooting continues suppressing the unadjusted native image");
            Check(!beforeShooting.Destroyed && !beforeShooting.gameObject.Destroyed, "shooting keeps private visual until the native actor hides");
            store.isShootingMode = false;
            Frame(runtime);
            Near(Display(runtime).transform.localScale.x, 1.8f, "return from shooting keeps per-image preference without rebinding");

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
            Check(Display(runtime) != null && source.forceRenderingOff, "post-shot visible actor retains its adjusted display until native hide");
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
            TestShootingLifecycle();
            TestAutomaticDefaults();
            TestExtensions();
            TestVisualAccess();
            TestPresentedTextureBindings();
            TestGlassCompositionOrder();
            TestForceCompatibilitySetting();
            TestAutomaticSettings();
            TestDeferredPortraitIdentification();
            TestSavedChoicesDuringTrading();
            TestApplyToModAndReload();
            TestAnimationIdentityResolution();
            TestAnimatedPortraitRuntime();
            TestModOwnershipAndDefaults();
            TestContentRecoveredOwnerAndBulk();
            TestIncrementalOwnerLookup();
            TestUnreadableImageIsolation();
            Console.WriteLine("PASS: " + count + " runtime lifecycle assertions (controlled API shims, no Unity engine).");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    private static void TestGlassCompositionOrder()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("glass-composition", 1.7f, .1f, -.2f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("glass-composition");
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        runtime.Initialize(log);
        Frame(runtime);
        var glass = Field<GlassCounter>(runtime, "glass");
        var floor = Field<FloorBackdrop>(runtime, "floor");
        Check(glass.ApplyCalls == 1 && floor.ApplyCalls == 1, "first frame composes one glass display after scene setup");
        Check(glass.LastFloor == floor.Display && glass.LastPortrait == Display(runtime), "glass borrows only the owned floor and adjusted portrait");
        Near(glass.LastPortraitScale.x, 1.7f, "first composition sees the saved portrait scale");
        Near(glass.LastPortraitPosition.y, -.8f, "first composition sees the fitted portrait position");

        int floorCallsAtComposition = 0;
        glass.OnApply = () => floorCallsAtComposition = floor.ApplyCalls;
        source.transform.position = new Vector3(2f, 1f, 0f);
        Frame(runtime);
        Check(floorCallsAtComposition == 2 && glass.ApplyCalls == 2, "floor updates before composition on the same ordinary trading frame");
        Near(glass.LastPortraitPosition.x, Display(runtime).transform.position.x, "composition follows this frame's native actor motion");

        store.isMagnifyingMode = true;
        Input.mousePosition = new Vector3(500, 500, 0);
        Input.mouseScrollDelta = new Vector2(0, 1);
        Frame(runtime);
        Check(glass.LastPortraitScale.x > 1.7f, "composition includes a scroll edit made during this frame");
        Near(glass.LastPortraitScale.x, Display(runtime).transform.localScale.x, "glass never captures the portrait before pointer editing finishes");
        Near(glass.LastPortraitPosition.x, Display(runtime).transform.position.x, "composition includes pointer-anchored zoom positioning");

        store.gameOptionUIManager.IsOpen = true;
        int calls = glass.ApplyCalls;
        Frame(runtime);
        Check(glass.ApplyCalls == calls + 1 && glass.LastPortraitVisible, "blocked observer input still refreshes the glass display");
        store.gameOptionUIManager.IsOpen = false;
        store.isShootingMode = true;
        Frame(runtime);
        Check(glass.LastPortrait == Display(runtime) && glass.LastPortraitVisible, "shooting early return still composes the retained portrait");
        source.gameObject.SetActive(false);
        Frame(runtime);
        Check(glass.LastPortrait == null && !glass.LastPortraitVisible && glass.LastFloor == floor.Display,
            "actor hiding clears glass portrait on the same frame while retaining the floor");

        source.gameObject.SetActive(true);
        source.enabled = false;
        store.isShootingMode = false;
        store.isMagnifyingMode = false;
        Frame(runtime);
        Check(glass.LastPortrait == Display(runtime) && !glass.LastPortraitVisible, "disabled source remains hidden in the compositor input");
        source.enabled = true;
        Frame(runtime);
        Check(glass.LastPortraitVisible, "a visible actor is available to composition again");

        calls = glass.ApplyCalls;
        store.isMagnifyingMode = true;
        PortraitToolbar.FailCreate = true;
        Frame(runtime);
        Check(Field<bool>(runtime, "faulted") && Display(runtime) == null, "injected observer failure releases the portrait");
        Check(glass.ApplyCalls == calls + 1 && glass.LastPortrait == null && glass.LastFloor == floor.Display,
            "failure cleanup immediately removes stale portrait from glass without removing its floor");
        PortraitToolbar.FailCreate = false;
        Frame(runtime);
        Check(glass.ApplyCalls == calls + 2 && glass.LastPortrait == null && floorCallsAtComposition == floor.ApplyCalls,
            "faulted portrait editing continues refreshing the independent glass and floor");
        Check(log.Errors.Count == 1, "faulted frame composition does not repeat the editor diagnostic");

        NewStore();
        Frame(runtime);
        var replacement = Field<GlassCounter>(runtime, "glass");
        Check(glass.Disposed && replacement != glass && replacement.ApplyCalls == 1,
            "scene rebinding disposes the previous glass and composes only the new instance");
        Check(replacement.LastFloor == Field<FloorBackdrop>(runtime, "floor").Display && replacement.LastPortrait == Display(runtime),
            "new scene composition receives only the new scene's floor and portrait");
        runtime.Shutdown();
        Frame(runtime);
        Check(replacement.Disposed && replacement.ApplyCalls == 1, "shutdown prevents further glass composition");
    }

    private static void TestForceCompatibilitySetting()
    {
        ProfilePersistence.Seed = new ProfileStore();
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        NewSource("compatibility-setting");
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        Core.ForceCompatibility = false;
        runtime.Initialize(log);
        Frame(runtime);
        var glass = Field<GlassCounter>(runtime, "glass");
        Check(!glass.LastForceCompatibility, "ordinary composition passes the disabled compatibility setting");
        Core.ForceCompatibility = true;
        Frame(runtime);
        Check(glass.LastForceCompatibility && Field<GlassCounter>(runtime, "glass") == glass,
            "live setting changes reach the existing compositor on the next normal frame");
        Core.ForceCompatibility = false;
        Frame(runtime);
        Check(!glass.LastForceCompatibility, "turning compatibility off reaches normal composition without rebinding");
        Core.ForceCompatibility = true;
        store.isMagnifyingMode = true;
        PortraitToolbar.FailCreate = true;
        int before = glass.ApplyCalls;
        Frame(runtime);
        Check(log.Errors.Count == 1 && Field<bool>(runtime, "faulted") && glass.ApplyCalls == before + 1 &&
            glass.LastPortrait == null && glass.LastForceCompatibility,
            "exception cleanup forwards current compatibility while clearing the stale portrait");
        PortraitToolbar.FailCreate = false;
        Core.ForceCompatibility = false;
        Frame(runtime);
        Check(!glass.LastForceCompatibility && glass.ApplyCalls == before + 2,
            "a faulted editor still forwards later compatibility changes to independent glass rendering");
        runtime.Shutdown();
    }

    private static void TestShootingLifecycle()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("shooting-manual", 1.6f, .15f, -.3f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("shooting-manual");
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        runtime.Initialize(log);

        // Shooting may become active before this runtime has drawn any frame.
        // It must resolve a saved profile directly, without a prior capture.
        store.isShootingMode = true;
        Frame(runtime);
        var adjusted = Display(runtime);
        Check(adjusted != null && source.forceRenderingOff, "shooting before first frame binds adjusted portrait directly");
        Near(adjusted.transform.localScale.x, 1.6f, "first shooting frame uses saved scale");
        Near(adjusted.transform.localPosition.y, -1.2f, "first shooting frame uses saved vertical placement");
        Check(Field<PortraitToolbar>(runtime, "toolbar") == null && !runtime.OwnsObserverInput,
            "shooting never creates editor controls or takes observer input");

        // IdleAnimator writes an absolute local pose every Update. Exercise
        // repeated writes, not relative nudges, before our LateUpdate runs.
        for (int i = 0; i < 3; i++)
        {
            float bob = (i - 1) * .006f;
            source.transform.localPosition = new Vector3(.04f, bob, 0f);
            Frame(runtime);
            Check(Display(runtime) == adjusted, "native idle writes retain the same private renderer");
            Near(source.transform.localPosition.y, bob, "shooting fitting never overwrites native absolute idle pose");
            Near(source.transform.localScale.x, 1f, "shooting fitting never modifies the actor scale");
            Near(adjusted.transform.localPosition.y, -1.2f, "absolute idle write cannot erase the child fitting offset");
            Near(adjusted.transform.position.y, bob - 1.2f, "adjusted portrait follows each native idle pose");
        }

        source.color = new Color(.2f, .25f, .3f, .8f);
        Frame(runtime);
        Check(adjusted.color.Equals(source.color), "native shooting wound tint reaches the adjusted portrait");
        source.enabled = false;
        Frame(runtime);
        Check(!adjusted.enabled, "native renderer disable suppresses the private shooting display");
        source.enabled = true;
        Frame(runtime);
        Check(adjusted.enabled, "native renderer re-enable restores the private shooting display");

        store.isShootingMode = false;
        Frame(runtime);
        Check(Display(runtime) == adjusted, "survivor exits shooting without destroying or rebinding its portrait");
        Near(source.transform.localPosition.y, .006f, "survivor exit does not subtract a stale fitting offset from actor position");
        Near(adjusted.transform.localPosition.y, -1.2f, "survivor exit keeps the fitted position");

        // An observer-to-shot transition closes only editing and camera ownership.
        store.isMagnifyingMode = true;
        Frame(runtime);
        Check(runtime.OwnsObserverInput, "observer owns input before shooting transition");
        store.isShootingMode = true;
        Frame(runtime);
        Check(Field<PortraitToolbar>(runtime, "toolbar") == null && !runtime.OwnsObserverInput,
            "shooting closes editor even if magnifying flag has not yet cleared");
        Check(Display(runtime) == adjusted, "observer-to-shoot transition keeps the same adjusted portrait");
        store.isMagnifyingMode = false;
        store.isShot = true;
        source.color = new Color(.1f, .1f, .1f, 1f);
        Frame(runtime);
        Check(Display(runtime) == adjusted && adjusted.color.Equals(source.color),
            "fatal wound frames preserve fitted image and native darkening");
        source.gameObject.SetActive(false);
        Check(!adjusted.gameObject.activeInHierarchy, "native actor hide immediately hides its adjusted child");
        Frame(runtime);
        Check(Display(runtime) == null && !source.forceRenderingOff,
            "fatal actor hide releases private display and restores native visibility ownership");
        Check(adjusted.Destroyed || adjusted.gameObject.Destroyed, "fatal hide disposes only the owned display");
        store.isShootingMode = false;
        Frame(runtime);
        Check(Display(runtime) == null, "body-fall exit never resurrects a hidden customer portrait");

        store.isShot = false;
        source = NewSource("shooting-unseen");
        store.isShootingMode = true;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x, 1.4f, "unseen shooting portrait receives automatic fitting");
        Near(Display(runtime).transform.localPosition.y, -.26f, "unseen shooting portrait receives automatic placement");
        runtime.Shutdown();
        Near(source.transform.localPosition.y, 0f, "shutdown never changes the original actor pose");
        Check(!source.forceRenderingOff && log.Errors.Count == 0, "shooting lifecycle cleans visibility without runtime errors");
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
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x, 1f, "explicit original size is not replaced with automatic zoom");
        Near(Display(runtime).transform.localPosition.y, 0f, "explicit manual position stays exact");
        Check(!Field<bool>(runtime, "automatic"), "saved preferences bypass automatic defaults");

        source.sprite = new Sprite { name = "newImage", bounds = new Bounds(Vector3.zero, new Vector3(2,4,0)) };
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x, 1.4f, "unseen image gets automatic 140 percent without opening editor");
        Near(Display(runtime).transform.localPosition.y, -.26f, "automatic placement is applied to normal display");
        var data = Field<ProfilePersistence>(runtime,"persistence");
        Check(data.Store.Count == 1 && !data.Dirty, "automatic defaults do not create manual entries or write preferences");
        source.transform.localPosition = new Vector3(3f,.2f,0f);
        Frame(runtime);
        Near(source.transform.localPosition.y,.2f,"automatic fitting leaves native animation transform untouched");
        Near(Display(runtime).transform.localPosition.y,-.26f,"automatic local placement remains stable during native motion");
        source.transform.localPosition = Vector3.zero;

        store.isMagnifyingMode=true;
        Frame(runtime);
        Call(runtime,"ChangeProfile",1.15f,.1f,-.35f);
        Frame(runtime);
        Check(!Field<bool>(runtime,"automatic"),"manual editing stops automatic defaults");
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
        Near(Display(runtime).transform.localPosition.y,0f,"original-size control restores the native position");
        Check(data.Store.TryGet("newImage",out ignored) && ignored.Scale==1f,"original-size choice is explicitly retained");
        store.isMagnifyingMode=false;
        Frame(runtime);

        source.sprite=new Sprite {name="anotherNewImage",bounds=new Bounds(Vector3.zero,new Vector3(2,4,0))};
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.4f,"other unconfigured images still receive defaults");
        source.sprite=new Sprite {name="newImage",bounds=new Bounds(Vector3.zero,new Vector3(2,4,0))};
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1f,"reused image preserves its explicit original-size choice");

        // No scene opening, silhouette, UVs or triangle data are supplied by
        // this fixture. The runtime must still apply the same automatic values.
        source.sprite=new Sprite {name="unmeasurableImage",bounds=new Bounds(Vector3.zero,new Vector3(2.88f,2.11f,0))};
        source.sprite.texture=new Texture2D {width=1728,height=1266,isReadable=false};
        store.isMagnifyingMode=true;
        Frame(runtime);
        Shown(runtime,1.4f,0f,-.065f,"unreadable high-resolution replacement needs no silhouette or scene geometry");
        Near(Field<PortraitToolbar>(runtime,"toolbar").ShownScale,1.4f,"toolbar reports the applied default without geometry fallback");
        Check(!Field<bool>(runtime,"faulted"),"unmeasurable portrait keeps editing active");
        Near(Display(runtime).transform.localPosition.y,-.13715f,"six-times-resolution artwork moves by 6.5 percent of its original canvas height");
        Frame(runtime);
        Check(log.Warnings.Count==0,"automatic display emits no geometry rejection or retry warning");
        source.sprite=new Sprite {name="differentAspect",bounds=new Bounds(new Vector3(0,-2,0),new Vector3(1,8,0))};
        Frame(runtime);
        Shown(runtime,1.4f,0f,-.065f,"a different aspect ratio or pivot does not change the configured rule");
        Near(Display(runtime).transform.localPosition.y,-.52f,"replacement offset scales with the displayed canvas height");
        runtime.Shutdown();
        Check(Field<StoreArtGeometry>(runtime,"storeGeometry").Clears==2,"shared scene geometry cache clears on scene bind and shutdown");
        Check(!source.forceRenderingOff,"automatic display is released on shutdown");
        Check(log.Errors.Count==0,"automatic lifecycle scenarios produced no runtime exceptions");
    }

    private static void TestAutomaticSettings()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("settings-manual", 1.7f, .12f, -.3f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("settings-auto");
        var initialSprite = source.sprite;
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        try
        {
            Core.AutomaticScale = 1.25f;
            Core.AutomaticOffsetX = .1f;
            Core.AutomaticOffsetY = -.15f;
            runtime.Initialize(log);
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            string records = data.Store.ToJson();
            Shown(runtime, 1.25f, .1f, -.215f, "automatic settings add normalized corrections to the fixed baseline");
            store.isMagnifyingMode = true;
            Frame(runtime);
            var sameDisplay = Display(runtime);
            Core.AutomaticScale = 1.6f;
            Core.AutomaticOffsetX = -.05f;
            Core.AutomaticOffsetY = .1f;
            Frame(runtime);
            Check(Display(runtime) == sameDisplay, "automatic setting changes update the existing portrait without rebinding");
            Shown(runtime, 1.6f, -.05f, .035f, "automatic size and position update on the next frame");
            Near(Field<PortraitToolbar>(runtime, "toolbar").ShownScale, 1.6f, "toolbar follows a changed automatic scale");
            Check(data.Store.ToJson() == records && !data.Dirty, "automatic settings do not create or rewrite image profiles");
            source.sprite = new Sprite { name = "settings-new", bounds = initialSprite.bounds };
            Frame(runtime);
            Shown(runtime, 1.6f, -.05f, .035f, "future automatic images use the current settings");
            source.sprite = initialSprite;
            Frame(runtime);
            Shown(runtime, 1.6f, -.05f, .035f, "reused automatic images do not retain obsolete settings");
            source.sprite = new Sprite { name = "settings-manual", bounds = initialSprite.bounds };
            Frame(runtime);
            Shown(runtime, 1.7f, .12f, -.3f, "existing manual scale and offsets take priority over automatic settings");
            Field<PortraitToolbar>(runtime, "toolbar").Reset();
            Shown(runtime, 1.6f, -.05f, .035f, "restore automatic selects current configured parameters rather than fixed 140 percent");
            Core.AutomaticScale = 1.1f;
            Core.AutomaticOffsetX = .2f;
            Core.AutomaticOffsetY = -.2f;
            Frame(runtime);
            Shown(runtime, 1.1f, .2f, -.265f, "a restored automatic image continues following later setting changes");
            Field<PortraitToolbar>(runtime, "toolbar").OriginalSize();
            Core.AutomaticScale = 1.9f;
            Frame(runtime);
            Shown(runtime, 1f, 0f, 0f, "original-size action restores 100 percent and zero offsets independently of automatic settings");
            source.sprite = new Sprite { name = "settings-waiting", bounds = initialSprite.bounds };
            Frame(runtime);
            Shown(runtime, 1.9f, .2f, -.265f, "new images apply settings even without a recognized scene opening");
            Core.AutomaticScale = 1.25f;
            Frame(runtime);
            Shown(runtime, 1.25f, .2f, -.265f, "scale changes retain the configured displacement");
        }
        finally
        {
            runtime.Shutdown();
            ResetAutomaticSettings();
        }
        Check(log.Errors.Count == 0, "automatic-settings lifecycle completes without runtime errors");
    }

    private static void TestDeferredPortraitIdentification()
    {
        Core.PerformanceMode = true;
        ProfilePersistence.Seed = new ProfileStore();
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("automatic-arrival");
        var runtime = new PortraitRuntime();
        var log = new ModLog();
        try
        {
            runtime.Initialize(log);
            int keys = SpriteIdentity.KeyQueries, owners = SpriteIdentity.OwnerQueries;
            Frame(runtime);
            Shown(runtime, 1.4f, 0f, -.065f, "a new customer gets the default pose immediately");
            Check(SpriteIdentity.KeyQueries == keys && SpriteIdentity.OwnerQueries == owners,
                "an arrival with no preferences needs neither an image key nor ownership");

            Core.AutomaticScale = 1.8f;
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Shown(runtime, 1.8f, 0f, -.065f, "automatic settings update without identifying this customer");
            source = NewSource("automatic-exception");
            var data = Field<ProfilePersistence>(runtime, "persistence");
            data.Store.UseAutomatic(source.sprite.name);
            Frame(runtime);
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Check(SpriteIdentity.KeyQueries == keys && SpriteIdentity.OwnerQueries == owners,
                "changing customers and crossing probe deadlines stays free of identity work with only automatic choices");

            store.isMagnifyingMode = true;
            PlayerStore.Instance.currentClientInstance = null;
            Frame(runtime);
            PlayerStore.Instance.currentClientInstance = new object();
            CustomUIManager.Instance = null;
            Frame(runtime);
            CustomUIManager.Instance = new CustomUIManager();
            var camera = store.shootingCamera;
            store.shootingCamera = null;
            Frame(runtime);
            Check(Field<PortraitToolbar>(runtime, "toolbar") == null &&
                SpriteIdentity.KeyQueries == keys && SpriteIdentity.OwnerQueries == owners,
                "a missing customer, UI or camera does not trigger identification for an unavailable editor");

            store.shootingCamera = camera;
            SpriteIdentity.Owners[source.sprite] = ("deferred-pack", "Deferred Pack");
            Frame(runtime);
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar != null && toolbar.ModName == null &&
                !toolbar.ModControlsVisible && SpriteIdentity.KeyQueries == keys &&
                SpriteIdentity.OwnerQueries == owners,
                "performance mode opens the editor without image or source lookup and hides the mod-wide controls");
            toolbar.OriginalSize();
            Check(SpriteIdentity.KeyQueries == keys + 1 && SpriteIdentity.OwnerQueries == owners,
                "the first single-image edit creates its stable key without checking ownership");
            Check(data.Store.TryGet(source.sprite.name, out PortraitProfile original) && original.Scale == 1f,
                "the first edit saves under the identity of the customer already on screen");
            store.isMagnifyingMode = false;
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Shown(runtime, 1f, 0f, 0f, "returning to trading retains the edited pose");
            Check(SpriteIdentity.KeyQueries == keys + 1 && SpriteIdentity.OwnerQueries == owners,
                "leaving the editor stops owner discovery immediately when no mod preset exists");
            var edited = source.sprite;
            source = NewSource("different-customer");
            Frame(runtime);
            Shown(runtime, 1.8f, 0f, -.065f, "a different customer still follows the automatic settings");
            source.sprite = edited;
            Frame(runtime);
            Shown(runtime, 1f, 0f, 0f, "the edited customer's next ordinary arrival restores its saved pose on the first frame");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Check(SpriteIdentity.OwnerQueries == owners,
                "single-image preferences alone never trigger ownership discovery in normal trading");
        }
        finally
        {
            runtime.Shutdown();
            Core.PerformanceMode = false;
            ResetAutomaticSettings();
            SpriteIdentity.Owners.Clear();
        }
        Check(log.Errors.Count == 0, "deferred identification completes without runtime errors");
    }

    private static void TestSavedChoicesDuringTrading()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("older-single", 1.1f, 0f, 0f);
        ProfilePersistence.Seed.ApplyToMod("saved-pack", 1.7f, .1f, -.2f);
        ProfilePersistence.Seed.Set("newer-single", 1.2f, -.1f, .2f);
        ProfilePersistence.Seed.UseAutomatic("newer-auto");
        NewStore();
        var source = NewSource("older-single");
        SpriteIdentity.Owners[source.sprite] = ("saved-pack", "Saved Pack");
        var runtime = new PortraitRuntime();
        var log = new ModLog();
        try
        {
            runtime.Initialize(log);
            int ownerQueries = SpriteIdentity.OwnerQueries;
            Frame(runtime);
            Shown(runtime, 1.7f, .1f, -.2f, "the default settings restore an existing newer mod preset on the first arrival");
            Check(SpriteIdentity.OwnerQueries == ownerQueries + 1,
                "the first ordinary arrival verifies the saved preset's owner with default settings");
            ownerQueries = SpriteIdentity.OwnerQueries;
            Core.PerformanceMode = true;
            Frame(runtime);
            Shown(runtime, 1.1f, 0f, 0f, "switching to performance mode immediately restores the single-image pose");
            Check(SpriteIdentity.OwnerQueries == ownerQueries,
                "entering performance mode makes no ownership query even with an existing mod preset");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Check(SpriteIdentity.OwnerQueries == ownerQueries,
                "performance mode skips ownership rechecks across their normal interval");

            var store = StoreUIManager.Instance;
            store.isMagnifyingMode = true;
            Frame(runtime);
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            var data = Field<ProfilePersistence>(runtime, "persistence");
            string savedChoices = data.Store.ToJson();
            Check(!toolbar.ModControlsVisible && SpriteIdentity.OwnerQueries == ownerQueries,
                "the observer keeps mod-wide controls hidden and skips ownership in performance mode");
            toolbar.ApplyToMod();
            Check(SpriteIdentity.OwnerQueries == ownerQueries && data.Store.ToJson() == savedChoices,
                "invoking a hidden mod-wide action performs no ownership lookup or preference write");

            SpriteIdentity.PendingOwnerFrames[source.sprite] = 5;
            Core.PerformanceMode = false;
            Frame(runtime);
            Check(toolbar.ModControlsVisible && toolbar.OwnerPending &&
                SpriteIdentity.OwnerQueries == ownerQueries + 1,
                "leaving performance mode in the observer starts source lookup and shows mod controls");
            int lookupCancels = SpriteIdentity.LookupCancelCalls;
            Core.PerformanceMode = true;
            Frame(runtime);
            Check(!toolbar.ModControlsVisible && !toolbar.OwnerPending &&
                SpriteIdentity.OwnerQueries == ownerQueries + 1 &&
                SpriteIdentity.LookupCancelCalls == lookupCancels + 1 &&
                data.Store.ToJson() == savedChoices,
                "entering performance mode hides controls, cancels source lookup, and retains the saved mod preset");
            Shown(runtime, 1.1f, 0f, 0f, "the saved single-image preference stays active in performance mode");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Check(SpriteIdentity.OwnerQueries == ownerQueries + 1,
                "cancelled ownership work does not resume across its probe interval in performance mode");

            SpriteIdentity.PendingOwnerFrames.Clear();
            Core.PerformanceMode = false;
            Frame(runtime);
            Check(toolbar.ModName == "Saved Pack" &&
                SpriteIdentity.OwnerQueries == ownerQueries + 2,
                "leaving performance mode immediately identifies the source after cancelled work");
            Shown(runtime, 1.7f, .1f, -.2f, "leaving performance mode reapplies the retained mod preset");
            source.sprite = OwnedSprite("newer-single", "saved-pack", "Saved Pack");
            Frame(runtime);
            Shown(runtime, 1.2f, -.1f, .2f, "a later single-image pose overrides the pack immediately in trading");
            source.sprite = OwnedSprite("newer-auto", "saved-pack", "Saved Pack");
            Frame(runtime);
            Shown(runtime, 1.4f, 0f, -.065f, "an explicit newer automatic choice overrides the saved pack during trading");
            source.sprite = OwnedSprite("unseen-single", "saved-pack", "Saved Pack");
            Frame(runtime);
            Shown(runtime, 1.7f, .1f, -.2f, "a first-seen image inherits the saved pack without opening the editor");
            var activeToolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(activeToolbar != null && activeToolbar.ModControlsVisible,
                "the observer's mod-wide controls are available again after leaving performance mode");
        }
        finally
        {
            runtime.Shutdown();
            Core.PerformanceMode = false;
            SpriteIdentity.Owners.Clear();
            SpriteIdentity.PendingOwnerFrames.Clear();
        }
        Check(log.Errors.Count == 0, "normal trading restores saved choices without runtime errors");
    }

    private static void TestApplyToModAndReload()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("bulk-current", 1.7f, .12f, -.3f);
        ProfilePersistence.Seed.Set("old-hash-image", .8f, -.2f, .1f);
        ProfilePersistence.Seed.Set("other-mod-image", 1.1f, .2f, -.1f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("bulk-current");
        var initial = source.sprite;
        var old = OwnedSprite("old-hash-image", "mod-a", "Mod A", 4f, 8f);
        var other = OwnedSprite("other-mod-image", "mod-b", "Mod B");
        SpriteIdentity.Owners[initial] = ("mod-a", "Mod A");
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        try
        {
            runtime.Initialize(log);
            store.isMagnifyingMode = true;
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar.ModName == "Mod A", "toolbar identifies the actual current illustration owner");
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1 && toolbar.LastAppliedMod == "Mod A", "third toolbar button applies and reports the current mod");
            Core.AutomaticScale = 2.2f;
            Core.AutomaticOffsetX = -.4f;
            Core.AutomaticOffsetY = .3f;
            Frame(runtime);
            Shown(runtime, 1.7f, .12f, -.3f, "mod-wide presentation remains fixed when automatic settings change");
            source.sprite = old;
            Frame(runtime);
            Shown(runtime, 1.7f, .12f, -.3f, "batch preset overrides an older manual hash profile even before that image was displayed");
            Near(Display(runtime).transform.localPosition.x, .48f, "batch uses normalized absolute offsets on a different-sized canvas");
            Near(Display(runtime).transform.localPosition.y, -2.4f, "batch does not add each image's automatic placement baseline");
            var future = OwnedSprite("future-mod-a", "mod-a", "Mod A");
            source.sprite = future;
            Frame(runtime);
            Shown(runtime, 1.7f, .12f, -.3f, "a future image from the same mod inherits the batch preset");
            Call(runtime, "ChangeProfile", 1.05f, .08f, -.1f);
            Frame(runtime);
            Shown(runtime, 1.05f, .08f, -.1f, "an image created after batching can still acquire a newer manual exception");
            source.sprite = other;
            Frame(runtime);
            Shown(runtime, 1.1f, .2f, -.1f, "batch application leaves a different mod's manual preference unchanged");
            source.sprite = old;
            Frame(runtime);
            Call(runtime, "ChangeProfile", .9f, -.1f, -.2f);
            Frame(runtime);
            Shown(runtime, .9f, -.1f, -.2f, "a newer single-image manual adjustment overrides an older batch preset");
            Field<PortraitToolbar>(runtime, "toolbar").Reset();
            Shown(runtime, 2.2f, -.4f, .235f, "restore automatic makes only this image follow current settings instead of the mod preset");
            source.sprite = initial;
            Frame(runtime);
            Shown(runtime, 1.7f, .12f, -.3f, "resetting one image does not reset the mod-wide preset for others");
            Call(runtime, "ChangeProfile", 1.3f, -.05f, -.4f);
            Field<PortraitToolbar>(runtime, "toolbar").ApplyToMod();
            source.sprite = old;
            Frame(runtime);
            Shown(runtime, 1.3f, -.05f, -.4f, "a later batch application overrides the prior single-image automatic exception");
            source.sprite = future;
            Frame(runtime);
            Shown(runtime, 1.3f, -.05f, -.4f, "a later batch also overrides manual exceptions created after the previous batch");
            source.sprite = other;
            Frame(runtime);
            Shown(runtime, 1.1f, .2f, -.1f, "repeated batch application still preserves other mod preferences");
            source.sprite = old;
            Frame(runtime);
            Field<PortraitToolbar>(runtime, "toolbar").Reset();
            string saved = data.Store.ToJson();
            runtime.Shutdown();
            ProfilePersistence.Seed = new ProfileStore();
            Check(ProfilePersistence.Seed.LoadJson(saved), "batch presets and later single-image choices can reload for a new runtime");
            runtime = new PortraitRuntime();
            runtime.Initialize(log);
            Frame(runtime);
            Shown(runtime, 2.2f, -.4f, .235f, "a newer automatic exception to a batch survives restarting the runtime");
            source.sprite = OwnedSprite("future-after-reload", "mod-a", "Mod A");
            Frame(runtime);
            Shown(runtime, 1.3f, -.05f, -.4f, "the persisted mod preset applies to future images after restart");
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            toolbar.ApplyToMod();
            Check(toolbar.ShowingAppliedFeedback, "successful batch application shows its completion feedback");
            Call(runtime, "ChangeProfile", 1.8f, .1f, -.2f);
            Check(!toolbar.ShowingAppliedFeedback && toolbar.ModName == "Mod A", "a later single-image adjustment clears stale all-images completion feedback");
            toolbar.ApplyToMod();
            toolbar.OriginalSize();
            Check(!toolbar.ShowingAppliedFeedback && toolbar.ModName == "Mod A", "single-image original size clears stale all-images completion feedback");
            toolbar.ApplyToMod();
            toolbar.Reset();
            Check(!toolbar.ShowingAppliedFeedback && toolbar.ModName == "Mod A", "single-image automatic reset clears stale all-images completion feedback");
        }
        finally
        {
            runtime.Shutdown();
            ResetAutomaticSettings();
        }
        Check(log.Errors.Count == 0, "mod batch and reload lifecycle completes without runtime errors");
    }

    private static void TestModOwnershipAndDefaults()
    {
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.ApplyToMod("late-mod", 1.75f, .1f, -.35f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("late-owner");
        var log = new ModLog();
        var runtime = new PortraitRuntime();
        IDisposable lease = null;
        try
        {
            runtime.Initialize(log);
            store.isMagnifyingMode = true;
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            string before = data.Store.ToJson();
            toolbar.ApplyToMod();
            Check(toolbar.ModName == null && toolbar.UnavailableCalls == 1 && data.Store.ToJson() == before && !data.Dirty,
                "unknown or ambiguous ownership refuses batch application without writing preferences");
            SpriteIdentity.Owners[source.sprite] = ("late-mod", "Late Mod");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Check(toolbar.ModName == "Late Mod", "late registration updates current ownership without changing the sprite");
            Shown(runtime, 1.75f, .1f, -.35f, "periodic ownership discovery immediately adopts the newly identified mod's preset");
            Near(toolbar.ShownScale, 1.75f, "periodic ownership discovery updates the toolbar to the adopted mod preset's scale");
            int ownerQueries = SpriteIdentity.OwnerQueries;
            for (int i = 0; i < 3; i++) Frame(runtime);
            Check(SpriteIdentity.OwnerQueries == ownerQueries, "steady ownership discovery is throttled rather than scanning registered assets every frame");
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1, "a now-known owner can be applied after periodic refresh");
            data.Store.ApplyToMod("replacement-mod", 1.9f, -.2f, -.4f);
            data.Flush();
            before = data.Store.ToJson();
            int unavailable = toolbar.UnavailableCalls;
            SpriteIdentity.Owners[source.sprite] = ("replacement-mod", "Replacement Mod");
            toolbar.ApplyToMod();
            Check(toolbar.ModName == "Replacement Mod" && toolbar.UnavailableCalls == unavailable + 1 &&
                toolbar.AppliedCalls == 1 && data.Store.ToJson() == before && !data.Dirty,
                "click-time owner changes refresh presentation and require another click without applying stale values");
            Shown(runtime, 1.9f, -.2f, -.4f, "changed owner immediately resolves that mod's existing preset");
            Near(toolbar.ShownScale, 1.9f, "click-time ownership changes update the toolbar to the replacement mod's preset scale");
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 2 && toolbar.LastAppliedMod == "Replacement Mod", "retry after an owner change applies the refreshed owner and display");
            SpriteIdentity.Owners.Remove(source.sprite);
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Check(toolbar.ModName == null, "periodic refresh also revokes an ownership mapping that disappears");
            Shown(runtime, 1.4f, 0f, -.065f, "lost ownership stops borrowing the previous mod's preset");

            source.sprite = OwnedSprite("unmeasurable-owner", "unmeasurable-mod", "Unmeasurable Mod");
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1 && toolbar.UnavailableCalls == 0,
                "known-owner automatic defaults can be copied without silhouette or scene geometry");
            Check(data.Store.TryResolve("unseen-owner-art", "unmeasurable-mod", out PortraitProfile automaticBatch) &&
                Math.Abs(automaticBatch.Scale-1.4f)<.0001f && Math.Abs(automaticBatch.OffsetY+.065f)<.0001f,
                "automatic batch saves the real fixed default instead of a 100 percent fallback");
            Frame(runtime);
            Shown(runtime, 1.4f, 0f, -.065f, "an automatic batch retains the same absolute normalized values");
            int applied = toolbar.AppliedCalls;
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == applied + 1, "an existing batch remains available without geometry checks");
            Call(runtime, "ChangeProfile", 1.6f, .1f, -.4f);
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == applied + 2, "manual presentation still copies its exact values to the mod");

            var native = OwnedSprite("extension-original", "native-art", "Native Art");
            source.sprite = native;
            Frame(runtime);
            var replacement = OwnedSprite("extension-replacement", "extension-art", "Extension Art", 2f, 6f);
            lease = PortraitExtensions.Register(new TestExtension { Image = replacement });
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar.ModName == "Extension Art", "batch ownership follows the actually presented extension sprite rather than its original source");
            Call(runtime, "ChangeProfile", 1.8f, -.12f, -.3f);
            toolbar.ApplyToMod();
            Check(data.Store.TryResolve("unseen-extension-art", "extension-art", out PortraitProfile appliedProfile) &&
                Math.Abs(appliedProfile.Scale - 1.8f) < .0001f && !data.Store.TryResolve("unseen-native-art", "native-art", out _),
                "extension batch affects only the displayed artwork's mod");
            lease.Dispose();
            lease = null;
            Frame(runtime);
            Shown(runtime, 1.4f, 0f, -.065f, "unregistering an extension leaves the original mod on its untouched automatic settings");
        }
        finally
        {
            lease?.Dispose();
            runtime.Shutdown();
        }
        Check(log.Errors.Count == 0, "ownership and fixed defaults complete without runtime errors");
    }

    private static void TestContentRecoveredOwnerAndBulk()
    {
        SpriteIdentity.Owners.Clear();
        ProfilePersistence.Seed = new ProfileStore();
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("content-clone-start");
        var registered = OwnedSprite("registered-original", "content-mod", "Content Mod");
        registered.ContentSignature = "sha256:portrait-content";
        var replacement = new Sprite
        {
            name = "runtime-clone",
            bounds = new Bounds(Vector3.zero, new Vector3(2f, 4f, 0f)),
            ContentSignature = registered.ContentSignature
        };
        SpriteIdentity.Owners[registered] = ("content-mod", "Content Mod");
        var runtime = new PortraitRuntime();
        var log = new ModLog();
        try
        {
            runtime.Initialize(log);
            store.isMagnifyingMode = true;
            Frame(runtime);
            source.sprite = replacement;
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(!object.ReferenceEquals(registered, replacement) &&
                !object.ReferenceEquals(registered.texture, replacement.texture),
                "content recovery covers a new Sprite and cloned Texture rather than reference aliases");
            Check(toolbar.ModName == "Content Mod", "unique registered content hash recovers the actual source mod in the runtime");
            Call(runtime, "ChangeProfile", 1.65f, .15f, -.2f);
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1 && data.Store.TryGetModProfile("content-mod", out PortraitProfile modProfile) &&
                Math.Abs(modProfile.Scale - 1.65f) < .0001f && Math.Abs(modProfile.OffsetX - .15f) < .0001f &&
                Math.Abs(modProfile.OffsetY + .2f) < .0001f,
                "a content-recovered owner can save the current presentation as a mod-wide profile");
            data.Flush();

            var collisionOne = OwnedSprite("registered-collision-one", "collision-a", "Collision A");
            var collisionTwo = OwnedSprite("registered-collision-two", "collision-b", "Collision B");
            collisionOne.ContentSignature = collisionTwo.ContentSignature = "sha256:shared-content";
            SpriteIdentity.Owners[collisionOne] = ("collision-a", "Collision A");
            SpriteIdentity.Owners[collisionTwo] = ("collision-b", "Collision B");
            source.sprite = new Sprite
            {
                name = "shared-content-clone",
                bounds = new Bounds(Vector3.zero, new Vector3(2f, 4f, 0f)),
                ContentSignature = collisionOne.ContentSignature
            };
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            string before = data.Store.ToJson();
            int unavailable = toolbar.UnavailableCalls;
            toolbar.ApplyToMod();
            Check(toolbar.ModName == null,
                "identical content registered to different mods remains ambiguous in the toolbar (" + toolbar.ModName + ")");
            Check(toolbar.UnavailableCalls == unavailable + 1,
                "ambiguous content refuses bulk application with feedback");
            Check(data.Store.ToJson() == before && !data.Dirty,
                "ambiguous content refuses bulk application without modifying preferences");

            string[] changedContent = { "sha256:transformed-content", "sha256:cropped-content", "sha256:recolored-content" };
            string[] changes = { "transform", "crop", "pixel color" };
            for (int i = 0; i < changedContent.Length; i++)
            {
                source.sprite = new Sprite
                {
                    name = "changed-content-" + changes[i],
                    bounds = new Bounds(Vector3.zero, new Vector3(2f, 4f, 0f)),
                    ContentSignature = changedContent[i]
                };
                Frame(runtime);
                toolbar = Field<PortraitToolbar>(runtime, "toolbar");
                Check(toolbar.ModName == null, changes[i] + " content no longer matches a registered source texture");
                before = data.Store.ToJson();
                unavailable = toolbar.UnavailableCalls;
                toolbar.ApplyToMod();
                Check(toolbar.UnavailableCalls == unavailable + 1 && data.Store.ToJson() == before && !data.Dirty,
                    changes[i] + " content cannot inherit a source owner or write a mod-wide profile");
            }
        }
        finally
        {
            runtime.Shutdown();
            SpriteIdentity.Owners.Clear();
        }
        Check(log.Errors.Count == 0, "content owner recovery lifecycle completes without runtime errors");
    }

    private static void TestIncrementalOwnerLookup()
    {
        SpriteIdentity.Owners.Clear();
        SpriteIdentity.PendingOwnerFrames.Clear();
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.ApplyToMod("deferred-mod", 1.8f, .2f, -.3f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("incremental-owner");
        SpriteIdentity.Owners[source.sprite] = ("deferred-mod", "Deferred Mod");
        SpriteIdentity.PendingOwnerFrames[source.sprite] = 3;
        var runtime = new PortraitRuntime();
        var log = new ModLog();
        try
        {
            runtime.Initialize(log);
            store.isMagnifyingMode = true;
            int queries = SpriteIdentity.OwnerQueries;
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            string before = data.Store.ToJson();
            Check(SpriteIdentity.OwnerQueries == queries + 1,
                "a newly bound portrait consumes one owner probe in its arrival frame");
            Check(toolbar.OwnerPending && !toolbar.ApplyModInteractable && toolbar.ModName == null,
                "incomplete identification shows pending and disables batch application");
            Shown(runtime, 1.4f, 0f, -.065f,
                "normal display remains available without applying an unconfirmed mod profile");
            queries = SpriteIdentity.OwnerQueries;
            Frame(runtime);
            Check(SpriteIdentity.OwnerQueries == queries + 1 && toolbar.OwnerPending,
                "unfinished lookup resumes on the next frame instead of waiting one second");
            toolbar.ApplyToMod();
            Check(toolbar.OwnerPending && !toolbar.ApplyModInteractable && toolbar.AppliedCalls == 0 &&
                data.Store.ToJson() == before && !data.Dirty,
                "clicks while identification is pending cannot write a mod-wide preference");
            Call(runtime, "ChangeProfile", 1.65f, .1f, -.2f);
            Check(toolbar.OwnerPending && !toolbar.ApplyModInteractable,
                "single-image edits retain the pending source indication");
            Frame(runtime);
            Check(toolbar.OwnerPending, "lookup still waits while bounded work remains");
            data.Flush();
            before = data.Store.ToJson();
            Frame(runtime);
            Check(!toolbar.OwnerPending && toolbar.ApplyModInteractable && toolbar.ModName == "Deferred Mod",
                "completion refreshes the source and enables batch application");
            Shown(runtime, 1.65f, .1f, -.2f,
                "a newer single-image edit made during identification wins over the old mod preset");
            Check(data.Store.ToJson() == before && !data.Dirty,
                "identification completion itself does not write preferences");
            queries = SpriteIdentity.OwnerQueries;
            for (int i = 0; i < 3; i++) Frame(runtime);
            Check(SpriteIdentity.OwnerQueries == queries,
                "completed identification returns to one-second probing");
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1 && toolbar.LastAppliedMod == "Deferred Mod",
                "a user can apply the confirmed source after incremental identification finishes");
            Check(data.Store.TryGetModProfile("deferred-mod", out PortraitProfile preset) &&
                Math.Abs(preset.Scale - 1.65f) < .0001f,
                "confirmed batch action saves the user's current scale");
            data.Flush();

            data.Store.ApplyToMod("next-mod", 1.9f, -.1f, -.4f);
            data.Flush();
            var abandoned = OwnedSprite("abandoned-owner", "deferred-mod", "Deferred Mod");
            SpriteIdentity.PendingOwnerFrames[abandoned] = 9;
            source.sprite = abandoned;
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar.OwnerPending, "another portrait may leave its own search unfinished");
            var next = OwnedSprite("next-owner", "next-mod", "Next Mod");
            SpriteIdentity.PendingOwnerFrames[next] = 1;
            source.sprite = next;
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar.OwnerPending && toolbar.ModName == null && !toolbar.ApplyModInteractable,
                "switching portraits clears the previous source and batch availability");
            Shown(runtime, 1.4f, 0f, -.065f,
                "new portrait cannot inherit the previous pending source's profile");
            before = data.Store.ToJson();
            Frame(runtime);
            Check(!toolbar.OwnerPending && toolbar.ModName == "Next Mod" && toolbar.ApplyModInteractable,
                "only the new portrait's confirmed source reaches the toolbar");
            Shown(runtime, 1.9f, -.1f, -.4f,
                "the next portrait adopts its existing mod profile after identification completes");
            Check(data.Store.ToJson() == before && !data.Dirty,
                "switching and identifying portraits cannot overwrite either mod's profile");

            source.sprite = new Sprite { name = "unknown-after-search", bounds = next.bounds };
            SpriteIdentity.PendingOwnerFrames[source.sprite] = 1;
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar.OwnerPending, "an unmatched portrait starts with the pending indication");
            Frame(runtime);
            Check(!toolbar.OwnerPending && toolbar.ModName == null && !toolbar.ApplyModInteractable,
                "an exhausted unmatched search changes pending to unknown even without an owner change");
            before = data.Store.ToJson();
            toolbar.ApplyToMod();
            Check(toolbar.UnavailableCalls == 1 && data.Store.ToJson() == before && !data.Dirty,
                "a completed unknown search still refuses batch application without writing");
        }
        finally
        {
            runtime.Shutdown();
            SpriteIdentity.Owners.Clear();
            SpriteIdentity.PendingOwnerFrames.Clear();
        }
        Check(log.Errors.Count == 0, "incremental ownership lifecycle completes without runtime errors");
    }

    private static void TestUnreadableImageIsolation()
    {
        SpriteIdentity.Owners.Clear();
        ProfilePersistence.Seed = new ProfileStore();
        ProfilePersistence.Seed.Set("readable-after-dynamic", 1.8f, .1f, -.3f);
        ProfilePersistence.Seed.ApplyToMod("late-dynamic-owner", 1.9f, -.1f, -.4f);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        var store = NewStore();
        var source = NewSource("before-dynamic");
        var runtime = new PortraitRuntime();
        var log = new ModLog();
        try
        {
            runtime.Initialize(log);
            store.isMagnifyingMode = true;
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            string originalData = data.Store.ToJson();
            var dynamicImage = new Sprite { name = "dynamic-without-stable-key", bounds = source.sprite.bounds };
            SpriteIdentity.KeyFailures[dynamicImage] = new UnityException("controlled identity readback failure");
            SpriteIdentity.OwnerFailures[dynamicImage] = new ArgumentException("Texture is not readable");
            source.sprite = dynamicImage;
            Frame(runtime);
            var toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(!Field<bool>(runtime, "faulted") && runtime.OwnsObserverInput && toolbar != null,
                "unreadable dynamic image leaves observer input and toolbar available");
            Check(Field<string>(runtime, "imageKey") == null && !toolbar.ApplyModInteractable,
                "unreadable image has no invented persistent identity or unverified mod action");
            Shown(runtime, 1.4f, 0f, -.065f, "unreadable identity does not prevent automatic positioning");
            int warnings = log.Warnings.Count;
            for (int i = 0; i < 3; i++) { Time.unscaledTime += 1.1f; Frame(runtime); }
            Check(warnings == 2 && log.Warnings.Count == warnings && log.Errors.Count == 0,
                "repeated texture failures produce one warning per optional service without global faults");

            Call(runtime, "ChangeProfile", 1.65f, .1f, -.2f);
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Shown(runtime, 1.65f, .1f, -.2f, "manual edit survives repeated failed owner probes");
            Check(data.Store.ToJson() == originalData && !data.Dirty,
                "manual changes without a stable identity remain in memory and never alter saved profiles");
            int forcedQueries = SpriteIdentity.ForcedOwnerQueries;
            toolbar.ApplyToMod();
            Check(SpriteIdentity.ForcedOwnerQueries == forcedQueries + 1 && toolbar.AppliedCalls == 0 &&
                data.Store.ToJson() == originalData,
                "batch click forces a fresh ownership check and refuses the failed read without writing");
            store.isMagnifyingMode = false;
            Frame(runtime);
            store.isMagnifyingMode = true;
            Frame(runtime);
            Shown(runtime, 1.65f, .1f, -.2f, "closing and reopening observer retains current dynamic image edits");

            SpriteIdentity.OwnerFailures.Remove(dynamicImage);
            SpriteIdentity.Owners[dynamicImage] = ("late-dynamic-owner", "Dynamic Owner");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(toolbar.ModName == "Dynamic Owner", "ownership may recover without recreating the image or scene");
            Shown(runtime, 1.65f, .1f, -.2f, "later owner discovery cannot replace a temporary manual choice");
            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1 && data.Store.TryGetModProfile("late-dynamic-owner", out PortraitProfile bulk) &&
                Math.Abs(bulk.Scale - 1.65f) < .0001f,
                "a verified owner permits an explicit batch save even if no per-image key can be generated");
            data.Flush();
            string afterBulk = data.Store.ToJson();
            toolbar.Reset();
            Shown(runtime, 1.4f, 0f, -.065f, "reset to automatic overrides the current dynamic image's bulk choice in memory");
            SpriteIdentity.Owners.Remove(dynamicImage);
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            SpriteIdentity.Owners[dynamicImage] = ("late-dynamic-owner", "Dynamic Owner");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Shown(runtime, 1.4f, 0f, -.065f, "owner loss and recovery preserve the temporary automatic choice");
            toolbar.OriginalSize();
            Shown(runtime, 1f, 0f, 0f, "original-size action remains usable on an unidentified image");
            Check(data.Store.ToJson() == afterBulk && !data.Dirty,
                "temporary automatic and original-size actions cannot write an invalid image key");

            source.sprite = new Sprite { name = "readable-after-dynamic", bounds = dynamicImage.bounds };
            Frame(runtime);
            toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Shown(runtime, 1.8f, .1f, -.3f, "next readable portrait restores its saved preference in the same scene");
            Check(toolbar != null && !Field<bool>(runtime, "faulted"), "next customer keeps a working editor without scene restart");
            SpriteIdentity.OwnerFailures[source.sprite] = new InvalidOperationException("controlled owner read failure");
            Time.unscaledTime += 1.1f;
            Frame(runtime);
            Call(runtime, "ChangeProfile", 1.7f, -.1f, -.2f);
            Check(data.Store.TryGet("readable-after-dynamic", out PortraitProfile saved) &&
                Math.Abs(saved.Scale - 1.7f) < .0001f,
                "ownership failure does not disable persistent single-image edits with a valid identity");
            Check(log.Errors.Count == 0, "all texture boundary failures remain local to optional identity and ownership features");
        }
        finally
        {
            runtime.Shutdown();
            SpriteIdentity.KeyFailures.Clear();
            SpriteIdentity.OwnerFailures.Clear();
            SpriteIdentity.Owners.Clear();
        }
    }

    private static void TestAnimationIdentityResolution()
    {
        var resolver = new PortraitAnimation();
        ModLoader.Mods.Clear();
        var simpleObject = new GameObject("simpleAnimation");
        var simpleRenderer = simpleObject.AddComponent<SpriteRenderer>();
        var simpleAnchor = new Sprite { name = "simple-anchor", bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
        var simpleFrame = new Sprite { name = "simple-frame", bounds = new Bounds(Vector3.zero, new Vector3(5, 2, 0)) };
        var simple = simpleObject.AddComponent<SimpleAnimator>();
        simple.sprites = new List<Sprite> { simpleAnchor, simpleFrame };
        simpleRenderer.sprite = simpleFrame;
        Check(resolver.ResolveIdentity(simpleRenderer, out bool canBulk) == simpleAnchor && !canBulk,
            "SimpleAnimator frames resolve to the first sequence sprite as a stable portrait identity");
        simpleRenderer.sprite = new Sprite { name = "simple-outsider", bounds = simpleFrame.bounds };
        Check(resolver.ResolveIdentity(simpleRenderer) == simpleRenderer.sprite,
            "a sprite outside SimpleAnimator's frame set is treated as a new identity");
        simple.enabled = false;
        simpleRenderer.sprite = simpleFrame;
        Check(resolver.ResolveIdentity(simpleRenderer) == simpleFrame, "disabled animation no longer claims a reused sprite");

        var coroutineObject = new GameObject("coroutineAnimation");
        var coroutineRenderer = coroutineObject.AddComponent<SpriteRenderer>();
        var coroutineAnchor = new Sprite { name = "coroutine-anchor", bounds = new Bounds(Vector3.zero, new Vector3(3, 6, 0)) };
        var coroutineFrame = new Sprite { name = "coroutine-frame", bounds = new Bounds(Vector3.zero, new Vector3(4, 1, 0)) };
        coroutineObject.AddComponent<SimpleSpriteAnimator>().frames = new[] { null, coroutineAnchor, coroutineFrame };
        coroutineRenderer.sprite = coroutineFrame;
        Check(resolver.ResolveIdentity(coroutineRenderer) == coroutineAnchor,
            "SimpleSpriteAnimator frames resolve to the first non-null sequence sprite");

        var sarronaObject = new GameObject("sarronaAnimation");
        var sarronaRenderer = sarronaObject.AddComponent<SpriteRenderer>();
        var portrait = new Sprite { name = "sarrona-base", bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
        var sarronaMod = new LoadedMod { Manifest = new ModManifest { ID = "sarrona_the_dragon", Name = "Sarrona" } };
        sarronaMod.Sprites[portrait.name] = portrait;
        ModLoader.Mods.Add(sarronaMod);
        var cell = AtlasCell(portrait.name, 6, 2);
        var nextCell = AtlasCell(portrait.name, 3, 7);
        sarronaRenderer.sprite = cell;
        Check(resolver.ResolveIdentity(sarronaRenderer) == cell, "a matching atlas name without the playback component does not establish ownership");
        sarronaObject.AddComponent<SarronaTheDragon.SarronaIdlePlayback>();
        Check(resolver.ResolveIdentity(sarronaRenderer) == portrait,
            "a registered Sarrona animation atlas cell resolves to its base portrait");
        sarronaRenderer.sprite = nextCell;
        Check(resolver.ResolveIdentity(sarronaRenderer) == portrait,
            "Sarrona animation cells keep identity stable when their cropped bounds differ");
        var unrelated = new Sprite
        {
            name = portrait.name,
            bounds = cell.bounds,
            texture = new Texture2D { name = "Unrelated/Portrait" }
        };
        sarronaRenderer.sprite = unrelated;
        Check(resolver.ResolveIdentity(sarronaRenderer) == unrelated,
            "a same-name sprite from an unrelated texture remains a separate image");

        sarronaMod.IsEnabled = false;
        sarronaRenderer.sprite = nextCell;
        Check(resolver.ResolveIdentity(sarronaRenderer) == nextCell,
            "disabled Sarrona mod registration cannot claim a matching texture");
        sarronaMod.IsEnabled = true;
        sarronaMod.Manifest.ID = "other_mod";
        Check(resolver.ResolveIdentity(sarronaRenderer) == nextCell,
            "another mod ID cannot claim the Sarrona atlas convention");
        sarronaMod.Manifest.ID = "sarrona_the_dragon";
        sarronaMod.Sprites.Remove(portrait.name);
        Check(resolver.ResolveIdentity(sarronaRenderer) == nextCell,
            "an unregistered base portrait is not inferred from its texture name alone");
        sarronaMod.Sprites[portrait.name] = portrait;

        var variant = new Sprite { name = "sarrona-variant", bounds = new Bounds(Vector3.zero, new Vector3(3, 5, 0)) };
        sarronaMod.Sprites[variant.name] = variant;
        var variantCell = AtlasCell(variant.name, 6, 2);
        sarronaRenderer.sprite = variantCell;
        Check(resolver.ResolveIdentity(sarronaRenderer) == variant && variant != portrait,
            "a different Sarrona base portrait remains a separate identity");
        ModLoader.Mods.Clear();
    }

    private static void TestAnimatedPortraitRuntime()
    {
        SpriteIdentity.Owners.Clear();
        ProfilePersistence.Seed = new ProfileStore();
        var portrait = new Sprite { name = "sarrona-portrait", bounds = new Bounds(Vector3.zero, new Vector3(2, 4, 0)) };
        var firstCell = AtlasCell(portrait.name, 5, 2);
        var secondCell = AtlasCell(portrait.name, 3, 7);
        ProfilePersistence.Seed.Set(portrait.name, 1.65f, .12f, -.1f);
        SpriteIdentity.Owners[portrait] = ("sarrona_the_dragon", "Sarrona The Dragon");
        ModLoader.Mods.Clear();
        var sarronaMod = new LoadedMod { Manifest = new ModManifest { ID = "sarrona_the_dragon", Name = "Sarrona The Dragon" } };
        sarronaMod.Sprites[portrait.name] = portrait;
        ModLoader.Mods.Add(sarronaMod);
        PlayerStore.Instance = new PlayerStore { currentClientInstance = new object() };
        CustomUIManager.Instance = new CustomUIManager();
        StoreUIManager store = NewStore();
        SpriteRenderer source = NewSource("unused-native-name");
        source.gameObject.AddComponent<SarronaTheDragon.SarronaIdlePlayback>();
        source.sprite = firstCell;
        var runtime = new GameObject("animation-test-runtime").AddComponent<PortraitRuntime>();
        var log = new ModLog();
        try
        {
            Input.Down = Input.Held = false;
            runtime.Initialize(log);
            store.isMagnifyingMode = true;
            Frame(runtime);
            SpriteRenderer display = Display(runtime);
            PortraitToolbar toolbar = Field<PortraitToolbar>(runtime, "toolbar");
            Check(display != null && display.sprite == firstCell && Field<Sprite>(runtime, "activeSprite") == portrait,
                "the private renderer displays the current Sarrona cell while preferences use its base portrait");
            Check(Field<string>(runtime, "imageKey") == portrait.name && toolbar.ModName == "Sarrona The Dragon",
                "the base portrait supplies the saved image key and bulk owner");
            Near(display.transform.localScale.x, 1.65f, "animation uses the base portrait's saved manual scale");
            Near(display.transform.localPosition.x, .24f, "manual horizontal offset uses the base canvas width");
            Near(display.transform.localPosition.y, -.4f, "manual vertical offset uses the base canvas height");

            Call(runtime, "ChangeProfile", 1.7f, .12f, -.1f);
            Input.mousePosition = new Vector3(500, 500, 0);
            Input.Down = true;
            Input.Held = true;
            Frame(runtime);
            Input.mousePosition = new Vector3(550, 500, 0);
            source.sprite = secondCell;
            Check(!PortraitExtensions.TryGetCurrentDisplay(out _), "before late update a new animation cell cannot borrow a stale frame");
            Frame(runtime);
            Input.Held = false;
            Frame(runtime);
            var data = Field<ProfilePersistence>(runtime, "persistence");
            Check(data.Store.TryGet(portrait.name, out PortraitProfile dragged) && Math.Abs(dragged.OffsetX - .37f) < .0001f,
                "dragging an animated portrait stores movement in the base canvas coordinate system");

            source.sprite = secondCell;
            Frame(runtime);
            Check(ReferenceEquals(Display(runtime), display) && Field<PortraitToolbar>(runtime, "toolbar") == toolbar,
                "changing animation cells preserves the private renderer and editing toolbar");
            Check(display.sprite == secondCell && Field<Sprite>(runtime, "activeSprite") == portrait &&
                Field<string>(runtime, "imageKey") == portrait.name,
                "animation cell changes update the visible artwork without changing preference identity");
            Near(display.transform.localPosition.x, dragged.OffsetX * portrait.bounds.size.x,
                "dragged horizontal offset remains stable across animation bounds");
            Near(display.transform.localPosition.y, dragged.OffsetY * portrait.bounds.size.y,
                "dragged vertical offset remains stable across animation bounds");
            Near(display.bounds.size.x, secondCell.bounds.size.x * dragged.Scale,
                "rendered and hit-test bounds follow the current animation cell");
            Check(Field<GlassCounter>(runtime,"glass").LastPortraitSprite == secondCell, "the counter foreground gets the edited current cell");

            toolbar.ApplyToMod();
            Check(toolbar.AppliedCalls == 1 && data.Store.TryGetModProfile("sarrona_the_dragon", out PortraitProfile batch) &&
                Math.Abs(batch.Scale - dragged.Scale) < .0001f && Math.Abs(batch.OffsetX - dragged.OffsetX) < .0001f,
                "bulk adjustment is applied to the base portrait's registered mod owner");

            using (PortraitExtensions.Register(new TestExtension()))
            {
                Frame(runtime);
                var extToolbar = Field<PortraitToolbar>(runtime, "toolbar");
                var extDisplay = Display(runtime);
                source.sprite = firstCell;
                Frame(runtime);
                Check(Display(runtime) == extDisplay && extDisplay.sprite == firstCell && Field<PortraitToolbar>(runtime, "toolbar") == extToolbar,
                    "a framing-only extension keeps the editor and forwards the new animation cell");
                Near(extDisplay.transform.localPosition.x, dragged.OffsetX * portrait.bounds.size.x, "framing-only layout uses the full animation canvas");
                Core.AutomaticScale = 1.25f;
                Core.AutomaticOffsetY = .05f;
                Check(runtime.ResetAllPortraitAdjustments() && !data.Store.TryGetModProfile("sarrona_the_dragon", out _) &&
                    !data.Store.TryGet(portrait.name, out _) && Field<bool>(runtime, "automatic"), "global reset immediately clears image and batch choices on active animation");
                Near(extDisplay.transform.localScale.x, 1.25f, "global reset applies current configured scale");
                Near(extDisplay.transform.localPosition.y, -.015f * portrait.bounds.size.y, "global reset applies current configured offset to the base canvas");
                ResetAutomaticSettings();
            }

            Sprite unrelated = new Sprite { name = "unrelated-animation-replacement", bounds = secondCell.bounds };
            source.sprite = unrelated;
            Frame(runtime);
            Check(!ReferenceEquals(Display(runtime), display) && Field<Sprite>(runtime, "activeSprite") == unrelated &&
                Field<string>(runtime, "imageKey") == unrelated.name,
                "an unrelated replacement sprite receives a new runtime identity and profile");
            Near(Display(runtime).transform.localScale.x, 1.4f,
                "an unrecognized replacement keeps the normal automatic default instead of falling back");
        }
        finally
        {
            Input.Down = Input.Held = false;
            Input.mousePosition = new Vector3(500, 500, 0);
            ModLoader.Mods.Clear();
            runtime.Shutdown();
            SpriteIdentity.Owners.Clear();
        }
        Check(log.Errors.Count == 0, "animated portrait lifecycle completes without runtime errors");
    }

    private static Sprite AtlasCell(string name, float width, float height)
    {
        return new Sprite
        {
            name = name,
            bounds = new Bounds(Vector3.zero, new Vector3(width, height, 0)),
            texture = new Texture2D { name = "Animations/SarronaIdle/" + name }
        };
    }

    private static Sprite OwnedSprite(string key, string modId, string modName, float width=2f, float height=4f)
    {
        var sprite = new Sprite { name=key, bounds=new Bounds(Vector3.zero,new Vector3(width,height,0)) };
        SpriteIdentity.Owners[sprite] = (modId,modName);
        return sprite;
    }

    private static void ResetAutomaticSettings()
    {
        Core.AutomaticScale=1.4f;
        Core.AutomaticOffsetX=Core.AutomaticOffsetY=0f;
    }

    private static void Shown(PortraitRuntime runtime, float scale, float x, float y, string message)
    {
        var display = Display(runtime);
        Check(display != null && Math.Abs(display.transform.localScale.x-scale)<.0001f &&
            Math.Abs(display.transform.localPosition.x/display.sprite.bounds.size.x-x)<.0001f &&
            Math.Abs(display.transform.localPosition.y/display.sprite.bounds.size.y-y)<.0001f,
            message + " (actual " + (display == null ? "null" : display.transform.localScale.x + "," +
            display.transform.localPosition.x/display.sprite.bounds.size.x + "," +
            display.transform.localPosition.y/display.sprite.bounds.size.y) + ")");
    }

    private static void TestExtensions()
    {
        ProfilePersistence.Seed=new ProfileStore();
        ProfilePersistence.Seed.Set("original",1.2f,.1f,-.2f);
        PlayerStore.Instance=new PlayerStore { currentClientInstance=new object() };
        CustomUIManager.Instance=new CustomUIManager();
        StoreUIManager store=NewStore();
        SpriteRenderer source=NewSource("original");
        var nativeSprite=source.sprite;
        var camera=store.shootingCamera.GetComponent<Camera>();
        camera.transform.position=new Vector3(0f,1.21f,-10f);
        var log=new ModLog();
        var runtime=new PortraitRuntime(); runtime.Initialize(log);
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.2f,"base manual profile loads before optional extension");
        Check(!runtime.OwnsObserverFraming(store),"base mode never intercepts native camera framing");

        var expanded=new Sprite {name="expanded",bounds=new Bounds(new Vector3(0,-1,0),new Vector3(2,6,0))};
        var provider=new TestExtension {Image=expanded};
        IDisposable lease=PortraitExtensions.Register(provider);
        Frame(runtime);
        Check(Display(runtime).sprite==expanded && source.sprite==nativeSprite,"extension changes only the private presented sprite");
        Near(Display(runtime).transform.localScale.x,1.4f,"extension gets independent automatic defaults rather than the base manual choice");
        Near(Display(runtime).transform.localPosition.y,-.39f,"extension offset is normalized to its own six-unit canvas");
        Shown(runtime,1.4f,0f,-.065f,"extension uses the same defaults with its actual displayed canvas");
        var data=Field<ProfilePersistence>(runtime,"persistence");
        Check(data.Store.Count==1 && !data.Dirty,"entering an extension does not write defaults or overwrite base preferences");
        string extendedKey=Field<string>(runtime,"imageKey");
        Check(extendedKey!="original" && extendedKey.Contains("glass_window"),"extension preferences use an explicit independent scope");
        Check(!runtime.OwnsObserverFraming(store),"normal trading uses extension image without taking camera ownership");

        store.isMagnifyingMode=true;
        int beforeFrame=LetterboxManager.SizeWrites;
        Frame(runtime);
        Check(runtime.OwnsObserverFraming(store),"extension observer owns only the active store camera path");
        Near(camera.IntendedSize,1.62f,"extension observer includes the deeper glass-window bottom");
        Near(camera.transform.position.y,1.08f,"extension observer shifts frame down to include legs");
        Near(camera.transform.position.z,-10f,"extension framing preserves camera depth");
        Check(LetterboxManager.SizeWrites==beforeFrame+1,"observer frame is applied once at session entry");
        Frame(runtime);
        Check(LetterboxManager.SizeWrites==beforeFrame+1,"steady frames do not repeatedly write camera size");
        Check(!runtime.OwnsObserverFraming(new StoreUIManager()),"camera prefix never intercepts an unrelated store instance");

        Call(runtime,"ChangeProfile",1.6f,.2f,-.3f);
        Near(data.Store.Get("original").Scale,1.2f,"extension edits preserve the base profile");
        Near(data.Store.Get(extendedKey).Scale,1.6f,"extension edit is saved in its own profile");
        KeyBindHelper.SecondaryDown=true;
        Frame(runtime);
        Check(!runtime.OwnsObserverFraming(store),"asynchronous exit immediately releases extension camera ownership");
        Near(camera.IntendedSize,1.35f,"exit restores the native intended orthographic size");
        Near(camera.transform.position.y,1.21f,"exit restores the original observer position");
        Near(Display(runtime).transform.localScale.x,1.6f,"extension edit remains displayed while exit animation is pending");
        store.isMagnifyingMode=false;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.6f,"extension edit remains displayed in normal trading");

        store.isMagnifyingMode=true;
        Frame(runtime);
        lease.Dispose();
        Check(!runtime.OwnsObserverFraming(store),"unregistering releases camera interception immediately before the next frame");
        Frame(runtime);
        Check(Display(runtime).sprite==nativeSprite,"unregistering restores the original displayed image");
        Near(Display(runtime).transform.localScale.x,1.2f,"unregistering restores the untouched base manual choice");
        Near(camera.IntendedSize,1.35f,"unregistering during observer restores intended size");
        Near(camera.transform.position.y,1.21f,"unregistering during observer restores position");

        IDisposable nextLease=PortraitExtensions.Register(provider);
        lease.Dispose();
        Check(ReferenceEquals(PortraitExtensions.Current,provider),"disposing a stale lease cannot remove a newer registration");
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.6f,"re-enabling the same extension restores its separate manual choice");
        Call(runtime,"ResetCurrent");
        PortraitProfile ignored;
        Check(!data.Store.TryGet(extendedKey,out ignored),"restore automatic removes only the extension override");
        Near(data.Store.Get("original").Scale,1.2f,"extension reset leaves base preference intact");
        Call(runtime,"UseOriginalSize");
        Near(Display(runtime).transform.localScale.x,1f,"original-size button also works for extension presentations");
        Near(Display(runtime).transform.localPosition.y,0f,"original-size button restores zero offset for the extension image");

        provider.Ready=false;
        Frame(runtime);
        Check(!runtime.OwnsObserverFraming(store) && Display(runtime).sprite==nativeSprite,"unready layout safely returns camera and display to the base mode");
        provider.Ready=true;
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1f,"late extension recovery retains its manual 100 percent choice");
        provider.Throw=true;
        Frame(runtime);
        Frame(runtime);
        Check(!Field<bool>(runtime,"faulted") && log.Errors.Count==0,"provider exception does not permanently disable the base runtime");
        Check(log.Warnings.Count==1,"repeated provider errors emit one warning until recovery");
        Check(!runtime.OwnsObserverFraming(store) && Display(runtime).sprite==nativeSprite,"provider exception restores base camera and source presentation");
        provider.Throw=false;
        Frame(runtime);
        Check(runtime.OwnsObserverFraming(store),"provider can recover after an exception without restart");

        camera.enabled=false;
        Frame(runtime);
        Check(!runtime.OwnsObserverFraming(store) && !Field<bool>(runtime,"session"),"disabled observer camera releases extension session until usable again");
        Near(camera.IntendedSize,1.35f,"temporarily unavailable observer camera has its owned size restored");
        camera.enabled=true;
        Frame(runtime);
        Check(runtime.OwnsObserverFraming(store),"re-enabled observer camera resumes extension framing without user action");
        var previousCamera=camera;
        store.shootingCamera=new GameObject("replacementObserver");
        camera=store.shootingCamera.AddComponent<Camera>();
        camera.transform.position=new Vector3(0f,1.21f,-10f);
        Frame(runtime);
        Near(previousCamera.IntendedSize,1.35f,"replacing the observer camera restores the previous owned camera");
        Check(runtime.OwnsObserverFraming(store) && Field<Camera>(runtime,"viewCamera")==camera,
            "replacing the observer camera rebinds input and framing to the new camera");

        camera.transform.position=new Vector3(7f,8f,-10f);
        camera.IntendedSize=2.5f;
        nextLease.Dispose();
        Frame(runtime);
        Near(camera.transform.position.y,8f,"cleanup does not overwrite a newer external camera pose");
        Near(camera.IntendedSize,2.5f,"cleanup does not overwrite a newer external intended size");

        nextLease=PortraitExtensions.Register(provider);
        provider.Variant="another-art";
        Frame(runtime);
        Near(Display(runtime).transform.localScale.x,1.4f,"a distinct presentation variant has separate automatic defaults");
        runtime.Shutdown();
        nextLease.Dispose();
        Check(!source.forceRenderingOff && !runtime.OwnsObserverFraming(store),"shutdown releases extension display and camera ownership");
        Check(log.Errors.Count==0,"extension lifecycle produced no runtime exceptions");

        bool rejected=false;
        try { PortraitExtensions.Register(new TestExtension {Identity=""}); } catch(ArgumentException) {rejected=true;}
        Check(rejected && PortraitExtensions.Current==null,"invalid registration cannot occupy the extension slot");
        var first=PortraitExtensions.Register(new TestExtension());
        rejected=false;
        try { PortraitExtensions.Register(new TestExtension {Identity="other"}); } catch(InvalidOperationException) {rejected=true;}
        Check(rejected,"a second extension cannot silently steal an owned presentation slot");
        first.Dispose();
    }

    private static void TestVisualAccess()
    {
        ProfilePersistence.Seed=new ProfileStore();
        var store=NewStore();
        var source=NewSource("access-original");
        var log=new ModLog();
        var runtime=new GameObject("runtime").AddComponent<PortraitRuntime>();
        runtime.Initialize(log);
        SpriteRenderer borrowed;
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed == null,
            "current portrait is unavailable before the runtime binds a customer");
        Check(!PortraitExtensions.TryGetFloor("glass_window",out borrowed),
            "floor is unavailable before runtime scene binding");
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) && borrowed==null,
            "unregistered callers cannot borrow a portrait");
        Frame(runtime);
        Check(PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed == Display(runtime),
            "the effective portrait can be read in base mode without a registered extension");
        Check(!PortraitExtensions.TryGetDisplay("glass_window", out borrowed),
            "the legacy extension-scoped API remains unavailable without a registered extension");
        var provider=new TestExtension {Image=source.sprite};
        var lease=PortraitExtensions.Register(provider);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed),
            "an extension cannot read the base portrait before its presentation is applied");
        Frame(runtime);
        Check(PortraitExtensions.TryGetDisplay("glass_window",out borrowed) && borrowed==Display(runtime),
            "registered extension borrows the adjusted private renderer in normal trading");
        Check(PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed == Display(runtime),
            "the independent API returns the same effective renderer while GlassWindow owns presentation");
        Check(!PortraitExtensions.TryGetDisplay("other",out borrowed) && borrowed==null,
            "another extension ID cannot read the owned portrait");
        Check(PortraitExtensions.TryGetFloor("glass_window",out borrowed) && borrowed==Field<FloorBackdrop>(runtime,"floor").Display,
            "extension borrows the base supplemental floor");
        Check(PortraitExtensions.TryGetNativeFloor("glass_window",out borrowed) && borrowed==Field<FloorBackdrop>(runtime,"floor").NativeFloor,
            "extension borrows the native floor for composition");
        source.enabled=false;
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed),"source disabled between frames immediately hides borrowed portrait");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "current portrait access rejects a disabled source renderer");
        source.enabled=true;
        source.forceRenderingOff=false;
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed),"lost private-rendering ownership denies portrait access");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "current portrait access rejects lost source-rendering ownership");
        source.forceRenderingOff=true;
        Display(runtime).forceRenderingOff=true;
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed),"externally hidden private display is not resurrected by composition");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "current portrait access rejects a hidden private display");
        Display(runtime).forceRenderingOff=false;
        Display(runtime).enabled=false;
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) &&
            !PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "both portrait APIs reject a disabled private renderer before the next update");
        Display(runtime).enabled=true;
        Display(runtime).gameObject.SetActive(false);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) &&
            !PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "both portrait APIs reject an inactive private renderer before the next update");
        Display(runtime).gameObject.SetActive(true);
        store.isShootingMode=true;
        Check(PortraitExtensions.TryGetDisplay("glass_window",out borrowed) && borrowed==Display(runtime),
            "shooting keeps the adjusted portrait available to the fixed window");
        Check(PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed==Display(runtime),
            "current portrait remains available during shooting");
        Check(PortraitExtensions.TryGetFloor("glass_window",out borrowed),"fixed window retains floor during shooting");
        store.isShot=true;
        source.color=new Color(.2f,.2f,.25f,1f);
        Frame(runtime);
        Check(PortraitExtensions.TryGetDisplay("glass_window",out borrowed) && borrowed.color.Equals(source.color),
            "wound frames expose the same tinted adjusted portrait to the fixed window");
        Check(PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed==Display(runtime),
            "current portrait remains available until the wounded actor is hidden");
        source.gameObject.SetActive(false);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) && borrowed==null,
            "death hides the window portrait immediately before base cleanup runs");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed==null,
            "death immediately revokes the current portrait when the actor becomes inactive");
        Frame(runtime);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) &&
            !PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "both portrait APIs remain unavailable after fatal actor cleanup");
        Check(PortraitExtensions.TryGetFloor("glass_window",out borrowed),
            "the fixed window still receives its floor after the customer disappears");
        source.gameObject.SetActive(true);
        store.isShootingMode=false;
        store.isShot=false;
        Frame(runtime);
        lease.Dispose();
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) &&
            !PortraitExtensions.TryGetFloor("glass_window",out borrowed),"lease disposal immediately revokes visual access");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "current portrait access rejects an unregistered extension image until the base refreshes it");
        var replacement=new TestExtension {Image=source.sprite};
        lease=PortraitExtensions.Register(replacement);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed),"same ID new provider cannot borrow stale previous presentation");
        Frame(runtime);
        Check(PortraitExtensions.TryGetDisplay("glass_window",out borrowed),"new provider obtains access after its presentation is applied");
        replacement.Ready=false; Frame(runtime);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed),"unready extension cannot borrow the fallback base portrait");
        Check(PortraitExtensions.TryGetCurrentDisplay(out borrowed) && borrowed == Display(runtime) && borrowed.sprite == source.sprite,
            "the independent API exposes the valid base fallback when GlassWindow declines presentation");
        replacement.Ready=true; Frame(runtime);
        runtime.enabled=false;
        Check(!PortraitExtensions.TryGetFloor("glass_window",out borrowed),"disabled runtime denies all visual access");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "current portrait access is revoked when the runtime is disabled");
        runtime.enabled=true;
        runtime.gameObject.SetActive(false);
        Check(!PortraitExtensions.TryGetFloor("glass_window",out borrowed),"inactive runtime host denies visual access");
        runtime.gameObject.SetActive(true);
        store.gameObject.scene.isLoaded=false;
        Check(!PortraitExtensions.TryGetFloor("glass_window",out borrowed),"unloaded store scene cannot leak old background renderers");
        store.gameObject.scene.isLoaded=true;
        StoreClientMono.Instance=null; Frame(runtime);
        Check(!PortraitExtensions.TryGetDisplay("glass_window",out borrowed) && PortraitExtensions.TryGetFloor("glass_window",out borrowed),
            "fixed window still receives background when no customer is present");
        Check(!PortraitExtensions.TryGetCurrentDisplay(out borrowed),
            "current portrait API refuses access after the customer renderer is released");
        var nextStore=NewStore();
        Check(!PortraitExtensions.TryGetFloor("glass_window",out borrowed),"store replacement immediately revokes the prior scene visuals");
        Frame(runtime);
        var newer=new GameObject("new-runtime").AddComponent<PortraitRuntime>(); newer.Initialize(log); Frame(newer);
        runtime.Shutdown();
        Check(PortraitExtensions.TryGetFloor("glass_window",out borrowed) && borrowed==Field<FloorBackdrop>(newer,"floor").Display,
            "old runtime cleanup cannot revoke newer runtime visual access");
        newer.Shutdown();
        Check(!PortraitExtensions.TryGetFloor("glass_window",out borrowed) &&
            !PortraitExtensions.TryGetNativeFloor("glass_window",out borrowed),"shutdown revokes every borrowed visual before object destruction");
        lease.Dispose();
        Check(log.Errors.Count==0,"visual access lifecycle has no runtime exceptions");
    }

    private static MaterialPropertyBlock Block(SpriteRenderer renderer)
    {
        var result=new MaterialPropertyBlock();renderer.GetPropertyBlock(result);return result;
    }

    private static void TestPresentedTextureBindings()
    {
        ProfilePersistence.Seed=new ProfileStore();
        PlayerStore.Instance=new PlayerStore {currentClientInstance=new object()};
        NewStore();var source=NewSource("texture-source");var original=source.sprite;
        var originalMain=original.texture;var originalAlpha=new Texture2D();var otherTexture=new Texture2D();
        var sourceBlock=new MaterialPropertyBlock();
        // Match the observed engine behavior: GetPropertyBlock contains the old
        // sprite's textures, in addition to unrelated material overrides.
        sourceBlock.SetTexture("_MainTex",originalMain);
        sourceBlock.SetTexture("_AlphaTex",originalAlpha);
        sourceBlock.SetFloat("_EnableExternalAlpha",1f);
        sourceBlock.SetTexture("_OtherTexture",otherTexture);
        sourceBlock.SetFloat("_OtherFloat",.73f);
        sourceBlock.SetColor("_OtherColor",new Color(.2f,.3f,.4f,.5f));
        source.SetPropertyBlock(sourceBlock);
        var log=new ModLog();var runtime=new PortraitRuntime();runtime.Initialize(log);Frame(runtime);
        var displayed=Block(Display(runtime));
        Check(Display(runtime).sprite==original&&displayed.GetTexture("_MainTex")==originalMain,"base presentation samples its original sprite texture");
        Check(displayed.GetTexture("_AlphaTex")==Texture2D.whiteTexture&&displayed.GetFloat("_EnableExternalAlpha")==0f,"unsplit base sprite clears stale external alpha binding");
        Check(Block(source).GetTexture("_AlphaTex")==originalAlpha&&Block(source).GetFloat("_EnableExternalAlpha")==1f,"clearing display alpha does not alter source block");
        original.associatedAlphaSplitTexture=originalAlpha;Frame(runtime);displayed=Block(Display(runtime));
        Check(displayed.GetTexture("_AlphaTex")==originalAlpha&&displayed.GetFloat("_EnableExternalAlpha")==1f,"base split-alpha sprite keeps its own alpha texture");

        var expanded=new Sprite {name="texture-expanded",texture=new Texture2D(),bounds=new Bounds(new Vector3(0,-1,0),new Vector3(2,6,0))};
        var provider=new TestExtension {Image=expanded};var lease=PortraitExtensions.Register(provider);Frame(runtime);
        displayed=Block(Display(runtime));
        Check(Display(runtime).sprite==expanded&&displayed.GetTexture("_MainTex")==expanded.texture&&displayed.GetTexture("_MainTex")!=originalMain,"extended sprite replaces the copied original _MainTex");
        Check(displayed.GetTexture("_AlphaTex")==Texture2D.whiteTexture&&displayed.GetFloat("_EnableExternalAlpha")==0f,"unsplit extension clears source split-alpha sampling");
        Check(displayed.GetTexture("_OtherTexture")==otherTexture&&displayed.GetFloat("_OtherFloat")==.73f&&displayed.GetColor("_OtherColor").a==.5f,"texture rebinding preserves unrelated texture float and color overrides");
        Check(source.sprite==original&&Block(source).GetTexture("_MainTex")==originalMain&&Block(source).GetTexture("_AlphaTex")==originalAlpha&&Block(source).GetFloat("_EnableExternalAlpha")==1f,"extension leaves original sprite and all source texture bindings intact");
        Near(Display(runtime).transform.localPosition.y,-.39f,"texture binding retains extension-sized normalized placement");

        sourceBlock.SetFloat("_OtherFloat",.91f);source.SetPropertyBlock(sourceBlock);Frame(runtime);
        displayed=Block(Display(runtime));
        Check(displayed.GetTexture("_MainTex")==expanded.texture&&displayed.GetFloat("_OtherFloat")==.91f,"each sync keeps current unrelated source changes while rebinding extended texture");
        var extendedAlpha=new Texture2D();expanded.associatedAlphaSplitTexture=extendedAlpha;Frame(runtime);
        displayed=Block(Display(runtime));
        Check(displayed.GetTexture("_MainTex")==expanded.texture&&displayed.GetTexture("_AlphaTex")==extendedAlpha&&displayed.GetFloat("_EnableExternalAlpha")==1f,"split-alpha extension binds its own color and alpha textures");
        var beforeShot = Display(runtime);
        StoreUIManager.Instance.isShootingMode = true;
        Frame(runtime);
        Check(Display(runtime)==beforeShot && Display(runtime).sprite==expanded,
            "shooting retains the active replacement illustration without swapping back to source art");
        Check(Block(Display(runtime)).GetTexture("_MainTex")==expanded.texture && source.sprite==original,
            "shooting preserves replacement texture bindings without modifying native sprite ownership");
        StoreUIManager.Instance.isShootingMode = false;
        Frame(runtime);
        expanded.associatedAlphaSplitTexture=null;Frame(runtime);displayed=Block(Display(runtime));
        Check(displayed.GetTexture("_AlphaTex")==Texture2D.whiteTexture&&displayed.GetFloat("_EnableExternalAlpha")==0f,"removing extension split alpha clears previous binding on next sync");

        provider.Image=original;Frame(runtime);displayed=Block(Display(runtime));
        Check(Display(runtime).sprite==original&&displayed.GetTexture("_MainTex")==originalMain&&displayed.GetTexture("_AlphaTex")==originalAlpha&&displayed.GetFloat("_EnableExternalAlpha")==1f,"extension reusing source sprite restores original main and split-alpha bindings");
        provider.Image=expanded;Frame(runtime);lease.Dispose();Frame(runtime);displayed=Block(Display(runtime));
        Check(Display(runtime).sprite==original&&displayed.GetTexture("_MainTex")==originalMain&&displayed.GetTexture("_AlphaTex")==originalAlpha&&displayed.GetFloat("_EnableExternalAlpha")==1f,"disabling extension restores original main and split-alpha bindings");
        runtime.Shutdown();
        var restored=Block(source);
        Check(!source.forceRenderingOff&&source.sprite==original&&restored.GetTexture("_MainTex")==originalMain&&restored.GetTexture("_AlphaTex")==originalAlpha,"shutdown leaves original sprite and source textures unchanged");
        Check(restored.GetFloat("_OtherFloat")==.91f&&restored.GetTexture("_OtherTexture")==otherTexture&&restored.GetColor("_OtherColor").a==.5f,"source unrelated properties survive the entire extension lifecycle");
        Check(sourceBlock.GetTexture("_MainTex")==originalMain&&sourceBlock.GetTexture("_AlphaTex")==originalAlpha,"renderer property copy semantics do not mutate caller blocks");
        Check(log.Errors.Count==0,"texture binding lifecycle has no runtime errors");
    }

    private sealed class TestExtension : IPortraitExtension
    {
        public string Identity="glass_window", Variant="window";
        public string Id=>Identity;
        public Sprite Image;
        public bool Ready=true,Throw;
        public bool TryGetPresentation(SpriteRenderer source,out PortraitPresentation result)
        {
            if(Throw) throw new InvalidOperationException("injected provider error");
            result=Ready?new PortraitPresentation(Image??source.sprite,Variant,new Rect(-1.56f,-.54f,3.15f,3.24f)):null;
            return Ready;
        }
    }
}
