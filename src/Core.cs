using HarmonyLib;
using UnityEngine;

namespace GlassCounterPortrait
{
    public sealed class Core : IMod
    {
        public const string Id = "glass_counter_portrait";
        internal static PortraitRuntime Runtime;
        private static ConfigEntry<bool> forceCompatibility;
        private static ConfigEntry<bool> performanceMode;
        private static ConfigEntry<int> automaticScalePercent;
        private static ConfigEntry<int> automaticOffsetXPercent;
        private static ConfigEntry<int> automaticOffsetYPercent;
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
