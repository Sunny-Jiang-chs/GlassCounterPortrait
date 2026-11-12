using System;
using UnityEngine;

namespace GlassCounterPortrait
{
    internal sealed class PortraitToolbar : IDisposable
    {
        private const float PanelWidth = 236f;
        private const float PanelHeight = 286f;
        private const float EdgeMargin = 20f;
        private CustomUIWindow window;
        private CustomUIElement scaleLabel;
        public bool IsAlive { get { return window != null && window.IsAlive; } }

        public bool Create(Action reset, Action originalSize)
        {
            if (CustomUIManager.Instance == null) return false;
            // Official machinery widgets use the game's pixel border and palette.
            var builder = CustomUIManager.Instance.CreateWindow(Core.Id + ".controls", "立绘调整",
                CustomUIManager.LAYER_OVERLAY, null, CustomUIManager.Style.Machinery)
                .SetSize(PanelWidth, PanelHeight).SetDraggable(true)
                .AddLabel("滚轮：缩放\n左键拖动：移动\n右键：退出", "help")
                .AddLabel("当前：140%", "scale")
                .AddButton("恢复自动适配", reset, "reset")
                .WithTooltip("仅这张图恢复默认140%并自动下移，其他立绘不变。")
                .AddButton("原图大小", originalSize, "original")
                .WithTooltip("仅这张图使用100%，自动接到柜台后方并记住选择。");
            window = builder.Show();
            if (window.frame != null && window.frame.closeButton != null)
                window.frame.closeButton.gameObject.SetActive(false);
            scaleLabel = window.Get("scale");
            // Machinery style reserves 40px for its header and 16px padding on
            // each side. Fixed multiline height prevents the help from crowding
            // the scale and button when Chinese glyph metrics change by locale.
            window.Get("help").SetPreferredSize(PanelWidth - 32f, 78f);
            scaleLabel.SetPreferredSize(PanelWidth - 32f, 26f);
            window.Get("reset").SetPreferredSize(PanelWidth - 32f, 36f);
            window.Get("original").SetPreferredSize(PanelWidth - 32f, 36f);
            Position();
            return true;
        }

        public void Position()
        {
            if (!IsAlive) return;
            RectTransform rect = window.Rect;
            var parent = rect.parent as RectTransform;
            if (parent == null) return;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            Vector2 lowerLeft, upperRight;
            var canvas = parent.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,
                new Vector2(LetterboxManager.GameAreaX, LetterboxManager.GameAreaY), cam, out lowerLeft)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,
                new Vector2(LetterboxManager.GameAreaX + LetterboxManager.GameAreaWidth,
                    LetterboxManager.GameAreaY + LetterboxManager.GameAreaHeight), cam, out upperRight))
                return;
            float left = Mathf.Max(parent.rect.xMin, Mathf.Min(lowerLeft.x, upperRight.x));
            float right = Mathf.Min(parent.rect.xMax, Mathf.Max(lowerLeft.x, upperRight.x));
            float bottom = Mathf.Max(parent.rect.yMin, Mathf.Min(lowerLeft.y, upperRight.y));
            float top = Mathf.Min(parent.rect.yMax, Mathf.Max(lowerLeft.y, upperRight.y));
            float width = right - left;
            float height = top - bottom;
            if (width <= EdgeMargin * 2f || height <= EdgeMargin * 2f) return;

            // Keep the panel at the side, away from the lower portrait/counter
            // join. Shrink the whole native UI only for unusually small views,
            // so text and controls retain their proportions instead of clipping.
            float scale = Mathf.Min(1f, (width - EdgeMargin * 2f) / PanelWidth,
                (height - EdgeMargin * 2f) / PanelHeight);
            rect.localScale = new Vector3(scale, scale, 1f);
            rect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            float insetTop = Mathf.Clamp(height * .1f, EdgeMargin,
                Mathf.Max(EdgeMargin, height - PanelHeight * scale - EdgeMargin));
            rect.anchoredPosition = new Vector2(left + EdgeMargin - parent.rect.xMin,
                top - insetTop - parent.rect.yMax);
        }

        public void SetScale(float scale)
        {
            if (IsAlive) scaleLabel.SetText("当前：" + Mathf.RoundToInt(scale * 100f) + "%");
        }

        public bool Contains(Vector2 screenPoint)
        {
            if (!IsAlive || !window.IsVisible) return false;
            var canvas = window.Rect.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(window.Rect, screenPoint, cam);
        }

        public void SetVisible(bool visible)
        {
            if (!IsAlive || window.IsVisible == visible) return;
            if (visible) window.Show(); else window.Hide();
        }

        public void Dispose()
        {
            if (IsAlive) window.Close();
            window = null;
            scaleLabel = null;
        }
    }
}
