using System;
using GlassCounterPortrait;

internal static class ConfigReadoutTests
{
    private static int assertions;
    private const string Scale = "auto_scale_percent";
    private const string X = "auto_offset_x_percent";
    private const string Y = "auto_offset_y_percent";
    private const string InfoLink = "<link=\"modcfg:glass_counter_portrait:auto_scale_percent\"><sprite name=\"info\" tint=1></link>";

    private static void Main()
    {
        OtherModsAndInvalidWindowsAreUntouched();
        InitialAndDraggedValuesRetainTooltip();
        ResetAndApplyReadTheWidgetAfterOfficialActions();
        ReopeningBindsTheNewWindowOnlyOnce();
        DeadWindowsAndWidgetsDoNotReceiveUpdates();
        MissingWidgetsDoNotPreventOtherReadouts();
        ResetAllButtonUsesTheRuntimeAndReportsPersistence(); HeightSnaps();
        Console.WriteLine("PASS: " + assertions + " official configuration readout assertions (actual AutomaticConfigReadout.cs).");
    }

    private static void HeightSnaps()
    {
        var w = Window(); var h = w.Elements["counter_height"] = new CustomUIElement { Value = 25.2f };
        w.Elements["label_counter_height"] = new CustomUIElement { Text = "Short counter height" };
        AutomaticConfigReadout.Postfix(OurMod(), w);
        Check(h.Value == 25f && Label(w, "counter_height") == "Short counter height: 25%", "saved 25.2 opens as 25");
        foreach (var p in new[] { (25.8f, 25f), (12.1f, 12.5f), (49f, 50f), (5f, 5f), (100f, 100f), (5.9f, 5f) })
        { h.SetFloat(p.Item1, true); Check(h.Value == p.Item2, p.Item1 + " snaps, got " + h.Value); }
        var o = Window(); var st = o.Elements["overlay_opacity"] = new CustomUIElement { Value = 2f }; o.Elements["label_overlay_opacity"] = new CustomUIElement { Text = "Strength" };
        var ln = o.Elements["outline_opacity"] = new CustomUIElement { Value = 100f }; o.Elements["label_outline_opacity"] = new CustomUIElement { Text = "x" };
        Core.ShowOverlay = false; AutomaticConfigReadout.Postfix(OurMod(), o);
        Check(Label(o, "overlay_opacity") == "Strength: 2% (hidden by ShortCounter style)", "hidden strip is explained");
        Core.ShowOverlay = true; st.SetFloat(30, true); ln.SetFloat(40, true);
        Check(Label(o, "overlay_opacity") == "Strength: 30%" && Label(o, "outline_opacity") == "Dotted line strength: 40%", "strength labels");
        w.Get(Scale).SetFloat(137, true); Check(w.Get(Scale).Value == 137, "other sliders do not snap");
    }

    private static LoadedMod OurMod()
    {
        return new LoadedMod { Manifest = new ModManifest { ID = Core.Id } };
    }

    private static CustomUIWindow Window(float scale = 140, float x = 0, float y = 0)
    {
        var window = new CustomUIWindow();
        window.Elements[Scale] = new CustomUIElement { Value = scale };
        window.Elements[X] = new CustomUIElement { Value = x };
        window.Elements[Y] = new CustomUIElement { Value = y };
        window.Elements["label_" + Scale] = new CustomUIElement { Text = "Automatic zoom (%) " + InfoLink };
        window.Elements["label_" + X] = new CustomUIElement { Text = "Horizontal shift (%)" };
        window.Elements["label_" + Y] = new CustomUIElement { Text = "Vertical shift (%)" };
        window.Elements["force_compatibility"] = new CustomUIElement { Text = "unrelated widget" };
        window.Elements["reset"] = new CustomUIElement();
        window.Elements["apply"] = new CustomUIElement();
        // Match official Open: button handlers exist before our Postfix, and
        // ResetWidgets writes through SetFloat with notification disabled.
        window.Get("reset").OnClick(() =>
        {
            window.Get(Scale)?.SetFloat(140);
            window.Get(X)?.SetFloat(0);
            window.Get(Y)?.SetFloat(0);
        });
        return window;
    }

    private static string Label(CustomUIWindow window, string key)
    {
        return window.Get("label_" + key).Text;
    }

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void OtherModsAndInvalidWindowsAreUntouched()
    {
        CustomUIWindow other = Window();
        string original = Label(other, Scale);
        AutomaticConfigReadout.Postfix(new LoadedMod { Manifest = new ModManifest { ID = "other_mod" } }, other);
        AutomaticConfigReadout.Postfix(null, other);
        AutomaticConfigReadout.Postfix(new LoadedMod(), other);
        AutomaticConfigReadout.Postfix(OurMod(), null);
        Check(Label(other, Scale) == original, "Other mods and invalid mod arguments must not change labels.");
        Check(other.Get(Scale).SliderBindings == 0 && other.Get(X).SliderBindings == 0
            && other.Get(Y).SliderBindings == 0, "Other mods must receive no slider listeners.");
        Check(other.Get("reset").ClickBindings == 1 && other.Get("apply").ClickBindings == 0,
            "Other mods must receive no additional button listeners.");
        other.IsAlive = false;
        AutomaticConfigReadout.Postfix(OurMod(), other);
        Check(other.Get(Scale).SliderBindings == 0, "Already-closed windows must not be bound.");
    }

    private static void InitialAndDraggedValuesRetainTooltip()
    {
        CustomUIWindow window = Window(125, 5, -3);
        int applyCalls = 0;
        window.Get("apply").OnClick(() => applyCalls++);
        AutomaticConfigReadout.Postfix(OurMod(), window);
        Check(Label(window, Scale) == "Automatic zoom: 125% " + InfoLink, "Opening must show the stored scale and retain the exact tooltip link.");
        Check(Label(window, X) == "Horizontal shift: +5%", "Positive X correction must show its sign and unit.");
        Check(Label(window, Y) == "Vertical shift: -3%", "Negative Y correction must show its sign and unit.");
        Check(window.Get("force_compatibility").Text == "unrelated widget"
            && window.Get("force_compatibility").TextWrites == 0, "Unrelated controls in our own config must be unchanged.");
        window.Get(Scale).SetFloat(150, true);
        window.Get(X).SetFloat(-8, true);
        window.Get(Y).SetFloat(0, true);
        Check(Label(window, Scale) == "Automatic zoom: 150% " + InfoLink, "Dragging must refresh the current scale without appending repeated values.");
        Check(Label(window, X) == "Horizontal shift: -8%", "Dragging must refresh negative X correction.");
        Check(Label(window, Y) == "Vertical shift: 0%", "Zero correction must not show a redundant positive sign.");
        Check(applyCalls == 0, "Reading or dragging values must not apply configuration.");
        Check(window.Get(Scale).Value == 150 && window.Get(X).Value == -8 && window.Get(Y).Value == 0,
            "Readout updates must not modify pending widget values.");
    }

    private static void ResetAndApplyReadTheWidgetAfterOfficialActions()
    {
        CustomUIWindow window = Window(125, 5, -3);
        int applyCalls = 0;
        window.Get("apply").OnClick(() =>
        {
            applyCalls++;
            // Simulate official validation restoring/clamping a pending value
            // without dispatching slider.onValueChanged.
            window.Get(Scale).SetFloat(400);
            window.Get(X).SetFloat(100);
            window.Get(Y).SetFloat(-100);
        });
        AutomaticConfigReadout.Postfix(OurMod(), window);
        window.Get("reset").Click();
        Check(Label(window, Scale) == "Automatic zoom: 140% " + InfoLink, "Reset must refresh scale after the official silent write.");
        Check(Label(window, X) == "Horizontal shift: 0%" && Label(window, Y) == "Vertical shift: 0%",
            "Reset must refresh both correction labels after silent writes.");
        Check(applyCalls == 0, "Resetting displayed widgets must not automatically commit configuration.");
        window.Get("apply").Click();
        Check(applyCalls == 1, "The original Apply handler must run once.");
        Check(Label(window, Scale) == "Automatic zoom: 400% " + InfoLink, "Apply must display the corrected scale value.");
        Check(Label(window, X) == "Horizontal shift: +100%" && Label(window, Y) == "Vertical shift: -100%",
            "Apply must display corrected signed offsets.");
    }

    private static void ReopeningBindsTheNewWindowOnlyOnce()
    {
        CustomUIWindow first = Window();
        AutomaticConfigReadout.Postfix(OurMod(), first);
        int writes = first.Get("label_" + Scale).TextWrites;
        AutomaticConfigReadout.Postfix(OurMod(), first);
        Check(first.Get(Scale).SliderBindings == 1 && first.Get(X).SliderBindings == 1
            && first.Get(Y).SliderBindings == 1, "Repeated binding must not add duplicate slider listeners.");
        Check(first.Get("reset").ClickBindings == 2 && first.Get("apply").ClickBindings == 1,
            "Repeated binding must not add duplicate refresh button listeners.");
        Check(first.Get("label_" + Scale).TextWrites == writes, "Repeated binding must not rewrite the labels or capture modified templates.");
        first.Get(Scale).SetFloat(155, true);
        Check(first.Get("label_" + Scale).TextWrites == writes + 1, "A slider event must refresh exactly once.");
        first.IsAlive = false;
        CustomUIWindow reopened = Window(170, 10, -20);
        AutomaticConfigReadout.Postfix(OurMod(), reopened);
        Check(Label(reopened, Scale) == "Automatic zoom: 170% " + InfoLink, "A newly opened window must display its own current value.");
        Check(Label(reopened, X) == "Horizontal shift: +10%" && Label(reopened, Y) == "Vertical shift: -20%",
            "Reopening must bind both new correction widgets.");
        Check(reopened.Get(Scale).SliderBindings == 1, "A new window must receive its own listener.");
    }

    private static void DeadWindowsAndWidgetsDoNotReceiveUpdates()
    {
        CustomUIWindow window = Window();
        AutomaticConfigReadout.Postfix(OurMod(), window);
        int scaleWrites = window.Get("label_" + Scale).TextWrites;
        window.IsAlive = false;
        window.Get(Scale).SetFloat(200, true);
        window.Get("reset").Click();
        window.Get("apply").Click();
        Check(window.Get("label_" + Scale).TextWrites == scaleWrites, "Retained callbacks must not write into a closed window.");

        CustomUIWindow partial = Window();
        AutomaticConfigReadout.Postfix(OurMod(), partial);
        int xWrites = partial.Get("label_" + X).TextWrites;
        int yWrites = partial.Get("label_" + Y).TextWrites;
        partial.Get("label_" + X).IsAlive = false;
        partial.Get(Y).IsAlive = false;
        partial.Get(X).SetFloat(10, true);
        partial.Get(Y).SetFloat(10, true);
        Check(partial.Get("label_" + X).TextWrites == xWrites, "Destroyed labels must not receive updates.");
        Check(partial.Get("label_" + Y).TextWrites == yWrites, "Destroyed sliders must not be read for updates.");
    }

    private static void MissingWidgetsDoNotPreventOtherReadouts()
    {
        CustomUIWindow window = Window(135);
        window.Elements.Remove(X);
        window.Elements.Remove("label_" + Y);
        window.Elements.Remove("reset");
        window.Elements.Remove("apply");
        AutomaticConfigReadout.Postfix(OurMod(), window);
        Check(Label(window, Scale) == "Automatic zoom: 135% " + InfoLink, "Missing optional controls must not prevent available readouts from initializing.");
        window.Get(Scale).SetFloat(145, true);
        Check(Label(window, Scale) == "Automatic zoom: 145% " + InfoLink, "Available slider listeners must continue to work with missing controls.");
        Check(window.Get(Y).SliderBindings == 0, "A slider with no surviving label must not receive a listener.");
    }

    private static void ResetAllButtonUsesTheRuntimeAndReportsPersistence()
    {
        CustomUIManager.Instance = new CustomUIManager();
        CustomUIBuilder.AddedButtons = CustomUIBuilder.AddedLabels = CustomUIBuilder.AddedSeparators = 0;
        CustomUIWindow window = Window(125, 5, -3);
        var runtime = new PortraitRuntime();
        Core.Runtime = runtime;
        AutomaticConfigReadout.Postfix(OurMod(), window);
        Check(CustomUIBuilder.AddedButtons == 1 && CustomUIBuilder.AddedSeparators == 1
            && CustomUIBuilder.AddedLabels == 1, "The mod settings window receives one reset control and its status line.");
        Check(window.Get("reset_all_portraits").Text == "Reset all adjusted portraits to automatic",
            "The new button uses the requested label.");
        Check(window.Get(Scale).Value == 125 && window.Get(X).Value == 5 && window.Get(Y).Value == -3,
            "Adding the reset action does not alter the automatic placement settings.");
        window.Get("reset_all_portraits").Click();
        Check(runtime.ResetCalls == 0 && window.Get("reset_all_portraits_status").Text.Contains("Click again"),
            "a first click explains the scope without clearing any data");
        window.Get("reset_all_portraits").Click();
        Check(runtime.ResetCalls == 1 && ProfilePersistence.ResetCalls == 0,
            "The reset action delegates to the active runtime when it exists.");
        Check(window.Get("reset_all_portraits_status").Text == "All portraits are back to automatic.",
            "The button reports a successful reset.");
        runtime.ResetResult = false;
        window.Get("reset_all_portraits").Click();
        window.Get("reset_all_portraits").Click();
        Check(window.Get("reset_all_portraits_status").Text.Contains("could not be saved"),
            "A failed save is reported instead of claiming the reset was saved.");

        Core.Runtime = null;
        ProfilePersistence.ResetResult = true;
        window.Get("reset_all_portraits").Click();
        window.Get("reset_all_portraits").Click();
        Check(ProfilePersistence.ResetCalls == 1,
            "The settings button can reset persisted preferences when the runtime is unavailable.");
        Check(CustomUIBuilder.AddedButtons == 1,
            "The reset button is not duplicated by the configuration binding callback.");
        Core.Runtime = null;
        CustomUIManager.Instance = null;
    }
}
