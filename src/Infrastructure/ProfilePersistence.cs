using System;

namespace GlassCounterPortrait
{
    internal sealed class ProfilePersistence
    {
        private const string FileName = "portrait-profiles.json";
        private const string BackupName = "portrait-profiles.backup.json";
        private readonly Action<string> warn;
        private string lastSaved;
        private string damagedOriginal;
        private bool readFailed;
        private bool resetPending;
        public readonly ProfileStore Store = new ProfileStore();
        public bool Dirty { get; private set; }

        public ProfilePersistence(Action<string> warn) { this.warn = warn; }

        public static bool ResetAllOnDisk(Action<string> warn)
        {
            var persistence = new ProfilePersistence(warn);
            persistence.Load();
            return persistence.ResetAll();
        }

        public void Load()
        {
            try
            {
                string text = ModHelper.ReadModDataFileText(Core.Id, FileName);
                // Missing/blank primary data can be the result of an interrupted
                // WriteAllText. Try the previous known-good snapshot before treating
                // this as a first installation with no preferences.
                if (!string.IsNullOrWhiteSpace(text) && Store.LoadJson(text))
                {
                    lastSaved = Store.ToJson();
                    return;
                }
                damagedOriginal = text;
                string backup = ModHelper.ReadModDataFileText(Core.Id, BackupName);
                bool recovered = !string.IsNullOrWhiteSpace(backup) && Store.LoadJson(backup);
                lastSaved = Store.ToJson();
                if (recovered)
                    warn("Portrait settings were missing or damaged, so the last backup was loaded.");
                else if (text != null || backup != null)
                    warn("Portrait settings could not be read. Using defaults this time; the original file is kept.");
            }
            catch (Exception e)
            {
                readFailed = true;
                warn("Reading portrait settings failed. Adjustments are temporary this time so the original file isn't overwritten: " + e.Message);
            }
        }

        public void MarkDirty() { Dirty = true; }

        public bool ResetAll()
        {
            Store.ResetAll();
            if (readFailed) return false;
            resetPending = true;
            MarkDirty();
            return Flush();
        }

        public bool Flush()
        {
            if (!Dirty || readFailed) return !Dirty;
            try
            {
                string next = Store.ToJson();
                if (!resetPending && damagedOriginal == null && next == lastSaved)
                {
                    Dirty = false;
                    return true;
                }
                if (damagedOriginal != null)
                {
                    ModHelper.WriteModDataFileText(Core.Id, "portrait-profiles.recovered-original.json", damagedOriginal);
                    damagedOriginal = null;
                }
                // A pre-reset backup must not resurrect the old adjustments.
                if (resetPending || !string.IsNullOrEmpty(lastSaved))
                    ModHelper.WriteModDataFileText(Core.Id, BackupName, resetPending ? next : lastSaved);
                ModHelper.WriteModDataFileText(Core.Id, FileName, next);
                resetPending = false;
                lastSaved = next;
                Dirty = false;
                return true;
            }
            catch (Exception e)
            {
                warn("Portrait settings not saved yet, will retry: " + e.Message);
                return false;
            }
        }
    }
}
