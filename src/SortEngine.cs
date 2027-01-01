using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PhotoSorter
{
    public enum SortAction { Move, Copy, Duplicate, Skip, AlreadyInPlace }

    public sealed class PlanItem
    {
        public MediaFile File;
        public string Target = "";
        public SortAction Action;
        public string Note = "";
        public string Error;
    }

    public sealed class SortResult
    {
        public int Total;
        public int SortedFiles;
        public int Duplicates;
        public int Skipped;
        public int Errors;
        public string Source = "";
        public string Destination = "";
        public string JournalPath = "";
        public string ReportPath = "";
        public List<PlanItem> Items = new List<PlanItem>();
        public SortedDictionary<string, int> ByMonth = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public List<string> ErrorMessages = new List<string>();
        public DateTime Started = DateTime.Now;
        public DateTime Finished = DateTime.Now;
        public bool Cancelled;
    }

    public sealed class SortEngine
    {
        public const string DefaultMask = "{name}_{date}_{time}";
        public const string SampleName = "IMG_1234";

        // подставляет теги маски; регистр тегов не важен
        public static string ApplyMask(string mask, string baseName, DateTime date, string dateSource, bool hasTime)
        {
            if (string.IsNullOrEmpty(mask)) return baseName;
            string datePart = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (dateSource == "Файл") datePart = "~" + datePart;
            string timePart = hasTime ? date.ToString("HH-mm-ss", CultureInfo.InvariantCulture) : "";
            string year = date.ToString("yyyy", CultureInfo.InvariantCulture);
            string month = date.ToString("MM", CultureInfo.InvariantCulture);
            string day = date.ToString("dd", CultureInfo.InvariantCulture);
            string hour = date.ToString("HH", CultureInfo.InvariantCulture);
            string minute = date.ToString("mm", CultureInfo.InvariantCulture);
            string second = date.ToString("ss", CultureInfo.InvariantCulture);

            string r = mask;
            r = Regex.Replace(r, @"\{name\}", delegate { return baseName; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{date\}", delegate { return datePart; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{time\}", delegate { return timePart; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{year\}", delegate { return year; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{month\}", delegate { return month; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{day\}", delegate { return day; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{hour\}", delegate { return hour; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{minute\}", delegate { return minute; }, RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"\{second\}", delegate { return second; }, RegexOptions.IgnoreCase);
            return r.Trim().Trim(' ', '-', '_', '.');
        }

        // пример имени для предпросмотра в интерфейсе
        public static string PreviewName(string mask)
        {
            DateTime sample = new DateTime(2021, 7, 27, 18, 25, 40);
            string n = ApplyMask(mask, SampleName, sample, "EXIF", true);
            if (n.Trim().Length == 0) n = SampleName;
            return PathUtil.SafeName(n, 120);
        }

        public static string BuildFileName(SortOptions opt, MediaFile f)
        {
            if (!opt.Rename) return PathUtil.SafeName(f.BaseName, 200) + f.Ext;

            string baseClean = Regex.Replace(f.BaseName, @"_[~]?\d{4}-\d{2}-\d{2}(_\d{2}-\d{2}-\d{2})?$", "");
            if (baseClean.Trim().Length == 0) baseClean = f.BaseName;

            string mask = string.IsNullOrWhiteSpace(opt.NameMask) ? DefaultMask : opt.NameMask;
            string built = ApplyMask(mask, baseClean, f.Date, f.DateSource, f.HasTime);
            if (built.Trim().Length == 0) built = baseClean;
            return PathUtil.SafeName(built, 120) + f.Ext;
        }

        static readonly string[] PhotoExt = { ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".heic", ".heif", ".avif" };
        static readonly string[] RawExt = { ".arw", ".sr2", ".srf", ".cr2", ".cr3", ".nef", ".nrw", ".orf", ".rw2", ".raf", ".srw", ".pef", ".dng", ".x3f", ".3fr", ".iiq", ".mos", ".mrw" };
        static readonly string[] VideoExt = { ".mp4", ".mov", ".m4v", ".avi", ".mts", ".m2ts", ".3gp", ".3g2", ".mkv", ".wmv", ".mpg", ".mpeg", ".mod", ".tod" };
        static readonly string[] SkipNames = { "$RECYCLE.BIN", "System Volume Information", "$Recycle.Bin", "RECYCLER" };

        readonly Dictionary<string, string> _hashCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly IProgress<ProgressInfo> _progress;
        readonly SortResult _result = new SortResult();
        double _lastPercent = -2;
        DateTime _lastReportTime = DateTime.MinValue;

        public volatile bool CancelRequested;

        public SortEngine(IProgress<ProgressInfo> progress)
        {
            _progress = progress;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##", CultureInfo.InvariantCulture) + " ГБ";
            if (bytes >= 1024L * 1024) return (bytes / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture) + " МБ";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " КБ";
            return bytes + " Б";
        }

        public static FileKind ClassifyExtension(string ext)
        {
            string e = (ext ?? "").ToLowerInvariant();
            if (Array.IndexOf(PhotoExt, e) >= 0) return FileKind.Photo;
            if (Array.IndexOf(RawExt, e) >= 0) return FileKind.Raw;
            if (Array.IndexOf(VideoExt, e) >= 0) return FileKind.Video;
            return FileKind.Other;
        }

        public static bool IsServiceFolder(string name)
        {
            return Array.IndexOf(SkipNames, name) >= 0;
        }

        // Сообщение о прогрессе. Percent < 0 — «бегущая» шкала (этап без известного объёма).
        // Чтобы интерфейс не захлёбывался, обновляем не чаще раза в 150 мс,
        // если процент не изменился заметно.
        void Report(double percent, string status)
        {
            DateTime now = DateTime.UtcNow;
            bool changed = Math.Abs(percent - _lastPercent) >= 0.05;
            bool timeDue = (now - _lastReportTime).TotalMilliseconds >= 150;
            if (!changed && !timeDue) return;
            _lastPercent = percent;
            _lastReportTime = now;
            if (_progress == null) return;
            _progress.Report(new ProgressInfo { Percent = Math.Max(-1, Math.Min(100, percent)), Status = status });
        }

        void Log(string line, bool isError = false)
        {
            if (_progress == null) return;
            _progress.Report(new ProgressInfo { Percent = Math.Max(0, _lastPercent), Status = "", LogLine = line, IsError = isError });
        }

        public SortResult Run(SortOptions opt)
        {
            _result.Started = DateTime.Now;
            _result.Source = opt.Source;
            _result.Destination = opt.Destination;

            Report(-1, "Поиск файлов...");
            List<MediaFile> files = ScanFiles(opt.Source, opt.Destination);
            _result.Total = files.Count;

            if (files.Count == 0)
            {
                _result.Finished = DateTime.Now;
                Report(100, "Файлов для обработки не найдено");
                return _result;
            }

            Report(5, "Шаг 1 из 4: чтение даты снимка (0 из " + files.Count + ")");
            ResolveDates(files);

            Report(35, "Шаг 2 из 4: поиск дубликатов (SHA-256)");
            ComputeHashes(files);

            Report(55, "Шаг 3 из 4: построение плана");
            List<PlanItem> plan = BuildPlan(files, opt);
            _result.Items = plan;

            Report(65, "Шаг 4 из 4: раскладка файлов");
            Execute(plan, opt);

            _result.Finished = DateTime.Now;
            BuildStats(plan);
            if (!CancelRequested) Report(100, "Готово");
            return _result;
        }

        // ---------------- сканирование ----------------

        List<MediaFile> ScanFiles(string root, string destRoot)
        {
            List<MediaFile> result = new List<MediaFile>();
            Queue<string> queue = new Queue<string>();
            queue.Enqueue(root);
            int dirsSeen = 0;
            bool excludeDest = !string.IsNullOrEmpty(destRoot)
                && destRoot.Length > root.Length + 1
                && PathUtil.IsUnder(destRoot, root);

            while (queue.Count > 0)
            {
                if (CancelRequested) break;
                string cur = queue.Dequeue();
                dirsSeen++;
                if (dirsSeen % 25 == 0)
                    Report(-1, "Поиск файлов: найдено " + result.Count + " · просмотрено папок " + dirsSeen);
                string[] dirs = TryGetDirectories(cur);
                foreach (string f in TryGetFiles(cur))
                {
                    if (excludeDest && PathUtil.IsUnder(f, destRoot)) continue;
                    FileInfo fi;
                    try { fi = new FileInfo(PathUtil.Long(f)); } catch { continue; }
                    if (!fi.Exists) continue;
                    MediaFile mf = new MediaFile();
                    mf.FullPath = f;
                    mf.Dir = cur;
                    mf.Name = fi.Name;
                    mf.BaseName = Path.GetFileNameWithoutExtension(fi.Name);
                    mf.Ext = fi.Extension;
                    mf.Size = fi.Length;
                    mf.Kind = ClassifyExtension(mf.Ext);
                    result.Add(mf);
                }
                foreach (string d in dirs)
                {
                    string name = Path.GetFileName(d);
                    if (IsServiceFolder(name)) continue;
                    if (excludeDest && (d.Equals(destRoot, StringComparison.OrdinalIgnoreCase) || PathUtil.IsUnder(d, destRoot))) continue;
                    bool reparse = false;
                    try { reparse = (new DirectoryInfo(PathUtil.Long(d)).Attributes & FileAttributes.ReparsePoint) != 0; }
                    catch { reparse = true; }
                    if (reparse) continue;
                    queue.Enqueue(d);
                }
            }
            return result;
        }

        static string[] TryGetDirectories(string dir)
        {
            try { return Directory.GetDirectories(PathUtil.Long(dir)); }
            catch { return new string[0]; }
        }

        static string[] TryGetFiles(string dir)
        {
            try { return Directory.GetFiles(PathUtil.Long(dir)); }
            catch { return new string[0]; }
        }

        // ---------------- даты ----------------

        void ResolveDates(List<MediaFile> files)
        {
            int i = 0;
            int n = files.Count;
            foreach (MediaFile f in files)
            {
                i++;
                if (CancelRequested) return;
                Report(5 + 28.0 * i / n, "Шаг 1 из 4 · определение даты: " + i + " из " + n);
                if (f.Kind == FileKind.Other) continue;
                DateTime dt;
                if (f.Kind == FileKind.Photo)
                {
                    if (Exif.TryImageDate(f.FullPath, out dt)) { SetDate(f, dt, "EXIF"); continue; }
                    if (Exif.TryShellDate(f.FullPath, out dt)) { SetDate(f, dt, "Свойства файла"); continue; }
                }
                else if (f.Kind == FileKind.Raw)
                {
                    if (Exif.TryTiffDate(f.FullPath, out dt)) { SetDate(f, dt, "EXIF"); continue; }
                    if (Exif.TryShellDate(f.FullPath, out dt)) { SetDate(f, dt, "Свойства файла"); continue; }
                }
                else
                {
                    if (Exif.TryShellDate(f.FullPath, out dt)) { SetDate(f, dt, "Свойства файла"); continue; }
                }
            }

            // парные файлы (RAW + JPG с одинаковым именем)
            Dictionary<string, MediaFile> pairs = new Dictionary<string, MediaFile>(StringComparer.OrdinalIgnoreCase);
            foreach (MediaFile f in files)
            {
                if (!f.HasDate) continue;
                string key = f.Dir + "|" + f.BaseName;
                if (!pairs.ContainsKey(key)) pairs[key] = f;
            }
            foreach (MediaFile f in files)
            {
                if (f.HasDate || f.Kind == FileKind.Other) continue;
                MediaFile pair;
                if (pairs.TryGetValue(f.Dir + "|" + f.BaseName, out pair))
                {
                    f.Date = pair.Date;
                    f.DateSource = "Парный файл";
                    f.HasDate = true;
                    f.HasTime = pair.HasTime;
                }
            }

            // системные свойства и дата файла
            i = 0;
            foreach (MediaFile f in files)
            {
                if (f.HasDate || f.Kind == FileKind.Other) continue;
                i++;
                Report(33 + 2.0 * i / Math.Max(1, n), "Шаг 1 из 4 · свойства файлов: " + i);
                DateTime dt;
                if (Exif.TryShellDate(f.FullPath, out dt)) { SetDate(f, dt, "Свойства файла"); continue; }
                if (Exif.TryFileDate(f.FullPath, out dt)) { SetDate(f, dt, "Файл"); }
            }
        }

        static void SetDate(MediaFile f, DateTime dt, string source)
        {
            f.Date = dt;
            f.DateSource = source;
            f.HasDate = true;
            f.HasTime = dt.TimeOfDay.TotalSeconds > 0;
        }

        // ---------------- дубликаты ----------------

        void ComputeHashes(List<MediaFile> files)
        {
            List<MediaFile> real = files.Where(x => x.Kind != FileKind.Other).ToList();
            var groups = real.GroupBy(x => x.Size).Where(g => g.Count() > 1).ToList();
            int total = groups.Sum(g => g.Count());
            long totalBytes = 0;
            foreach (var g in groups) foreach (MediaFile f in g) totalBytes += f.Size;
            int done = 0;
            long doneBytes = 0;
            foreach (var g in groups)
            {
                foreach (MediaFile f in g)
                {
                    if (CancelRequested) return;
                    done++;
                    doneBytes += f.Size;
                    Report(35 + 20.0 * doneBytes / Math.Max(1, totalBytes),
                        "Шаг 2 из 4 · SHA-256: " + done + " из " + total + " · " + FormatSize(doneBytes) + " из " + FormatSize(totalBytes));
                    try { f.Hash = GetHash(f.FullPath); }
                    catch { f.Hash = null; }
                }
            }
        }

        string GetHash(string file)
        {
            string cached;
            if (_hashCache.TryGetValue(file, out cached)) return cached;
            string h;
            using (FileStream fs = new FileStream(PathUtil.Long(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                h = sb.ToString();
            }
            _hashCache[file] = h;
            return h;
        }

        // ---------------- план ----------------

        List<PlanItem> BuildPlan(List<MediaFile> files, SortOptions opt)
        {
            List<PlanItem> plan = new List<PlanItem>();
            string dupFolder = Path.Combine(opt.Destination, "_Дубли");
            string noDateFolder = Path.Combine(opt.Destination, "_Без даты");
            Dictionary<string, string> firstByHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<long, List<string>> archive = BuildArchiveIndex(opt);

            List<MediaFile> ordered = files.OrderBy(x => x.FullPath, StringComparer.OrdinalIgnoreCase).ToList();
            int i = 0;
            foreach (MediaFile f in ordered)
            {
                i++;
                if (CancelRequested) break;
                if (i % 25 == 0) Report(55 + 10.0 * i / ordered.Count, "Шаг 3 из 4 · план: " + i + " из " + ordered.Count);

                PlanItem item = new PlanItem();
                item.File = f;

                if (f.Kind == FileKind.Other)
                {
                    item.Action = SortAction.Skip;
                    item.Note = "служебный или неизвестный файл";
                    plan.Add(item);
                    continue;
                }
                if (f.Kind == FileKind.Raw && !opt.IncludeRaw)
                {
                    item.Action = SortAction.Skip;
                    item.Note = "RAW отключён в настройках";
                    plan.Add(item);
                    continue;
                }
                if (f.Kind == FileKind.Video && !opt.IncludeVideo)
                {
                    item.Action = SortAction.Skip;
                    item.Note = "видео отключено в настройках";
                    plan.Add(item);
                    continue;
                }

                string folder;
                string newName;
                if (f.HasDate)
                {
                    folder = Path.Combine(Path.Combine(opt.Destination, f.Date.ToString("yyyy", CultureInfo.InvariantCulture)),
                                          f.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture));
                    if (opt.SeparateNoDate && f.DateSource == "Файл") folder = noDateFolder;
                    newName = BuildFileName(opt, f);
                    item.Note = "дата: " + f.DateSource;
                }
                else
                {
                    folder = noDateFolder;
                    newName = PathUtil.SafeName(f.BaseName, 200) + f.Ext;
                    item.Note = "дата не определена";
                }

                // скриншоты — в отдельную папку, без переименования
                if (opt.SeparateScreenshots)
                {
                    ScreenshotItem shot;
                    if (ScreenshotEngine.LooksLikeScreenshot(f.FullPath, out shot))
                    {
                        folder = Path.Combine(opt.Destination, "_Скриншоты");
                        newName = PathUtil.SafeName(f.BaseName, 200) + f.Ext;
                        item.Note = "скриншот: " + shot.Reason;
                    }
                }

                // видео — в отдельную папку, без переименования
                if (opt.SeparateVideo && f.Kind == FileKind.Video)
                {
                    folder = Path.Combine(opt.Destination, "_Видео");
                    newName = PathUtil.SafeName(f.BaseName, 200) + f.Ext;
                    item.Note = "видео: в отдельную папку";
                }

                // дубль внутри набора
                if (f.Hash != null && firstByHash.ContainsKey(f.Hash))
                {
                    string path = ResolveTarget(dupFolder, newName, f);
                    item.Target = path;
                    item.Action = SortAction.Duplicate;
                    item.Note = "точная копия: " + firstByHash[f.Hash];
                    plan.Add(item);
                    continue;
                }
                if (f.Hash != null) firstByHash[f.Hash] = f.FullPath;

                // файл уже есть в архиве
                string archiveMatch = FindInArchive(archive, f);
                if (archiveMatch != null)
                {
                    string path = ResolveTarget(dupFolder, newName, f);
                    item.Target = path;
                    item.Action = SortAction.Duplicate;
                    item.Note = "такое фото уже есть в архиве: " + archiveMatch;
                    plan.Add(item);
                    continue;
                }

                string target = ResolveTarget(folder, newName, f);
                item.Target = target;
                if (string.Equals(target, f.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    item.Action = SortAction.AlreadyInPlace;
                    item.Note = "файл уже лежит там, где нужно";
                }
                else
                {
                    item.Action = opt.Copy ? SortAction.Copy : SortAction.Move;
                }
                plan.Add(item);
            }
            return plan;
        }

        string FindInArchive(Dictionary<long, List<string>> archive, MediaFile f)
        {
            if (archive == null) return null;
            List<string> candidates;
            if (!archive.TryGetValue(f.Size, out candidates)) return null;
            if (f.Hash == null)
            {
                try { f.Hash = GetHash(f.FullPath); }
                catch { return null; }
            }
            foreach (string c in candidates)
            {
                try { if (GetHash(c) == f.Hash) return c; }
                catch { }
            }
            return null;
        }

        Dictionary<long, List<string>> BuildArchiveIndex(SortOptions opt)
        {
            if (!opt.CheckArchive) return null;
            if (!Directory.Exists(PathUtil.Long(opt.Destination))) return null;
            Dictionary<long, List<string>> index = new Dictionary<long, List<string>>();
            Queue<string> queue = new Queue<string>();
            queue.Enqueue(opt.Destination);
            int count = 0;
            while (queue.Count > 0 && count < 200000)
            {
                string cur = queue.Dequeue();
                foreach (string d in TryGetDirectories(cur))
                {
                    string name = Path.GetFileName(d);
                    if (name == "$RECYCLE.BIN" || name == "System Volume Information") continue;
                    queue.Enqueue(d);
                }
                foreach (string file in TryGetFiles(cur))
                {
                    if (ClassifyExtension(Path.GetExtension(file)) == FileKind.Other) continue;
                    long len = PathUtil.FileLength(file);
                    if (len <= 0) continue;
                    List<string> list;
                    if (!index.TryGetValue(len, out list)) { list = new List<string>(); index[len] = list; }
                    list.Add(file);
                    count++;
                }
            }
            return index;
        }

        string ResolveTarget(string folder, string name, MediaFile src)
        {
            string baseName = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            string candidate = Path.Combine(folder, name);
            int i = 1;
            while (PathUtil.FileExists(candidate))
            {
                long len = PathUtil.FileLength(candidate);
                if (len == src.Size)
                {
                    try
                    {
                        string srcHash = src.Hash ?? GetHash(src.FullPath);
                        if (GetHash(candidate) == srcHash) return candidate;
                    }
                    catch { }
                }
                i++;
                candidate = Path.Combine(folder, baseName + "_" + i + ext);
                if (i > 9999) break;
            }
            return candidate;
        }

        // ---------------- выполнение ----------------

        void Execute(List<PlanItem> plan, SortOptions opt)
        {
            List<PlanItem> work = plan.Where(x => x.Action == SortAction.Move || x.Action == SortAction.Copy || x.Action == SortAction.Duplicate).ToList();
            int done = 0;
            foreach (PlanItem item in work)
            {
                if (CancelRequested) { _result.Cancelled = true; break; }
                done++;
                Report(65 + 33.0 * done / Math.Max(1, work.Count), "Шаг 4 из 4 · раскладка: " + done + " из " + work.Count);
                try
                {
                    PathUtil.EnsureDir(Path.GetDirectoryName(item.Target));
                    MoveCopy(item.File.FullPath, item.Target, opt.Copy);
                    Log((item.Action == SortAction.Duplicate ? "дубль  " : "        ") + item.File.Name + "  ->  " + item.Target);
                }
                catch (Exception ex)
                {
                    item.Error = ex.Message;
                    _result.ErrorMessages.Add(item.File.FullPath + " — " + ex.Message);
                    Log("ОШИБКА: " + item.File.Name + " — " + ex.Message, true);
                }
            }
            Report(100, "Готово");
        }

        static void MoveCopy(string source, string target, bool copy)
        {
            string src = PathUtil.Long(source);
            string dst = PathUtil.Long(target);
            if (copy)
            {
                File.Copy(src, dst, false);
                return;
            }
            try
            {
                File.Move(src, dst);
            }
            catch (UnauthorizedAccessException)
            {
                FileAttributes attr = File.GetAttributes(src);
                if ((attr & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(src, attr & ~FileAttributes.ReadOnly);
                    File.Move(src, dst);
                }
                else throw;
            }
        }

        void BuildStats(List<PlanItem> plan)
        {
            foreach (PlanItem item in plan)
            {
                if (item.Action == SortAction.Move || item.Action == SortAction.Copy) _result.SortedFiles++;
                else if (item.Action == SortAction.Duplicate) _result.Duplicates++;
                else if (item.Action == SortAction.Skip || item.Action == SortAction.AlreadyInPlace) _result.Skipped++;
                if (item.Error != null) _result.Errors++;

                if (item.File != null && item.File.HasDate && item.Action != SortAction.Skip)
                {
                    string key = item.File.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                    if (_result.ByMonth.ContainsKey(key)) _result.ByMonth[key]++;
                    else _result.ByMonth[key] = 1;
                }
            }
        }
    }
}
