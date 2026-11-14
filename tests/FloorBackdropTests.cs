using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GlassCounterPortrait;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

// Exercises the actual floor module without a Unity renderer. Foreign artwork
// getters can throw so independence from skin sprites/materials is observable.
internal static class FloorBackdropTests
{
    private static int assertions, sceneId;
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
        public SpriteRenderer Wall, Floor;
        public Texture2D Asset;
        public LoadedMod Mod;
        public readonly List<string> Warnings = new List<string>();
    }
    private static SpriteRenderer Native(string name, int order)
    {
        var result = new GameObject(name).AddComponent<SpriteRenderer>();
        result.sprite = Sprite.Create(new Texture2D(960, 540), new Rect(0, 0, 960, 540),
            new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
        result.sprite.name = name;
        result.sortingOrder = order;
        result.sharedMaterial = new Material();
        return result;
    }
    private static Fixture NewFixture(bool withAsset = true, bool withAnchors = true)
    {
        Time.unscaledTime = 0;
        ModLoader.Reads = 0;
        Shader.Missing = false;
        Sprite.ThrowOnCreate = false;
        var f = new Fixture();
        f.Scene = Scene.Current = new Scene { handle = ++sceneId };
        StoreUIManager.Instance = new StoreUIManager { gameObject = new GameObject("store") };
        if (withAnchors)
        {
            f.Wall = Native("EmporiumWall", 3);
            f.Floor = Native("store_front_floor", -3);
        }
        f.Asset = new Texture2D(960, 540);
        f.Mod = new LoadedMod { Manifest = new ModManifest { ID = Core.Id } };
        if (withAsset) f.Mod.Textures["customer_floor"] = f.Asset;
        ModLoader.Values = new List<LoadedMod> { f.Mod };
        return f;
    }

    private static void LateAssetAndOwnership()
    {
        var f = NewFixture(false);
        Sprite wallSprite = f.Wall.sprite, floorSprite = f.Floor.sprite;
        Material nativeMaterial = f.Floor.sharedMaterial;
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            Check(ModHook.SubscriberCount == 1, "constructor subscribes once");
            floor.Apply();
            Check(floor.Display == null && ModLoader.Reads == 1 && f.Scene.RootQueries == 0,
                "missing own asset avoids creating art or scanning the scene");
            Time.unscaledTime = .5f;
            floor.Apply();
            Check(ModLoader.Reads == 1, "resource probes are throttled");
            var unrelated = new LoadedMod { Manifest = new ModManifest { ID = "other_mod" } };
            unrelated.Textures["customer_floor"] = new Texture2D(960, 540);
            ModHook.Fire(unrelated);
            floor.Apply();
            Check(floor.Display == null, "foreign mod cannot supply our floor resource");
            f.Mod.Textures["customer_floor"] = f.Asset;
            ModHook.Fire(f.Mod);
            floor.Apply();
            var display = floor.Display;
            var texture = Field<Texture2D>(floor, "texture");
            var material = Field<Material>(floor, "material");
            Check(display != null && display.enabled, "late resource event mounts immediately");
            Check(floor.NativeFloor == f.Floor, "native floor is only a borrowed optional export");
            Check(display.sortingLayerID == 0 && display.sortingOrder == -6,
                "own background has a fixed independent layer and order");
            Check(display.transform.parent == f.Wall.transform && display.transform.localPosition.Equals(Vector3.zero) &&
                display.transform.localScale.Equals(Vector3.one), "wall anchors only the canvas pose");
            Check(texture != f.Asset && texture.filterMode == FilterMode.Point && texture.wrapMode == TextureWrapMode.Clamp,
                "private texture owns its sampling settings");
            Check(f.Asset.filterMode == FilterMode.Bilinear && f.Asset.wrapMode == TextureWrapMode.Repeat,
                "loaded resource settings remain unchanged");
            Check(display.sharedMaterial == material && material != nativeMaterial && material.shader.name == "Sprites/Default",
                "floor owns a standard sprite material instead of borrowing skin material");
            Check(display.color.Equals(Color.white), "floor has opaque white tint");
            int queries = f.Scene.RootQueries, probes = ModLoader.Reads;
            for (int i = 0; i < 20; i++) { Time.unscaledTime += 1; floor.Apply(); }
            Check(f.Scene.RootQueries == queries && ModLoader.Reads == probes, "mounted floor does no discovery work");
            var ownSprite = display.sprite;
            var ownHost = display.gameObject;
            floor.Dispose();
            Check(ModHook.SubscriberCount == 0 && floor.Display == null && floor.NativeFloor == null,
                "dispose removes event subscription and revokes borrowed references");
            Check(ownHost.Destroyed && ownSprite.Destroyed && texture.Destroyed && material.Destroyed,
                "dispose releases every owned texture sprite material and host");
            Check(!f.Asset.Destroyed && !wallSprite.Destroyed && !floorSprite.Destroyed && !nativeMaterial.Destroyed,
                "dispose never releases foreign objects or loaded resources");
            Check(f.Wall.sprite == wallSprite && f.Floor.sprite == floorSprite && f.Floor.sharedMaterial == nativeMaterial,
                "source renderers retain their original art and material");
            int destroys = UObject.DestroyCalls.Count;
            floor.Dispose();
            ModHook.Fire(f.Mod);
            floor.Apply();
            Check(UObject.DestroyCalls.Count == destroys && floor.Display == null, "dispose is idempotent");
        }
        completed.Add("late assets, resource ownership, private standard material, fixed tint and search-free mounted path");
    }

    private static void ForeignArtworkIndependence()
    {
        var f = NewFixture();
        f.Wall.sprite = null;
        f.Floor.sprite = null;
        f.Wall.sortingLayerID = 17;
        f.Wall.sortingOrder = 99;
        f.Floor.sharedMaterial = null;
        f.Floor.color = new Color(.1f, .2f, .3f, 0f);
        f.Floor.enabled = false;
        f.Wall.ForbidAppearanceReads = f.Floor.ForbidAppearanceReads = true;
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            floor.Apply();
            var display = floor.Display;
            Check(display != null && display.enabled && f.Warnings.Count == 0,
                "floor mounts without any foreign sprite material tint or alpha read");
            var texture = display.sprite.texture;
            var material = display.sharedMaterial;
            int queries = f.Scene.RootQueries;
            for (int i = 0; i < 10; i++)
            {
                f.Wall.sprite = Sprite.Create(new Texture2D(12, 7), new Rect(0, 0, 12, 7), new Vector2(0, 0), 15, 0, SpriteMeshType.FullRect);
                f.Floor.sprite = null;
                f.Floor.sharedMaterial = new Material();
                f.Floor.color = new Color(i / 10f, 0, 0, 0);
                f.Floor.gameObject.SetActive(false);
                Time.unscaledTime += 1;
                floor.Apply();
            }
            Check(floor.Display == display && display.sprite.texture == texture && display.sharedMaterial == material,
                "repeated foreign skin changes do not rebuild own artwork");
            Check(display.enabled && display.color.Equals(Color.white), "hidden transparent native floor cannot fade our background");
            Check(f.Scene.RootQueries == queries, "foreign sprite swaps never restart anchor discovery");
            f.Wall.enabled = false;
            floor.Apply();
            Check(!display.enabled && floor.NativeFloor == null, "anchor visibility hides the owned background and optional export");
            f.Wall.enabled = true;
            f.Wall.gameObject.SetActive(false);
            floor.Apply();
            Check(!display.enabled, "inactive wall anchor hides owned art");
            f.Wall.gameObject.SetActive(true);
            floor.Apply();
            Check(display.enabled, "reactivated anchor restores same private background");
            UObject.Destroy(f.Floor.gameObject);
            floor.Apply();
            Check(floor.Display == display && display.enabled && floor.NativeFloor == null && !texture.Destroyed,
                "destroyed native floor does not destroy or disable owned background");
        }
        f.Wall.ForbidAppearanceReads = f.Floor.ForbidAppearanceReads = false;
        Check(f.Wall.sprite.rect.width == 12 && f.Floor.color.a == 0,
            "no foreign artwork or alpha was overwritten during updates or dispose");

        var noFloor = NewFixture(true, false);
        noFloor.Wall = Native("EmporiumWall", 3);
        using (var floor = new FloorBackdrop())
        {
            floor.Apply();
            Check(floor.Display != null && floor.Display.enabled && floor.NativeFloor == null,
                "native floor is not required to mount");
        }
        var ambiguousFloor = NewFixture();
        Native("store_front_floor", -3);
        using (var floor = new FloorBackdrop())
        {
            floor.Apply();
            Check(floor.Display != null && floor.NativeFloor == null, "ambiguous optional floor cannot block own art");
        }
        completed.Add("foreign artwork getters forbidden, missing or changing skin sprites, alpha/material independence and optional native floor");
    }

    private static void RetryAndSceneCleanup()
    {
        var f = NewFixture(false, false);
        using (var floor = new FloorBackdrop(f.Warnings.Add))
        {
            floor.Apply();
            Time.unscaledTime = 1;
            floor.Apply();
            Check(ModLoader.Reads == 2, "resource polling retries once a second");
            ModHook.Fire(f.Mod);
            for (int i = 2; i <= 8; i++) { Time.unscaledTime = i; floor.Apply(); }
            Check(f.Warnings.Count == 1, "missing resource warns only once");
            f.Mod.Textures["customer_floor"] = f.Asset;
            Time.unscaledTime = 9;
            floor.Apply();
            Check(floor.Display == null && f.Scene.RootQueries == 1, "missing wall defers mount after asset arrival");
            f.Wall = Native("EmporiumWall", 3);
            Time.unscaledTime = 9.5f;
            floor.Apply();
            Check(f.Scene.RootQueries == 1, "missing anchor discovery is throttled");
            Time.unscaledTime = 10;
            floor.Apply();
            Check(floor.Display != null, "late wall mounts without a native floor");
            var oldDisplay = floor.Display;
            var oldTexture = oldDisplay.sprite.texture;
            var oldMaterial = oldDisplay.sharedMaterial;
            UObject.Destroy(f.Wall.gameObject);
            floor.Apply();
            Check(oldTexture.Destroyed && oldMaterial.Destroyed && floor.Display == null,
                "destroyed anchor releases orphaned assets including the private material");
            f.Wall = Native("EmporiumWall", 3);
            Time.unscaledTime = 11;
            floor.Apply();
            Check(floor.Display != null && floor.Display.transform.parent == f.Wall.transform, "replacement wall is reacquired");
            oldDisplay = floor.Display;
            oldTexture = oldDisplay.sprite.texture;
            oldMaterial = oldDisplay.sharedMaterial;
            var nextScene = NewFixture();
            floor.Apply();
            Check(oldDisplay.gameObject.Destroyed && oldTexture.Destroyed && oldMaterial.Destroyed,
                "scene switch releases all previous private resources");
            Check(floor.Display.transform.parent == nextScene.Wall.transform && !f.Asset.Destroyed && !f.Wall.Destroyed,
                "new scene uses its wall while retaining foreign ownership");
        }
        var ambiguousWall = NewFixture();
        Native("EmporiumWall", 3);
        using (var floor = new FloorBackdrop(ambiguousWall.Warnings.Add))
        {
            floor.Apply();
            Check(floor.Display == null && ambiguousWall.Warnings.Count == 1,
                "ambiguous placement anchor does not choose arbitrary coordinates");
        }
        completed.Add("resource and wall retries, missing wall, destroyed anchor and scene cleanup");
    }

    private static void FailureAndOwnResourceReplacement()
    {
        var bad = NewFixture();
        bad.Mod.Textures["customer_floor"] = new Texture2D(128, 128);
        using (var floor = new FloorBackdrop(bad.Warnings.Add))
        {
            floor.Apply();
            Check(floor.Display == null && bad.Scene.RootQueries == 0, "wrong-size own asset is rejected before mounting");
            bad.Mod.Textures["customer_floor"] = bad.Asset;
            ModHook.Fire(bad.Mod);
            floor.Apply();
            Check(floor.Display != null && floor.Display.enabled, "a corrected own asset event recovers from invalid package data");
            var oldDisplay = floor.Display;
            var oldTexture = oldDisplay.sprite.texture;
            var oldMaterial = oldDisplay.sharedMaterial;
            var nextAsset = new Texture2D(960, 540);
            bad.Mod.Textures["customer_floor"] = nextAsset;
            ModHook.Fire(bad.Mod);
            floor.Apply();
            Check(oldTexture.Destroyed && oldMaterial.Destroyed && floor.Display != oldDisplay,
                "only an own asset replacement rebuilds the mounted floor");
            Check(!nextAsset.Destroyed && !bad.Asset.Destroyed, "both loader-owned asset versions remain untouched");
        }
        var failure = NewFixture();
        int destroyed = UObject.DestroyCalls.Count;
        using (var floor = new FloorBackdrop(failure.Warnings.Add))
        {
            Sprite.ThrowOnCreate = true;
            floor.Apply();
            Sprite.ThrowOnCreate = false;
            Check(floor.Display == null && failure.Warnings.Count == 1, "partial mount failure is contained");
            Check(UObject.DestroyCalls.Skip(destroyed).Count(value => value is Texture2D) == 1 &&
                UObject.DestroyCalls.Skip(destroyed).Count(value => value is Material) == 1,
                "failed mount releases both allocated private texture and material");
            Check(!failure.Asset.Destroyed && !failure.Floor.sharedMaterial.Destroyed,
                "partial failure preserves loaded resource and skin material");
        }
        completed.Add("own asset validation and replacement, private material cleanup after partial creation failure");
    }

    private static int Main()
    {
        try
        {
            LateAssetAndOwnership();
            ForeignArtworkIndependence();
            RetryAndSceneCleanup();
            FailureAndOwnResourceReplacement();
            Check(ModHook.SubscriberCount == 0, "all test sessions release subscriptions");
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                Passed = true, Assertions = assertions, Source = "src/Visuals/FloorBackdrop.cs",
                Boundary = "Controlled Unity/Game shims; not Unity runtime or visual verification", Scenarios = completed
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
