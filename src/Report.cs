using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PhotoSorter
{
    public static class ReportWriter
    {
        const string Css =
            "body{font-family:'Segoe UI',Arial,sans-serif;margin:28px;color:#1f2328;background:#fbfbfb}" +
            "h1{font-size:22px;margin:0 0 4px}h2{font-size:17px;margin:26px 0 8px}" +
            ".sub{color:#6a737d;margin:0 0 18px}" +
            "table{border-collapse:collapse;background:#fff;box-shadow:0 1px 2px rgba(0,0,0,.06);margin-bottom:8px}" +
            "th,td{border:1px solid #e1e4e8;padding:6px 10px;font-size:14px;text-align:left;vertical-align:top}" +
            "th{background:#f6f8fa;font-weight:600;white-space:nowrap}" +
            "code{font-family:Consolas,monospace;font-size:13px;word-break:break-all}" +
            ".ok{color:#22863a;font-weight:600}.bad{color:#cb2431;font-weight:600}.warn{color:#b08800;font-weight:600}" +
            ".num{text-align:right;white-space:nowrap}.muted{color:#6a737d}";

        static string H(string s)
        {
            return System.Net.WebUtility.HtmlEncode(s ?? "");
        }

        static string Csv(string s)
        {
            if (s == null) s = "";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        static void WriteText(string path, string text)
        {
            PathUtil.EnsureDir(Path.GetDirectoryName(path));
            File.WriteAllText(PathUtil.Long(path), text, new UTF8Encoding(true));
        }

        public static void WriteJournal(IEnumerable<string> header, IEnumerable<string[]> rows, string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Join(";", header.Select(Csv).ToArray()));
            foreach (string[] row in rows)
                sb.AppendLine(string.Join(";", row.Select(Csv).ToArray()));
            WriteText(path, sb.ToString());
        }

        public static string ActionText(SortAction a)
        {
            switch (a)
            {
                case SortAction.Move: return "Перемещено";
                case SortAction.Copy: return "Скопировано";
                case SortAction.Duplicate: return "Дубль";
                case SortAction.AlreadyInPlace: return "Уже на месте";
                default: return "Пропуск";
            }
        }

        public static void WriteSortJournal(SortResult res, string path)
        {
            List<string[]> rows = new List<string[]>();
            foreach (PlanItem item in res.Items)
            {
                if (item.Action == SortAction.Skip) continue;
                rows.Add(new string[]
                {
                    item.File.FullPath,
                    item.Target,
                    item.Error != null ? "Ошибка" : ActionText(item.Action),
                    item.File.HasDate ? item.File.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "",
                    item.File.DateSource,
                    item.File.Size.ToString(CultureInfo.InvariantCulture),
                    item.File.Hash ?? "",
                    item.Error ?? item.Note
                });
            }
            WriteJournal(new string[] { "Исходный файл", "Куда", "Действие", "Дата снимка", "Источник даты", "Размер", "SHA256", "Примечание" }, rows, path);
        }

        public static void WriteSortReport(SortResult res, SortOptions opt, string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\">");
            sb.Append("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
            sb.Append("<title>Отчёт о сортировке фотографий</title><style>").Append(Css).Append("</style></head><body>");
            sb.Append("<h1>Сортировка фотографий</h1>");
            sb.Append("<p class=\"sub\">Отчёт сформирован: ").Append(res.Finished.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
            sb.Append(" · заняло ").Append(Math.Max(1, (int)(res.Finished - res.Started).TotalSeconds)).Append(" с</p>");

            sb.Append("<table>");
            sb.Append("<tr><th>Откуда</th><td><code>").Append(H(res.Source)).Append("</code></td></tr>");
            sb.Append("<tr><th>Куда</th><td><code>").Append(H(res.Destination)).Append("</code></td></tr>");
            sb.Append("<tr><th>Найдено файлов</th><td class=\"num\">").Append(res.Total).Append("</td></tr>");
            sb.Append("<tr><th>Разложено по датам</th><td class=\"num\">").Append(res.SortedFiles).Append("</td></tr>");
            sb.Append("<tr><th>Дубликатов</th><td class=\"num\">").Append(res.Duplicates).Append("</td></tr>");
            sb.Append("<tr><th>Пропущено</th><td class=\"num\">").Append(res.Skipped).Append("</td></tr>");
            sb.Append("<tr><th>Ошибок</th><td class=\"num\">").Append(res.Errors).Append("</td></tr>");
            if (res.Cancelled) sb.Append("<tr><th>Замечание</th><td><span class=\"warn\">обработка прервана пользователем</span></td></tr>");
            sb.Append("</table>");

            if (res.ByMonth.Count > 0)
            {
                sb.Append("<h2>По месяцам</h2><table><tr><th>Месяц</th><th class=\"num\">Файлов</th></tr>");
                foreach (KeyValuePair<string, int> kv in res.ByMonth)
                    sb.Append("<tr><td>").Append(H(kv.Key)).Append("</td><td class=\"num\">").Append(kv.Value).Append("</td></tr>");
                sb.Append("</table>");
            }

            List<PlanItem> dups = res.Items.Where(x => x.Action == SortAction.Duplicate).ToList();
            sb.Append("<h2>Дубликаты (").Append(dups.Count).Append(")</h2>");
            if (dups.Count == 0)
            {
                sb.Append("<p class=\"muted\">Точных копий не найдено.</p>");
            }
            else
            {
                sb.Append("<table><tr><th>Файл</th><th>Куда</th><th>Совпадает с</th></tr>");
                foreach (PlanItem d in dups.Take(500))
                    sb.Append("<tr><td><code>").Append(H(d.File.FullPath)).Append("</code></td><td><code>")
                      .Append(H(Path.GetFileName(d.Target))).Append("</code></td><td class=\"muted\">").Append(H(d.Note)).Append("</td></tr>");
                sb.Append("</table>");
                if (dups.Count > 500) sb.Append("<p class=\"muted\">Показаны первые 500 из ").Append(dups.Count).Append(".</p>");
            }

            List<PlanItem> moved = res.Items.Where(x => x.Action == SortAction.Move || x.Action == SortAction.Copy).ToList();
            if (moved.Count > 0)
            {
                sb.Append("<h2>Разложенные файлы (").Append(moved.Count).Append(")</h2><table><tr><th>Файл</th><th>Дата</th><th>Новое имя</th></tr>");
                foreach (PlanItem m in moved.Take(300))
                    sb.Append("<tr><td><code>").Append(H(m.File.Name)).Append("</code></td><td>")
                      .Append(m.File.HasDate ? m.File.Date.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) : "—").Append("</td><td><code>")
                      .Append(H(Path.GetFileName(m.Target))).Append("</code></td></tr>");
                sb.Append("</table>");
                if (moved.Count > 300) sb.Append("<p class=\"muted\">Показаны первые 300 из ").Append(moved.Count).Append(".</p>");
            }

            if (res.ErrorMessages.Count > 0)
            {
                sb.Append("<h2>Ошибки</h2><table><tr><th>Сообщение</th></tr>");
                foreach (string e in res.ErrorMessages) sb.Append("<tr><td><code>").Append(H(e)).Append("</code></td></tr>");
                sb.Append("</table>");
            }

            if (!string.IsNullOrEmpty(res.JournalPath))
            {
                sb.Append("<h2>Журнал</h2><p><code>").Append(H(res.JournalPath)).Append("</code></p>");
            }
            sb.Append("</body></html>");
            WriteText(path, sb.ToString());
        }

        public static void WriteShotsJournal(ScreenshotMoveResult res, string path)
        {
            List<string[]> rows = new List<string[]>();
            foreach (ScreenshotItem it in res.Items)
            {
                rows.Add(new string[]
                {
                    it.FullPath,
                    it.Target,
                    res.Copy ? "Скопировано" : "Перемещено",
                    it.FileDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    "Файл",
                    it.Size.ToString(CultureInfo.InvariantCulture),
                    "",
                    "скриншот: " + it.Reason
                });
            }
            WriteJournal(new string[] { "Исходный файл", "Куда", "Действие", "Дата снимка", "Источник даты", "Размер", "SHA256", "Примечание" }, rows, path);
        }

        public static void WriteShotsReport(ScreenshotMoveResult res, string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\">");
            sb.Append("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
            sb.Append("<title>Отчёт: скриншоты</title><style>").Append(Css).Append("</style></head><body>");
            sb.Append("<h1>Скриншоты</h1>");
            sb.Append("<p class=\"sub\">Отчёт сформирован: ").Append(res.Finished.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)).Append("</p>");

            sb.Append("<table>");
            sb.Append("<tr><th>Откуда</th><td><code>").Append(H(res.Source)).Append("</code></td></tr>");
            sb.Append("<tr><th>Куда</th><td><code>").Append(H(res.Destination)).Append("</code></td></tr>");
            sb.Append("<tr><th>Режим</th><td>").Append(res.Copy ? "копирование" : "перемещение").Append(res.ByMonth ? ", по годам-месяцам" : ", в одну папку").Append("</td></tr>");
            sb.Append("<tr><th>Найдено скриншотов</th><td class=\"num\">").Append(res.Total).Append("</td></tr>");
            sb.Append("<tr><th>").Append(res.Copy ? "Скопировано" : "Перенесено").Append("</th><td class=\"num\">").Append(res.Moved).Append("</td></tr>");
            sb.Append("<tr><th>Ошибок</th><td class=\"num\">").Append(res.Errors).Append("</td></tr>");
            if (res.Cancelled) sb.Append("<tr><th>Замечание</th><td><span class=\"warn\">обработка прервана пользователем</span></td></tr>");
            sb.Append("</table>");

            sb.Append("<h2>Файлы (").Append(res.Items.Count).Append(")</h2>");
            if (res.Items.Count == 0) sb.Append("<p class=\"muted\">Ничего не переносилось.</p>");
            else
            {
                sb.Append("<table><tr><th class=\"num\">#</th><th>Файл</th><th>Куда</th><th>Почему скриншот</th></tr>");
                int n = 0;
                foreach (ScreenshotItem it in res.Items)
                {
                    n++;
                    sb.Append("<tr><td class=\"num\">").Append(n).Append("</td><td><code>").Append(H(it.Name)).Append("</code></td><td><code>")
                      .Append(H(Path.GetFileName(it.Target))).Append("</code></td><td class=\"muted\">").Append(H(it.Reason)).Append("</td></tr>");
                }
                sb.Append("</table>");
            }

            if (res.ErrorMessages.Count > 0)
            {
                sb.Append("<h2>Ошибки</h2><table><tr><th>Сообщение</th></tr>");
                foreach (string e in res.ErrorMessages) sb.Append("<tr><td><code>").Append(H(e)).Append("</code></td></tr>");
                sb.Append("</table>");
            }

            if (!string.IsNullOrEmpty(res.JournalPath))
                sb.Append("<h2>Журнал</h2><p><code>").Append(H(res.JournalPath)).Append("</code></p>");
            sb.Append("</body></html>");
            WriteText(path, sb.ToString());
        }

        public static void WriteEmptyJournal(EmptyDeleteResult res, string path)
        {
            List<string[]> rows = res.Removed.Select(p => new string[] { p }).ToList();
            WriteJournal(new string[] { "Удалённая папка" }, rows, path);
        }

        public static void WriteEmptyReport(EmptyDeleteResult res, string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\">");
            sb.Append("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
            sb.Append("<title>Отчёт: удаление пустых папок</title><style>").Append(Css).Append("</style></head><body>");
            sb.Append("<h1>Удаление пустых папок</h1>");
            sb.Append("<p class=\"sub\">Отчёт сформирован: ").Append(res.Finished.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)).Append("</p>");

            sb.Append("<table>");
            sb.Append("<tr><th>Папка</th><td><code>").Append(H(res.Root)).Append("</code></td></tr>");
            sb.Append("<tr><th>Просмотрено вложенных папок</th><td class=\"num\">").Append(res.Scanned).Append("</td></tr>");
            sb.Append("<tr><th>Удалено пустых папок</th><td class=\"num\">").Append(res.Removed.Count).Append("</td></tr>");
            sb.Append("<tr><th>Ошибок</th><td class=\"num\">").Append(res.Errors.Count).Append("</td></tr>");
            sb.Append("<tr><th>Проверка: удалённые папки</th><td>");
            sb.Append(res.NotDeleted.Count == 0
                ? "<span class=\"ok\">OK — на диске не осталось</span>"
                : "<span class=\"bad\">" + res.NotDeleted.Count + " шт. остались</span>");
            sb.Append("</td></tr><tr><th>Проверка: осталось пустых</th><td>");
            sb.Append(res.StillEmpty.Count == 0
                ? "<span class=\"ok\">OK — пустых больше нет</span>"
                : "<span class=\"warn\">осталось " + res.StillEmpty.Count + "</span>");
            sb.Append("</td></tr></table>");

            if (res.Removed.Count > 0)
            {
                Dictionary<string, int> top = new Dictionary<string, int>();
                foreach (string p in res.Removed)
                {
                    string rel = p.Length > res.Root.Length ? p.Substring(res.Root.Length).TrimStart('\\') : p;
                    string first = rel.Split('\\')[0];
                    if (first.Length == 0) first = "(корень)";
                    if (top.ContainsKey(first)) top[first]++; else top[first] = 1;
                }
                sb.Append("<h2>Где удалено</h2><table><tr><th>Папка верхнего уровня</th><th class=\"num\">Удалено</th></tr>");
                foreach (string k in top.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    sb.Append("<tr><td><code>").Append(H(k)).Append("</code></td><td class=\"num\">").Append(top[k]).Append("</td></tr>");
                sb.Append("</table>");
            }

            sb.Append("<h2>Удалённые папки (").Append(res.Removed.Count).Append(")</h2>");
            if (res.Removed.Count == 0) sb.Append("<p class=\"muted\">Пустых папок не было.</p>");
            else
            {
                sb.Append("<table><tr><th class=\"num\">#</th><th>Путь</th></tr>");
                int n = 0;
                foreach (string p in res.Removed)
                {
                    n++;
                    sb.Append("<tr><td class=\"num\">").Append(n).Append("</td><td><code>").Append(H(p)).Append("</code></td></tr>");
                }
                sb.Append("</table>");
            }

            if (res.Errors.Count > 0)
            {
                sb.Append("<h2>Ошибки</h2><table><tr><th>Сообщение</th></tr>");
                foreach (string e in res.Errors) sb.Append("<tr><td><code>").Append(H(e)).Append("</code></td></tr>");
                sb.Append("</table>");
            }

            if (res.StillEmpty.Count > 0 || res.NotDeleted.Count > 0)
            {
                sb.Append("<h2>Что требует внимания</h2><table><tr><th>Путь</th><th>Почему</th></tr>");
                foreach (string p in res.NotDeleted)
                    sb.Append("<tr><td><code>").Append(H(p)).Append("</code></td><td>должна была удалиться, но осталась</td></tr>");
                foreach (string p in res.StillEmpty)
                    sb.Append("<tr><td><code>").Append(H(p)).Append("</code></td><td>осталась пустой</td></tr>");
                sb.Append("</table>");
            }

            if (!string.IsNullOrEmpty(res.JournalPath))
                sb.Append("<h2>Журнал</h2><p><code>").Append(H(res.JournalPath)).Append("</code></p>");
            sb.Append("</body></html>");
            WriteText(path, sb.ToString());
        }
    }
}
