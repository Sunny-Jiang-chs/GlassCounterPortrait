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
        private string portraitModId;
        private string portraitModName;
        private float nextOwnerProbe;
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
        private bool warnedAutoPlacement;
        private float saveAfter;
        private int lastWidth, lastHeight;
        private IDisposable visualLease;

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
                source.sprite != activeSprite || originalForceOff || !source.forceRenderingOff ||
                display == null || display.sprite != presentedSprite ||
                !display.enabled || !display.gameObject.activeInHierarchy) return null;
            return display;
        }

        private SpriteRenderer GetCurrentDisplay()
        {
            if (!CanShareVisuals() || source == null ||
                StoreClientMono.Instance == null || StoreClientMono.Instance.image != source ||
                !source.enabled || !source.gameObject.activeInHierarchy || source.sprite != activeSprite ||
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
                glass?.Apply(floor?.Display, display, Core.ForceCompatibility);
            }
            catch (Exception e)
            {
                faulted = true;
                try { EndSession(); ReleasePortrait(); } catch (Exception cleanup) { log.Error(cleanup); }
                // The glass remains independent of portrait editing. Clear a
                // failed portrait immediately instead of retaining its last frame.
                glass?.Apply(floor?.Display, null, Core.ForceCompatibility);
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
                warnedAutoPlacement = false;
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
                Sprite nextPresented = nextPresentation == null ? next.sprite : nextPresentation.Sprite;
                if (source != next || activeSprite != next.sprite || display == null ||
                    presentedSprite != nextPresented || !ReferenceEquals(extension, nextExtension) ||
                    extensionId != nextExtensionId || !SameFraming(presentation, nextPresentation))
                {
                    EndSession();
                    ReleasePortrait();
                    BindPortrait(next, nextExtension, nextExtensionId, nextPresentation);
                }
                else presentation = nextPresentation;
                if (Time.unscaledTime >= nextOwnerProbe) RefreshPortraitOwner();
                SyncDisplay();
            }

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
                    log.Warning("立绘扩展暂未就绪，已恢复基础显示：" + ex.Message);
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

        private void BindPortrait(SpriteRenderer next, IPortraitExtension provider,
            string providerId, PortraitPresentation nextPresentation)
        {
            string key = identities.Get(next.sprite);
            source = next;
            activeSprite = next.sprite;
            extension = provider;
            extensionId = providerId;
            presentation = nextPresentation;
            presentedSprite = presentation == null ? activeSprite : presentation.Sprite;
            // Different occlusion layouts need independent preferences. Never
            // overwrite a base-mod adjustment when an optional window is on.
            if (presentation != null)
                key = "layout:" + extensionId.Length + ":" + extensionId + ":" +
                    presentation.Variant.Length + ":" + presentation.Variant + ":" + key;
            imageKey = key;
            RefreshPortraitOwner();
            ResolveCurrentProfile();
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
            if (!toolbar.Create(ResetCurrent, UseOriginalSize, ApplyToMod)) throw new InvalidOperationException("原版控件尚未就绪。");
            if (store.zoomUI != null)
            {
                store.zoomUI.SetActive(false);
                hintsHidden = true;
            }
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName);
            ApplyObserverFraming();
            previousMouse = Input.mousePosition;
            dragging = false;
            SyncDisplay();
        }

        private void SyncDisplay()
        {
            if (automatic && autoPlacement != null)
            {
                PortraitProfile fitted;
                if (!autoPlacement.TryCreate(source, Core.AutomaticScale, presentedSprite, out fitted))
                {
                    fitted = PortraitProfile.Default;
                    if (!warnedAutoPlacement)
                    {
                        warnedAutoPlacement = true;
                        log.Warning("该立绘暂未通过柜台自动适配检查，已保留原始比例和位置；原因：" +
                            autoPlacement.LastFailureReason + "；场景恢复兼容后会自动重试。");
                    }
                }
                else
                {
                    warnedAutoPlacement = false;
                    fitted = new PortraitProfile(fitted.Scale,
                        fitted.OffsetX + Core.AutomaticOffsetX, fitted.OffsetY + Core.AutomaticOffsetY);
                }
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
            Vector3 size = presentedSprite.bounds.size;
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
            Vector3 size = presentedSprite.bounds.size;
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
            Vector3 size = presentedSprite.bounds.size;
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
            Bounds b = presentedSprite.bounds;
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
            toolbar.SetModState(portraitModName);
        }

        private void ResetCurrent()
        {
            if (!session) return;
            persistence.Store.UseAutomatic(imageKey);
            automatic = true;
            profile = PortraitProfile.Default;
            persistence.MarkDirty();
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName);
        }

        private void ResolveCurrentProfile()
        {
            automatic = !persistence.Store.TryResolve(imageKey, portraitModId, out profile);
            if (automatic) profile = PortraitProfile.Default;
        }

        private bool RefreshPortraitOwner()
        {
            string owner, name;
            identities.TryGetOwner(presentedSprite, out owner, out name);
            bool changed = !string.Equals(portraitModId, owner, StringComparison.Ordinal);
            bool renamed = !string.Equals(portraitModName, name, StringComparison.Ordinal);
            portraitModId = owner;
            portraitModName = name;
            nextOwnerProbe = Time.unscaledTime + 1f;
            if (changed) ResolveCurrentProfile();
            if ((changed || renamed) && toolbar != null)
            {
                toolbar.SetModState(portraitModName);
                toolbar.SetScale(profile.Scale);
            }
            return changed;
        }

        private void ApplyToMod()
        {
            if (!session) return;
            // Resolve the actual displayed artwork again at the moment of the
            // action. Never infer bulk ownership from a cached key or customer ID.
            bool changed = RefreshPortraitOwner();
            SyncDisplay();
            if (changed || string.IsNullOrEmpty(portraitModId))
            {
                toolbar.ShowModUnavailable();
                return;
            }
            if (automatic && warnedAutoPlacement)
            {
                toolbar.ShowModUnavailable();
                return;
            }
            // Store the same absolute normalized pose as a single-image edit.
            // A newer mod revision supersedes every earlier choice from that
            // owner, including images that have not been encountered this run.
            persistence.Store.ApplyToMod(portraitModId, profile.Scale, profile.OffsetX, profile.OffsetY);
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
            PortraitProfile fitted;
            if (autoPlacement == null || !autoPlacement.TryCreate(source, 1f, presentedSprite, out fitted))
                fitted = PortraitProfile.Default;
            profile = persistence.Store.Set(imageKey, fitted.Scale, fitted.OffsetX, fitted.OffsetY);
            automatic = false;
            persistence.MarkDirty();
            saveAfter = Time.unscaledTime;
            dragging = false;
            SyncDisplay();
            toolbar.SetScale(profile.Scale);
            toolbar.SetModState(portraitModName);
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
            presentedSprite = null;
            extension = null;
            extensionId = null;
            presentation = null;
            properties = null;
            imageKey = null;
            portraitModId = null;
            portraitModName = null;
            nextOwnerProbe = 0f;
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
