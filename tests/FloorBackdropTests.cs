using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GlassCounterPortrait;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

// Exercises the actual FloorBackdrop.cs through controlled Unity/Game boundaries.
// It verifies lifecycle, retries and ownership; it does not execute Unity rendering.
internal static class FloorBackdropTests
{
    private static int assertions;
    private static int sceneId;
    private static readonly List<string> completed = new List<string>();

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception("FAIL: " + message);
    }
    private static T Field<T>(FloorBackdrop floor, string name) =>
        (T)typeof(FloorBackdrop).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(floor);

    private sealed class Fixture
    {
        public Scene Scene;
        public SpriteRenderer Wall, Floor, Customer;
        public Texture2D Asset;
        public LoadedMod Mod;
        public readonly List<string> Warnings = new List<string>();
    }

    private static SpriteRenderer Native(string objectName, string spriteName, int order)
    {
        var result = new GameObject(objectName).AddComponent<SpriteRenderer>();
        result.sprite = Sprite.Create(new Texture2D(960, 540), new Rect(0, 0, 960, 540),
            new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
        result.sprite.name = spriteName;
        result.sortingOrder = order;
        result.sharedMaterial = new Material();
        return result;
    }

    private static Fixture NewFixture(bool withAsset = true, bool withAnchors = true)
    {
        Time.unscaledTime = 0;
        ModLoader.Reads = 0;
        var f = new Fixture();
        f.Scene = Scene.Current = new Scene { handle = ++sceneId };
        StoreUIManager.Instance = new StoreUIManager { gameObject = new GameObject("store") };
        if (withAnchors)
        {
            f.Wall = Native("EmporiumWall", "wall", 3);
            f.Floor = Native("store_front_floor", "store_front_floor", -3);
            f.Customer = Native("nativeCustomer", "portrait", 2);
        }
        f.Asset = new Texture2D(960, 540);
        f.Mod = new LoadedMod { Manifest = new ModManifest { ID = Core.Id } };
        if (withAsset) f.Mod.Textures["customer_floor"] = f.Asset;
        ModLoader.Values = new List<LoadedMod> { f.Mod };
        return f;
    }

    private static void LateAssetAndMountedOwnership()
    {
        var f = NewFixture(false);
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            Check(ModHook.SubscriberCount == 1, "constructor subscribes once");
            floor.Apply();
            Check(Field<GameObject>(floor, "host") == null, "no art before texture arrival");
            Check(ModLoader.Reads == 1 && f.Scene.RootQueries == 0, "first asset probe avoids premature scene traversal");
            Time.unscaledTime = .5f;
            floor.Apply();
            Check(ModLoader.Reads == 1, "asset probing is throttled within one second");
            var unrelated = new LoadedMod { Manifest = new ModManifest { ID = "other_mod" } };
            unrelated.Textures["customer_floor"] = new Texture2D(960, 540);
            ModHook.Fire(unrelated);
            floor.Apply();
            Check(Field<GameObject>(floor, "host") == null, "other mod assets do not satisfy our resource");
            f.Mod.Textures["customer_floor"] = f.Asset;
            ModHook.Fire(f.Mod);
            floor.Apply();
            var display = Field<SpriteRenderer>(floor, "renderer");
            var texture = Field<Texture2D>(floor, "texture");
            Check(display != null && display.enabled, "late official asset event mounts without waiting for next probe");
            Check(display.sortingLayerID == 0 && display.sortingOrder == -6 &&
                display.sortingOrder < f.Customer.sortingOrder && display.sortingOrder < f.Floor.sortingOrder,
                "new floor is behind the native floor and customer");
            Check(display.transform.parent == f.Wall.transform, "wall anchors placement independent of background drift");
            Check(display.transform.localPosition.Equals(Vector3.zero) && display.transform.localScale.Equals(Vector3.one),
                "canvas keeps verified origin and scale");
            Check(!ReferenceEquals(texture, f.Asset) && texture.filterMode == FilterMode.Point &&
                texture.wrapMode == TextureWrapMode.Clamp, "private copied texture owns sampling settings");
            Check(f.Asset.filterMode == FilterMode.Bilinear && f.Asset.wrapMode == TextureWrapMode.Repeat,
                "loader texture sampling is unchanged");
            Check(ReferenceEquals(display.sharedMaterial, f.Floor.sharedMaterial), "native material is referenced without replacement");
            int searches = f.Scene.RootQueries;
            int probes = ModLoader.Reads;
            for (int i = 0; i < 20; i++) { Time.unscaledTime += 1; floor.Apply(); }
            Check(f.Scene.RootQueries == searches && ModLoader.Reads == probes, "mounted fast path performs no searches or loader probes");
            f.Floor.color = new Color(.5f, .2f, .4f, .6f);
            floor.Apply();
            Check(display.color.Equals(f.Floor.color), "native background tint changes propagate");
            f.Floor.gameObject.SetActive(false);
            floor.Apply();
            Check(!display.enabled, "hiding native background hides private floor");
            f.Floor.gameObject.SetActive(true);
            floor.Apply();
            Check(display.enabled, "background reactivation restores floor");

            var privateSprite = display.sprite;
            var privateHost = display.gameObject;
            floor.Dispose();
            Check(ModHook.SubscriberCount == 0, "Dispose removes official asset event subscription");
            Check(privateHost.Destroyed && privateSprite.Destroyed && texture.Destroyed,
                "Dispose releases all three owned objects");
            Check(!f.Asset.Destroyed && !f.Wall.Destroyed && !f.Wall.sprite.Destroyed &&
                !f.Floor.Destroyed && !f.Floor.sprite.Destroyed && !f.Floor.sharedMaterial.Destroyed && !f.Customer.Destroyed,
                "Dispose preserves loaded asset and all native objects");
            int destroyCount = UObject.DestroyCalls.Count;
            floor.Dispose();
            ModHook.Fire(f.Mod);
            floor.Apply();
            Check(UObject.DestroyCalls.Count == destroyCount && Field<GameObject>(floor, "host") == null,
                "Dispose is idempotent and later events cannot recreate art");
        }
        completed.Add("late asset event, one-second probe, layering, fast path, visibility, ownership and disposal");
    }

    private static void MissingResourceRecovery()
    {
        var f = NewFixture(false);
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            floor.Apply();
            Time.unscaledTime = .99f;
            floor.Apply();
            Check(ModLoader.Reads == 1, "missing resource does not poll before one second");
            Time.unscaledTime = 1f;
            floor.Apply();
            Check(ModLoader.Reads == 2, "missing resource probes again after one second");
            ModHook.Fire(f.Mod);
            for (int i = 2; i <= 8; i++) { Time.unscaledTime = i; floor.Apply(); }
            Check(f.Warnings.Count == 1, "missing asset warning is emitted once across event and polling");
            f.Mod.Textures["customer_floor"] = f.Asset;
            Time.unscaledTime = 9f;
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") != null, "resource recovers through polling even without another event");
        }
        completed.Add("missing resource warning and recovery without asset event");
    }

    private static void SceneArrivalAndSwitch()
    {
        var f = NewFixture(true, false);
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            floor.Apply();
            Check(f.Scene.RootQueries == 1 && Field<GameObject>(floor, "host") == null, "missing scene anchors defer mount");
            Time.unscaledTime = .5f;
            f.Wall = Native("EmporiumWall", "wall", 3);
            f.Floor = Native("store_front_floor", "store_front_floor", -3);
            floor.Apply();
            Check(f.Scene.RootQueries == 1, "scene retries are also throttled");
            Time.unscaledTime = 1f;
            floor.Apply();
            var oldHost = Field<GameObject>(floor, "host");
            var oldSprite = Field<Sprite>(floor, "sprite");
            var oldTexture = Field<Texture2D>(floor, "texture");
            Check(oldHost != null && f.Scene.RootQueries == 2, "late anchors recover on next scene retry");
            var next = NewFixture();
            floor.Apply();
            Check(oldHost.Destroyed && oldSprite.Destroyed && oldTexture.Destroyed, "scene switch frees previous private art");
            Check(Field<GameObject>(floor, "host").transform.parent == next.Wall.transform,
                "scene switch mounts on new wall rather than stale anchor");
            Check(!f.Wall.Destroyed && !f.Floor.Destroyed && !f.Asset.Destroyed,
                "scene switch does not destroy old native scene or loader resources");
        }
        completed.Add("late scene anchors, throttled scene retry and scene switch cleanup");
    }

    private static void InvalidLayoutAndFailureCleanup()
    {
        var alternate = NewFixture();
        alternate.Wall.sprite.name = "wall2";
        using (var floor = new FloorBackdrop(alternate.Warnings.Add))
        {
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") != null && alternate.Warnings.Count == 0,
                "native wall2 faucet state uses the same verified opening and mounts normally");
            Check(alternate.Wall.sprite.name == "wall2", "mount preserves native alternate wall selection");
        }
        var f = NewFixture();
        f.Wall.sortingOrder = 99;
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            floor.Apply();
            Check(Field<GameObject>(floor, "host") == null && f.Warnings.Count == 1,
                "changed native layout leaves scene untouched and warns once");
            int searches = f.Scene.RootQueries;
            Time.unscaledTime = 3f;
            floor.Apply();
            Check(f.Scene.RootQueries == searches && f.Warnings.Count == 1,
                "invalid layout does not repeatedly search or warn");
            Check(f.Wall.sortingOrder == 99 && f.Floor.sprite.name == "store_front_floor",
                "invalid layout retains native sorting and sprite");
            var valid = NewFixture();
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") != null,
                "layout rejection is isolated to old scene and clears on new valid scene");
        }
        var badAsset = NewFixture();
        badAsset.Mod.Textures["customer_floor"] = new Texture2D(128, 128);
        using (var floor = new FloorBackdrop(badAsset.Warnings.Add))
        {
            floor.Apply();
            Check(Field<GameObject>(floor, "host") == null && badAsset.Scene.RootQueries == 0,
                "wrong-size package asset is rejected before scene mutation");
        }
        var failure = NewFixture();
        int destroyed = UObject.DestroyCalls.Count;
        using (var floor = new FloorBackdrop(failure.Warnings.Add))
        {
            Sprite.ThrowOnCreate = true;
            floor.Apply();
            Sprite.ThrowOnCreate = false;
            Check(failure.Warnings.Count == 1 && Field<Texture2D>(floor, "texture") == null &&
                Field<GameObject>(floor, "host") == null, "partial mount exception is contained and references are released");
            Check(UObject.DestroyCalls.Skip(destroyed).Count(value => value is Texture2D) == 1 &&
                !failure.Asset.Destroyed && !failure.Floor.Destroyed,
                "partial failure destroys private copy while preserving loaded asset and scene");
        }
        completed.Add("native wall2 compatibility, layout rejection, invalid texture and injected partial-mount cleanup");
    }

    private static void SkinReplacementAndRecovery()
    {
        foreach (string name in new[] { "Azusa.bound.wall", "Azusa.bound.wall2", "some_other_skin.window" })
        {
            var f = NewFixture();
            f.Wall.sprite.name = name;
            f.Floor.sprite.name = "reskinned.floor";
            using (var floor = new FloorBackdrop(f.Warnings.Add))
            {
                floor.Apply();
                Check(Field<SpriteRenderer>(floor, "renderer") != null &&
                    Field<SpriteRenderer>(floor, "renderer").enabled && f.Warnings.Count == 0,
                    "a renamed wall and floor with compatible geometry mount: " + name);
                Check(f.Wall.sprite.name == name && f.Floor.sprite.name == "reskinned.floor",
                    "mount never replaces skin-owned sprites: " + name);
            }
        }

        var bad = NewFixture();
        bad.Wall.sprite.OpeningCompatible = false;
        using (var floor = new FloorBackdrop(bad.Warnings.Add))
        {
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") == null && !Field<bool>(floor, "failed"),
                "an incompatible opening defers instead of permanently disabling the scene");
            int searches = bad.Scene.RootQueries;
            for (int i = 1; i <= 8; i++) { Time.unscaledTime = i; floor.Apply(); }
            Check(bad.Scene.RootQueries == searches && bad.Warnings.Count == 1,
                "an unchanged incompatible opening causes no repeated searches or warnings");
            bad.Wall.sprite = NativeSprite("Azusa.bound.wall2");
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") != null && Field<SpriteRenderer>(floor, "renderer").enabled,
                "a later compatible sprite recovers without reopening the scene");

            var display = Field<SpriteRenderer>(floor, "renderer");
            var privateTexture = Field<Texture2D>(floor, "texture");
            bad.Wall.sprite = NativeSprite("another.compatible.skin");
            bad.Floor.sharedMaterial = new Material();
            floor.Apply();
            Check(ReferenceEquals(display, Field<SpriteRenderer>(floor, "renderer")) && display.enabled &&
                ReferenceEquals(privateTexture, Field<Texture2D>(floor, "texture")),
                "mounted compatible skin changes reuse the private display and texture");
            Check(ReferenceEquals(display.sharedMaterial, bad.Floor.sharedMaterial),
                "mounted display follows a replacement background material without editing it");
            bad.Wall.sprite.OpeningCompatible = false;
            floor.Apply();
            Check(!display.enabled && !privateTexture.Destroyed,
                "a mounted opening becoming incompatible hides only our floor");
            bad.Wall.sprite.OpeningCompatible = true;
            floor.Apply();
            Check(display.enabled && ReferenceEquals(display, Field<SpriteRenderer>(floor, "renderer")),
                "same-sprite geometry recovery restores the existing floor");
            bad.Wall.sortingOrder = 99;
            floor.Apply();
            Check(!display.enabled, "mounted sorting changes cannot silently retain an incompatible floor");
            bad.Wall.sortingOrder = 3;
            floor.Apply();
            Check(display.enabled, "sorting recovery does not require a scene reload");
            bad.Wall.gameObject.SetActive(false);
            floor.Apply();
            Check(!display.enabled, "inactive wall hides the private display");
            bad.Wall.gameObject.SetActive(true);
            floor.Apply();
            Check(display.enabled, "reactivated wall restores the display");
        }

        var late = NewFixture();
        Sprite ready = late.Wall.sprite;
        late.Wall.sprite = null;
        using (var floor = new FloorBackdrop(late.Warnings.Add))
        {
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") == null && late.Warnings.Count == 0,
                "wall sprite loading is a silent retryable state");
            late.Wall.sprite = ready;
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") != null,
                "late wall sprite mounts on the following frame");
            var oldHost = Field<GameObject>(floor, "host");
            var oldTexture = Field<Texture2D>(floor, "texture");
            var oldSprite = Field<Sprite>(floor, "sprite");
            UObject.Destroy(late.Wall.gameObject);
            floor.Apply();
            Check(oldHost.Destroyed && oldTexture.Destroyed && oldSprite.Destroyed,
                "destroyed wall releases orphaned private sprite and texture");
            late.Wall = Native("EmporiumWall", "Azusa.bound.wall", 3);
            Time.unscaledTime = 1;
            floor.Apply();
            Check(Field<GameObject>(floor, "host") != null &&
                Field<GameObject>(floor, "host").transform.parent == late.Wall.transform,
                "replacement wall object is reacquired and mounted");
            var secondHost = Field<GameObject>(floor, "host");
            UObject.Destroy(late.Floor.gameObject);
            floor.Apply();
            Check(secondHost.Destroyed, "destroyed background releases the old private host");
            late.Floor = Native("store_front_floor", "reskinned.floor", -3);
            Time.unscaledTime = 2;
            floor.Apply();
            Check(Field<SpriteRenderer>(floor, "renderer") != null &&
                Field<SpriteRenderer>(floor, "renderer").enabled, "replacement background object is reacquired");
        }
        completed.Add("renamed skins, invalid-to-valid geometry, mounted replacement, material/visibility and destroyed-anchor recovery");
    }

    private static Sprite NativeSprite(string name)
    {
        var result = Sprite.Create(new Texture2D(960, 540), new Rect(0, 0, 960, 540),
            new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
        result.name = name;
        return result;
    }

    private static int Main()
    {
        try
        {
            LateAssetAndMountedOwnership();
            MissingResourceRecovery();
            SceneArrivalAndSwitch();
            InvalidLayoutAndFailureCleanup();
            SkinReplacementAndRecovery();
            Check(ModHook.SubscriberCount == 0, "all test sessions release subscriptions");
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                Passed = true,
                Assertions = assertions,
                Source = "src/Visuals/FloorBackdrop.cs",
                Boundary = "Controlled Unity/Game shims; not Unity runtime or visual verification",
                Scenarios = completed
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
