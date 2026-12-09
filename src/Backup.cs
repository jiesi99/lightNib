using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LightNib
{
    /// <summary>
    /// 自動備份（防止停電、當機時遺失還沒存檔的內容）：
    /// 檔案開始被編輯時，在主程式旁的 backup 資料夾複製一份「_原檔名」；
    /// 之後每個備份時間點，把還沒存檔的檔案目前的內容寫進備份。存檔不會動到備份。
    /// 程式啟動時，上次留下的備份移到 backup\history（原檔名 + 備份檔修改日期 MMdd + _流水號）；
    /// 程式結束時刪除 history 裡超過 30 天的檔案。任何錯誤都安靜略過。
    /// </summary>
    internal sealed class Backup
    {
        public static readonly string Dir = Path.Combine(AppSettings.AppDir, "backup");
        public static readonly string HistoryDir = Path.Combine(Dir, "history");
        public const int KeepHistoryDays = 30;

        sealed class Entry
        {
            public string SourcePath;   // 建立備份時的原檔路徑（改名／另存後會不同）
            public string File;         // 備份檔完整路徑
        }

        readonly Dictionary<EditorDoc, Entry> entries = new Dictionary<EditorDoc, Entry>();

        static void EnsureDirs()
        {
            Directory.CreateDirectory(Dir);
            Directory.CreateDirectory(HistoryDir);
        }

        /// <summary>這份文件這次執行有沒有建立過備份（原檔改名或另存後，備份跟著改名）。</summary>
        public bool Has(EditorDoc d)
        {
            if (!entries.TryGetValue(d, out var e)) return false;
            if (string.Equals(e.SourcePath, d.Path, StringComparison.OrdinalIgnoreCase)) return true;
            entries.Remove(d);
            if (d.Path == null) { TryDelete(e.File); return false; }
            var ne = GetEntry(d);
            try { if (File.Exists(e.File)) { TryDelete(ne.File); File.Move(e.File, ne.File); } } catch { }
            return File.Exists(ne.File);
        }

        Entry GetEntry(EditorDoc d)
        {
            if (Has(d)) return entries[d];
            // 「_原檔名」；不同資料夾有同名檔案時加上 (2)、(3)…
            string name = Path.GetFileNameWithoutExtension(d.Path), ext = Path.GetExtension(d.Path);
            var used = new HashSet<string>(entries.Values.Select(x => x.File), StringComparer.OrdinalIgnoreCase);
            string file = Path.Combine(Dir, "_" + name + ext);
            for (int n = 2; used.Contains(file); n++) file = Path.Combine(Dir, "_" + name + " (" + n + ")" + ext);
            var e = new Entry { SourcePath = d.Path, File = file };
            entries[d] = e;
            return e;
        }

        /// <summary>
        /// 把編輯中（還沒存檔）的內容寫進備份。只在內容有變動時呼叫（由 EditorDoc.BackupStale 判斷），
        /// 文字一段一段向編輯器拿，不複製整份文字。
        /// </summary>
        public void SyncText(EditorDoc d, int length, Func<int, int, string> range)
        {
            if (d?.Path == null) return;
            try
            {
                EnsureDirs();
                var e = GetEntry(d);
                TextFile.WriteChunked(e.File, length, range, d.Format);
            }
            catch { }
        }

        /// <summary>檔案開始被編輯：還沒有備份的話，先把磁碟上的原檔複製一份。</summary>
        public void EnsureCopy(EditorDoc d)
        {
            if (d?.Path == null || Has(d)) return;
            try
            {
                if (!File.Exists(d.Path)) return;
                EnsureDirs();
                var e = GetEntry(d);
                File.Copy(d.Path, e.File, true);
                File.SetLastWriteTime(e.File, DateTime.Now);
            }
            catch { }
        }

        /// <summary>
        /// 程式啟動時：上次留下的備份全部移到 history，
        /// 改名為「原檔名 + 備份檔修改日期 MMdd + _NN + 副檔名」（去掉開頭的底線）。空檔直接刪掉。
        /// </summary>
        public static void MoveAllToHistory()
        {
            try
            {
                if (!Directory.Exists(Dir)) return;
                foreach (var f in Directory.GetFiles(Dir))
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        if (fi.Length == 0) { fi.Delete(); continue; }
                        Directory.CreateDirectory(HistoryDir);
                        string baseName = Path.GetFileNameWithoutExtension(f);
                        if (baseName.StartsWith("_", StringComparison.Ordinal)) baseName = baseName.Substring(1);
                        string ext = Path.GetExtension(f);
                        string prefix = baseName + fi.LastWriteTime.ToString("MMdd") + "_";
                        string target = null;
                        for (int n = 1; n < 10000 && target == null; n++)
                        {
                            string p = Path.Combine(HistoryDir, prefix + n.ToString("00") + ext);
                            if (!File.Exists(p)) target = p;
                        }
                        if (target != null) File.Move(f, target);
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// <summary>程式結束時：刪掉 history 裡超過 30 天的檔案（以檔案修改日期為準）。</summary>
        public static void PurgeHistory()
        {
            try
            {
                if (!Directory.Exists(HistoryDir)) return;
                var limit = DateTime.Now.AddDays(-KeepHistoryDays);
                foreach (var f in Directory.GetFiles(HistoryDir))
                    try { if (File.GetLastWriteTime(f) < limit) File.Delete(f); } catch { }
            }
            catch { }
        }

        static void TryDelete(string f)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }
}
