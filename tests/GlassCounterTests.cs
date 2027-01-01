using System;
using System.Linq;
using GlassCounterPortrait;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal static class GlassCounterTests
{
    private static int assertions;
    private static int Main()
    {
        TestIndependentForeground();
        TestOwnDisplayCopy();
        TestSecurityDisplayCopies();
        TestVisibilityAndLifetime();
        TestLateAssetsAndFailure();
        TestForcedSortingAndToggle();
        TestShutterProjectionAndTint();
        TestUnavailableShutter(); TestShortCounter();
        Console.WriteLine("PASS: " + assertions + " GlassCounter foreground assertions (controlled Unity boundaries; no live stencil rendering).");
        return 0;
    }

    private static void TestIndependentForeground()
    {
        var floor = Source("our-floor", 960, 540);
        var portrait = Source("our-adjusted-portrait", 220, 420);
        portrait.sortingOrder = 2;
        var external = Source("front_counter", 960, 540);
        external.sortingOrder = 7;
        external.color = new Color(.4f, .5f, .6f, .7f);
        var skinProperties = new MaterialPropertyBlock();
        skinProperties.SetFloat(123, 17f);
        external.SetPropertyBlock(skinProperties);
        Sprite externalSprite = external.sprite;
        Material externalMaterial = external.sharedMaterial;
        SpriteRenderer.PropertyReads = 0;
        var glass = new GlassCounter();
        glass.Apply(floor, portrait);
        GameObject root = CurrentRoot();
        var group = root.GetComponent<SortingGroup>();
        Check(group.sortingLayerID == 0 && group.sortingOrder == 7 && root.transform.parent == floor.transform,
            "default composition retains its native layer order and nesting below the shutter");
        Check(Near(root.transform.localPosition.z, -.01f) && root.transform.parent == floor.transform,
            "composition is nearer than native z0 while following only our floor anchor");
        SpriteRenderer bottom = Child("counter_floor"), person = Child("counter_portrait"), top = Child("counter_glass");
        CheckMaskedLayers(person);
        GameObject maskHost = Find("glass_counter_portrait.counter_mask");
        SpriteMask mask = maskHost.GetComponent<SpriteMask>();
        Check(maskHost.transform.parent == root.transform && mask.isCustomRangeActive,
            "mask is scoped inside the private sorting group with explicit internal range");
        Check(mask.sprite.rect.width == 286 && mask.sprite.rect.height == 46 &&
            Near(maskHost.transform.localPosition.x, 0) && Near(maskHost.transform.localPosition.y, .37f),
            "fixed mask covers original and 1.0.5 counter union x337..622 y210..255");
        Check(mask.sprite.texture.Pixels.All(p => p.a == 255), "mask is entirely opaque");
        Check(top.sprite.rect.width == 285 && top.sprite.rect.height == 46 &&
            Near(top.transform.localPosition.x, .005f) && Near(top.transform.localPosition.y, .37f),
            "fixed glass retains native counter shape x338..622 y210..255");
        var tex = top.sprite.texture; var px = tex.Pixels; int mid = 285 * 23 + 142, up = tex.Uploads;
        Check(px.All(p => p.a <= 75 && p.r == 225 && p.b == 240) && px[0].a == 0 && px[mid].a == 75, "default overlay");
        glass.SetOverlay(new Color32(225, 225, 240, 75), 12f); Check(tex.Uploads == up, "unchanged settings do not repaint");
        glass.SetOverlay(new Color32(10, 20, 30, 200), 0f); px = tex.Pixels;
        Check(tex.Uploads == up + 1 && px.All(p => p.r == 10 && p.g == 20 && p.b == 30 && p.a == 200), "live colour, strength and crisp edge");
        glass.SetOverlay(new Color32(10, 20, 30, 0), 23f); Check(tex.Pixels.All(p => p.a == 0), "strength 0 hides it");
        glass.SetOverlay(new Color32(10, 20, 30, 100), 23f); px = tex.Pixels; Check(px[0].a == 0 && px[mid].a > 90, "widest softness still peaks mid-strip");
        Check(bottom.sharedMaterial != floor.sharedMaterial && person.sharedMaterial == portrait.sharedMaterial &&
            bottom.sharedMaterial == top.sharedMaterial && top.sharedMaterial.shader.name == "Sprites/Default",
            "all private layers use one owned default sprite material");
        Check(external.sprite == externalSprite && external.sharedMaterial == externalMaterial && !external.forceRenderingOff &&
            external.enabled && external.sortingOrder == 7 && external.color.Equals(new Color(.4f, .5f, .6f, .7f)),
            "unrelated native/skin counter state remains untouched");
        Check(SpriteRenderer.PropertyReads == 1, "only the portrait's own effects are read"); var fx = new MaterialPropertyBlock(); portrait.GetPropertyBlock(fx); fx.SetFloat(777, .6f); portrait.SetPropertyBlock(fx); glass.Apply(floor, portrait); person.GetPropertyBlock(fx); Check(Near(fx.GetFloat(777), .6f) && fx.GetTexture(Shader.PropertyToID("_MainTex")) == portrait.sprite.texture, "silhouette blend follows the customer");
        fx.SetFloat(777, 0f); portrait.SetPropertyBlock(fx); glass.Apply(floor, portrait); person.GetPropertyBlock(fx); Check(Near(fx.GetFloat(777), 0f), "blend clears again"); glass.Apply(floor, portrait);
        Sprite fixedGlass = top.sprite;
        int objectCount = GameObject.All.Count;
        for (int i = 0; i < 20; i++)
        {
            external.sprite = MakeSprite(960, 540);
            glass.Apply(floor, portrait);
        }
        Check(top.sprite == fixedGlass && GameObject.All.Count == objectCount,
            "arbitrary external skin replacements do not rebuild or change foreground");
        glass.Dispose();
        Check(!externalSprite.Destroyed && !floor.sprite.Destroyed && !portrait.sprite.Destroyed,
            "dispose never destroys source assets");
        Check(root.Destroyed && fixedGlass.Destroyed && fixedGlass.texture.Destroyed && top.sharedMaterial.Destroyed,
            "dispose releases owned hierarchy sprite texture and material");
        glass.Dispose();
    }

    private static void TestOwnDisplayCopy()
    {
        var floor = Source("our-floor", 960, 540);
        floor.transform.localScale = new Vector3(2, 3, 1);
        floor.transform.position = new Vector3(3, 4, 0);
        var portrait = Source("our-adjusted-portrait", 180, 300);
        portrait.transform.position = new Vector3(1, 2, 0);
        portrait.transform.localScale = new Vector3(1.4f, 1.8f, 1);
        portrait.transform.rotation = new Quaternion(0, 0, .1f, .995f);
        portrait.flipX = true;
        portrait.color = new Color(.7f, .4f, .2f, .9f);
        portrait.sprite.associatedAlphaSplitTexture = new Texture2D(180, 300, TextureFormat.RGBA32, false);
        var glass = new GlassCounter();
        glass.Apply(floor, portrait);
        SpriteRenderer copied = Child("counter_portrait");
        Check(copied.sprite == portrait.sprite && copied.flipX && copied.color.Equals(portrait.color),
            "only final owned portrait image tint and flip are copied");
        Check(Near(copied.transform.position.x, 1) && Near(copied.transform.position.y, 2) &&
            Near(copied.transform.lossyScale.x, 1.4f) && Near(copied.transform.lossyScale.y, 1.8f),
            "portrait world pose survives a scaled and translated floor anchor");
        Check(Near(copied.transform.rotation.z, portrait.transform.rotation.z), "portrait world rotation follows the supplied display");
        var props = new MaterialPropertyBlock();
        copied.GetPropertyBlock(props);
        Check(props.GetTexture(Shader.PropertyToID("_MainTex")) == portrait.sprite.texture &&
            props.GetTexture(Shader.PropertyToID("_AlphaTex")) == portrait.sprite.associatedAlphaSplitTexture &&
            props.GetFloat(Shader.PropertyToID("_EnableExternalAlpha")) == 1,
            "private portrait binds actual image and split alpha without importing source material");
        portrait.sprite = MakeSprite(200, 350);
        portrait.flipX = false;
        glass.Apply(floor, portrait);
        copied.GetPropertyBlock(props);
        Check(copied.sprite == portrait.sprite && !copied.flipX &&
            props.GetTexture(Shader.PropertyToID("_AlphaTex")) == Texture2D.whiteTexture &&
            props.GetFloat(Shader.PropertyToID("_EnableExternalAlpha")) == 0,
            "portrait changes replace image and clear obsolete alpha binding");
        Check(!portrait.forceRenderingOff && portrait.enabled && !floor.forceRenderingOff,
            "source display visibility is never changed");
        glass.Dispose();
    }

    private static void TestVisibilityAndLifetime()
    {
        var floor = Source("our-floor", 960, 540);
        var portrait = Source("our-portrait", 180, 350);
        var glass = new GlassCounter();
        glass.Apply(floor, portrait);
        GameObject root = CurrentRoot();
        portrait.enabled = false;
        glass.Apply(floor, portrait);
        Check(!Child("counter_portrait").enabled && Child("counter_floor").enabled && Child("counter_glass").enabled,
            "customer hiding leaves the opaque floor and glass in place");
        portrait.enabled = true;
        portrait.forceRenderingOff = true;
        glass.Apply(floor, portrait);
        Check(!Child("counter_portrait").enabled && portrait.forceRenderingOff, "hidden source portrait is not borrowed or changed");
        floor.enabled = false;
        glass.Apply(floor, portrait);
        Check(!root.activeSelf && !floor.enabled, "no visible owned floor hides the entire foreground");
        floor.enabled = true;
        glass.Apply(floor, null);
        Check(root.activeSelf && !Child("counter_portrait").enabled, "floor recovers without customer or rebuilding root");
        CheckMaskedLayers();
        var nextFloor = Source("new-scene-floor", 960, 540);
        nextFloor.gameObject.scene.handle = 2;
        glass.Apply(nextFloor, null);
        Check(root.Destroyed && CurrentRoot().transform.parent == nextFloor.transform,
            "new anchor and scene release old hierarchy and attach only to new owned floor");
        GameObject secondRoot = CurrentRoot();
        Object.Destroy(nextFloor.gameObject);
        glass.Apply(nextFloor, null);
        Check(secondRoot.Destroyed, "destroyed owned anchor clears foreground resources");
        glass.Dispose();
    }

    private static void TestSecurityDisplayCopies()
    {
        var floor = Source("security-floor", 960, 540);
        var customer = Source("security-customer", 180, 350);
        customer.sortingOrder = 2;
        var firstActor = Source("security-first-actor", 180, 350);
        var secondActor = Source("security-second-actor", 180, 350);
        firstActor.sortingOrder = secondActor.sortingOrder = 1;
        firstActor.transform.position = new Vector3(-1, 2, 0);
        secondActor.transform.position = new Vector3(1, 2, 0);
        firstActor.color = new Color(.2f, .3f, .4f, .5f);
        var firstDisplay = AdaptedSecurityDisplay(firstActor, "security-first-display", -.18f);
        var secondDisplay = AdaptedSecurityDisplay(secondActor, "security-second-display", -.22f);
        var glass = new GlassCounter();
        glass.Apply(floor, customer, firstDisplay, secondDisplay);

        SpriteRenderer firstCopy = Child("counter_security_one");
        SpriteRenderer secondCopy = Child("counter_security_two");
        SpriteRenderer customerCopy = Child("counter_portrait");
        Check(firstCopy.enabled && secondCopy.enabled && firstCopy.sprite == firstDisplay.sprite &&
            secondCopy.sprite == secondDisplay.sprite,
            "both independently supplied police displays render at once");
        CheckMaskedLayers(firstCopy, secondCopy, customerCopy);
        Check(firstCopy.sortingOrder < customerCopy.sortingOrder && secondCopy.sortingOrder < customerCopy.sortingOrder,
            "both police copies remain behind the normal customer inside the glass");
        Check(Near(firstCopy.transform.position.x, firstDisplay.transform.position.x) &&
            Near(firstCopy.transform.position.y, firstDisplay.transform.position.y) &&
            Near(firstCopy.transform.lossyScale.x, 1.4f) && Near(secondCopy.transform.lossyScale.x, 1.4f),
            "police copies preserve the adapted world pose and enlarged scale");
        Check(firstCopy.color.Equals(firstActor.color), "police approach tint is copied independently from the customer");

        Shutter(Vector3.zero, new Vector3(0, 100, 0), new Vector3(0, 100, 0));
        firstDisplay.sortingOrder = short.MinValue;
        secondDisplay.sortingOrder = short.MaxValue;
        glass.Apply(floor, customer, firstDisplay, secondDisplay, true);
        CheckMaskedLayers(firstCopy, customerCopy, secondCopy);
        Check(firstCopy.sortingOrder < customerCopy.sortingOrder && customerCopy.sortingOrder < secondCopy.sortingOrder,
            "forced composition preserves the order of all three sources even at Unity's sorting limits");
        StoreShutterButton.Instance = null;

        Sprite nextFrame = MakeSprite(190, 360);
        firstDisplay.sprite = nextFrame;
        firstDisplay.color = new Color(.8f, .7f, .6f, .4f);
        secondDisplay.enabled = false;
        glass.Apply(floor, customer, firstDisplay, secondDisplay);
        Check(firstCopy.sprite == nextFrame && firstCopy.color.Equals(firstDisplay.color) && !secondCopy.enabled,
            "animated police frames and fade tint update while an absent second officer is hidden");
        firstDisplay.gameObject.SetActive(false);
        glass.Apply(floor, customer, firstDisplay, null);
        Check(!firstCopy.enabled && !secondCopy.enabled,
            "leaving officers stop rendering without affecting the customer portrait");
        CheckMaskedLayers(customerCopy);
        glass.Dispose();
    }

    private static void TestShortCounter()
    {
        GameObject.All.Clear();
        var store = new GameObject("store"); var wall = new GameObject("wall"); wall.transform.SetParent(store.transform, false);
        var floor = Source("our-floor", 960, 540); floor.transform.SetParent(wall.transform, false);
        var native = Source("front_counter", 960, 540);
        var glass = new GlassCounter(); glass.SetStyle(false, .5f); glass.Apply(floor, null);
        SpriteRenderer shorty = Child("counter_short"), top = Child("counter_glass");
        Check(!shorty.enabled && top.enabled, "missing counter falls back to the overlay");
        native.transform.SetParent(store.transform, false); glass.Apply(floor, null);
        Func<float, float> y = v => shorty.transform.position.y + v * shorty.transform.lossyScale.y;
        Check(shorty.enabled && !top.enabled && shorty.sprite == native.sprite, "short counter alone");
        Check(Near(y(.14f), .14f) && Near(y(.60f), .37f), "bottom edge fixed, height halved");
        for (int i = 0; i < 3; i++) glass.Apply(floor, null);
        Check(Near(y(.14f), .14f) && Near(y(.60f), .37f), "repeated frames do not drift");
        CheckOrder(shorty, top);
        glass.SetStyle(true, 1f); glass.Apply(floor, null); Check(shorty.enabled && top.enabled && Near(y(.60f), .60f), "both, full height");
        glass.SetStyle(true, .125f); glass.Apply(floor, null); Check(Near(y(.14f), .14f) && Near(y(.60f), .1975f), "one eighth height"); glass.SetStyle(true, 0f); glass.Apply(floor, null); Check(!shorty.enabled && top.enabled, "overlay alone");
        Check(native.enabled && Near(native.transform.localScale.y, 1f), "original counter untouched"); glass.Dispose();
    }
    private static void CheckOrder(SpriteRenderer s, SpriteRenderer top)
    { Check(s.sortingOrder == 4 && top.sortingOrder == 5 && s.maskInteraction == SpriteMaskInteraction.VisibleInsideMask, "portrait < counter < overlay"); }

    private static void CheckMaskedLayers(params SpriteRenderer[] portraits)
    {
        var mask = Find("glass_counter_portrait.counter_mask").GetComponent<SpriteMask>();
        SpriteRenderer floor = Child("counter_floor"), glass = Child("counter_glass");
        Check(glass.enabled && glass.gameObject.activeInHierarchy && glass.maskInteraction == SpriteMaskInteraction.None &&
            floor.sortingOrder < glass.sortingOrder, "the glass stays above the floor with no stencil clipping");
        foreach (var renderer in portraits.Prepend(floor))
        {
            Check(renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.sprite != null &&
                renderer.maskInteraction == SpriteMaskInteraction.VisibleInsideMask &&
                renderer.sortingLayerID == mask.backSortingLayerID && renderer.sortingLayerID == mask.frontSortingLayerID &&
                mask.backSortingOrder < renderer.sortingOrder && renderer.sortingOrder < mask.frontSortingOrder,
                renderer.gameObject.name + " must be strictly inside the counter mask, got " + renderer.sortingOrder +
                " between " + mask.backSortingOrder + " and " + mask.frontSortingOrder);
        }
        foreach (var portrait in portraits)
            Check(floor.sortingOrder < portrait.sortingOrder && portrait.sortingOrder < glass.sortingOrder,
                portrait.gameObject.name + " must be drawn between the floor and the glass");
    }

    private static SpriteRenderer AdaptedSecurityDisplay(SpriteRenderer source, string name, float offsetY)
    {
        var host = new GameObject(name);
        host.transform.SetParent(source.transform, false);
        host.transform.localPosition = new Vector3(0f, offsetY, 0f);
        host.transform.localScale = new Vector3(1.4f, 1.4f, 1f);
        var display = host.AddComponent<SpriteRenderer>();
        display.sprite = source.sprite;
        display.color = source.color;
        display.sortingOrder = source.sortingOrder;
        display.enabled = true;
        return display;
    }

    private static void TestLateAssetsAndFailure()
    {
        int before = GameObject.All.Count;
        var glass = new GlassCounter();
        glass.Apply(null, null);
        Check(GameObject.All.Count == before, "missing owned assets create no scene objects");
        var floor = Source("late-floor", 960, 540);
        Shader.Available = false;
        Time.unscaledTime = 0;
        glass.Apply(floor, null);
        Check(GameObject.All.Count == before + 1, "missing private shader does not change source or leave hierarchy");
        Shader.Available = true;
        glass.Apply(floor, null);
        Check(GameObject.All.Count == before + 1, "failed setup waits before retrying allocations");
        Time.unscaledTime = 1.1f;
        glass.Apply(floor, null);
        Check(CurrentRoot() != null && !floor.forceRenderingOff, "late shader recovers without source visibility mutations");
        glass.Dispose();
    }

    private static void TestForcedSortingAndToggle()
    {
        SortingLayer.Values = new[] {
            new SortingLayer { id = 991, value = -100 },
            new SortingLayer { id = 17, value = 400 },
            new SortingLayer { id = 82, value = 50 }
        };
        SortingLayer.Reads = 0;
        var floor = Source("forced-floor", 960, 540);
        var portrait = Source("forced-portrait", 200, 400);
        floor.color = new Color(.3f, .4f, .5f, .8f);
        portrait.color = new Color(.8f, .6f, .4f, .6f);
        var shutter = Shutter(Vector3.zero, new Vector3(0, 241, 0), new Vector3(0, 120.5f, 0));
        var external = Source("other-skin-overlay", 960, 540);
        external.sortingLayerID = 17;
        external.sortingOrder = 10;
        Sprite originalSprite = external.sprite;
        Material originalMaterial = external.sharedMaterial;
        var glass = new GlassCounter();
        glass.Apply(floor, portrait);
        var root = CurrentRoot();
        var top = Child("counter_glass");
        Sprite glassSprite = top.sprite;
        Material glassMaterial = top.sharedMaterial;
        int created = GameObject.All.Count;
        var group = root.GetComponent<SortingGroup>();
        Check(group.sortingLayerID == 0 && group.sortingOrder == 7 && Near(top.color.a, 1f),
            "default ignores a half-open shutter and custom higher sorting layers");

        glass.Apply(floor, portrait, true);
        Check(group.sortingLayerID == 17 && group.sortingOrder == 32767 && root.transform.parent == null,
            "forced mode uses highest layer value rather than largest id or final array entry");
        Check(CurrentRoot() == root && top.sprite == glassSprite && top.sharedMaterial == glassMaterial && GameObject.All.Count == created,
            "enabling compatibility reuses the owned hierarchy material and glass art");
        Check(Near(Child("counter_floor").color.a, .4f) && Near(Child("counter_portrait").color.a, .3f) && Near(top.color.a, .5f),
            "half opening multiplies each layer's own source alpha");
        int layerReads = SortingLayer.Reads;
        Check(layerReads > 0, "compatibility resolves the configured sorting layers");
        for (int i = 0; i < 15; i++) glass.Apply(floor, portrait, true);
        Check(SortingLayer.Reads == layerReads, "steady frames do not allocate or reread sorting-layer lists");
        floor.transform.position = new Vector3(3, 4, 5);
        floor.transform.localScale = new Vector3(2, 3, 4);
        glass.Apply(floor, portrait, true);
        Check(root.transform.parent == null && Near(root.transform.position.x, 3) && Near(root.transform.position.y, 4) &&
            Near(root.transform.position.z, 4.96f) && Near(root.transform.lossyScale.x, 2) &&
            Near(root.transform.lossyScale.y, 3) && Near(root.transform.lossyScale.z, 4),
            "detached compatibility foreground still follows the moving scaled floor in world space");
        Check(Near(Child("counter_floor").transform.position.x, floor.transform.position.x) &&
            Near(Child("counter_portrait").transform.position.x, portrait.transform.position.x),
            "detached sorting preserves each supplied display's world position");

        glass.Apply(floor, portrait, false);
        Check(group.sortingLayerID == 0 && group.sortingOrder == 7 && root.transform.parent == floor.transform,
            "disabling compatibility restores original sorting and nesting");
        Check(Near(root.transform.localPosition.x, 0) && Near(root.transform.localPosition.y, 0) &&
            Near(root.transform.localPosition.z, -.01f) && Near(root.transform.localScale.x, 1) &&
            Near(root.transform.localScale.y, 1) && Near(root.transform.localScale.z, 1),
            "return to the anchor restores the original local pose without multiplying scale twice");
        Check(Near(Child("counter_floor").color.a, .8f) && Near(Child("counter_portrait").color.a, .6f) && Near(top.color.a, 1f),
            "disabling compatibility restores source alpha without residual fade");
        Check(CurrentRoot() == root && GameObject.All.Count == created, "both setting transitions avoid rebuilding the foreground");
        Check(external.sprite == originalSprite && external.sharedMaterial == originalMaterial && external.sortingLayerID == 17 &&
            external.sortingOrder == 10 && external.enabled && !external.forceRenderingOff && Near(external.color.a, 1f),
            "forced compatibility leaves the skin renderer and its shared assets untouched");
        Check(Near(shutter.blockerGameObject.transform.localPosition.y, 120.5f) &&
            Near(shutter.blockerStartPosition.y, 0) && Near(shutter.blockerEndPosition.y, 241) &&
            Near(floor.color.a, .8f) && Near(portrait.color.a, .6f),
            "sampling and fading never modify native shutter progress or supplied source colors");
        glass.Dispose();
        StoreShutterButton.Instance = null;
        SortingLayer.Values = new[] { new SortingLayer { id = 0, value = 0 } };
    }

    private static void TestShutterProjectionAndTint()
    {
        var floor = Source("projected-floor", 960, 540);
        var portrait = Source("projected-portrait", 200, 400);
        floor.color = new Color(.1f, .2f, .3f, .8f);
        portrait.color = new Color(.7f, .6f, .5f, .6f);
        var shutter = Shutter(new Vector3(4, 8, 2), new Vector3(10, 16, 2), new Vector3(7, 12, 2));
        var glass = new GlassCounter();
        glass.Apply(floor, portrait, true);
        var root = CurrentRoot();
        Check(root.activeSelf && Near(Child("counter_glass").color.a, .5f), "diagonal blocker trajectory yields halfway fade");
        shutter.blockerGameObject.transform.localPosition = new Vector3(11, 9, 2);
        glass.Apply(floor, portrait, true);
        Check(Near(Child("counter_glass").color.a, .5f), "perpendicular displacement does not change projected opening progress");
        Check(Near(Child("counter_floor").color.r, .1f) && Near(Child("counter_portrait").color.b, .5f),
            "fading preserves original RGB tint");
        shutter.blockerGameObject.SetActive(false);
        shutter.gameObject.SetActive(false);
        shutter.blockerGameObject.transform.localPosition = shutter.blockerEndPosition;
        glass.Apply(floor, portrait, true);
        Check(root.activeSelf && Near(Child("counter_glass").color.a, 1f),
            "inactive native shutter objects still report a valid fully open position");
        shutter.blockerGameObject.transform.localPosition = shutter.blockerStartPosition;
        glass.Apply(floor, portrait, true);
        Check(!root.activeSelf, "fully closed shutter hides the entire forced foreground");
        shutter.blockerGameObject.transform.localPosition = new Vector3(1, 4, 2);
        glass.Apply(floor, portrait, true);
        Check(!root.activeSelf, "progress before the closed endpoint clamps to hidden");
        shutter.blockerGameObject.transform.localPosition = new Vector3(13, 20, 2);
        glass.Apply(floor, portrait, true);
        Check(root.activeSelf && Near(Child("counter_glass").color.a, 1f), "progress beyond the open endpoint clamps to fully visible");

        shutter.blockerStartPosition = new Vector3(10, 0, 0);
        shutter.blockerEndPosition = new Vector3(2, 0, 0);
        shutter.blockerGameObject.transform.localPosition = new Vector3(8, 0, 0);
        glass.Apply(floor, portrait, true);
        Check(Near(Child("counter_glass").color.a, .25f), "reversed horizontal trajectory uses the actual endpoints rather than vertical distance");
        portrait.color = new Color(.7f, .6f, .5f, .2f);
        glass.Apply(floor, portrait, true);
        Check(Near(Child("counter_portrait").color.a, .05f) && Near(Child("counter_floor").color.a, .2f),
            "current source alpha is multiplied once on every frame without accumulated fading");
        glass.Dispose();
        StoreShutterButton.Instance = null;
    }

    private static void TestUnavailableShutter()
    {
        var floor = Source("guarded-floor", 960, 540);
        var glass = new GlassCounter();
        var shutter = Shutter(Vector3.zero, new Vector3(0, 100, 0), new Vector3(0, 100, 0));
        glass.Apply(floor, null, true);
        var root = CurrentRoot();
        Check(root.activeSelf, "valid open shutter shows a foreground even without a customer");
        StoreShutterButton.Instance = null;
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "missing shutter singleton fails closed");
        StoreShutterButton.Instance = shutter;
        var blocker = shutter.blockerGameObject;
        shutter.blockerGameObject = null;
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "missing blocker fails closed");
        shutter.blockerGameObject = blocker;
        shutter.gameObject.scene.handle = 2;
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "shutter from a different scene cannot control the foreground");
        shutter.gameObject.scene.handle = 1;
        blocker.scene.handle = 2;
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "blocker from a different scene cannot control the foreground");
        blocker.scene.handle = 1;
        shutter.blockerEndPosition = shutter.blockerStartPosition;
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "zero-length shutter travel fails closed");
        shutter.blockerEndPosition = new Vector3(0, float.PositiveInfinity, 0);
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "infinite travel fails closed");
        shutter.blockerEndPosition = new Vector3(0, 100, 0);
        blocker.transform.localPosition = new Vector3(float.NaN, 50, 0);
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "non-finite blocker position fails closed");
        blocker.transform.localPosition = shutter.blockerEndPosition;
        glass.Apply(floor, null, true);
        Check(root.activeSelf && Near(Child("counter_glass").color.a, 1f), "valid shutter data recovers visibility without rebuilding");
        Object.Destroy(blocker);
        glass.Apply(floor, null, true);
        Check(!root.activeSelf, "destroyed Unity blocker fails closed");
        glass.Apply(floor, null, false);
        Check(root.activeSelf && root.GetComponent<SortingGroup>().sortingOrder == 7 && Near(Child("counter_glass").color.a, 1f),
            "switching compatibility off restores default visibility even with unavailable shutter data");
        Shutter(Vector3.zero, new Vector3(0, 100, 0), new Vector3(0, 100, 0));
        glass.Apply(floor, null, true);
        Check(root.transform.parent == null && root.activeSelf, "re-enabling compatibility detaches the reused foreground again");
        Object.Destroy(floor.gameObject);
        Check(!root.Destroyed, "detached foreground is not owned by the destroyed floor hierarchy");
        glass.Apply(floor, null, true);
        Check(root.Destroyed, "destroyed anchor explicitly releases the detached forced foreground");
        glass.Dispose();
        StoreShutterButton.Instance = null;
    }

    private static StoreShutterButton Shutter(Vector3 start, Vector3 end, Vector3 position)
    {
        var shutter = new GameObject("native-shutter-control").AddComponent<StoreShutterButton>();
        shutter.blockerGameObject = new GameObject("native-shutter-blocker");
        shutter.blockerStartPosition = start;
        shutter.blockerEndPosition = end;
        shutter.blockerGameObject.transform.localPosition = position;
        StoreShutterButton.Instance = shutter;
        return shutter;
    }

    private static SpriteRenderer Source(string name, int width, int height)
    {
        var host = new GameObject(name);
        var source = host.AddComponent<SpriteRenderer>();
        source.sprite = MakeSprite(width, height);
        source.sharedMaterial = new Material(Shader.Find("external-test-material"));
        return source;
    }
    private static Sprite MakeSprite(int width, int height)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
    }
    private static GameObject Find(string name) { return GameObject.All.LastOrDefault(g => g != null && g.name == name); }
    private static GameObject CurrentRoot() { return Find("glass_counter_portrait.counter_foreground"); }
    private static SpriteRenderer Child(string suffix) { return Find("glass_counter_portrait." + suffix).GetComponent<SpriteRenderer>(); }
    private static bool Near(float a, float b) { return Math.Abs(a - b) < .0001f; }
    private static void Check(bool value, string message)
    {
        assertions++;
        if (!value) throw new InvalidOperationException(message);
    }
}
