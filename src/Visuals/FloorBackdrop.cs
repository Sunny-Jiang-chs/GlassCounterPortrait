using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Fills the previously unpainted floor below the store background. The
    /// original background, customer and wall continue to render in front of it.
    /// </summary>
    internal sealed class FloorBackdrop : IDisposable
    {
        private const string TextureKey = "customer_floor";
        private const int ArtWidth = 960;
        private const int ArtHeight = 540;
        private const int FloorOrder = -6;
        private readonly Action<string> warn;
        private readonly StoreArtGeometry geometry;
        private readonly bool ownsGeometry;
        private Texture2D asset;
        private Texture2D texture;
        private Sprite sprite;
        private GameObject host;
        private SpriteRenderer renderer;
        private SpriteRenderer wall;
        private SpriteRenderer nativeFloor;
        private int sceneHandle = -1;
        private float nextAssetProbe;
        private float nextSceneProbe;
        private float assetWarningAfter;
        private bool warnedAsset;
        private bool warnedScene;
        private bool warnedLayout;
        private bool failed;
        private bool disposed;

        public FloorBackdrop(Action<string> warn = null, StoreArtGeometry geometry = null)
        {
            this.warn = warn;
            ownsGeometry = geometry == null;
            this.geometry = geometry ?? new StoreArtGeometry();
            assetWarningAfter = Time.unscaledTime + 5f;
            ModHook.OnModAssetsLoaded += OnAssetsLoaded;
        }

        /// <summary>Safe to call each frame; scene searches stop after mounting.</summary>
        public void Apply()
        {
            if (disposed) return;
            try
            {
                StoreUIManager store = StoreUIManager.Instance;
                if (store == null) return;
                Scene scene = store.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded) return;
                if (scene.handle != sceneHandle)
                {
                    ReleaseArtwork();
                    wall = null;
                    nativeFloor = null;
                    failed = false;
                    warnedScene = false;
                    warnedLayout = false;
                    if (ownsGeometry) geometry.Clear();
                    nextSceneProbe = 0f;
                    sceneHandle = scene.handle;
                }
                if (failed) return;
                if (wall == null || nativeFloor == null)
                {
                    // Reacquire destroyed anchors, including a wall whose
                    // destroyed child renderer still owns our texture/sprite.
                    ReleaseArtwork();
                }

                if (asset == null && Time.unscaledTime >= nextAssetProbe)
                {
                    nextAssetProbe = Time.unscaledTime + 1f;
                    foreach (LoadedMod mod in ModLoader.Mods)
                    {
                        if (IsOurMod(mod))
                        {
                            CacheTexture(mod);
                            break;
                        }
                    }
                    if (asset == null && Time.unscaledTime >= assetWarningAfter)
                        WarnMissingAsset();
                }
                if (asset == null) return;
                if (asset.width != ArtWidth || asset.height != ArtHeight)
                {
                    failed = true;
                    Warn("地面补景贴图尺寸不符合 960×540 布局，已跳过补景。");
                    return;
                }

                if (wall == null || nativeFloor == null)
                {
                    if (Time.unscaledTime < nextSceneProbe) return;
                    nextSceneProbe = Time.unscaledTime + 1f;
                    if (!FindAnchors(scene)) return;
                }
                // Skin mods can replace sprites after scene creation. Validate
                // their geometry, not their names, and recover on later swaps.
                // Geometry measurements are cached outside this frame loop.
                if (!HasCompatibleAnchors())
                {
                    if (renderer != null) renderer.enabled = false;
                    if (!warnedLayout && wall.sprite != null && nativeFloor.sprite != null)
                    {
                        warnedLayout = true;
                        Warn("商店墙体或地面暂不符合补景布局；贴图恢复兼容后将自动重试。");
                    }
                    return;
                }
                if (renderer == null) Mount();
                // Follow scene visibility, material and background tint without
                // editing the native renderers or any shared material.
                renderer.sharedMaterial = nativeFloor.sharedMaterial;
                renderer.color = nativeFloor.color;
                renderer.enabled = wall.enabled && wall.gameObject.activeInHierarchy &&
                    nativeFloor.enabled && nativeFloor.gameObject.activeInHierarchy;
            }
            catch (Exception ex)
            {
                failed = true;
                ReleaseArtwork();
                Warn("地面补景未能创建，已保留原场景：" + ex.Message);
            }
        }

        private static bool IsOurMod(LoadedMod mod)
        {
            return mod != null && mod.IsEnabled && mod.Manifest != null &&
                mod.Manifest.ID == Core.Id;
        }

        private void OnAssetsLoaded(LoadedMod mod)
        {
            if (disposed || !IsOurMod(mod)) return;
            CacheTexture(mod);
            if (asset == null) WarnMissingAsset();
        }

        private void CacheTexture(LoadedMod mod)
        {
            Texture2D loaded;
            if (mod.Textures != null && mod.Textures.TryGetValue(TextureKey, out loaded) && loaded != null)
                asset = loaded;
        }

        private bool FindAnchors(Scene scene)
        {
            var candidates = new List<SpriteRenderer>();
            foreach (GameObject root in scene.GetRootGameObjects())
                candidates.AddRange(root.GetComponentsInChildren<SpriteRenderer>(true));
            int walls = 0, floors = 0;
            foreach (SpriteRenderer candidate in candidates)
            {
                if (candidate == null) continue;
                if (candidate.gameObject.name == "EmporiumWall")
                {
                    wall = candidate;
                    walls++;
                }
                if (candidate.gameObject.name == "store_front_floor")
                {
                    nativeFloor = candidate;
                    floors++;
                }
            }
            if (walls != 1 || floors != 1)
            {
                wall = null;
                nativeFloor = null;
                if (!warnedScene)
                {
                    warnedScene = true;
                    Warn("尚未找到唯一的商店墙体和背景地面，补景将在场景就绪后重试。");
                }
                return false;
            }
            return true;
        }

        private bool HasCompatibleAnchors()
        {
            return wall != null && nativeFloor != null &&
                wall.sortingLayerID == 0 && wall.sortingOrder == 3 &&
                nativeFloor.sortingLayerID == 0 && nativeFloor.sortingOrder == -3 &&
                nativeFloor.sharedMaterial != null &&
                StoreArtGeometry.MatchesCanvas(nativeFloor) && geometry.HasWallOpening(wall);
        }

        private void Mount()
        {
            // A destroyed scene object can compare equal to null while its
            // generated texture and sprite still need explicit cleanup.
            ReleaseArtwork();
            // Own the copy so point filtering never changes the loader's asset.
            texture = Object.Instantiate(asset);
            texture.name = Core.Id + ".floor_texture";
            texture.hideFlags = HideFlags.DontSave;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            sprite = Sprite.Create(texture, new Rect(0, 0, ArtWidth, ArtHeight),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = Core.Id + ".floor_sprite";
            sprite.hideFlags = HideFlags.DontSave;

            host = new GameObject(Core.Id + ".floor");
            host.hideFlags = HideFlags.DontSave;
            host.layer = wall.gameObject.layer;
            host.transform.SetParent(wall.transform, false);
            host.transform.localPosition = Vector3.zero;
            host.transform.localRotation = Quaternion.identity;
            host.transform.localScale = Vector3.one;
            renderer = host.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sharedMaterial = nativeFloor.sharedMaterial;
            renderer.color = nativeFloor.color;
            renderer.sortingLayerID = wall.sortingLayerID;
            renderer.sortingOrder = FloorOrder;
            renderer.maskInteraction = SpriteMaskInteraction.None;
            renderer.enabled = wall.enabled && nativeFloor.enabled &&
                nativeFloor.gameObject.activeInHierarchy;
        }

        private void WarnMissingAsset()
        {
            if (warnedAsset) return;
            warnedAsset = true;
            Warn("未找到地面补景 Textures/customer_floor.png，请完整替换模组文件夹；玻璃与立绘调整仍可使用。");
        }

        private void Warn(string message) { warn?.Invoke(message); }

        private void ReleaseArtwork()
        {
            if (renderer != null) renderer.enabled = false;
            if (host != null) Object.Destroy(host);
            if (sprite != null) Object.Destroy(sprite);
            if (texture != null) Object.Destroy(texture);
            host = null;
            renderer = null;
            sprite = null;
            texture = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ModHook.OnModAssetsLoaded -= OnAssetsLoaded;
            ReleaseArtwork();
            wall = null;
            nativeFloor = null;
            asset = null;
            if (ownsGeometry) geometry.Clear();
        }
    }
}
