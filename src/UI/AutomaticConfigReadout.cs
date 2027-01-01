using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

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
            Bind(__result, "counter_height", "矮柜台高度", false, refreshers, step: 2.5f);
            Bind(__result, "outline_opacity", "虚线强度", false, refreshers);
            Bind(__result, "overlay_opacity", "强度", false, refreshers, note: () => Core.ShowOverlay ? "" : "（ShortCounter样式下隐藏）");
            Bind(__result, "overlay_softness", "边缘柔和度", false, refreshers, " px");
            Bind(__result, "overlay_red", "自定义红", false, refreshers, "");
            Bind(__result, "overlay_green", "自定义绿", false, refreshers, "");
            Bind(__result, "overlay_blue", "自定义蓝", false, refreshers, "");
            Action refreshAll = () =>
            {
                foreach (Action refresh in refreshers) refresh();
            };
            // The official actions were registered first. Both write slider values
            // without notification, so refresh after those actions have completed.
            __result.Get("reset")?.OnClick(refreshAll);
            __result.Get("apply")?.OnClick(refreshAll);
            AddResetAllButton(__result);
            refreshAll();
        }

        private static void AddResetAllButton(CustomUIWindow window)
        {
            CustomUIManager manager = CustomUIManager.Instance;
            if (manager == null) return;

            const string statusId = "reset_all_portraits_status";
            bool confirming = false;
            CustomUIElement status = null;
            Action reset = () =>
            {
                if (!window.IsAlive || status == null || !status.IsAlive) return;
                if (!confirming)
                {
                    confirming = true;
                    status.SetText("将清除所有存档共用的立绘调整。再点一次确认，关闭窗口取消。");
                    return;
                }
                confirming = false;
                bool saved = Core.Runtime != null
                    ? Core.Runtime.ResetAllPortraitAdjustments()
                    : ProfilePersistence.ResetAllOnDisk(message => Debug.LogWarning("[" + Core.Id + "] " + message));
                status.SetText(saved ? "所有立绘已恢复自动适配。" : "立绘调整未能保存。请查看日志后重试。");
            };

            var builder = new CustomUIBuilder(manager, window);
            builder.AddSeparator()
                .AddButton("重置所有调整过的立绘至自动", reset, "reset_all_portraits")
                .AddLabel("", statusId);
            status = window.Get(statusId);
        }

        private static void Bind(CustomUIWindow window, string key, string caption, bool signed,
            List<Action> refreshers, string unit = "%", float step = 0f, Func<string> note = null)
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
                // Snap to the nearest step, so neat values are easy to hit with the mouse.
                if (step > 0f) slider.SetFloat((float)Math.Round(slider.GetFloat() / step) * step);
                string value = slider.GetFloat().ToString(signed ? "+0;-0;0" : "0.#", CultureInfo.InvariantCulture);
                label.SetText(caption + "：" + value + unit + (note == null ? "" : note()) + tooltip);
            };
            // Read the pending widget value; committing the configuration remains
            // the responsibility of the official Apply button.
            slider.OnSlider(_ => refresh());
            refreshers.Add(refresh);
        }
    }
}
