using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PhotoSorter
{
    public enum FileKind { Photo, Raw, Video, Other }

    public sealed class MediaFile
    {
        public string FullPath = "";
        public string Dir = "";
        public string Name = "";
        public string BaseName = "";
        public string Ext = "";
        public long Size;
        public FileKind Kind;
        public DateTime Date = DateTime.MinValue;
        public bool HasDate;
        public string DateSource = "";
        public bool HasTime;
        public string Hash;
    }

    public sealed class SortOptions
    {
        public string Source = "";
        public string Destination = "";
        public bool Copy;
        public bool Rename = true;
        public string NameMask = "{name}_{date}_{time}";
        public bool IncludeRaw = true;
        public bool IncludeVideo = true;
        public bool SeparateNoDate;
        public bool SeparateScreenshots;
        public bool SeparateVideo;
        public bool CheckArchive = true;
    }

    public class ProgressInfo
    {
        public double Percent;
        public string Status = "";
        public string LogLine;
        public bool IsError;
    }

    public static class PathUtil
    {
        public static string Long(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.Length >= 248 && !path.StartsWith(@"\\?\"))
            {
                if (path.StartsWith(@"\\")) return @"\\?\UNC\" + path.Substring(2);
                return @"\\?\" + path;
            }
            return path;
        }

        public static bool IsUnder(string child, string parent)
        {
            if (string.IsNullOrEmpty(child) || string.IsNullOrEmpty(parent)) return false;
            return child.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static string SafeName(string name, int maxLength)
        {
            if (string.IsNullOrEmpty(name)) return "photo";
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                if (c < 32) { sb.Append('_'); continue; }
                if (c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|') sb.Append('_');
                else sb.Append(c);
            }
            string n = sb.ToString().Trim().TrimEnd('.');
            if (n.Length > maxLength) n = n.Substring(0, maxLength).TrimEnd(' ', '.', '_');
            if (n.Length == 0) return "photo";
            return n;
        }

        public static void EnsureDir(string dir)
        {
            string lp = Long(dir);
            if (!Directory.Exists(lp)) Directory.CreateDirectory(lp);
        }

        public static bool FileExists(string path)
        {
            try { return File.Exists(Long(path)); }
            catch { return false; }
        }

        public static long FileLength(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(Long(path));
                return fi.Exists ? fi.Length : -1;
            }
            catch { return -1; }
        }
    }

    public static class Exif
    {
        static readonly string[] Formats = new string[]
        {
            "yyyy:MM:dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy:MM:dd HH:mm",
            "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.fffffff", "yyyy:MM:dd", "yyyy-MM-dd",
            "dd.MM.yyyy HH:mm:ss", "dd.MM.yyyy"
        };

        public static bool ParseDate(string text, out DateTime date)
        {
            date = DateTime.MinValue;
            if (string.IsNullOrEmpty(text)) return false;
            string v = text.Trim('\0').Trim();
            if (v.Length == 0) return false;
            v = Regex.Replace(v, @"\s+", " ");
            v = v.Replace('/', '-');

            DateTime parsed;
            if (DateTime.TryParseExact(v, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                if (parsed.Year < 1900 || parsed.Year > DateTime.Now.Year + 1) return false;
                date = parsed;
                return true;
            }
            if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                if (parsed.Year < 1900 || parsed.Year > DateTime.Now.Year + 1) return false;
                date = parsed;
                return true;
            }
            return false;
        }

        // EXIF через GDI+ (JPG, TIFF, PNG без EXIF не мешает)
        public static bool TryImageDate(string file, out DateTime date)
        {
            date = DateTime.MinValue;
            Image img = null;
            try
            {
                img = Image.FromFile(file);
                int[] ids = new int[] { 0x9003, 0x9004, 0x0132 };
                foreach (int id in ids)
                {
                    foreach (PropertyItem pi in img.PropertyItems)
                    {
                        if (pi.Id != id) continue;
                        string text = Encoding.ASCII.GetString(pi.Value);
                        if (ParseDate(text, out date)) return true;
                        break;
                    }
                }
                return false;
            }
            catch { return false; }
            finally { if (img != null) img.Dispose(); }
        }

        // EXIF из TIFF-контейнера (RAW: ARW, CR2, NEF, ORF, RW2, DNG...)
        public static bool TryTiffDate(string file, out DateTime date)
        {
            date = DateTime.MinValue;
            try
            {
                using (FileStream fs = new FileStream(PathUtil.Long(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    byte[] head = br.ReadBytes(8);
                    if (head.Length < 8) return false;
                    bool le;
                    if (head[0] == 0x49 && head[1] == 0x49) le = true;
                    else if (head[0] == 0x4D && head[1] == 0x4D) le = false;
                    else return false;

                    long ifd0 = le
                        ? (long)BitConverter.ToUInt32(head, 4)
                        : (((long)head[4] << 24) | ((long)head[5] << 16) | ((long)head[6] << 8) | (long)head[7]);

                    long len = fs.Length;
                    if (ifd0 < 8 || ifd0 >= len) return false;

                    Dictionary<string, string> tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    ReadIfd(br, le, ifd0, tags);

                    string exifIfdText;
                    if (tags.TryGetValue("ExifIfd", out exifIfdText))
                    {
                        long sub;
                        if (long.TryParse(exifIfdText, out sub) && sub > 0 && sub < len)
                        {
                            Dictionary<string, string> sub2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            ReadIfd(br, le, sub, sub2);
                            foreach (KeyValuePair<string, string> kv in sub2)
                                if (!tags.ContainsKey(kv.Key)) tags[kv.Key] = kv.Value;
                        }
                    }

                    string[] order = new string[] { "DateTimeOriginal", "DateTimeDigitized", "DateTime" };
                    foreach (string key in order)
                    {
                        string val;
                        if (tags.TryGetValue(key, out val) && ParseDate(val, out date)) return true;
                    }
                    return false;
                }
            }
            catch { return false; }
        }

        static void ReadIfd(BinaryReader br, bool le, long offset, Dictionary<string, string> tags)
        {
            if (offset < 8 || offset >= br.BaseStream.Length) return;
            br.BaseStream.Position = offset;
            int count = ReadU16(br, le);
            if (count <= 0 || count > 512) return;
            for (int i = 0; i < count; i++)
            {
                int tag = ReadU16(br, le);
                ReadU16(br, le);              // тип
                long cnt = ReadU32(br, le);
                long val = ReadU32(br, le);
                if (tag == 0x8769) tags["ExifIfd"] = val.ToString(CultureInfo.InvariantCulture);
                else if (tag == 0x9003) tags["DateTimeOriginal"] = ReadAsciiAt(br, val, cnt);
                else if (tag == 0x9004) { if (!tags.ContainsKey("DateTimeDigitized")) tags["DateTimeDigitized"] = ReadAsciiAt(br, val, cnt); }
                else if (tag == 0x0132) { if (!tags.ContainsKey("DateTime")) tags["DateTime"] = ReadAsciiAt(br, val, cnt); }
            }
        }

        static string ReadAsciiAt(BinaryReader br, long offset, long count)
        {
            if (offset <= 0 || count <= 0 || count > 8192) return null;
            long pos = br.BaseStream.Position;
            try
            {
                br.BaseStream.Position = offset;
                byte[] bytes = br.ReadBytes((int)count);
                return Encoding.ASCII.GetString(bytes);
            }
            finally { br.BaseStream.Position = pos; }
        }

        static int ReadU16(BinaryReader br, bool le)
        {
            byte[] b = br.ReadBytes(2);
            if (b.Length < 2) throw new EndOfStreamException();
            return le ? BitConverter.ToUInt16(b, 0) : (b[0] << 8) | b[1];
        }

        static long ReadU32(BinaryReader br, bool le)
        {
            byte[] b = br.ReadBytes(4);
            if (b.Length < 4) throw new EndOfStreamException();
            return le ? BitConverter.ToUInt32(b, 0)
                      : (((long)b[0] << 24) | ((long)b[1] << 16) | ((long)b[2] << 8) | (long)b[3]);
        }

        // Свойства файла из Проводника (HEIC, видео). Проводник отдаёт UTC.
        public static bool TryShellDate(string file, out DateTime date)
        {
            date = DateTime.MinValue;
            object shellObj = null;
            object folderObj = null;
            object itemObj = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return false;
                shellObj = Activator.CreateInstance(shellType);
                dynamic shell = shellObj;
                folderObj = shell.Namespace(Path.GetDirectoryName(file));
                if (folderObj == null) return false;
                dynamic folder = folderObj;
                itemObj = folder.ParseName(Path.GetFileName(file));
                if (itemObj == null) return false;
                dynamic item = itemObj;

                string[] props = new string[] { "System.Photo.DateTaken", "System.Media.DateEncoded", "System.Media.DateReleased" };
                foreach (string prop in props)
                {
                    object value = null;
                    try { value = item.ExtendedProperty(prop); }
                    catch { value = null; }
                    if (value == null) continue;

                    DateTime dt;
                    if (value is DateTime)
                    {
                        dt = (DateTime)value;
                        if (dt.Kind == DateTimeKind.Local)
                        {
                            // уже местное
                        }
                        else
                        {
                            if (dt.Kind == DateTimeKind.Unspecified) dt = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                            dt = dt.ToLocalTime();
                        }
                    }
                    else
                    {
                        if (!ParseDate(Convert.ToString(value, CultureInfo.InvariantCulture), out dt)) continue;
                    }
                    if (dt.Year < 1900 || dt.Year > DateTime.Now.Year + 1) continue;
                    date = dt;
                    return true;
                }
                return false;
            }
            catch { return false; }
            finally
            {
                Release(itemObj);
                Release(folderObj);
                Release(shellObj);
            }
        }

        static void Release(object com)
        {
            if (com == null) return;
            try { if (Marshal.IsComObject(com)) Marshal.ReleaseComObject(com); }
            catch { }
        }

        public static bool TryFileDate(string file, out DateTime date)
        {
            date = DateTime.MinValue;
            try
            {
                FileInfo fi = new FileInfo(PathUtil.Long(file));
                DateTime c = fi.CreationTime;
                DateTime w = fi.LastWriteTime;
                DateTime d;
                if (c.Year >= 1900 && w.Year >= 1900) d = (c <= w) ? c : w;
                else if (c.Year >= 1900) d = c;
                else d = w;
                if (d.Year < 1900 || d.Year > DateTime.Now.Year + 1) return false;
                date = d;
                return true;
            }
            catch { return false; }
        }
    }
}
