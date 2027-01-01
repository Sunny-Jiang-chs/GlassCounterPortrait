using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlassCounterPortrait
{
    [DefaultExecutionOrder(1000)]
    public sealed partial class PortraitRuntime : MonoBehaviour
    {
        private ModLog log;
        private ProfilePersistence persistence;
        private readonly SpriteIdentity identities = new SpriteIdentity();
        private readonly PortraitAnimation animation = new PortraitAnimation();
        private readonly StoreArtGeometry storeGeometry = new StoreArtGeometry();
        private GlassCounter glass;
        private FloorBackdrop floor;
        private PortraitViewBounds viewBounds;
        private StoreUIManager store;
        private SpriteRenderer source;
        private SpriteRenderer display;
        private readonly SecurityPortrait securityOne = new SecurityPortrait();
        private readonly SecurityPortrait securityTwo = new SecurityPortrait();
        private Sprite activeSprite;
        private Sprite sourceFrame;
        private float nextAnimationProbe;
        private Sprite canvasSprite;
        private bool allowBatch;
        private Sprite presentedSprite;
        private IPortraitExtension extension;
        private string extensionId;
        private PortraitPresentation presentation;
        private IPortraitExtension warnedExtension;
        private Camera viewCamera;
        private PortraitToolbar toolbar;
        private MaterialPropertyBlock properties;
        private PortraitProfile profile;
        private string imageKey;
        private bool imageKeyAttempted;
        private bool temporaryChoice;
        private bool modAdjustmentsEnabled;
        private bool warnedImageIdentity, warnedOwnerLookup;
        private string portraitModId;
        private string portraitModName;
        private bool portraitOwnerPending;
        private float nextOwnerProbe;
        private int lastOwnerProbeFrame = -1;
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
        private Vector3 originalCameraPosition, appliedCameraPosition;
        private float originalCameraSize, appliedCameraSize;
        private bool ownsCameraFrame;
        private float saveAfter;
        private int lastWidth, lastHeight;
        private IDisposable visualLease;

        private sealed class SecurityPortrait
        {
            public GenericClientMono actor;
            public SpriteRenderer source;
            public SpriteRenderer display;
            public bool originalForceOff;
        }

        private bool CanShareVisuals()
        {
            return initialized && !faulted && enabled && gameObject.activeInHierarchy &&
                store != null && store == StoreUIManager.Instance &&
                store.gameObject.activeInHierarchy && store.gameObject.scene.IsValid() &&
                store.gameObject.scene.isLoaded;
        }

        private SpriteRenderer GetExtensionDisplay()
        {
            if (!CanShareVisuals() ||
                presentation == null || extension == null ||
                !ReferenceEquals(extension, PortraitExtensions.Current) ||
                extensionId != PortraitExtensions.CurrentId || source == null ||
                StoreClientMono.Instance == null || StoreClientMono.Instance.image != source ||
                !source.enabled || !source.gameObject.activeInHierarchy ||
                source.sprite != sourceFrame || originalForceOff || !source.forceRenderingOff ||
                display == null || display.sprite != presentedSprite ||
                !display.enabled || !display.gameObject.activeInHierarchy) return null;
            return display;
        }

        private SpriteRenderer GetCurrentDisplay()
        {
            if (!CanShareVisuals() || source == null ||
                StoreClientMono.Instance == null || StoreClientMono.Instance.image != source ||
                !source.enabled || !source.gameObject.activeInHierarchy || source.sprite != sourceFrame ||
                originalForceOff || !source.forceRenderingOff || display == null ||
                display.sprite != presentedSprite || !display.enabled || !display.gameObject.activeInHierarchy ||
                (extension != null && (!ReferenceEquals(extension, PortraitExtensions.Current) ||
                    extensionId != PortraitExtensions.CurrentId)))
                return null;
            return display;
        }

        private SpriteRenderer GetExtensionFloor()
        {
            return CanShareVisuals() && floor != null ? floor.Display : null;
        }

        private SpriteRenderer GetExtensionNativeFloor()
        {
            return CanShareVisuals() && floor != null ? floor.NativeFloor : null;
        }

        internal bool OwnsObserverInput
        {
            get
            {
                return initialized && !faulted && StoreUIManager.Instance != null
                    && StoreUIManager.Instance.isMagnifyingMode
                    && !StoreUIManager.Instance.isShootingMode && !StoreUIManager.Instance.isShot;
            }
        }

        internal bool OwnsObserverFraming(StoreUIManager target)
        {
            return initialized && !faulted && session && ownsCameraFrame && target != null &&
                target == store && target == StoreUIManager.Instance && target.isMagnifyingMode &&
                !target.isShootingMode && !target.isShot && extension != null &&
                ReferenceEquals(extension, PortraitExtensions.Current) && viewCamera != null &&
                viewCamera.enabled && viewCamera.orthographic && target.shootingCamera != null &&
                target.shootingCamera == viewCamera.gameObject && target.shootingCamera.activeInHierarchy;
        }

        internal void Initialize(ModLog modLog)
        {
            log = modLog;
            persistence = new ProfilePersistence(message => log.Warning(message));
            persistence.Load();
            modAdjustmentsEnabled = Core.ModAdjustmentsEnabled;
            initialized = true;
            visualLease = PortraitExtensions.AttachVisuals(GetExtensionDisplay, GetCurrentDisplay,
                GetExtensionFloor, GetExtensionNativeFloor);
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            try
            {
                Tick();
                // Compose only after this frame's fitting, pointer edits and
                // visibility cleanup have settled, including Tick's early exits.
                glass?.SetOverlay(Core.OverlayTint, Core.OverlaySoftness);
                glass?.SetStyle(Core.ShowOverlay, Core.ShortCounterHeight);
                glass?.Apply(floor?.Display, display, securityOne.display, securityTwo.display,
                    Core.ForceCompatibility);
            }
            catch (Exception e)
            {
                faulted = true;
                try { EndSession(); ReleasePortrait(); ReleaseSecurityPortraits(); } catch (Exception cleanup) { log.Error(cleanup); }
                // The glass remains independent of portrait editing. Clear a
                // failed portrait immediately instead of retaining its last frame.
                glass?.Apply(floor?.Display, null, null, null, Core.ForceCompatibility);
                log.Error("Portrait adjustment went back to the game's own controls so trading is not affected: " + e);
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
                ReleaseSecurityPortraits();
                if (glass != null) glass.Dispose();
                if (floor != null) floor.Dispose();
                identities.Clear();
                storeGeometry.Clear();
                store = current;
                viewBounds = store == null ? null : new PortraitViewBounds(store, storeGeometry);
                faulted = false;
                awaitingExit = false;
                glass = store == null ? null : new GlassCounter(message => log.Warning(message));
                floor = store == null ? null : new FloorBackdrop(message => log.Warning(message));
            }
            // Resource loading may finish after OnEnable or scene creation.
            // Each visual module caches a completed scene and does no GPU work
            // on later calls; incomplete setup is safe to retry.
            if (floor != null) floor.Apply();
            if (persistence.Dirty && !dragging && Time.unscaledTime >= saveAfter)
            {
                bool saved = persistence.Flush();
                saveAfter = Time.unscaledTime + (saved ? .5f : 10f);
            }
            if (faulted || store == null) return;
            bool modeChanged = modAdjustmentsEnabled != Core.ModAdjustmentsEnabled;
            if (modeChanged)
            {
                modAdjustmentsEnabled = Core.ModAdjustmentsEnabled;
                if (!modAdjustmentsEnabled) identities.CancelLookup();
                else if (imageKey == null && !temporaryChoice) imageKeyAttempted = false;
                portraitModId = portraitModName = null;
                portraitOwnerPending = false;
                nextOwnerProbe = 0f;
                lastOwnerProbeFrame = -1;
                toolbar?.SetModState(null, false);
                toolbar?.SetModControlsVisible(modAdjustmentsEnabled);
            }
            if (store.isShootingMode || store.isShot)
            {
                // Keep the same private display during the native shot. The game
                // still animates/tints the source and hides its actor on death;
                // SyncDisplay follows those changes without touching its pose.
                EndSession();
                awaitingExit = false;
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
                IPortraitExtension nextExtension;
                string nextExtensionId;
                PortraitPresentation nextPresentation;
                ResolvePresentation(next, out nextExtension, out nextExtensionId, out nextPresentation);
                Sprite frame = next.sprite;
                bool nextAllowBatch = allowBatch;
                Sprite nextIdentity = activeSprite;
                if (source != next || sourceFrame != frame || activeSprite == null || Time.unscaledTime >= nextAnimationProbe)
                {
                    nextIdentity = animation.ResolveIdentity(next, out nextAllowBatch);
                    nextAnimationProbe = Time.unscaledTime + 1f;
                }
                Sprite nextPresented = nextPresentation == null ? frame : nextPresentation.Sprite;
                Sprite nextCanvas = nextPresented == frame ? nextIdentity : nextPresented;
                if (source != next || activeSprite != nextIdentity || display == null ||
                    canvasSprite != nextCanvas || !ReferenceEquals(extension, nextExtension) ||
                    extensionId != nextExtensionId || !SameFraming(presentation, nextPresentation))
                {
                    EndSession();
                    ReleasePortrait();
                    BindPortrait(next, nextIdentity, nextCanvas, nextAllowBatch, nextExtension, nextExtensionId, nextPresentation);
                }
                else
                {
                    presentation = nextPresentation;
                    sourceFrame = frame;
                    presentedSprite = nextPresented;
                    if (allowBatch != nextAllowBatch) nextOwnerProbe = 0f;
                    allowBatch = nextAllowBatch;
                    if (modeChanged) ResolveCurrentProfile();
                }
                if (modAdjustmentsEnabled && persistence.Store.HasModProfiles) RefreshPortraitOwnerIfDue();
                SyncDisplay();
                if (modeChanged) toolbar?.SetScale(profile.Scale);
            }

            SyncSecurityPortrait(securityOne, store.secGameObject);
            SyncSecurityPortrait(securityTwo, store.secGameObject2);

            if (!store.isMagnifyingMode || store.isShootingMode || store.isShot)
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
            if (session && presentation != null && (viewCamera == null ||
                !viewCamera.enabled || !viewCamera.orthographic || store.shootingCamera == null ||
                store.shootingCamera != viewCamera.gameObject || !store.shootingCamera.activeInHierarchy))
                EndSession();
            if (!session) BeginSession();
            else if (RefreshPortraitOwnerIfDue()) SyncDisplay();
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

        private void ResolvePresentation(SpriteRenderer next, out IPortraitExtension provider,
            out string providerId, out PortraitPresentation result)
        {
            provider = PortraitExtensions.Current;
            providerId = PortraitExtensions.CurrentId;
            result = null;
            if (provider == null) return;
            try
            {
                if (provider.TryGetPresentation(next, out result) && result != null && result.Sprite != null)
                {
                    warnedExtension = null;
                    return;
                }
            }
            catch (Exception ex)
            {
                // An optional add-on must not disable the base editor or leave
                // its camera override active when its scene/resources fail.
                if (!ReferenceEquals(warnedExtension, provider))
                {
                    warnedExtension = provider;
                    log.Warning("Portrait extension not ready, using the basic display: " + ex.Message);
                }
            }
            provider = null;
            providerId = null;
            result = null;
        }

        private static bool SameFraming(PortraitPresentation first, PortraitPresentation second)
        {
            if (first == null || second == null) return first == second;
            Rect a = first.ObserverRect, b = second.ObserverRect;
            return first.Variant == second.Variant &&
                Mathf.Approximately(a.x, b.x) && Mathf.Approximately(a.y, b.y) &&
                Mathf.Approximately(a.width, b.width) && Mathf.Approximately(a.height, b.height);
        }

        private void BindPortrait(SpriteRenderer next, Sprite identitySprite, Sprite canvas, bool batch, IPortraitExtension provider,
            string providerId, PortraitPresentation nextPresentation)
        {
            source = next;
            activeSprite = identitySprite;
            sourceFrame = next.sprite;
            canvasSprite = canvas;
            allowBatch = batch;
            extension = provider;
            extensionId = providerId;
            presentation = nextPresentation;
            presentedSprite = presentation == null ? next.sprite : presentation.Sprite;
            if (persistence.Store.Count != 0) EnsureImageKey();
            ResolveCurrentProfile();
            originalForceOff = source.forceRenderingOff;
            var visual = new GameObject(Core.Id + ".portrait");
            visual.hideFlags = HideFlags.DontSave;
            visual.layer = source.gameObject.layer;
            visual.transform.SetParent(source.transform, false);
            display = visual.AddComponent<SpriteRenderer>();
            properties = new MaterialPropertyBlock();
            source.forceRenderingOff = true;
        }

        private void EnsureImageKey()
        {
            if (imageKeyAttempted) return;
            imageKeyAttempted = true;
            imageKey = GetImageKey(activeSprite);
            if (imageKey != null && presentation != null)
                imageKey = "layout:" + extensionId.Length + ":" + extensionId + ":" +
                    presentation.Variant.Length + ":" + presentation.Variant + ":" + imageKey;
        }

        private string GetImageKey(Sprite sprite)
        {
            try
            {
                string key = identities.Get(sprite);
                warnedImageIdentity = false;
                return key;
            }
            catch (Exception error) when (error is UnityException || error is ArgumentException ||
                error is InvalidOperationException)
            {
                // Stable identity is optional for displaying and editing a dynamic
                // image. Never persist an invented key when its pixels are unavailable.
                if (!warnedImageIdentity)
                {
                    warnedImageIdentity = true;
                    log.Warning("This portrait can't be identified for saving. It can still be adjusted for now, but the change won't be saved: " + error.Message);
                }
                return null;
            }
        }

        private void BeginSession()
        {
            if (store.shootingCamera == null || CustomUIManager.Instance == null) return;
            Camera camera = store.shootingCamera.GetComponent<Camera>();
            if (camera == null) return;
            if (presentation != null && (!camera.enabled || !camera.orthographic ||
                !store.shootingCamera.activeInHierarchy)) return;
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
            if (!toolbar.Create(ResetCurrent, UseOriginalSize, ApplyToMod)) throw new InvalidOperationException("The game's UI controls are not ready yet.");
            toolbar.SetModControlsVisible(modAdjustmentsEnabled);
            RefreshPortraitOwnerIfDue();
            if (store.zoomUI != null)
            {
                store.zoomUI.SetActive(false);
                hintsHidden = true;
            }
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName, portraitOwnerPending);
            ApplyObserverFraming();
            previousMouse = Input.mousePosition;
            dragging = false;
            SyncDisplay();
        }

        private void SyncDisplay()
        {
            if (automatic)
            {
                PortraitProfile fitted = PortraitAutoPlacement.Create(Core.AutomaticScale,
                    Core.AutomaticOffsetX, Core.AutomaticOffsetY);
                bool scaleChanged = !Mathf.Approximately(profile.Scale, fitted.Scale);
                profile = fitted;
                if (scaleChanged && toolbar != null) toolbar.SetScale(profile.Scale);
            }
            display.sprite = presentedSprite;
            display.sharedMaterial = source.sharedMaterial;
            display.color = source.color;
            display.flipX = source.flipX;
            display.flipY = source.flipY;
            display.sortingLayerID = source.sortingLayerID;
            display.sortingOrder = source.sortingOrder;
            display.maskInteraction = source.maskInteraction;
            display.enabled = source.enabled && !originalForceOff;
            source.GetPropertyBlock(properties);
            // SpriteRenderer exposes its source sprite's texture bindings in the
            // property block. Preserve other overrides, but sample the sprite
            // actually assigned to our private renderer (including extensions).
            Texture2D splitAlpha = presentedSprite.associatedAlphaSplitTexture;
            properties.SetTexture("_MainTex", presentedSprite.texture);
            properties.SetTexture("_AlphaTex", splitAlpha != null ? splitAlpha : Texture2D.whiteTexture);
            properties.SetFloat("_EnableExternalAlpha", splitAlpha != null ? 1f : 0f);
            display.SetPropertyBlock(properties);
            Vector3 size = canvasSprite.bounds.size;
            display.transform.localPosition = new Vector3(profile.OffsetX * size.x,
                profile.OffsetY * size.y, 0f);
            display.transform.localScale = new Vector3(profile.Scale, profile.Scale, 1f);
        }

        private void SyncSecurityPortrait(SecurityPortrait tracked, GenericClientMono actor)
        {
            SpriteRenderer next = actor == null ? null : actor.image;
            if (!ReferenceEquals(tracked.actor, actor) || tracked.source != next)
                ReleaseSecurityPortrait(tracked);

            if (actor == null || !actor.gameObject.activeInHierarchy)
            {
                ReleaseSecurityPortrait(tracked);
                return;
            }
            if (next == null || !next.gameObject.activeInHierarchy)
            {
                ReleaseSecurityPortrait(tracked);
                return;
            }

            if (tracked.source == null)
            {
                if (next.forceRenderingOff) return;
                tracked.actor = actor;
                tracked.source = next;
                tracked.originalForceOff = next.forceRenderingOff;
                var visual = new GameObject(Core.Id + ".security_portrait");
                visual.hideFlags = HideFlags.DontSave;
                visual.layer = next.gameObject.layer;
                visual.transform.SetParent(next.transform, false);
                tracked.display = visual.AddComponent<SpriteRenderer>();
                next.forceRenderingOff = true;
            }

            if (tracked.source.sprite == null)
            {
                tracked.display.enabled = false;
                return;
            }

            SpriteRenderer sourceImage = tracked.source;
            SpriteRenderer displayImage = tracked.display;
            displayImage.sprite = sourceImage.sprite;
            displayImage.color = sourceImage.color;
            displayImage.flipX = sourceImage.flipX;
            displayImage.flipY = sourceImage.flipY;
            displayImage.sortingOrder = sourceImage.sortingOrder;
            displayImage.enabled = sourceImage.enabled && !tracked.originalForceOff;
            PortraitProfile fitted = PortraitAutoPlacement.Create(Core.AutomaticScale,
                Core.AutomaticOffsetX, Core.AutomaticOffsetY);
            Vector3 size = sourceImage.sprite.bounds.size;
            displayImage.transform.localPosition = new Vector3(fitted.OffsetX * size.x,
                fitted.OffsetY * size.y, 0f);
            displayImage.transform.localScale = new Vector3(fitted.Scale, fitted.Scale, 1f);
        }

        private void ReleaseSecurityPortrait(SecurityPortrait tracked)
        {
            if (tracked.display != null)
            {
                tracked.display.enabled = false;
                Object.Destroy(tracked.display.gameObject);
            }
            if (tracked.source != null && tracked.source.forceRenderingOff)
                tracked.source.forceRenderingOff = tracked.originalForceOff;
            tracked.actor = null;
            tracked.source = null;
            tracked.display = null;
            tracked.originalForceOff = false;
        }

        private void ReleaseSecurityPortraits()
        {
            ReleaseSecurityPortrait(securityOne);
            ReleaseSecurityPortrait(securityTwo);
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
            Vector3 size = canvasSprite.bounds.size;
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
            Vector3 size = canvasSprite.bounds.size;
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
            Bounds b = canvasSprite.bounds;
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
            profile = SaveImageProfile(scale, x, y);
            automatic = false;
            saveAfter = Time.unscaledTime + .6f;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName, portraitOwnerPending);
        }

        private void ResetCurrent()
        {
            if (!session) return;
            EnsureImageKey();
            if (imageKey == null) temporaryChoice = true;
            else
            {
                temporaryChoice = false;
                persistence.Store.UseAutomatic(imageKey);
                persistence.MarkDirty();
            }
            automatic = true;
            profile = PortraitProfile.Default;
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName, portraitOwnerPending);
        }

        private void ResolveCurrentProfile()
        {
            if (imageKey == null && temporaryChoice) return;
            if (!modAdjustmentsEnabled) automatic = !persistence.Store.TryGet(imageKey, out profile);
            else if (imageKey == null) automatic = !persistence.Store.TryGetModProfile(portraitModId, out profile);
            else automatic = !persistence.Store.TryResolve(imageKey, portraitModId, out profile);
            if (automatic) profile = PortraitProfile.Default;
        }

        private PortraitProfile SaveImageProfile(float scale, float x, float y)
        {
            EnsureImageKey();
            if (imageKey == null)
            {
                temporaryChoice = true;
                return new PortraitProfile(scale, x, y);
            }
            PortraitProfile saved = persistence.Store.Set(imageKey, scale, x, y);
            temporaryChoice = false;
            persistence.MarkDirty();
            return saved;
        }

        private bool RefreshPortraitOwner(bool forceRefresh = false)
        {
            string owner = null, name = null;
            bool pending = false;
            try
            {
                if (allowBatch || presentedSprite != sourceFrame)
                {
                    identities.TryGetOwner(canvasSprite, out owner, out name, forceRefresh);
                    pending = identities.IsOwnerLookupPending;
                }
                warnedOwnerLookup = false;
            }
            catch (Exception error) when (error is UnityException || error is ArgumentException ||
                error is InvalidOperationException)
            {
                // Ownership only gates mod-wide preferences. A foreign texture
                // read failure must not stop the portrait or its editor.
                owner = name = null;
                if (!warnedOwnerLookup)
                {
                    warnedOwnerLookup = true;
                    log.Warning("Can't tell which mod this portrait is from, so per-mod adjustment is unavailable. Single-portrait adjustment still works: " + error.Message);
                }
            }
            bool changed = !string.Equals(portraitModId, owner, StringComparison.Ordinal);
            bool renamed = !string.Equals(portraitModName, name, StringComparison.Ordinal);
            bool pendingChanged = portraitOwnerPending != pending;
            portraitModId = owner;
            portraitModName = name;
            portraitOwnerPending = pending;
            nextOwnerProbe = Time.unscaledTime + 1f;
            lastOwnerProbeFrame = Time.frameCount;
            if (changed) ResolveCurrentProfile();
            if ((changed || renamed || pendingChanged) && toolbar != null)
            {
                toolbar.SetModState(portraitModName, portraitOwnerPending);
                toolbar.SetScale(profile.Scale);
            }
            return changed;
        }

        private bool RefreshPortraitOwnerIfDue()
        {
            if (!modAdjustmentsEnabled || lastOwnerProbeFrame == Time.frameCount ||
                (!portraitOwnerPending && Time.unscaledTime < nextOwnerProbe)) return false;
            // An unregistered, non-readable sprite needs its exact image fingerprint
            // to look up candidate files. Its key also distinguishes newer image choices.
            EnsureImageKey();
            return RefreshPortraitOwner();
        }

        private void ApplyToMod()
        {
            if (!session || !modAdjustmentsEnabled || !Core.ModAdjustmentsEnabled) return;
            if (source == null || source.sprite != sourceFrame ||
                animation.ResolveIdentity(source, out bool batch) != activeSprite ||
                (!batch && presentedSprite == sourceFrame)) { toolbar.ShowModUnavailable(); return; }
            // Resolve the actual displayed artwork again at the moment of the
            // action. Never infer bulk ownership from a cached key or customer ID.
            bool changed = RefreshPortraitOwner(true);
            SyncDisplay();
            if (portraitOwnerPending)
            {
                toolbar.SetModState(portraitModName, true);
                return;
            }
            if (changed || string.IsNullOrEmpty(portraitModId))
            {
                toolbar.ShowModUnavailable();
                return;
            }
            // Store the same absolute normalized pose as a single-image edit.
            // A newer mod revision supersedes every earlier choice from that
            // owner, including images that have not been encountered this run.
            persistence.Store.ApplyToMod(portraitModId, profile.Scale, profile.OffsetX, profile.OffsetY);
            temporaryChoice = false;
            ResolveCurrentProfile();
            persistence.MarkDirty();
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
            toolbar.ShowModApplied(portraitModName);
        }

        private void UseOriginalSize()
        {
            if (!session) return;
            profile = SaveImageProfile(1f, 0f, 0f);
            automatic = false;
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName, portraitOwnerPending);
        }

        private void RequestExit()
        {
            awaitingExit = true;
            EndSession();
            if (store != null && store.isMagnifyingMode) store.ExitMagnifyingMode();
        }

        private void ApplyObserverFraming()
        {
            if (presentation == null || viewCamera == null) return;
            Rect rect = presentation.ObserverRect;
            originalCameraPosition = viewCamera.transform.position;
            originalCameraSize = LetterboxManager.GetIntendedOrthographicSize(viewCamera);
            // Intended sizes use the game's reference 16:9 frame. LetterboxManager
            // applies the actual viewport correction once, including on resize.
            appliedCameraSize = Mathf.Max(originalCameraSize,
                Mathf.Max(rect.height * .5f, rect.width * .5f / (16f / 9f)));
            appliedCameraPosition = new Vector3(rect.x + rect.width * .5f,
                rect.y + rect.height * .5f, originalCameraPosition.z);
            ownsCameraFrame = true;
            LetterboxManager.SetIntendedOrthographicSize(viewCamera, appliedCameraSize);
            viewCamera.transform.position = appliedCameraPosition;
        }

        private void RestoreObserverFraming()
        {
            if (!ownsCameraFrame) return;
            ownsCameraFrame = false;
            if (viewCamera == null) return;
            Vector3 current = viewCamera.transform.position;
            if ((current - appliedCameraPosition).sqrMagnitude < .00000001f)
                viewCamera.transform.position = originalCameraPosition;
            if (Mathf.Approximately(LetterboxManager.GetIntendedOrthographicSize(viewCamera), appliedCameraSize))
                LetterboxManager.SetIntendedOrthographicSize(viewCamera, originalCameraSize);
        }

        private void EndSession()
        {
            if (!session) return;
            session = false;
            dragging = false;
            RestoreObserverFraming();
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
            sourceFrame = canvasSprite = null;
            allowBatch = false;
            presentedSprite = null;
            extension = null;
            extensionId = null;
            presentation = null;
            properties = null;
            imageKey = null;
            imageKeyAttempted = false;
            temporaryChoice = false;
            portraitModId = null;
            portraitModName = null;
            portraitOwnerPending = false;
            nextOwnerProbe = 0f;
            lastOwnerProbeFrame = -1;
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
            if (visualLease != null) visualLease.Dispose();
            visualLease = null;
            EndSession();
            ReleasePortrait();
            ReleaseSecurityPortraits();
            if (glass != null) glass.Dispose();
            glass = null;
            if (floor != null) floor.Dispose();
            floor = null;
            identities.Clear();
            storeGeometry.Clear();
            persistence.Flush();
        }
    }
}
