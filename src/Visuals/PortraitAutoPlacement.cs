using System;
using UnityEngine;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Automatic presentation for pictures without a manual override. Measure
    /// once per sprite, but place relative to the native resting pose, never to
    /// the current walking/idle animation or the observer camera.
    /// </summary>
    internal sealed class PortraitAutoPlacement
    {
        public const float DefaultScale = 1.4f;
        private const float SeamOverlap = .04f;
        private const float HeadRoom = .06f;
        private readonly StoreUIManager store;
        private readonly PortraitContentBounds content;
        private readonly PortraitViewBounds opening;
        private readonly StoreArtGeometry geometry;
        private SpriteRenderer desk;
        private float nextProbe;

        public PortraitAutoPlacement(StoreUIManager store, PortraitContentBounds content,
            PortraitViewBounds opening, StoreArtGeometry geometry = null)
        {
            this.store = store;
            this.content = content;
            this.opening = opening;
            this.geometry = geometry ?? new StoreArtGeometry();
        }

        public bool TryCreate(SpriteRenderer source, float scale, out PortraitProfile profile)
        {
            profile = PortraitProfile.Default;
            if (store == null || source == null || source.sprite == null || content == null)
                return false;
            StoreClientMono actor = StoreClientMono.Instance;
            // The checked native scene uses a world-space path on RightLeave.
            // Its lastSrcPosition is the stable dock point, even when the parent
            // has moved during a right-side departure. Its current position is
            // therefore unsuitable as an automatic profile origin.
            if (actor == null || actor.image != source || actor.pathRight == null ||
                source.transform.parent != actor.pathRight.transform ||
                actor.pathRight.relative || actor.pathRight.isLocal)
                return false;
            if (!FindDesk()) return false;
            Rect window;
            if (opening == null || !opening.TryGetWorldRect(out window)) return false;
            Bounds visible;
            if (!content.TryGet(source.sprite, out visible)) return false;

            Transform transform = source.transform;
            Transform parent = transform.parent;
            Vector3 up = parent.TransformVector(transform.localRotation *
                new Vector3(0f, transform.localScale.y, 0f));
            Vector3 right = parent.TransformVector(transform.localRotation *
                new Vector3(transform.localScale.x, 0f, 0f));
            if (Mathf.Abs(up.x) > .0001f || Mathf.Abs(up.z) > .0001f ||
                Mathf.Abs(right.y) > .0001f || Mathf.Abs(up.y) < .0001f)
                return false;

            // At x324..638 the verified Desk edge becomes opaque at y269
            // on the 960x540 canvas, including compatible replacement artwork.
            // Use that opaque surface, not the
            // newly transparent front_counter or the much lower wall opening.
            Sprite deskSprite = desk.sprite;
            float edgeLocalY = (540f - 269f - deskSprite.pivot.y) / deskSprite.pixelsPerUnit;
            float leftLocalX = (324f - deskSprite.pivot.x) / deskSprite.pixelsPerUnit;
            float rightLocalX = (639f - deskSprite.pivot.x) / deskSprite.pixelsPerUnit;
            Vector3 edgeLeft = desk.transform.TransformPoint(new Vector3(leftLocalX, edgeLocalY, 0f));
            Vector3 edgeRight = desk.transform.TransformPoint(new Vector3(rightLocalX, edgeLocalY, 0f));
            if (Mathf.Abs(edgeLeft.y - edgeRight.y) > .0001f) return false;
            return TryPlan(source.sprite.bounds, visible, source.flipY,
                actor.pathRight.lastSrcPosition.y, up.y, edgeLeft.y - SeamOverlap,
                window.yMax - HeadRoom, scale, out profile);
        }

        private bool FindDesk()
        {
            if (desk == null)
            {
                if (Time.unscaledTime < nextProbe) return false;
                nextProbe = Time.unscaledTime + 1f;
                var scene = store.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded) return false;
                int count = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (SpriteRenderer candidate in root.GetComponentsInChildren<SpriteRenderer>(true))
                        if (candidate != null && candidate.gameObject.name == "Desk")
                        {
                            desk = candidate;
                            count++;
                        }
                if (count != 1) { desk = null; return false; }
            }
            // A skin can replace or rename the sprite after scene creation.
            // Validate its actual covering geometry; an unsupported interim
            // sprite must not permanently disable later compatible artwork.
            return desk.gameObject.name == "Desk" && desk.sortingOrder == 5 &&
                desk.enabled && desk.gameObject.activeInHierarchy && geometry.HasDeskEdge(desk);
        }

        /// <summary>Pure layout policy, independently testable from Unity rendering.</summary>
        internal static bool TryPlan(Bounds canvas, Bounds visible, bool flipY,
            float restingWorldY, float worldYPerLocalUnit, float coveredBottomWorldY,
            float maximumTopWorldY, float scale, out PortraitProfile profile)
        {
            profile = PortraitProfile.Default;
            if (!Finite(canvas.size.y) || canvas.size.y <= .0001f ||
                !Finite(visible.min.y) || !Finite(visible.max.y) || visible.size.y <= 0f ||
                !Finite(restingWorldY) || !Finite(worldYPerLocalUnit) ||
                Math.Abs(worldYPerLocalUnit) < .0001f || !Finite(coveredBottomWorldY) ||
                !Finite(maximumTopWorldY) || maximumTopWorldY <= coveredBottomWorldY ||
                !Finite(scale) || scale < PortraitProfile.MinScale || scale > PortraitProfile.MaxScale)
                return false;
            float low = flipY ? -visible.max.y : visible.min.y;
            float high = flipY ? -visible.min.y : visible.max.y;
            float a = restingWorldY + low * scale * worldYPerLocalUnit;
            float b = restingWorldY + high * scale * worldYPerLocalUnit;
            float bottom = Math.Min(a, b), top = Math.Max(a, b);
            // Only lower the picture. A full-body image already behind the desk
            // is never pulled upward just to put its feet on the desktop. Keep
            // its head inside the opening when the 140% enlargement needs room.
            float down = Math.Min(0f, Math.Min(coveredBottomWorldY - bottom,
                maximumTopWorldY - top));
            float offsetY = down / worldYPerLocalUnit / canvas.size.y;
            if (!Finite(offsetY)) return false;
            profile = new PortraitProfile(scale, 0f, offsetY);
            return true;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
