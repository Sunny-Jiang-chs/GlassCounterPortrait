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
            counterStyle = config.DefineEnum("counter_style", CounterStyle.Both, "Counter style", () => "Style",
                () => "ShortCounter: the game's own counter, squashed. SoftOverlay: the colour strip. Both: the strip over the short counter.");
            counterHeight = config.Define("counter_height", 25f, "Counter style", () => "Short counter height", 5f, 100f,
                () => "Compared with the original counter. 50 is half height, 25 is a quarter. Not used by SoftOverlay.");
            itemOutline = config.Define("item_outline", true, "Counter style", () => "Dotted outline",
                () => "Shows a moving dotted line around the item area while the mouse is near it. Uses the soft overlay colour.");
            outlineOpacity = config.Define("outline_opacity", 100, "Counter style", () => "Dotted line strength", 0, 100,
                () => "How visible the dotted line is. 0 hides it, 100 is solid.");
            const string overlay = "Soft overlay";
            overlayColour = config.DefineEnum("overlay_colour", OverlayColour.Pale, overlay, () => "Colour",
                () => "Pick a ready-made colour, or Custom to use the red, green and blue sliders below.");
            overlayOpacity = config.Define("overlay_opacity", 30, overlay, () => "Strength", 0, 100,
                () => "How visible the colour strip is. 0 hides it, 100 is solid. The strip only shows when Style is Both or SoftOverlay.");
            overlaySoftness = config.Define("overlay_softness", 12, overlay, () => "Edge softness", 0, 23,
                () => "How wide the faded edge is, in game pixels. 0 gives a crisp edge.");
            overlayRed = config.Define("overlay_red", 225, overlay, () => "Custom red", 0, 255, () => "Only used when Colour is Custom.");
            overlayGreen = config.Define("overlay_green", 225, overlay, () => "Custom green", 0, 255, () => "Only used when Colour is Custom.");
            overlayBlue = config.Define("overlay_blue", 240, overlay, () => "Custom blue", 0, 255, () => "Only used when Colour is Custom.");
            automaticScalePercent = config.Define("auto_scale_percent", 140, "Automatic fit",
                () => "Automatic zoom (%)", 35, 400,
                () => "Zoom for portraits you haven't adjusted yourself, or have set back to automatic. Default 140%. Takes effect when you press Apply.", false);
            automaticOffsetXPercent = config.Define("auto_offset_x_percent", 0, "Automatic fit",
                () => "Horizontal shift (%)", -100, 100,
                () => "Moves automatic portraits sideways, as a share of the picture's width. Positive is right, negative is left. Default 0. Portraits and mods you adjusted by hand are not affected.", false);
            automaticOffsetYPercent = config.Define("auto_offset_y_percent", 0, "Automatic fit",
                () => "Vertical shift (%)", -100, 100,
                () => "Portraits already sit 6.5% of their height lower than normal. This adds to that: positive is up, negative is down. Default 0.", false);
            forceCompatibility = config.Define("force_compatibility", false, "Compatibility",
                () => "Force on top",
                () => "Turn on if a shop reskin covers the counter. The counter, the floor behind it and the portrait are drawn over shop decorations, and fade with the shutter. May not match the reskin's style. Takes effect when you press Apply.", false);
            performanceMode = config.Define("performance_mode", false, "Performance",
                () => "Performance mode",
                () => "Skips checking which mod a portrait comes from and pauses per-mod adjustments. Turning it off brings saved per-mod adjustments back. Global and single-portrait adjustments still work, though saved single-portrait ones still need each picture to be identified.", false);
        }

        public void OnEnable()
        {
            if (Runtime != null) return;
            var host = new GameObject(Id + ".runtime");
            Object.DontDestroyOnLoad(host);
            Runtime = host.AddComponent<PortraitRuntime>();
            Runtime.Initialize(log);
            host.AddComponent<ItemAreaOutline>(); // removed together with host in OnDisable
            log.Log("Glass counter and portrait adjustment enabled. In the customer window, scroll to zoom and left-drag to move.");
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
