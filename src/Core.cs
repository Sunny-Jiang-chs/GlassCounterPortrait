using HarmonyLib;
using UnityEngine;

namespace GlassCounterPortrait
{
    public sealed class Core : IMod
    {
        public const string Id = "glass_counter_portrait";
        internal static PortraitRuntime Runtime;
        private ModLog log;

        public void Init(ModManifest manifest) { log = new ModLog(manifest); }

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
}
