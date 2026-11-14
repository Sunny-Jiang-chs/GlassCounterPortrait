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
    internal static class Core { public const string Id = "glass_counter_portrait"; }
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
