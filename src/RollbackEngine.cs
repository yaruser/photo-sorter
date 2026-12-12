using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PhotoSorter
{
    public sealed class RollbackResult
    {
        public int Restored;
        public int Deleted;
        public int Skipped;
        public int Errors;
        public List<string> Messages = new List<string>();
        public string JournalPath = "";
    }

    public static class RollbackEngine
    {
        public static List<string[]> ReadCsv(string path)
        {
            List<string[]> rows = new List<string[]>();
            if (!File.Exists(PathUtil.Long(path))) return rows;
            string text = File.ReadAllText(PathUtil.Long(path), Encoding.UTF8);

            // разделитель может быть «;» (пишет приложение) или «,» (старые журналы PowerShell)
            char delimiter = DetectDelimiter(text);

            List<string> fields = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { cur.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else cur.Append(c);
                }
                else if (c == '"') inQuotes = true;
                else if (c == delimiter) { fields.Add(cur.ToString()); cur.Length = 0; }
                else if (c == '\r') { }
                else if (c == '\n')
                {
                    fields.Add(cur.ToString());
                    cur.Length = 0;
                    rows.Add(fields.ToArray());
                    fields.Clear();
                }
                else cur.Append(c);
            }
            if (cur.Length > 0 || fields.Count > 0)
            {
                fields.Add(cur.ToString());
                rows.Add(fields.ToArray());
            }
            return rows;
        }

        static char DetectDelimiter(string text)
        {
            int semicolons = 0, commas = 0, tabs = 0;
            bool inQuotes = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"') { inQuotes = !inQuotes; continue; }
                if (inQuotes) continue;
                if (c == ';') semicolons++;
                else if (c == ',') commas++;
                else if (c == '\t') tabs++;
                else if (c == '\n') break;
            }
            if (semicolons > 0 && semicolons >= commas && semicolons >= tabs) return ';';
            if (tabs > 0 && tabs >= commas) return '\t';
            return ',';
        }

        public static RollbackResult Run(string journalPath, IProgress<ProgressInfo> progress)
        {
            RollbackResult result = new RollbackResult();
            result.JournalPath = journalPath;

            if (!File.Exists(PathUtil.Long(journalPath)))
            {
                result.Messages.Add("Журнал не найден: " + journalPath);
                result.Errors++;
                return result;
            }

            List<string[]> rows = ReadCsv(journalPath);
            int total = rows.Count;
            int done = 0;
            bool first = true;
            foreach (string[] row in rows)
            {
                done++;
                if (first) { first = false; continue; } // заголовок
                if (row.Length < 3) continue;
                string source = row[0];
                string target = row[1];
                string action = row[2];
                if (source.Length == 0 || target.Length == 0) continue;

                if (progress != null && done % 10 == 0)
                    progress.Report(new ProgressInfo { Percent = (int)(100.0 * done / Math.Max(1, total)), Status = "Возврат: " + done + " из " + total });

                try
                {
                    if (action == "Скопировано")
                    {
                        if (File.Exists(PathUtil.Long(target)))
                        {
                            File.Delete(PathUtil.Long(target));
                            result.Deleted++;
                        }
                        else result.Skipped++;
                        continue;
                    }

                    if (action == "Перемещено" || action == "Дубль")
                    {
                        if (!File.Exists(PathUtil.Long(target))) { result.Skipped++; continue; }
                        if (File.Exists(PathUtil.Long(source)))
                        {
                            result.Skipped++;
                            result.Messages.Add("место занято, пропуск: " + source);
                            continue;
                        }
                        PathUtil.EnsureDir(Path.GetDirectoryName(source));
                        File.Move(PathUtil.Long(target), PathUtil.Long(source));
                        result.Restored++;
                        continue;
                    }
                    result.Skipped++;
                }
                catch (Exception ex)
                {
                    result.Errors++;
                    result.Messages.Add(source + " — " + ex.Message);
                }
            }
            return result;
        }
    }
}
