using UnityEngine;

namespace GlassCounterPortrait
{
    public sealed partial class PortraitRuntime
    {
        internal bool ResetAllPortraitAdjustments()
        {
            if (persistence == null)
                return ProfilePersistence.ResetAllOnDisk(message => log?.Warning(message));

            bool saved = persistence.ResetAll();
            saveAfter = Time.unscaledTime + (saved ? .5f : 10f);
            temporaryChoice = false;
            dragging = false;

            if (source != null && display != null && presentedSprite != null && canvasSprite != null)
            {
                automatic = true;
                profile = PortraitProfile.Default;
                SyncDisplay();
                if (toolbar != null)
                {
                    toolbar.SetScale(profile.Scale);
                    toolbar.SetModState(portraitModName, portraitOwnerPending);
                }
            }

            return saved;
        }
    }
}
