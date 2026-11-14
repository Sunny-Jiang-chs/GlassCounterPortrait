using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace GlassCounterPortrait
{
    [HarmonyPatch(typeof(ModConfigWindow), nameof(ModConfigWindow.Open))]
    internal static class AutomaticConfigReadout
    {
        private static readonly ConditionalWeakTable<CustomUIWindow, object> boundWindows
            = new ConditionalWeakTable<CustomUIWindow, object>();

        internal static void Postfix(LoadedMod mod, CustomUIWindow __result)
        {
            if (mod == null || mod.Manifest == null || mod.Manifest.ID != Core.Id
                || __result == null || !__result.IsAlive) return;
            object marker;
            if (boundWindows.TryGetValue(__result, out marker)) return;
            boundWindows.Add(__result, new object());

            var refreshers = new List<Action>();
            Bind(__result, "auto_scale_percent", "自动适配倍率", false, refreshers);
            Bind(__result, "auto_offset_x_percent", "水平位置修正", true, refreshers);
            Bind(__result, "auto_offset_y_percent", "垂直位置修正", true, refreshers);
            Action refreshAll = () =>
            {
                foreach (Action refresh in refreshers) refresh();
            };
            // The official actions were registered first. Both write slider values
            // without notification, so refresh after those actions have completed.
            __result.Get("reset")?.OnClick(refreshAll);
            __result.Get("apply")?.OnClick(refreshAll);
            refreshAll();
        }

        private static void Bind(CustomUIWindow window, string key, string caption, bool signed,
            List<Action> refreshers)
        {
            CustomUIElement slider = window.Get(key);
            CustomUIElement label = window.Get("label_" + key);
            if (slider == null || !slider.IsAlive || label == null || !label.IsAlive) return;
            string originalLabel = label.GetText() ?? "";
            int linkStart = originalLabel.IndexOf("<link", StringComparison.Ordinal);
            string tooltip = linkStart < 0 ? "" : " " + originalLabel.Substring(linkStart);
            Action refresh = () =>
            {
                if (!window.IsAlive || !slider.IsAlive || !label.IsAlive) return;
                string value = slider.GetFloat().ToString(signed ? "+0;-0;0" : "0", CultureInfo.InvariantCulture);
                label.SetText(caption + "：" + value + "%" + tooltip);
            };
            // Read the pending widget value; committing the configuration remains
            // the responsibility of the official Apply button.
            slider.OnSlider(_ => refresh());
            refreshers.Add(refresh);
        }
    }
}
