using System;

namespace GlassCounterPortrait
{
    /// <summary>Presentation values relative to the game's unmodified portrait transform.</summary>
    public sealed class PortraitProfile
    {
        public const float MinScale = 0.35f;
        public const float MaxScale = 4f;

        public static readonly PortraitProfile Default = new PortraitProfile(1f, 0f, 0f);

        public float Scale { get; private set; }
        public float OffsetX { get; private set; }
        public float OffsetY { get; private set; }

        public bool IsDefault
        {
            get { return Scale == 1f && OffsetX == 0f && OffsetY == 0f; }
        }

        public PortraitProfile(float scale, float offsetX, float offsetY)
        {
            Scale = IsFinite(scale) ? Math.Max(MinScale, Math.Min(MaxScale, scale)) : 1f;
            OffsetX = IsFinite(offsetX) ? offsetX : 0f;
            OffsetY = IsFinite(offsetY) ? offsetY : 0f;
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
