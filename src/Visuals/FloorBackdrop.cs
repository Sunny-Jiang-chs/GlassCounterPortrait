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
        private Texture2D asset;
        private Texture2D texture;
        private Sprite sprite;
        private Material material;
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
        private bool failed;
        private bool disposed;

        // Borrowed by the registered presentation extension; ownership stays here.
        internal SpriteRenderer Display { get { return disposed || failed ? null : renderer; } }
        internal SpriteRenderer NativeFloor
        {
            get
            {
                return disposed || failed || wall == null || !wall.enabled ||
                    !wall.gameObject.activeInHierarchy ? null : nativeFloor;
            }
        }

        public FloorBackdrop(Action<string> warn = null)
        {
            this.warn = warn;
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
                    nextSceneProbe = 0f;
                    sceneHandle = scene.handle;
                }
                if (failed) return;
                if (wall == null)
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
                    Warn("The floor picture is not 960x540, so it was skipped.");
                    return;
                }

                if (wall == null)
                {
                    if (Time.unscaledTime < nextSceneProbe) return;
                    nextSceneProbe = Time.unscaledTime + 1f;
                    if (!FindAnchors(scene)) return;
                }
                if (renderer == null) Mount();
                // The wall provides only placement and scene visibility. Neither
                // a skin's artwork nor its floor tint/material controls our art.
                renderer.enabled = wall.enabled && wall.gameObject.activeInHierarchy;
            }
            catch (Exception ex)
            {
                failed = true;
                ReleaseArtwork();
                Warn("The floor could not be created, original scene kept: " + ex.Message);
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
            {
                if (asset != loaded)
                {
                    ReleaseArtwork();
                    failed = false;
                }
                asset = loaded;
            }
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
            // NativeFloor is an optional read-only export for existing window
            // consumers. Missing or ambiguous native floor art never gates us.
            if (floors != 1) nativeFloor = null;
            if (walls != 1)
            {
                wall = null;
                nativeFloor = null;
                if (!warnedScene)
                {
                    warnedScene = true;
                    Warn("Could not find the shop wall yet. The floor will retry once the scene is ready.");
                }
                return false;
            }
            return true;
        }

        private void Mount()
        {
            // A destroyed scene object can compare equal to null while its
            // generated texture and sprite still need explicit cleanup.
            ReleaseArtwork();
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) throw new InvalidOperationException("The standard sprite material is not ready yet.");
            material = new Material(shader);
            material.name = Core.Id + ".floor_material";
            material.hideFlags = HideFlags.DontSave;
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
            renderer.sharedMaterial = material;
            renderer.color = Color.white;
            renderer.sortingLayerID = 0;
            renderer.sortingOrder = FloorOrder;
            renderer.maskInteraction = SpriteMaskInteraction.None;
            renderer.enabled = wall.enabled && wall.gameObject.activeInHierarchy;
        }

        private void WarnMissingAsset()
        {
            if (warnedAsset) return;
            warnedAsset = true;
            Warn("Textures/customer_floor.png is missing. Replace the whole mod folder. The counter display is hidden for now, but portrait adjustment still works.");
        }

        private void Warn(string message) { warn?.Invoke(message); }

        private void ReleaseArtwork()
        {
            if (renderer != null) renderer.enabled = false;
            if (host != null) Object.Destroy(host);
            if (sprite != null) Object.Destroy(sprite);
            if (texture != null) Object.Destroy(texture);
            if (material != null) Object.Destroy(material);
            host = null;
            renderer = null;
            sprite = null;
            texture = null;
            material = null;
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
        }
    }
}
