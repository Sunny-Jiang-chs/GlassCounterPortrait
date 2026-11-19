namespace GlassCounterPortrait
{
    /// <summary>Shared defaults for any portrait, independent of its pixels or the scene.</summary>
    internal static class PortraitAutoPlacement
    {
        public const float DefaultScale = 1.4f;
        // Matches the previous 140% placement of native 288x211 portraits:
        // 0.1359 world units / 2.11 canvas height, rounded to 6.5%.
        public const float DefaultOffsetY = -.065f;

        public static PortraitProfile Create(float scale, float offsetX = 0f, float offsetY = 0f)
        {
            return new PortraitProfile(scale, offsetX, DefaultOffsetY + offsetY);
        }
    }
}
