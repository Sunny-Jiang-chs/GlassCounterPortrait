using System;
using UnityEngine;

namespace GlassCounterPortrait
{
    internal sealed class PortraitToolbar : IDisposable
    {
        private const float PanelWidth = 296f;
        private const float SingleImageHeight = 288f;
        private const float ModControlsHeight = 388f;
        private const float EdgeMargin = 20f;
        private CustomUIWindow window;
        private CustomUIElement scaleLabel;
        private CustomUIElement modLabel;
        private CustomUIElement applyModButton;
        private float panelHeight;
        public bool IsAlive { get { return window != null && window.IsAlive; } }

        public bool Create(Action reset, Action originalSize, Action applyToMod)
        {
            if (CustomUIManager.Instance == null) return false;
            panelHeight = Core.ModAdjustmentsEnabled ? ModControlsHeight : SingleImageHeight;
            // Official machinery widgets use the game's pixel border and palette.
            var builder = CustomUIManager.Instance.CreateWindow(Core.Id + ".controls", "Adjust portrait",
                CustomUIManager.LAYER_OVERLAY, null, CustomUIManager.Style.Machinery)
                .SetSize(PanelWidth, panelHeight).SetDraggable(true)
                .AddLabel("Scroll: zoom\nLeft-drag: move\nRight-click: exit", "help")
                .AddLabel("Zoom: -", "scale")
                .AddLabel("From: checking...", "mod")
                .AddButton("Back to automatic", reset, "reset")
                .WithTooltip("Only this portrait goes back to the automatic zoom and position from the settings, replacing any earlier adjustment.")
                .AddButton("Original size", originalSize, "original")
                .WithTooltip("Only this portrait is shown at 100% in its original position, and the choice is remembered.")
                .AddButton("Apply to whole mod", applyToMod, "applyMod")
                .WithTooltip("Uses the current zoom and position for every portrait from this mod, including ones you haven't seen yet. Replaces earlier adjustments to that mod's portraits. Other mods are not affected.");
            window = builder.Show();
            if (window.frame != null && window.frame.closeButton != null)
                window.frame.closeButton.gameObject.SetActive(false);
            scaleLabel = window.Get("scale");
            modLabel = window.Get("mod");
            applyModButton = window.Get("applyMod");
            // Machinery style reserves 40px for its header and 16px padding on
            // each side. Fixed multiline height prevents the help from crowding
            // the scale and button when Chinese glyph metrics change by locale.
            window.Get("help").SetPreferredSize(PanelWidth - 32f, 78f);
            scaleLabel.SetPreferredSize(PanelWidth - 32f, 26f);
            modLabel.SetPreferredSize(PanelWidth - 32f, 48f);
            window.Get("reset").SetPreferredSize(PanelWidth - 32f, 36f);
            window.Get("original").SetPreferredSize(PanelWidth - 32f, 36f);
            applyModButton.SetPreferredSize(PanelWidth - 32f, 36f);
            modLabel.root.gameObject.SetActive(Core.ModAdjustmentsEnabled);
            applyModButton.root.gameObject.SetActive(Core.ModAdjustmentsEnabled);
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
                (height - EdgeMargin * 2f) / panelHeight);
            rect.localScale = new Vector3(scale, scale, 1f);
            rect.sizeDelta = new Vector2(PanelWidth, panelHeight);
            float insetTop = Mathf.Clamp(height * .1f, EdgeMargin,
                Mathf.Max(EdgeMargin, height - panelHeight * scale - EdgeMargin));
            rect.anchoredPosition = new Vector2(left + EdgeMargin - parent.rect.xMin,
                top - insetTop - parent.rect.yMax);
        }

        public void SetScale(float scale)
        {
            if (IsAlive) scaleLabel.SetText("Zoom: " + Mathf.RoundToInt(scale * 100f) + "%");
        }

        public void SetModControlsVisible(bool visible)
        {
            if (!IsAlive) return;
            modLabel.root.gameObject.SetActive(visible);
            applyModButton.root.gameObject.SetActive(visible);
            float height = visible ? ModControlsHeight : SingleImageHeight;
            if (panelHeight == height) return;
            panelHeight = height;
            Position();
        }

        public void SetModState(string modName, bool pending = false)
        {
            if (!IsAlive) return;
            applyModButton.SetInteractable(!pending && !string.IsNullOrEmpty(modName));
            modLabel.SetText(pending ? "From: checking...\nYou can still adjust it" :
                string.IsNullOrEmpty(modName) ? "From: unknown mod\nYou can still adjust it" :
                "From: " + ShortName(modName) + "\nReplaces older tweaks");
        }

        public void ShowModApplied(string modName)
        {
            if (IsAlive) modLabel.SetText("Applied: " + ShortName(modName) + "\nAll portraits updated");
        }

        public void ShowModUnavailable()
        {
            if (IsAlive) modLabel.SetText("Not identified yet\nNothing changed");
        }

        private static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Unknown";
            name = name.Replace('<', '(').Replace('>', ')').Replace('\n', ' ').Replace('\r', ' ');
            return name.Length > 14 ? name.Substring(0, 14) + "…" : name;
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
            modLabel = null;
            applyModButton = null;
        }
    }
}
