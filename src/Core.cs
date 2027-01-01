using HarmonyLib;
using UnityEngine;

namespace GlassCounterPortrait
{
    public enum OverlayColour { Pale, Teal, Amber, Custom }

    public enum CounterStyle { Both, ShortCounter, SoftOverlay }

    public sealed class Core : IMod
    {
        public const string Id = "glass_counter_portrait";
        internal static PortraitRuntime Runtime;
        private static ConfigEntry<bool> forceCompatibility;
        private static ConfigEntry<bool> performanceMode;
        private static ConfigEntry<int> automaticScalePercent;
        private static ConfigEntry<int> automaticOffsetXPercent;
        private static ConfigEntry<int> automaticOffsetYPercent;
        private static ConfigEntry<CounterStyle> counterStyle;
        private static ConfigEntry<float> counterHeight;
        private static ConfigEntry<bool> itemOutline;
        private static ConfigEntry<int> outlineOpacity;
        internal static float OutlineStrength { get { return outlineOpacity == null ? 1f : outlineOpacity.Value / 100f; } }
        internal static bool ShowItemOutline { get { return itemOutline == null || itemOutline.Value; } }
        internal static bool ShowOverlay { get { return counterStyle == null || counterStyle.Value != CounterStyle.ShortCounter; } }
        internal static float ShortCounterHeight { get { return counterStyle == null || counterStyle.Value == CounterStyle.SoftOverlay ? 0f : counterHeight.Value / 100f; } }
        private static ConfigEntry<OverlayColour> overlayColour;
        private static ConfigEntry<int> overlayOpacity, overlaySoftness, overlayRed, overlayGreen, overlayBlue;
        internal static float OverlaySoftness { get { return overlaySoftness == null ? 12f : overlaySoftness.Value; } }
        internal static Color32 OverlayTint
        {
            get
            {
                if (overlayColour == null) return new Color32(225, 225, 240, 75);
                byte alpha = (byte)(overlayOpacity.Value * 255 / 100);
                switch (overlayColour.Value)
                {
                    case OverlayColour.Teal: return new Color32(110, 200, 190, alpha);
                    case OverlayColour.Amber: return new Color32(240, 190, 110, alpha);
                    case OverlayColour.Custom: return new Color32((byte)overlayRed.Value, (byte)overlayGreen.Value, (byte)overlayBlue.Value, alpha);
                    default: return new Color32(225, 225, 240, alpha);
                }
            }
        }
        internal static bool ForceCompatibility { get { return forceCompatibility != null && forceCompatibility.Value; } }
        internal static bool ModAdjustmentsEnabled { get { return performanceMode == null || !performanceMode.Value; } }
        internal static float AutomaticScale { get { return automaticScalePercent == null ? 1.4f : Mathf.Clamp(automaticScalePercent.Value, 35, 400) / 100f; } }
        internal static float AutomaticOffsetX { get { return automaticOffsetXPercent == null ? 0f : Mathf.Clamp(automaticOffsetXPercent.Value, -100, 100) / 100f; } }
        internal static float AutomaticOffsetY { get { return automaticOffsetYPercent == null ? 0f : Mathf.Clamp(automaticOffsetYPercent.Value, -100, 100) / 100f; } }
        private ModLog log;

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            ModConfig config = ModHelper.GetConfig(manifest.ID);
            counterStyle = config.DefineEnum("counter_style", CounterStyle.Both, "柜台样式", () => "样式",
                () => "ShortCounter：压低的原版柜台。SoftOverlay：柔和色带。Both：矮柜台加色带。");
            counterHeight = config.Define("counter_height", 25f, "柜台样式", () => "矮柜台高度", 5f, 100f,
                () => "相对原版柜台的高度。50为一半，25为四分之一。SoftOverlay样式不使用此项。");
            itemOutline = config.Define("item_outline", true, "柜台样式", () => "虚线框",
                () => "鼠标靠近时，在物品区域周围显示移动的虚线。使用柔和色带的颜色。");
            outlineOpacity = config.Define("outline_opacity", 100, "柜台样式", () => "虚线强度", 0, 100,
                () => "虚线的明显程度。0为隐藏，100为不透明。");
            const string overlay = "柔和色带";
            overlayColour = config.DefineEnum("overlay_colour", OverlayColour.Pale, overlay, () => "颜色",
                () => "选择预设颜色，或选Custom使用下方的红、绿、蓝滑块。");
            overlayOpacity = config.Define("overlay_opacity", 30, overlay, () => "强度", 0, 100,
                () => "色带的明显程度。0为隐藏，100为不透明。仅在样式为Both或SoftOverlay时显示。");
            overlaySoftness = config.Define("overlay_softness", 12, overlay, () => "边缘柔和度", 0, 23,
                () => "边缘渐变的宽度，单位为游戏像素。0为清晰边缘。");
            overlayRed = config.Define("overlay_red", 225, overlay, () => "自定义红", 0, 255, () => "仅在颜色为Custom时使用。");
            overlayGreen = config.Define("overlay_green", 225, overlay, () => "自定义绿", 0, 255, () => "仅在颜色为Custom时使用。");
            overlayBlue = config.Define("overlay_blue", 240, overlay, () => "自定义蓝", 0, 255, () => "仅在颜色为Custom时使用。");
            automaticScalePercent = config.Define("auto_scale_percent", 140, "自动适配",
                () => "自动适配倍率（%）", 35, 400,
                () => "未单独调整或明确恢复自动适配的立绘使用此倍率。默认140%，可改为125%等；应用后立即生效。", false);
            automaticOffsetXPercent = config.Define("auto_offset_x_percent", 0, "自动适配",
                () => "水平位置修正（%）", -100, 100,
                () => "按原图画布宽度左右移动。正值向右，负值向左，默认0。单图与整包手动设置不受影响。", false);
            automaticOffsetYPercent = config.Define("auto_offset_y_percent", 0, "自动适配",
                () => "垂直位置修正（%）", -100, 100,
                () => "默认下移原图高度的6.5%，此项追加上下修正，按原图画布高度计算。正值向上，负值向下，默认0；特殊构图可在这里调整。", false);
            forceCompatibility = config.Define("force_compatibility", false, "兼容性",
                () => "强制兼容（玻璃柜台置顶）",
                () => "柜台被装修遮挡时开启。玻璃、后方地板和立绘会覆盖店铺装饰，随卷帘门开合淡入淡出；可能与装修风格不一致。应用后立即生效。", false);
            performanceMode = config.Define("performance_mode", false, "性能",
                () => "性能模式",
                () => "开启后跳过立绘来源识别，暂停按模组调整。关闭后恢复已保存的整包设置。全局和单图调整仍可用，有单图记录时仍需识别图片。", false);
        }

        public void OnEnable()
        {
            if (Runtime != null) return;
            var host = new GameObject(Id + ".runtime");
            Object.DontDestroyOnLoad(host);
            Runtime = host.AddComponent<PortraitRuntime>();
            Runtime.Initialize(log);
            host.AddComponent<ItemAreaOutline>(); // removed together with host in OnDisable
            log.Log("玻璃柜台与立绘调整已启用。进入原版顾客视窗后可滚轮缩放、左键拖动。");
        }

        public void OnDisable()
        {
            if (Runtime == null) return;
            Runtime.Shutdown();
            Object.Destroy(Runtime.gameObject);
            Runtime = null;
        }
    }

    // No official hook exposes the existing observer's left-click branch.
    // Scope the override to that mode; the controller keeps the native exit path.
    [HarmonyPatch(typeof(StoreMagnifyingWindow), "Update")]
    internal static class ObserverInputPatch
    {
        private static bool Prefix()
        {
            return Core.Runtime == null || !Core.Runtime.OwnsObserverInput;
        }
    }

    // The native observer writes its pose each Update. Suspend only that write
    // while a registered extension owns the current observer framing; ordinary
    // play and the base mod continue to use the unmodified native camera path.
    [HarmonyPatch(typeof(StoreUIManager), "UpdateMagnifyCamera")]
    internal static class ObserverFramingPatch
    {
        private static bool Prefix(StoreUIManager __instance)
        {
            return Core.Runtime == null || !Core.Runtime.OwnsObserverFraming(__instance);
        }
    }
}
