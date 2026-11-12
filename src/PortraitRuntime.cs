using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    [DefaultExecutionOrder(1000)]
    public sealed class PortraitRuntime : MonoBehaviour
    {
        private ModLog log;
        private ProfilePersistence persistence;
        private readonly SpriteIdentity identities = new SpriteIdentity();
        private readonly PortraitContentBounds contentBounds = new PortraitContentBounds();
        private readonly StoreArtGeometry storeGeometry = new StoreArtGeometry();
        private GlassCounter glass;
        private FloorBackdrop floor;
        private PortraitViewBounds viewBounds;
        private PortraitAutoPlacement autoPlacement;
        private StoreUIManager store;
        private SpriteRenderer source;
        private SpriteRenderer display;
        private Sprite activeSprite;
        private Camera viewCamera;
        private PortraitToolbar toolbar;
        private MaterialPropertyBlock properties;
        private PortraitProfile profile;
        private string imageKey;
        private bool originalForceOff;
        private bool originalHintsActive;
        private bool hintsHidden;
        private bool initialized;
        private bool faulted;
        private bool session;
        private bool automatic;
        private bool dragging;
        private bool awaitingExit;
        private Vector2 previousMouse;
        private float originalPan, originalBreathX, originalBreathY;
        private float saveAfter;
        private int lastWidth, lastHeight;

        internal bool OwnsObserverInput
        {
            get
            {
                return initialized && !faulted && StoreUIManager.Instance != null
                    && StoreUIManager.Instance.isMagnifyingMode;
            }
        }

        internal void Initialize(ModLog modLog)
        {
            log = modLog;
            persistence = new ProfilePersistence(message => log.Warning(message));
            persistence.Load();
            initialized = true;
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            try { Tick(); }
            catch (Exception e)
            {
                faulted = true;
                try { EndSession(); ReleasePortrait(); } catch (Exception cleanup) { log.Error(cleanup); }
                log.Error("立绘调整已恢复原版操作，避免影响交易：" + e);
            }
        }

        private void Tick()
        {
            StoreUIManager current = StoreUIManager.Instance;
            // Normalize Unity's destroyed-object null before comparing CLR identities.
            // The persistent overlay must be cleaned even after its scene is gone.
            if (current == null) current = null;
            if (!ReferenceEquals(store, current))
            {
                EndSession();
                ReleasePortrait();
                if (glass != null) glass.Dispose();
                if (floor != null) floor.Dispose();
                identities.Clear();
                contentBounds.Clear();
                storeGeometry.Clear();
                store = current;
                viewBounds = store == null ? null : new PortraitViewBounds(store, storeGeometry);
                autoPlacement = store == null ? null : new PortraitAutoPlacement(store, contentBounds, viewBounds, storeGeometry);
                faulted = false;
                awaitingExit = false;
                glass = store == null ? null : new GlassCounter(message => log.Warning(message));
                floor = store == null ? null : new FloorBackdrop(message => log.Warning(message), storeGeometry);
            }
            // Resource loading may finish after OnEnable or scene creation.
            // Each visual module caches a completed scene and does no GPU work
            // on later calls; incomplete setup is safe to retry.
            if (glass != null) glass.Apply();
            if (floor != null) floor.Apply();
            if (persistence.Dirty && !dragging && Time.unscaledTime >= saveAfter)
            {
                bool saved = persistence.Flush();
                saveAfter = Time.unscaledTime + (saved ? .5f : 10f);
            }
            if (faulted || store == null) return;
            if (store.isShootingMode || store.isShot)
            {
                EndSession();
                ReleasePortrait();
                awaitingExit = false;
                return;
            }

            // A portrait belongs to the current visible customer, not to the
            // editor window. Keep its saved transform during ordinary trading
            // and the original arrival/departure animation.
            SpriteRenderer next = StoreClientMono.Instance == null ? null : StoreClientMono.Instance.image;
            if (next == null || next.sprite == null || !next.gameObject.activeInHierarchy)
            {
                EndSession();
                ReleasePortrait();
            }
            else
            {
                if (source != next || activeSprite != next.sprite || display == null)
                {
                    EndSession();
                    ReleasePortrait();
                    BindPortrait(next);
                }
                SyncDisplay();
            }

            if (!store.isMagnifyingMode)
            {
                EndSession();
                awaitingExit = false;
                return;
            }
            if (awaitingExit) return;
            bool blocked = !Application.isFocused || KeyBindHelper.SuppressHotkeys
                || StoreUIManager.IsAnyTyping()
                || (store.gameOptionUIManager != null && store.gameOptionUIManager.IsOpen)
                || (store.blackscreen != null && store.blackscreen.gameObject.activeInHierarchy)
                || (store.escapeUIManager != null && store.escapeUIManager.menuPanel != null
                    && store.escapeUIManager.menuPanel.activeInHierarchy);
            // Exit remains available even if a portrait or the custom controls
            // are not ready. Never trap the player behind our input override.
            if (!blocked && KeyBindHelper.GetKeyDown("secondary_click"))
            {
                RequestExit();
                return;
            }
            if (display == null || PlayerStore.Instance == null || PlayerStore.Instance.currentClientInstance == null)
            {
                EndSession();
                return;
            }
            if (!session) BeginSession();
            if (!session) return;
            toolbar.SetVisible(!blocked);
            if (blocked)
            {
                dragging = false;
                return;
            }
            if (Screen.width != lastWidth || Screen.height != lastHeight)
            {
                toolbar.Position();
                lastWidth = Screen.width;
                lastHeight = Screen.height;
            }
            HandlePointer();
        }

        private void BindPortrait(SpriteRenderer next)
        {
            string key = identities.Get(next.sprite);
            source = next;
            activeSprite = next.sprite;
            imageKey = key;
            // No saved override means automatic presentation, including images
            // not yet encountered. Never persist guessed defaults as user edits.
            automatic = !persistence.Store.TryGet(key, out profile);
            if (automatic) profile = PortraitProfile.Default;
            originalForceOff = source.forceRenderingOff;
            var visual = new GameObject(Core.Id + ".portrait");
            visual.hideFlags = HideFlags.DontSave;
            visual.layer = source.gameObject.layer;
            visual.transform.SetParent(source.transform, false);
            display = visual.AddComponent<SpriteRenderer>();
            properties = new MaterialPropertyBlock();
            source.forceRenderingOff = true;
            SyncDisplay();
        }

        private void BeginSession()
        {
            if (store.shootingCamera == null || CustomUIManager.Instance == null) return;
            Camera camera = store.shootingCamera.GetComponent<Camera>();
            if (camera == null) return;
            viewCamera = camera;
            originalPan = store.magnifyPanFactor;
            originalBreathX = store.magnifyBreathAmplitudeX;
            originalBreathY = store.magnifyBreathAmplitudeY;
            originalHintsActive = store.zoomUI != null && store.zoomUI.activeSelf;
            session = true; // Observer-only changes have their own cleanup owner.
            // Freeze only the observer camera's decorative drift while editing.
            store.magnifyPanFactor = 0f;
            store.magnifyBreathAmplitudeX = 0f;
            store.magnifyBreathAmplitudeY = 0f;
            toolbar = new PortraitToolbar();
            if (!toolbar.Create(ResetCurrent, UseOriginalSize)) throw new InvalidOperationException("原版控件尚未就绪。");
            if (store.zoomUI != null)
            {
                store.zoomUI.SetActive(false);
                hintsHidden = true;
            }
            toolbar.SetScale(profile.Scale);
            previousMouse = Input.mousePosition;
            dragging = false;
            SyncDisplay();
        }

        private void SyncDisplay()
        {
            if (automatic && autoPlacement != null)
            {
                PortraitProfile fitted;
                if (!autoPlacement.TryCreate(source, PortraitAutoPlacement.DefaultScale, out fitted))
                    fitted = PortraitProfile.Default;
                bool scaleChanged = !Mathf.Approximately(profile.Scale, fitted.Scale);
                profile = fitted;
                if (scaleChanged && toolbar != null) toolbar.SetScale(profile.Scale);
            }
            display.sprite = activeSprite;
            display.sharedMaterial = source.sharedMaterial;
            display.color = source.color;
            display.flipX = source.flipX;
            display.flipY = source.flipY;
            display.sortingLayerID = source.sortingLayerID;
            display.sortingOrder = source.sortingOrder;
            display.maskInteraction = source.maskInteraction;
            display.enabled = source.enabled && !originalForceOff;
            source.GetPropertyBlock(properties);
            display.SetPropertyBlock(properties);
            Vector3 size = activeSprite.bounds.size;
            display.transform.localPosition = new Vector3(profile.OffsetX * size.x, profile.OffsetY * size.y, 0f);
            display.transform.localScale = new Vector3(profile.Scale, profile.Scale, 1f);
        }

        private void HandlePointer()
        {
            Vector2 mouse = Input.mousePosition;
            var gameArea = new Rect(LetterboxManager.GameAreaX, LetterboxManager.GameAreaY,
                LetterboxManager.GameAreaWidth, LetterboxManager.GameAreaHeight);
            bool overToolbar = toolbar.Contains(mouse);
            bool allowNewAction = gameArea.Contains(mouse) && !overToolbar
                && !store.hoveringStoreUI && !UIDragHandler.isDraggingAnyUI;
            Rect opening;
            if (viewBounds != null && viewBounds.TryGetWorldRect(out opening))
                allowNewAction = allowNewAction && opening.Contains(PointerWorld(mouse));
            if (!Input.GetMouseButton(0)) dragging = false;
            if (Input.GetMouseButtonDown(0) && allowNewAction)
            {
                previousMouse = mouse;
                Vector3 world = PointerWorld(mouse);
                Bounds bounds = display.bounds;
                dragging = world.x >= bounds.min.x && world.x <= bounds.max.x
                    && world.y >= bounds.min.y && world.y <= bounds.max.y;
            }
            Vector3 size = activeSprite.bounds.size;
            if (size.x <= .0001f || size.y <= .0001f) return;
            if (dragging && Input.GetMouseButton(0))
            {
                // Convert both samples using this frame's camera and source transform.
                // Native idle animation cannot accumulate a spurious drag delta.
                Vector3 delta = source.transform.InverseTransformVector(PointerWorld(mouse) - PointerWorld(previousMouse));
                if (delta.sqrMagnitude > 0f)
                    ChangeProfile(profile.Scale, profile.OffsetX + delta.x / size.x,
                        profile.OffsetY + delta.y / size.y);
            }
            float scroll = Input.mouseScrollDelta.y;
            if (allowNewAction && Mathf.Abs(scroll) > .001f)
            {
                float scale = Mathf.Clamp(profile.Scale * Mathf.Pow(1.12f, scroll),
                    PortraitProfile.MinScale, PortraitProfile.MaxScale);
                Vector3 pointer = source.transform.InverseTransformPoint(PointerWorld(mouse));
                float ratio = scale / profile.Scale;
                // Keep the point under the cursor stationary while zooming.
                float x = (pointer.x - (pointer.x - profile.OffsetX * size.x) * ratio) / size.x;
                float y = (pointer.y - (pointer.y - profile.OffsetY * size.y) * ratio) / size.y;
                ChangeProfile(scale, x, y);
            }
            previousMouse = mouse;
        }

        private Vector3 PointerWorld(Vector2 screen)
        {
            float depth = viewCamera.WorldToScreenPoint(source.transform.position).z;
            return viewCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));
        }

        private void ChangeProfile(float scale, float x, float y)
        {
            // Keep at least a small part of the image within the view, even after
            // long drags. The reset button remains outside the portrait transform.
            Vector3 size = activeSprite.bounds.size;
            Vector3 lowWorld = PointerWorld(new Vector2(
                LetterboxManager.GameAreaX, LetterboxManager.GameAreaY));
            Vector3 highWorld = PointerWorld(new Vector2(
                LetterboxManager.GameAreaX + LetterboxManager.GameAreaWidth,
                LetterboxManager.GameAreaY + LetterboxManager.GameAreaHeight));
            Rect opening;
            if (viewBounds != null && viewBounds.TryGetWorldRect(out opening))
            {
                float leftEdge = Mathf.Max(lowWorld.x, opening.xMin);
                float rightEdge = Mathf.Min(highWorld.x, opening.xMax);
                float bottomEdge = Mathf.Max(lowWorld.y, opening.yMin);
                float topEdge = Mathf.Min(highWorld.y, opening.yMax);
                if (rightEdge > leftEdge && topEdge > bottomEdge)
                {
                    lowWorld.x = leftEdge; lowWorld.y = bottomEdge;
                    highWorld.x = rightEdge; highWorld.y = topEdge;
                }
            }
            Vector3 low = source.transform.InverseTransformPoint(lowWorld);
            Vector3 high = source.transform.InverseTransformPoint(highWorld);
            Bounds b = activeSprite.bounds;
            float left = source.flipX ? -b.max.x : b.min.x;
            float right = source.flipX ? -b.min.x : b.max.x;
            float bottom = source.flipY ? -b.max.y : b.min.y;
            float top = source.flipY ? -b.min.y : b.max.y;
            float marginX = Mathf.Abs(high.x - low.x) * .08f;
            float marginY = Mathf.Abs(high.y - low.y) * .08f;
            x = Mathf.Clamp(x, (Mathf.Min(low.x, high.x) + marginX - right * scale) / size.x,
                (Mathf.Max(low.x, high.x) - marginX - left * scale) / size.x);
            y = Mathf.Clamp(y, (Mathf.Min(low.y, high.y) + marginY - top * scale) / size.y,
                (Mathf.Max(low.y, high.y) - marginY - bottom * scale) / size.y);
            if (Mathf.Approximately(scale, profile.Scale) && Mathf.Approximately(x, profile.OffsetX)
                && Mathf.Approximately(y, profile.OffsetY)) return;
            profile = persistence.Store.Set(imageKey, scale, x, y);
            automatic = false;
            persistence.MarkDirty();
            saveAfter = Time.unscaledTime + .6f;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
        }

        private void ResetCurrent()
        {
            if (!session) return;
            persistence.Store.Reset(imageKey);
            automatic = true;
            profile = PortraitProfile.Default;
            persistence.MarkDirty();
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
        }

        private void UseOriginalSize()
        {
            if (!session) return;
            PortraitProfile fitted;
            if (autoPlacement == null || !autoPlacement.TryCreate(source, 1f, out fitted))
                fitted = PortraitProfile.Default;
            profile = persistence.Store.Set(imageKey, fitted.Scale, fitted.OffsetX, fitted.OffsetY);
            automatic = false;
            persistence.MarkDirty();
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
        }

        private void RequestExit()
        {
            awaitingExit = true;
            EndSession();
            if (store != null && store.isMagnifyingMode) store.ExitMagnifyingMode();
        }

        private void EndSession()
        {
            if (!session) return;
            session = false;
            dragging = false;
            if (store != null)
            {
                if (store.magnifyPanFactor == 0f) store.magnifyPanFactor = originalPan;
                if (store.magnifyBreathAmplitudeX == 0f) store.magnifyBreathAmplitudeX = originalBreathX;
                if (store.magnifyBreathAmplitudeY == 0f) store.magnifyBreathAmplitudeY = originalBreathY;
                if (hintsHidden && store.isMagnifyingMode && store.zoomUI != null && !store.zoomUI.activeSelf)
                    store.zoomUI.SetActive(originalHintsActive);
            }
            hintsHidden = false;
            if (toolbar != null) toolbar.Dispose();
            toolbar = null;
            viewCamera = null;
            if (persistence != null) persistence.Flush();
        }

        private void ReleasePortrait()
        {
            if (display != null)
            {
                display.enabled = false;
                Object.Destroy(display.gameObject);
            }
            if (source != null && source.forceRenderingOff) source.forceRenderingOff = originalForceOff;
            source = null;
            display = null;
            activeSprite = null;
            properties = null;
            imageKey = null;
            profile = null;
            automatic = false;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused || !initialized) return;
            dragging = false;
            persistence.Flush();
        }

        private void OnApplicationQuit() { Shutdown(); }
        private void OnDestroy() { Shutdown(); }

        internal void Shutdown()
        {
            if (!initialized) return;
            initialized = false;
            EndSession();
            ReleasePortrait();
            if (glass != null) glass.Dispose();
            glass = null;
            if (floor != null) floor.Dispose();
            floor = null;
            identities.Clear();
            contentBounds.Clear();
            storeGeometry.Clear();
            autoPlacement = null;
            persistence.Flush();
        }
    }
}
