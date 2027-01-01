using UnityEngine;
using UnityEngine.UI;

namespace GlassCounterPortrait
{
    /// <summary>
    /// A moving dashed line around the front counter's real item grid, shown while the mouse is near it.
    /// Four thin strips share one tiny repeating texture; sliding that texture makes the dashes crawl.
    /// </summary>
    internal sealed class ItemAreaOutline : MonoBehaviour
    {
        private const int Period = 8;        // 4 pixels of dash, 4 of gap
        private const float CrawlSpeed = 10f; // pixels per second
        private const float FadeSpeed = 6f;   // fully in or out in about 1/6 second
        private readonly RawImage[] edges = new RawImage[4];
        private Texture2D dash;
        private float alpha;

        private void Update()
        {
            EmporiumEntry shop = EmporiumEntry.Instance;
            GameGridInventory grid = shop == null ? null : shop.frontInvinvElement;
            RectTransform area = grid == null || grid.handler == null ? null : grid.rectTransform;
            if (area == null) return; // its strips were destroyed together with the old shop scene

            float unit = UISettings.current == null ? 1f : UISettings.current.gridSize / 16f;
            float width = grid.widthPixels, height = grid.heightPixels, margin = 16f * unit;
            // The grid's origin is its top-left corner; y runs downwards as negative numbers.
            // At sizes that are not exactly 16:9 (1366x768, for one) the game draws its windows through a camera,
            // and the mouse position only converts correctly when that camera is passed along.
            Canvas canvas = area.GetComponentInParent<Canvas>();
            if (canvas != null) canvas = canvas.rootCanvas;
            Camera view = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 mouse;
            bool near = Core.ShowItemOutline && area.gameObject.activeInHierarchy &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(area, Input.mousePosition, view, out mouse) &&
                mouse.x > -margin && mouse.x < width + margin && mouse.y < margin && mouse.y > -height - margin;
            alpha = Mathf.MoveTowards(alpha, near ? 1f : 0f, Time.unscaledDeltaTime * FadeSpeed);
            if (alpha <= 0f && edges[0] == null) return;
            if (edges[0] == null || edges[0].transform.parent != area) Build(area);

            Color color = Core.OverlayTint;
            color.a = alpha * Core.OutlineStrength;
            float crawl = Mathf.Repeat(Time.unscaledTime * CrawlSpeed / Period, 1f);
            // Clockwise from the top-left corner, so the dashes run on around the corners.
            Place(0, new Vector3(0f, 0f), 0f, width, 0f, unit, crawl, color);
            Place(1, new Vector3(width, 0f), -90f, height, width, unit, crawl, color);
            Place(2, new Vector3(width, -height), 180f, width, width + height, unit, crawl, color);
            Place(3, new Vector3(0f, -height), 90f, height, width * 2f + height, unit, crawl, color);
        }

        private void Place(int index, Vector3 corner, float angle, float length, float travelled, float unit, float crawl, Color color)
        {
            RawImage edge = edges[index];
            edge.enabled = alpha > 0f;
            if (!edge.enabled) return;
            RectTransform rect = edge.rectTransform;
            rect.localPosition = corner;
            rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            rect.sizeDelta = new Vector2(length, unit);
            edge.uvRect = new Rect(Mathf.Repeat(travelled / (Period * unit), 1f) - crawl, 0f, length / (Period * unit), 1f);
            edge.color = color;
        }

        private void Build(RectTransform area)
        {
            Clear();
            if (dash == null)
            {
                dash = new Texture2D(Period, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat
                };
                for (int x = 0; x < Period; x++) dash.SetPixel(x, 0, x < Period / 2 ? Color.white : Color.clear);
                dash.Apply(false, false);
            }
            for (int i = 0; i < edges.Length; i++)
            {
                var host = new GameObject(Core.Id + ".item_outline", typeof(RectTransform)) { layer = area.gameObject.layer };
                host.transform.SetParent(area, false);
                edges[i] = host.AddComponent<RawImage>();
                edges[i].texture = dash;
                edges[i].raycastTarget = false; // never steals clicks or drags from the items
                edges[i].rectTransform.anchorMin = edges[i].rectTransform.anchorMax = edges[i].rectTransform.pivot = new Vector2(0f, 1f);
            }
        }

        private void Clear()
        {
            for (int i = 0; i < edges.Length; i++)
            {
                if (edges[i] != null) Destroy(edges[i].gameObject);
                edges[i] = null;
            }
        }

        private void OnDestroy()
        {
            Clear();
            if (dash != null) Destroy(dash);
        }
    }
}
