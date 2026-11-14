using System;
using UnityEngine;

namespace GlassCounterPortrait
{
    /// <summary>
    /// An optional presentation policy. The source renderer remains owned by
    /// the game; an extension supplies only a display sprite and framing data.
    /// Return false while the extension's scene layout is not ready.
    /// </summary>
    public interface IPortraitExtension
    {
        string Id { get; }
        bool TryGetPresentation(SpriteRenderer source, out PortraitPresentation result);
    }

    public sealed class PortraitPresentation
    {
        private float legacyCoveredBottomY;
        public Sprite Sprite { get; private set; }
        public string Variant { get; private set; }
        [Obsolete("The base mod now fits portraits to its outside-counter geometry.")]
        public float CoveredBottomY { get { return legacyCoveredBottomY; } }
        public Rect ObserverRect { get; private set; }

        /// <param name="sprite">Displayed image, with its own correct pivot and pixels-per-unit.</param>
        /// <param name="variant">Stable preference scope within the extension.</param>
        /// <param name="observerRect">World-space rectangle to include in the observer camera; it does not affect automatic portrait placement.</param>
        public PortraitPresentation(Sprite sprite, string variant, Rect observerRect)
        {
            Validate(sprite, variant, observerRect);
            Sprite = sprite;
            Variant = variant;
            ObserverRect = observerRect;
            legacyCoveredBottomY = observerRect.yMin;
        }

        /// <summary>Compatibility overload; coveredBottomY no longer affects automatic fitting.</summary>
        [Obsolete("Use the overload without coveredBottomY; automatic fitting belongs to the base mod.")]
        public PortraitPresentation(Sprite sprite, string variant, float coveredBottomY, Rect observerRect)
        {
            Validate(sprite, variant, observerRect);
            if (!Finite(coveredBottomY) || coveredBottomY >= observerRect.yMax)
                throw new ArgumentException("Presentation framing must be finite and non-empty.", "coveredBottomY");
            Sprite = sprite;
            Variant = variant;
            legacyCoveredBottomY = coveredBottomY;
            ObserverRect = observerRect;
        }

        private static void Validate(Sprite sprite, string variant, Rect observerRect)
        {
            if (sprite == null) throw new ArgumentNullException("sprite");
            if (string.IsNullOrWhiteSpace(variant) || variant.Length > 128)
                throw new ArgumentException("A stable presentation variant is required.", "variant");
            if (!Finite(observerRect.xMin) || !Finite(observerRect.yMin) ||
                !Finite(observerRect.xMax) || !Finite(observerRect.yMax) ||
                observerRect.width <= .0001f || observerRect.height <= .0001f)
                throw new ArgumentException("Presentation framing must be finite and non-empty.");
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    /// <summary>
    /// One active framing policy at a time, with an explicit ownership lease.
    /// Disposing an old lease can never remove a newer registration.
    /// </summary>
    public static class PortraitExtensions
    {
        public const int ApiVersion = 4;
        private static Registration current;
        private static VisualSource visuals;
        internal static IPortraitExtension Current { get { return current == null ? null : current.Provider; } }
        internal static string CurrentId { get { return current == null ? null : current.Id; } }

        /// <summary>
        /// Borrow the currently adjusted portrait for a foreground composition.
        /// Call after the base runtime's LateUpdate (execution order 1000).
        /// Do not edit or retain the borrowed renderer between frames.
        /// </summary>
        public static bool TryGetDisplay(string extensionId, out SpriteRenderer renderer)
        {
            return TryRead(extensionId, visuals == null ? null : visuals.Display, out renderer);
        }

        /// <summary>
        /// Borrow the live adjusted customer portrait without claiming the
        /// presentation-extension slot. Call after execution order 1000.
        /// Do not edit or retain the renderer between frames.
        /// </summary>
        public static bool TryGetCurrentDisplay(out SpriteRenderer renderer)
        {
            return TryRead(visuals == null ? null : visuals.CurrentDisplay, out renderer);
        }

        /// <summary>Borrow the visible supplemental floor, also when no customer is present.</summary>
        public static bool TryGetFloor(string extensionId, out SpriteRenderer renderer)
        {
            return TryRead(extensionId, visuals == null ? null : visuals.Floor, out renderer);
        }

        /// <summary>Borrow the native floor behind the portrait without changing its renderer.</summary>
        public static bool TryGetNativeFloor(string extensionId, out SpriteRenderer renderer)
        {
            return TryRead(extensionId, visuals == null ? null : visuals.NativeFloor, out renderer);
        }

        private static bool TryRead(string extensionId, Func<SpriteRenderer> read, out SpriteRenderer renderer)
        {
            renderer = null;
            if (current == null || current.Id != extensionId || read == null) return false;
            return TryRead(read, out renderer);
        }

        private static bool TryRead(Func<SpriteRenderer> read, out SpriteRenderer renderer)
        {
            renderer = null;
            if (read == null) return false;
            SpriteRenderer candidate = read();
            if (candidate == null || candidate.sprite == null || !candidate.enabled ||
                candidate.forceRenderingOff || !candidate.gameObject.activeInHierarchy) return false;
            renderer = candidate;
            return true;
        }

        internal static IDisposable AttachVisuals(Func<SpriteRenderer> display,
            Func<SpriteRenderer> currentDisplay,
            Func<SpriteRenderer> floor, Func<SpriteRenderer> nativeFloor)
        {
            visuals = new VisualSource(display, currentDisplay, floor, nativeFloor);
            return visuals;
        }

        public static IDisposable Register(IPortraitExtension extension)
        {
            if (extension == null) throw new ArgumentNullException("extension");
            string id = extension.Id;
            if (string.IsNullOrWhiteSpace(id) || id.Length > 128)
                throw new ArgumentException("A stable extension ID is required.", "extension");
            if (current != null) throw new InvalidOperationException("A portrait presentation extension is already registered.");
            current = new Registration(extension, id);
            return current;
        }

        private sealed class Registration : IDisposable
        {
            internal readonly IPortraitExtension Provider;
            internal readonly string Id;
            internal Registration(IPortraitExtension provider, string id) { Provider = provider; Id = id; }
            public void Dispose() { if (ReferenceEquals(current, this)) current = null; }
        }

        private sealed class VisualSource : IDisposable
        {
            internal readonly Func<SpriteRenderer> Display, CurrentDisplay, Floor, NativeFloor;
            internal VisualSource(Func<SpriteRenderer> display, Func<SpriteRenderer> currentDisplay, Func<SpriteRenderer> floor,
                Func<SpriteRenderer> nativeFloor)
            { Display = display; CurrentDisplay = currentDisplay; Floor = floor; NativeFloor = nativeFloor; }
            public void Dispose() { if (ReferenceEquals(visuals, this)) visuals = null; }
        }
    }
}
