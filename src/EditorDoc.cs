using System.IO;
using ScintillaNET;

namespace LightNib
{
    /// <summary>一個開啟中的檔案。內容放在 Scintilla 的 Document 裡；還沒點到的檔案先不載入（Handle 為 Empty）。</summary>
    internal sealed class EditorDoc
    {
        public string Path;                 // null = 尚未存檔的「未命名」
        public FileFormat Format = FileFormat.Default();
        public Document Handle = Document.Empty;
        public bool Loaded;
        public bool Dirty;                  // 非作用中文件的修改狀態（作用中的以 editor.Modified 為準）
        public bool CreatedByNewFile;       // 由「建立新檔」產生；關閉時若仍是空檔就自動刪除

        // 偵測外部修改：最後一次讀檔／存檔時磁碟上的修改時間與大小
        public System.DateTime DiskTime;
        public long DiskLength = -1;
        public bool BackupStale;            // 上次備份後內容有變動

        /// <summary>記下目前磁碟上的修改時間與大小（讀檔、存檔、使用者決定不重新載入之後呼叫）。</summary>
        public void StampDisk()
        {
            try
            {
                var fi = new FileInfo(Path);
                if (fi.Exists) { DiskTime = fi.LastWriteTimeUtc; DiskLength = fi.Length; }
            }
            catch { }
        }

        /// <summary>磁碟上的檔案在 LightNib 之外被改過（檔案不見時不算）。</summary>
        public bool ChangedOnDisk()
        {
            if (Path == null || !Loaded || DiskLength < 0) return false;
            try
            {
                var fi = new FileInfo(Path);
                return fi.Exists && (fi.LastWriteTimeUtc != DiskTime || fi.Length != DiskLength);
            }
            catch { return false; }
        }

        // 切換時保存的游標與捲動位置
        public int Caret, Anchor, FirstVisibleLine;

        public string DisplayName => Path != null ? System.IO.Path.GetFileName(Path) : L.T("Doc.Untitled");
        public string Folder => Path != null ? System.IO.Path.GetDirectoryName(Path) : "";

        public bool IsPristineUntitled(bool modified) => Path == null && !modified;

        public bool SamePath(string other) =>
            Path != null && other != null && string.Equals(Path, other, System.StringComparison.OrdinalIgnoreCase);
    }
}
