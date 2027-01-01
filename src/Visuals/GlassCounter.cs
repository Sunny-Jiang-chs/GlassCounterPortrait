using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    /// <summary>
    /// A private, opaque floor/portrait/glass composition over the small counter.
    /// Only our supplied displays are read. Native and skin renderers are never
    /// found, sampled, hidden or changed.
    /// </summary>
    internal sealed class GlassCounter : IDisposable
    {
        private const int CounterOrder = 7;
        private const int GlassOrder = 5; // Floor at 0, up to three portraits at 1..3, short counter at 4.
        private const float ForegroundDepth = -.01f;
        private const int MaskLeft = 337, MaskTop = 210, MaskWidth = 286, MaskHeight = 46;
        private const int GlassLeft = 338, GlassTop = 210, GlassWidth = 285, GlassHeight = 46;
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int AlphaTexId = Shader.PropertyToID("_AlphaTex");
        private static readonly int ExternalAlphaId = Shader.PropertyToID("_EnableExternalAlpha");
        private readonly Action<string> warn;
        private readonly MaterialPropertyBlock floorProperties = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock portraitProperties = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock securityOneProperties = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock securityTwoProperties = new MaterialPropertyBlock();
        private Transform anchor;
        private int sceneHandle = -1;
        private GameObject root;
        private SortingGroup sortingGroup;
        private bool forced;
        private SpriteRenderer floorDisplay, portraitDisplay, securityOneDisplay, securityTwoDisplay, glassDisplay, counterDisplay, nativeCounter;
        private Material material;
        private Texture2D maskTexture, glassTexture;
        private Sprite maskSprite, glassSprite;
        private bool disposed, warned;
        private float retryAfter;

        private Color32 tint = new Color32(225, 225, 240, 75);
        private float fade = 12f;

        // Repaints only when a setting really changed, so calling it every frame is cheap.
        public void SetOverlay(Color32 newTint, float newFade)
        {
            if (tint.r == newTint.r && tint.g == newTint.g && tint.b == newTint.b && tint.a == newTint.a && fade == newFade) return;
            tint = newTint;
            fade = newFade;
            if (glassTexture != null) PaintOverlay();
        }

        private const float CounterBottom = .14f; // the original counter's bottom edge (y256) in sprite units
        private readonly MaterialPropertyBlock counterProperties = new MaterialPropertyBlock();
        private bool showOverlay = true;
        private float counterHeight;

        public void SetStyle(bool overlay, float height) { showOverlay = overlay; counterHeight = height; }

        // Draws the game's own counter picture squashed to counterHeight, bottom edge kept in place.
        // Only reads the original counter, so shop reskins carry over. False: picture not available.
        private bool DrawShortCounter(float opacity)
        {
            counterDisplay.enabled = false;
            if (counterHeight <= 0f) return false;
            if (nativeCounter == null)
                nativeCounter = anchor.parent?.parent?.Find("front_counter")?.GetComponent<SpriteRenderer>();
            if (!Visible(nativeCounter)) return false;
            CopyDisplay(nativeCounter, counterDisplay, counterProperties, opacity);
            Transform target = counterDisplay.transform;
            Vector3 scale = target.localScale, place = target.localPosition;
            target.localPosition = new Vector3(place.x, place.y + scale.y * CounterBottom * (1f - counterHeight), place.z);
            target.localScale = new Vector3(scale.x, scale.y * counterHeight, scale.z);
            return true;
        }

        private void PaintOverlay()
        {
            glassTexture.SetPixels32(CreateGlassPixels(tint, fade));
            glassTexture.Apply(false, false); // false: stay editable for the next settings change
        }

        public GlassCounter(Action<string> warn = null) { this.warn = warn; }

        public void Apply(SpriteRenderer floor, SpriteRenderer portrait, bool forceCompatibility = false)
        {
            Apply(floor, portrait, null, null, forceCompatibility);
        }

        public void Apply(SpriteRenderer floor, SpriteRenderer portrait, SpriteRenderer securityOne,
            SpriteRenderer securityTwo, bool forceCompatibility = false)
        {
            if (disposed) return;
            try
            {
                if (!Visible(floor)) { Hide(); return; }
                var scene = floor.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded) { Release(); return; }
                if (Time.unscaledTime < retryAfter) return;
                if (root == null || anchor != floor.transform || sceneHandle != scene.handle)
                {
                    Release();
                    anchor = floor.transform;
                    sceneHandle = scene.handle;
                    Mount(floor.gameObject.layer);
                }
                SetCompatibility(forceCompatibility);
                if (forced)
                {
                    // This Unity version has no SortingGroup.sortAtRoot. Keep
                    // only our forced group at the scene root so an ancestor's
                    // sorting group cannot cap its priority; follow our anchor.
                    root.transform.position = anchor.TransformPoint(new Vector3(0f, 0f, ForegroundDepth));
                    root.transform.rotation = anchor.rotation;
                    root.transform.localScale = anchor.lossyScale;
                }
                float opacity = forced ? ShutterOpenness(scene.handle) : 1f;
                if (opacity <= 0f) { Hide(); return; }
                root.SetActive(true);
                CopyDisplay(floor, floorDisplay, floorProperties, opacity);
                CopyPortrait(portrait, portraitDisplay, portraitProperties, opacity, securityOne, securityTwo);
                CopyPortrait(securityOne, securityOneDisplay, securityOneProperties, opacity, portrait, securityTwo);
                CopyPortrait(securityTwo, securityTwoDisplay, securityTwoProperties, opacity, portrait, securityOne);
                bool drawn = DrawShortCounter(opacity);
                glassDisplay.color = new Color(1f, 1f, 1f, opacity);
                glassDisplay.enabled = showOverlay || !drawn; // never leave the strip unmarked
                warned = false;
            }
            catch (Exception error)
            {
                Release();
                retryAfter = Time.unscaledTime + 1f;
                if (!warned) { warned = true; warn?.Invoke("Counter display not ready yet: " + error.Message); }
            }
        }

        private static bool Visible(SpriteRenderer renderer)
        {
            return renderer != null && renderer.sprite != null && renderer.enabled &&
                !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy;
        }

        private void SetCompatibility(bool enabled)
        {
            if (forced == enabled) return;
            forced = enabled;
            int layer = 0;
            if (enabled)
            {
                int highest = int.MinValue;
                // Sorting layers are fixed by the game. Query only on a mode
                // change; no scene scan or inspection of another mod's art.
                foreach (SortingLayer candidate in SortingLayer.layers)
                {
                    if (candidate.value > highest)
                    {
                        highest = candidate.value;
                        layer = candidate.id;
                    }
                }
            }
            sortingGroup.sortingLayerID = layer;
            sortingGroup.sortingOrder = enabled ? short.MaxValue : CounterOrder;
            root.transform.SetParent(enabled ? null : anchor, false);
            root.transform.localPosition = new Vector3(0f, 0f, ForegroundDepth);
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;
        }

        private static float ShutterOpenness(int scene)
        {
            StoreShutterButton shutter = StoreShutterButton.Instance;
            if (shutter == null || shutter.gameObject.scene.handle != scene ||
                shutter.blockerGameObject == null || shutter.blockerGameObject.scene.handle != scene)
                return 0f;
            // The visible door is a UI Image; its object can be inactive while
            // the native animation still updates its position. Read its actual
            // travel, not the target open/closed flag or GameObject visibility.
            Vector3 travel = shutter.blockerEndPosition - shutter.blockerStartPosition;
            Vector3 offset = shutter.blockerGameObject.transform.localPosition - shutter.blockerStartPosition;
            float lengthSquared = Vector3.Dot(travel, travel);
            if (lengthSquared <= .0001f || float.IsNaN(lengthSquared) || float.IsInfinity(lengthSquared)) return 0f;
            float progress = Vector3.Dot(offset, travel) / lengthSquared;
            if (float.IsNaN(progress) || float.IsInfinity(progress)) return 0f;
            return Mathf.Clamp01(progress);
        }

        private void Mount(int gameLayer)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) throw new InvalidOperationException("The sprite material is not ready yet.");
            material = new Material(shader) { name = "glass_counter_portrait.foreground_material", hideFlags = HideFlags.DontSave };
            root = NewChild("glass_counter_portrait.counter_foreground", anchor, gameLayer);
            root.transform.localPosition = new Vector3(0f, 0f, ForegroundDepth);
            sortingGroup = root.AddComponent<SortingGroup>();
            sortingGroup.sortingLayerID = 0;
            sortingGroup.sortingOrder = CounterOrder;
            // Native level1: counter order7/z0, shutters order8+, cameras at z-10.
            // The group is slightly nearer within order7; order8 always wins.

            maskTexture = NewTexture(MaskWidth, MaskHeight, "counter_mask");
            var maskPixels = new Color32[MaskWidth * MaskHeight];
            for (int i = 0; i < maskPixels.Length; i++) maskPixels[i] = new Color32(255, 255, 255, 255);
            maskTexture.SetPixels32(maskPixels);
            maskTexture.Apply(false, true);
            maskSprite = NewSprite(maskTexture, "counter_mask");
            GameObject maskHost = NewChild("glass_counter_portrait.counter_mask", root.transform, gameLayer);
            maskHost.transform.localPosition = CanvasCenter(MaskLeft, MaskTop, MaskWidth, MaskHeight);
            SpriteMask mask = maskHost.AddComponent<SpriteMask>();
            mask.sprite = maskSprite;
            mask.alphaCutoff = .5f;
            mask.isCustomRangeActive = true;
            mask.backSortingLayerID = 0;
            mask.frontSortingLayerID = 0;
            mask.backSortingOrder = -1;
            mask.frontSortingOrder = GlassOrder;
            // A SpriteMask inside this SortingGroup is confined to this group's
            // renderers. No native or another mod's SpriteRenderer is masked.

            floorDisplay = NewRenderer("counter_floor", 0, gameLayer, SpriteMaskInteraction.VisibleInsideMask);
            portraitDisplay = NewRenderer("counter_portrait", 1, gameLayer, SpriteMaskInteraction.VisibleInsideMask);
            securityOneDisplay = NewRenderer("counter_security_one", 1, gameLayer, SpriteMaskInteraction.VisibleInsideMask);
            securityTwoDisplay = NewRenderer("counter_security_two", 1, gameLayer, SpriteMaskInteraction.VisibleInsideMask);
            counterDisplay = NewRenderer("counter_short", 4, gameLayer, SpriteMaskInteraction.VisibleInsideMask);
            glassDisplay = NewRenderer("counter_glass", GlassOrder, gameLayer, SpriteMaskInteraction.None);
            glassTexture = NewTexture(GlassWidth, GlassHeight, "counter_glass");
            PaintOverlay();
            glassSprite = NewSprite(glassTexture, "counter_glass");
            glassDisplay.sprite = glassSprite;
            glassDisplay.transform.localPosition = CanvasCenter(GlassLeft, GlassTop, GlassWidth, GlassHeight);
            BindTexture(glassDisplay, glassSprite, new MaterialPropertyBlock());
        }

        private static GameObject NewChild(string name, Transform parent, int layer)
        {
            var host = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = layer };
            host.transform.SetParent(parent, false);
            host.transform.localPosition = Vector3.zero;
            host.transform.localRotation = Quaternion.identity;
            host.transform.localScale = Vector3.one;
            return host;
        }

        private SpriteRenderer NewRenderer(string suffix, int order, int gameLayer, SpriteMaskInteraction mask)
        {
            var host = NewChild("glass_counter_portrait." + suffix, root.transform, gameLayer);
            SpriteRenderer renderer = host.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingLayerID = 0;
            renderer.sortingOrder = order;
            renderer.maskInteraction = mask;
            return renderer;
        }

        private static Texture2D NewTexture(int width, int height, string suffix)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "glass_counter_portrait." + suffix,
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        private static Sprite NewSprite(Texture2D texture, string suffix)
        {
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = "glass_counter_portrait." + suffix;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Vector3 CanvasCenter(int left, int top, int width, int height)
        {
            return new Vector3((left + width * .5f - 480f) / 100f,
                (270f - top - height * .5f) / 100f, 0f);
        }

        // Modified from SunnyJ's original: a flat, soft-edged colour strip instead of glass.
        private static Color32[] CreateGlassPixels(Color32 tint, float fade)
        {
            var pixels = new Color32[GlassWidth * GlassHeight];
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = i % GlassWidth, y = i / GlassWidth;
                float dx = Mathf.Max(0f, fade - Mathf.Min(x, GlassWidth - 1 - x));
                float dy = Mathf.Max(0f, fade - Mathf.Min(y, GlassHeight - 1 - y));
                float t = fade <= 0f ? 1f : Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / fade);
                pixels[i] = new Color32(tint.r, tint.g, tint.b, (byte)(tint.a * t * t * (3f - 2f * t)));
            }
            return pixels;
        }

        private void CopyDisplay(SpriteRenderer source, SpriteRenderer target, MaterialPropertyBlock properties, float opacity,
            bool copyEffects = false)
        {
            target.sprite = source.sprite;
            Color tint = source.color;
            tint.a *= opacity;
            target.color = tint;
            target.flipX = source.flipX;
            target.flipY = source.flipY;
            target.gameObject.layer = root.layer;
            // Customers walk in and out as a flat silhouette, which the game draws with a
            // special material. Reuse it, or this strip stays lighter than the rest of them.
            if (copyEffects)
            {
                target.sharedMaterial = source.sharedMaterial;
                source.GetPropertyBlock(properties);
            }
            target.transform.position = source.transform.position;
            target.transform.rotation = source.transform.rotation;
            Vector3 worldScale = source.transform.lossyScale;
            Vector3 parentScale = root.transform.lossyScale;
            if (Mathf.Abs(parentScale.x) < .0001f || Mathf.Abs(parentScale.y) < .0001f || Mathf.Abs(parentScale.z) < .0001f)
                throw new InvalidOperationException("The counter display's anchor has an invalid scale.");
            target.transform.localScale = new Vector3(worldScale.x / parentScale.x,
                worldScale.y / parentScale.y, worldScale.z / parentScale.z);
            BindTexture(target, source.sprite, properties);
            target.enabled = true;
        }

        private void CopyPortrait(SpriteRenderer source, SpriteRenderer target, MaterialPropertyBlock properties,
            float opacity, SpriteRenderer otherA, SpriteRenderer otherB)
        {
            if (!Visible(source))
            {
                target.enabled = false;
                return;
            }
            // Keep native relative order (including ties) strictly inside the mask.
            int order = 1;
            if (otherA != null && otherA.sortingOrder < source.sortingOrder) order++;
            if (otherB != null && otherB.sortingOrder < source.sortingOrder) order++;
            target.sortingOrder = order;
            CopyDisplay(source, target, properties, opacity, true);
        }

        private static void BindTexture(SpriteRenderer renderer, Sprite sprite, MaterialPropertyBlock properties)
        {
            Texture2D alpha = sprite.associatedAlphaSplitTexture;
            properties.SetTexture(MainTexId, sprite.texture);
            properties.SetTexture(AlphaTexId, alpha != null ? alpha : Texture2D.whiteTexture);
            properties.SetFloat(ExternalAlphaId, alpha != null ? 1f : 0f);
            renderer.SetPropertyBlock(properties);
        }

        private void Hide()
        {
            if (root != null) root.SetActive(false);
            if (anchor == null) Release();
        }

        private void Release()
        {
            if (root != null) { root.SetActive(false); Object.Destroy(root); }
            if (maskSprite != null) Object.Destroy(maskSprite);
            if (glassSprite != null) Object.Destroy(glassSprite);
            if (maskTexture != null) Object.Destroy(maskTexture);
            if (glassTexture != null) Object.Destroy(glassTexture);
            if (material != null) Object.Destroy(material);
            root = null;
            sortingGroup = null;
            forced = false;
            floorDisplay = portraitDisplay = securityOneDisplay = securityTwoDisplay = glassDisplay = counterDisplay = nativeCounter = null;
            anchor = null;
            sceneHandle = -1;
            maskSprite = glassSprite = null;
            maskTexture = glassTexture = null;
            material = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Release();
        }
    }
}
