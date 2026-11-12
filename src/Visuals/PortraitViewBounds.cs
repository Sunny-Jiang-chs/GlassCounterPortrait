using UnityEngine;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Reads the verified opening in the native wall. It does not change any
    /// renderer, sorting order, transform or mask. The caller can use this area
    /// to keep a dragged portrait from becoming completely hidden by the wall.
    /// </summary>
    internal sealed class PortraitViewBounds
    {
        private const int ArtWidth = 960;
        private const int ArtHeight = 540;
        // Pixel edges, not inclusive pixel indices. The transparent pixels are
        // x=324..638 and top-origin y=0..328 in the installed wall sprite.
        private const int OpeningLeft = 324;
        private const int OpeningRight = 639;
        private const int OpeningTop = 0;
        private const int OpeningBottom = 329;
        private readonly StoreUIManager store;
        private readonly StoreArtGeometry geometry;
        private SpriteRenderer wall;
        private float nextProbe;

        public PortraitViewBounds(StoreUIManager store, StoreArtGeometry geometry = null)
        {
            this.store = store;
            this.geometry = geometry ?? new StoreArtGeometry();
        }

        private bool FindWall()
        {
            if (store == null) return false;
            var scene = store.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
                return false;

            if (store.wallRenderer != null &&
                store.wallRenderer.gameObject.scene.handle == scene.handle &&
                store.wallRenderer.gameObject.name == "EmporiumWall")
            {
                wall = store.wallRenderer;
                return true;
            }

            if (wall != null && wall.gameObject.scene.handle == scene.handle &&
                wall.gameObject.name == "EmporiumWall") return true;
            wall = null;
            if (Time.unscaledTime < nextProbe) return false;
            nextProbe = Time.unscaledTime + 1f;
            // Retry late or replaced objects at most once a second. Never pick
            // one of multiple ambiguous fallback anchors.
            SpriteRenderer found = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (renderer == null || renderer.gameObject.name != "EmporiumWall")
                        continue;
                    if (found != null)
                        return false;
                    found = renderer;
                }
            }
            wall = found;
            return wall != null;
        }

        public bool TryGetWorldRect(out Rect rect)
        {
            rect = default(Rect);
            if (!FindWall() || !wall.enabled || !wall.gameObject.activeInHierarchy ||
                !geometry.HasWallOpening(wall))
                return false;
            Sprite sprite = wall.sprite;

            Bounds art = sprite.bounds;
            // The measured opening is valid only for this full-canvas layout.
            // Reject a trimmed/reframed replacement that happens to reuse a name.
            if (!Mathf.Approximately(art.size.x, ArtWidth / sprite.pixelsPerUnit) ||
                !Mathf.Approximately(art.size.y, ArtHeight / sprite.pixelsPerUnit))
                return false;

            float left = art.min.x + art.size.x * OpeningLeft / ArtWidth;
            float right = art.min.x + art.size.x * OpeningRight / ArtWidth;
            float top = art.max.y - art.size.y * OpeningTop / ArtHeight;
            float bottom = art.max.y - art.size.y * OpeningBottom / ArtHeight;
            if (wall.flipX)
            {
                float originalLeft = left;
                left = -right;
                right = -originalLeft;
            }
            if (wall.flipY)
            {
                float originalBottom = bottom;
                bottom = -top;
                top = -originalBottom;
            }

            Transform transform = wall.transform;
            Vector3 lowerLeft = transform.TransformPoint(new Vector3(left, bottom, art.center.z));
            Vector3 lowerRight = transform.TransformPoint(new Vector3(right, bottom, art.center.z));
            Vector3 upperLeft = transform.TransformPoint(new Vector3(left, top, art.center.z));
            Vector3 upperRight = transform.TransformPoint(new Vector3(right, top, art.center.z));
            // The game's opening is axis-aligned. A rotated replacement needs
            // a polygon constraint; do not claim its bounding box is all clear.
            if (Mathf.Abs(lowerLeft.y - lowerRight.y) > .0001f ||
                Mathf.Abs(upperLeft.y - upperRight.y) > .0001f ||
                Mathf.Abs(lowerLeft.x - upperLeft.x) > .0001f ||
                Mathf.Abs(lowerRight.x - upperRight.x) > .0001f)
                return false;

            float minX = Mathf.Min(lowerLeft.x, upperRight.x);
            float maxX = Mathf.Max(lowerLeft.x, upperRight.x);
            float minY = Mathf.Min(lowerLeft.y, upperRight.y);
            float maxY = Mathf.Max(lowerLeft.y, upperRight.y);
            if (!IsFinite(minX) || !IsFinite(maxX) || !IsFinite(minY) || !IsFinite(maxY) ||
                maxX - minX <= .0001f || maxY - minY <= .0001f)
                return false;

            rect = Rect.MinMaxRect(minX, minY, maxX, maxY);
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
