using System;
using GlassCounterPortrait;

// This suite deliberately has no Unity or scene shims: automatic defaults only
// depend on the user's numerical settings. RuntimeTests cover applying them to
// actual displayed canvas sizes and preserving manual/batch preferences.
internal static class AutoPlacementTests
{
    private static int assertions;

    private static void Near(float actual, float expected, string message)
    {
        assertions++;
        if (Math.Abs(actual-expected) > .00001f)
            throw new Exception("FAIL: " + message + " (got " + actual + ", expected " + expected + ")");
    }

    private static void Pose(PortraitProfile profile, float scale, float x, float y, string label)
    {
        Near(profile.Scale, scale, label + " scale");
        Near(profile.OffsetX, x, label + " horizontal offset");
        Near(profile.OffsetY, y, label + " vertical offset");
    }

    public static int Main()
    {
        try
        {
            Pose(PortraitAutoPlacement.Create(PortraitAutoPlacement.DefaultScale),
                1.4f, 0f, -.065f, "default 140 percent with a fixed 6.5 percent downward offset");
            Pose(PortraitAutoPlacement.Create(1.25f, .1f, -.15f),
                1.25f, .1f, -.215f, "configured scale and downward correction");
            Pose(PortraitAutoPlacement.Create(1.6f, -.05f, .1f),
                1.6f, -.05f, .035f, "upward correction can exceed the baseline without a hidden safety clamp");
            Pose(PortraitAutoPlacement.Create(.35f, -1f, -1f),
                .35f, -1f, -1.065f, "minimum settings remain usable without layout checks");
            Pose(PortraitAutoPlacement.Create(4f, 1f, 1f),
                4f, 1f, .935f, "maximum settings remain usable without layout checks");
            Pose(PortraitProfile.Default, 1f, 0f, 0f,
                "automatic defaults leave the explicit original-size profile unchanged");
            Console.WriteLine("PASS: " + assertions + " automatic default assertions.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
