using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PhotoSorter
{
    public sealed class ScreenshotItem
    {
        public string FullPath = "";
        public string Name = "";
        public string Reason = "";
        public string Target = "";
        public long Size;
        public int Width;
        public int Height;
        public DateTime FileDate;
    }

    public sealed class ScreenshotScanResult
    {
        public int Scanned;
        public List<ScreenshotItem> Found = new List<ScreenshotItem>();
        public bool Cancelled;
    }

    public sealed class ScreenshotMoveResult
    {
        public int Total;
        public int Moved;
        public int Errors;
        public string Source = "";
        public string Destination = "";
        public string JournalPath = "";
        public string ReportPath = "";
        public bool Copy;
        public bool ByMonth;
        public List<ScreenshotItem> Items = new List<ScreenshotItem>();
        public List<string> ErrorMessages = new List<string>();
        public DateTime Started = DateTime.Now;
        public DateTime Finished = DateTime.Now;
        public bool Cancelled;
    }

    /// <summary>
    /// Определение скриншотов: по имени файла, по метаданным программы-снятия
    /// и по сочетанию «размер как у экрана + отсутствие данных камеры».
    /// </summary>
    public sealed class ScreenshotEngine
    {
        public volatile bool CancelRequested;

        static readonly string[] NameMarkers = new string[]
        {
            "screenshot", "screen shot", "screen_shot", "screen-shot", "screencapture", "screen capture", "screen_capture",
            "snipping", "snipaste", "sharex", "lightshot", "greenshot", "picpick", "faststone", "bandicam", "camtasia",
            "winsnap", "flameshot", "spectacle", "ksnip", "snip_",
            "скриншот", "скрин_", "скрин ", "снимок экрана", "снимок_экрана", "копия экрана",
            "bildschirmfoto", "bildschirmaufnahme", "skärmbild", "skarmbild", "captura de pantalla",
            "capture d'écran", "capture d’écran", "schermata", "zrzut ekranu"
        };

        static readonly string[] SoftwareMarkers = new string[]
        {
            "snip", "screenshot", "sharex", "greenshot", "lightshot", "скриншот", "bandicam", "camtasia", "picpick", "screen capture"
        };

        static readonly HashSet<string> ScreenSizes = BuildScreenSizes();

        static HashSet<string> BuildScreenSizes()
        {
            string[] list = new string[]
            {
                // десктоп
                "1280x720", "1280x800", "1280x1024", "1366x768", "1440x900", "1536x864", "1600x900", "1600x1200",
                "1680x1050", "1920x1080", "1920x1200", "2048x1152", "2256x1504", "2560x1080", "2560x1440", "2560x1600",
                "2736x1824", "2880x1800", "2880x1920", "3000x2000", "3024x1964", "3440x1440", "3456x2234", "3840x2160",
                "3840x2400", "4096x2304", "5120x1440", "5120x2880", "7680x4320",
                // телефоны и планшеты (портрет и альбом)
                "720x1280", "750x1334", "828x1792", "1080x1920", "1080x2160", "1080x2220", "1080x2280", "1080x2340",
                "1080x2400", "1080x2408", "1080x2412", "1125x2436", "1170x2532", "1179x2556", "1206x2622", "1242x2208",
                "1242x2688", "1284x2778", "1290x2796", "1320x2868", "1440x2560", "1440x2960", "1440x3040", "1440x3088",
                "1440x3120", "1440x3200", "1536x2048", "1600x720", "1624x750", "1640x2360", "1668x2224", "2048x1536",
                "2160x3840", "2340x1080", "2400x1080", "2532x1170", "2556x1179", "2622x1206", "2688x1242", "2778x1284",
                "2796x1290", "2868x1320", "2960x1440", "3040x1440", "3088x1440", "3200x1440", "1920x1440", "2560x1920"
            };
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string s in list)
            {
                set.Add(s);
                string[] parts = s.Split('x');
                set.Add(parts[1] + "x" + parts[0]);
            }
            return set;
        }

        public static bool IsScreenSize(int w, int h)
        {
            if (w <= 0 || h <= 0) return false;
            return ScreenSizes.Contains(w.ToString(CultureInfo.InvariantCulture) + "x" + h.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Скриншот ли это. reason — почему решили так (для отчёта и списка).</summary>
        public static bool LooksLikeScreenshot(string file, out ScreenshotItem info)
        {
            info = null;
            string name = Path.GetFileName(file);
            string lower = name.ToLowerInvariant();

            string reason = null;
            foreach (string marker in NameMarkers)
            {
                if (lower.Contains(marker)) { reason = "имя файла: «" + marker + "»"; break; }
            }

            int w = 0, h = 0;
            bool camera = false;
            string software = "";
            try
            {
                using (Image img = Image.FromFile(file))
                {
                    w = img.Width;
                    h = img.Height;
                    try
                    {
                        foreach (PropertyItem pi in img.PropertyItems)
                        {
                            if (pi.Id == 0x010F || pi.Id == 0x0110 || pi.Id == 0x9003) camera = true;
                            else if (pi.Id == 0x0131) software = Encoding.ASCII.GetString(pi.Value).Trim('\0', ' ');
                        }
                    }
                    catch { }
                }
            }
            catch { return false; }

            if (reason == null && software.Length > 0)
            {
                string sl = software.ToLowerInvariant();
                foreach (string marker in SoftwareMarkers)
                {
                    if (sl.Contains(marker)) { reason = "метаданные: " + software; break; }
                }
            }
            if (reason == null && !camera && IsScreenSize(w, h))
                reason = "размер " + w + "×" + h + ", как у экрана, и нет данных камеры";

            if (reason == null) return false;

            info = new ScreenshotItem();
            info.FullPath = file;
            info.Name = name;
            info.Reason = reason;
            info.Width = w;
            info.Height = h;
            try
            {
                info.Size = new FileInfo(file).Length;
                info.FileDate = File.GetLastWriteTime(file);
            }
            catch { }
            return true;
        }

        static bool IsInside(string child, string parent)
        {
            if (string.IsNullOrEmpty(parent)) return false;
            string p = parent.TrimEnd('\\');
            return child.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public ScreenshotScanResult Scan(string root, string excludeDir, IProgress<ProgressInfo> progress)
        {
            ScreenshotScanResult result = new ScreenshotScanResult();
            List<string> files = new List<string>();
            Queue<string> queue = new Queue<string>();
            queue.Enqueue(root);
            int dirsSeen = 0;
            DateTime last = DateTime.MinValue;
            while (queue.Count > 0)
            {
                if (CancelRequested) { result.Cancelled = true; break; }
                string cur = queue.Dequeue();
                dirsSeen++;
                if (progress != null && (DateTime.UtcNow - last).TotalMilliseconds >= 150)
                {
                    last = DateTime.UtcNow;
                    progress.Report(new ProgressInfo { Percent = -1, Status = "Поиск файлов: найдено " + files.Count + " · просмотрено папок " + dirsSeen });
                }
                try
                {
                    foreach (string d in Directory.GetDirectories(cur))
                    {
                        if (IsInside(d, excludeDir) || string.Equals(d, excludeDir, StringComparison.OrdinalIgnoreCase)) continue;
                        bool reparse = false;
                        try { reparse = (new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0; } catch { reparse = true; }
                        if (reparse) continue;
                        queue.Enqueue(d);
                    }
                }
                catch { }
                try
                {
                    foreach (string f in Directory.GetFiles(cur))
                    {
                        if (excludeDir != null && IsInside(f, excludeDir)) continue;
                        FileKind kind = SortEngine.ClassifyExtension(Path.GetExtension(f));
                        if (kind == FileKind.Photo || kind == FileKind.Raw) files.Add(f);
                    }
                }
                catch { }
            }

            result.Scanned = files.Count;
            int i = 0;
            last = DateTime.MinValue;
            foreach (string f in files)
            {
                i++;
                if (CancelRequested) { result.Cancelled = true; break; }
                if (progress != null && ((DateTime.UtcNow - last).TotalMilliseconds >= 120 || i == files.Count))
                {
                    last = DateTime.UtcNow;
                    progress.Report(new ProgressInfo { Percent = 100.0 * i / Math.Max(1, files.Count),
                        Status = "Проверка снимков: " + i + " из " + files.Count + " · найдено скриншотов: " + result.Found.Count });
                }
                ScreenshotItem item;
                if (LooksLikeScreenshot(f, out item)) result.Found.Add(item);
            }
            if (progress != null && files.Count == 0)
                progress.Report(new ProgressInfo { Percent = 100, Status = "Изображений для проверки не найдено" });
            return result;
        }

        static string ResolveUnique(string folder, string name)
        {
            string baseName = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            string candidate = Path.Combine(folder, name);
            int i = 1;
            while (PathUtil.FileExists(candidate))
            {
                i++;
                candidate = Path.Combine(folder, baseName + "_" + i + ext);
                if (i > 9999) break;
            }
            return candidate;
        }

        public ScreenshotMoveResult Move(List<ScreenshotItem> items, string sourceRoot, string dest, bool copy, bool byMonth, IProgress<ProgressInfo> progress)
        {
            ScreenshotMoveResult res = new ScreenshotMoveResult();
            res.Source = sourceRoot;
            res.Destination = dest;
            res.Copy = copy;
            res.ByMonth = byMonth;
            res.Total = items.Count;

            int i = 0;
            DateTime last = DateTime.MinValue;
            foreach (ScreenshotItem it in items)
            {
                i++;
                if (CancelRequested) { res.Cancelled = true; break; }
                if (progress != null && ((DateTime.UtcNow - last).TotalMilliseconds >= 120 || i == items.Count))
                {
                    last = DateTime.UtcNow;
                    progress.Report(new ProgressInfo { Percent = 100.0 * i / Math.Max(1, items.Count), Status = (copy ? "Копирование: " : "Перенос: ") + i + " из " + items.Count });
                }
                try
                {
                    string folder = dest;
                    if (byMonth)
                    {
                        DateTime d = it.FileDate == default(DateTime) ? DateTime.Now : it.FileDate;
                        folder = Path.Combine(Path.Combine(dest, d.ToString("yyyy", CultureInfo.InvariantCulture)), d.ToString("yyyy-MM", CultureInfo.InvariantCulture));
                    }
                    PathUtil.EnsureDir(folder);
                    string target = ResolveUnique(folder, it.Name);
                    if (copy) File.Copy(it.FullPath, target, false);
                    else File.Move(it.FullPath, target);
                    it.Target = target;
                    res.Items.Add(it);
                    res.Moved++;
                }
                catch (Exception ex)
                {
                    res.Errors++;
                    res.ErrorMessages.Add(it.FullPath + " — " + ex.Message);
                }
            }
            res.Finished = DateTime.Now;
            return res;
        }
    }
}
