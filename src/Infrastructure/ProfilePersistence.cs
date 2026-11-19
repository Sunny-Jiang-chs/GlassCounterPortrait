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
                    warn("立绘配置缺失或损坏，已读取上次备份。");
                else if (text != null || backup != null)
                    warn("立绘配置无法读取，本次使用默认值；原文件会保留。");
            }
            catch (Exception e)
            {
                readFailed = true;
                warn("立绘配置读取失败，本次调整仅临时生效，避免覆盖原文件：" + e.Message);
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
                warn("立绘配置暂未保存，将稍后重试：" + e.Message);
                return false;
            }
        }
    }
}
