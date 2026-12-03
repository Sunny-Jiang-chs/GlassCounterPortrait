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
            var builder = CustomUIManager.Instance.CreateWindow(Core.Id + ".controls", "立绘调整",
                CustomUIManager.LAYER_OVERLAY, null, CustomUIManager.Style.Machinery)
                .SetSize(PanelWidth, panelHeight).SetDraggable(true)
                .AddLabel("滚轮：缩放\n左键拖动：移动\n右键：退出", "help")
                .AddLabel("当前：—", "scale")
                .AddLabel("立绘来源：识别中", "mod")
                .AddButton("恢复自动适配", reset, "reset")
                .WithTooltip("仅这张图恢复设置中的自动适配倍率和位置，覆盖之前的单图或整包调整。")
                .AddButton("原图大小", originalSize, "original")
                .WithTooltip("仅这张图使用100%，自动接到柜台后方并记住选择。")
                .AddButton("应用于此模组全部立绘", applyToMod, "applyMod")
                .WithTooltip("将当前倍率和位置应用到这个立绘包的全部图片，覆盖该包以前的单独调整；之后出现的图片也沿用。其他模组不受影响。");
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
            if (IsAlive) scaleLabel.SetText("当前：" + Mathf.RoundToInt(scale * 100f) + "%");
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
            modLabel.SetText(pending ? "立绘来源：识别中\n仍可单独调整当前图片" :
                string.IsNullOrEmpty(modName) ? "无法确认立绘来源\n仍可单独调整当前图片" :
                "立绘来源：" + ShortName(modName) + "\n整包应用会覆盖该包旧调整");
        }

        public void ShowModApplied(string modName)
        {
            if (IsAlive) modLabel.SetText("已应用：" + ShortName(modName) + "\n全部立绘使用当前倍率和位置");
        }

        public void ShowModUnavailable()
        {
            if (IsAlive) modLabel.SetText("来源或自动适配尚未确定\n整包未更改，请确认后重试");
        }

        private static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "未知";
            name = name.Replace('<', '〈').Replace('>', '〉').Replace('\n', ' ').Replace('\r', ' ');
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
