using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PhotoSorter
{
    public sealed class EmptyScanResult
    {
        public int Scanned;
        public List<string> Empty = new List<string>();
    }

    public sealed class EmptyDeleteResult
    {
        public int Scanned;
        public List<string> Removed = new List<string>();
        public List<string> Errors = new List<string>();
        public List<string> NotDeleted = new List<string>();
        public List<string> StillEmpty = new List<string>();
        public string Root = "";
        public string JournalPath = "";
        public string ReportPath = "";
        public DateTime Started = DateTime.Now;
        public DateTime Finished = DateTime.Now;
        public bool Cancelled;
    }

    public sealed class EmptyEngine
    {
        static readonly string[] SkipNames = { "$RECYCLE.BIN", "System Volume Information", "$Recycle.Bin", "RECYCLER" };

        public volatile bool CancelRequested;

        public static bool IsServiceName(string name)
        {
            return Array.IndexOf(SkipNames, name) >= 0;
        }

        sealed class DirNode
        {
            public string Path;
            public int Files;
            public List<string> Children = new List<string>();
        }

        List<DirNode> Walk(string root, int[] progressCount, IProgress<ProgressInfo> progress)
        {
            List<DirNode> nodes = new List<DirNode>();
            Dictionary<string, DirNode> byPath = new Dictionary<string, DirNode>(StringComparer.OrdinalIgnoreCase);
            Queue<string> queue = new Queue<string>();
            queue.Enqueue(root);
            int guard = 0;
            DateTime lastReport = DateTime.MinValue;
            while (queue.Count > 0 && guard < 500000)
            {
                guard++;
                string cur = queue.Dequeue();
                if (progress != null && (DateTime.UtcNow - lastReport).TotalMilliseconds >= 150)
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(new ProgressInfo { Percent = -1, Status = "Поиск пустых папок: просмотрено папок " + nodes.Count });
                }
                string[] files;
                try { files = Directory.GetFiles(PathUtil.Long(cur)); } catch { files = new string[0]; }
                string[] subs;
                try { subs = Directory.GetDirectories(PathUtil.Long(cur)); } catch { subs = new string[0]; }

                if (!byPath.ContainsKey(cur))
                {
                    DirNode node = new DirNode();
                    node.Path = cur;
                    node.Files = files.Length;
                    byPath[cur] = node;
                    nodes.Add(node);
                }
                else byPath[cur].Files = files.Length;

                foreach (string s in subs)
                {
                    string name = Path.GetFileName(s);
                    if (IsServiceName(name)) continue;
                    bool reparse = false;
                    try { reparse = (new DirectoryInfo(PathUtil.Long(s)).Attributes & FileAttributes.ReparsePoint) != 0; }
                    catch { reparse = true; }
                    if (reparse) continue;
                    if (!byPath.ContainsKey(s))
                    {
                        DirNode child = new DirNode();
                        child.Path = s;
                        byPath[s] = child;
                        nodes.Add(child);
                        byPath[cur].Children.Add(s);
                    }
                    queue.Enqueue(s);
                }
                if (progressCount != null) progressCount[0] = nodes.Count;
            }
            return nodes;
        }

        public EmptyScanResult Scan(string root)
        {
            return Scan(root, null);
        }

        public EmptyScanResult Scan(string root, IProgress<ProgressInfo> progress)
        {
            EmptyScanResult result = new EmptyScanResult();
            List<DirNode> nodes = Walk(root, null, progress);
            Dictionary<string, DirNode> byPath = new Dictionary<string, DirNode>(StringComparer.OrdinalIgnoreCase);
            foreach (DirNode n in nodes) byPath[n.Path] = n;
            result.Scanned = Math.Max(0, nodes.Count - 1);

            List<DirNode> sorted = nodes.OrderByDescending(n => n.Path.Length).ToList();
            HashSet<string> willRemove = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DirNode n in sorted)
            {
                if (n.Files > 0) continue;
                bool ok = true;
                foreach (string c in n.Children)
                {
                    if (!willRemove.Contains(c)) { ok = false; break; }
                }
                if (ok) willRemove.Add(n.Path);
            }
            result.Empty = willRemove.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            if (progress != null) progress.Report(new ProgressInfo { Percent = 100, Status = "Поиск завершён: пустых папок " + result.Empty.Count });
            return result;
        }

        public EmptyDeleteResult Delete(string root, IProgress<ProgressInfo> progress)
        {
            EmptyDeleteResult result = new EmptyDeleteResult();
            result.Root = root;
            result.Started = DateTime.Now;

            if (progress != null) progress.Report(new ProgressInfo { Percent = -1, Status = "Поиск пустых папок..." });
            List<DirNode> nodes = Walk(root, null, progress);
            result.Scanned = Math.Max(0, nodes.Count - 1);
            if (progress != null) progress.Report(new ProgressInfo { Percent = 5, Status = "Удаление пустых папок: 0 из " + Math.Max(0, nodes.Count - 1) });

            List<DirNode> sorted = nodes.OrderByDescending(n => n.Path.Length).ToList();
            int i = 0;
            DateTime lastReport = DateTime.MinValue;
            foreach (DirNode n in sorted)
            {
                if (CancelRequested) { result.Cancelled = true; break; }
                i++;
                if (progress != null && ((DateTime.UtcNow - lastReport).TotalMilliseconds >= 120 || i == sorted.Count))
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(new ProgressInfo { Percent = 5 + 85.0 * i / Math.Max(1, sorted.Count),
                        Status = "Удаление пустых папок: " + i + " из " + sorted.Count + " · удалено: " + result.Removed.Count });
                }

                string name = Path.GetFileName(n.Path);
                if (IsServiceName(name)) continue;
                int count = -1;
                try { count = Directory.GetFileSystemEntries(PathUtil.Long(n.Path)).Length; }
                catch { count = -1; }
                if (count != 0) continue;
                try
                {
                    Directory.Delete(PathUtil.Long(n.Path), false);
                    result.Removed.Add(n.Path);
                }
                catch (Exception ex)
                {
                    result.Errors.Add(n.Path + " — " + ex.Message);
                }
            }

            if (progress != null) progress.Report(new ProgressInfo { Percent = 95, Status = "Проверка результата..." });
            foreach (string p in result.Removed)
            {
                try { if (Directory.Exists(PathUtil.Long(p))) result.NotDeleted.Add(p); }
                catch { }
            }
            result.StillEmpty = Scan(root).Empty;

            result.Finished = DateTime.Now;
            if (progress != null) progress.Report(new ProgressInfo { Percent = 100, Status = "Готово" });
            return result;
        }
    }
}
