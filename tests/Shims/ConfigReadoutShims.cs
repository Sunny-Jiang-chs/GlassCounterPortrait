using System;
using System.Collections.Generic;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string methodName) { }
    }
}

namespace GlassCounterPortrait
{
    internal static class Core
    {
        public const string Id = "glass_counter_portrait";
        public static PortraitRuntime Runtime; public static bool ShowOverlay = true;
    }

    internal sealed class PortraitRuntime
    {
        public bool ResetResult = true;
        public int ResetCalls;
        public bool ResetAllPortraitAdjustments() { ResetCalls++; return ResetResult; }
    }

    internal static class ProfilePersistence
    {
        public static int ResetCalls;
        public static bool ResetResult = true;
        public static bool ResetAllOnDisk(Action<string> warn) { ResetCalls++; return ResetResult; }
    }
}

public sealed class ModManifest { public string ID; }
public sealed class LoadedMod { public ModManifest Manifest; }
public static class ModConfigWindow
{
    public static CustomUIWindow Open(LoadedMod mod) { throw new NotSupportedException(); }
}

public sealed class CustomUIWindow
{
    public bool IsAlive = true;
    public readonly Dictionary<string, CustomUIElement> Elements = new Dictionary<string, CustomUIElement>();
    public CustomUIElement Get(string key)
    {
        CustomUIElement element;
        return Elements.TryGetValue(key, out element) ? element : null;
    }
}

public sealed class CustomUIManager
{
    public static CustomUIManager Instance;
}

public sealed class CustomUIBuilder
{
    private readonly CustomUIWindow window;
    public static int AddedButtons;
    public static int AddedSeparators;
    public static int AddedLabels;

    public CustomUIBuilder(CustomUIManager manager, CustomUIWindow target) { window = target; }
    public CustomUIBuilder AddSeparator(string id = null, int verticalPadding = 0)
    { AddedSeparators++; return this; }
    public CustomUIBuilder AddButton(string text, Action onClick, string id = null)
    {
        AddedButtons++;
        window.Elements[id] = new CustomUIElement { Text = text };
        window.Get(id).OnClick(onClick);
        return this;
    }
    public CustomUIBuilder AddLabel(string text, string id = null)
    { AddedLabels++; window.Elements[id] = new CustomUIElement { Text = text }; return this; }
}

namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(string message) { }
    }
}

public sealed class CustomUIElement
{
    public bool IsAlive = true;
    public string Text;
    public float Value;
    public int TextWrites;
    public int SliderBindings;
    public int ClickBindings;
    private event Action<float> sliderChanged;
    private event Action clicked;

    public string GetText() { return Text; }
    public CustomUIElement SetText(string value) { Text = value; TextWrites++; return this; }
    public float GetFloat() { return Value; }
    public CustomUIElement SetFloat(float value, bool notify = false)
    {
        Value = value;
        if (notify) sliderChanged?.Invoke(value);
        return this;
    }
    public CustomUIElement OnSlider(Action<float> callback)
    {
        SliderBindings++;
        sliderChanged += callback;
        return this;
    }
    public CustomUIElement OnClick(Action callback)
    {
        ClickBindings++;
        clicked += callback;
        return this;
    }
    public void Click() { clicked?.Invoke(); }
}
