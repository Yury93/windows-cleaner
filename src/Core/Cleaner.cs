using System;
using System.Collections.Generic;
using System.IO;

namespace WindowsCleaner
{
    /// <summary>
    /// Measures and deletes the contents of cleanup targets.
    /// The recycle bin is injected so this logic can be tested without touching the real one.
    /// </summary>
    class Cleaner
    {
        readonly IRecycleBin recycleBin;

        public Cleaner(IRecycleBin recycleBin)
        {
            this.recycleBin = recycleBin;
        }

        public long Measure(Target t)
        {
            if (t.Kind == TargetKind.RecycleBin) return recycleBin.Size();
            long total = 0;
            if (t.Paths == null) return 0;
            foreach (string dir in t.Paths)
            {
                if (!string.IsNullOrEmpty(dir)) total += MeasureDir(dir, t.Filter, 0);
            }
            return total;
        }

        static long MeasureDir(string dir, Func<string, bool> filter, int depth)
        {
            long total = 0;
            if (depth > 64 || !Directory.Exists(dir)) return 0;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir))
                {
                    if (filter != null && !filter(f)) continue;
                    try { total += new FileInfo(f).Length; }
                    catch { }
                }
                foreach (string d in Directory.EnumerateDirectories(dir))
                {
                    if (IsReparse(d)) continue;
                    total += MeasureDir(d, filter, depth + 1);
                }
            }
            catch { }
            return total;
        }

        static bool IsReparse(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        static bool HasFresh(string path, int minutes, int depth)
        {
            DateTime limit = DateTime.Now.AddMinutes(-minutes);
            try
            {
                if (File.Exists(path)) return File.GetLastWriteTime(path) > limit;

                foreach (string f in Directory.EnumerateFiles(path))
                {
                    try { if (File.GetLastWriteTime(f) > limit) return true; }
                    catch { }
                }
                if (depth <= 0) return false;
                foreach (string d in Directory.EnumerateDirectories(path))
                {
                    if (IsReparse(d)) continue;
                    if (HasFresh(d, minutes, depth - 1)) return true;
                }
            }
            catch { }
            return false;
        }

        public long Clean(Target t, List<string> errors)
        {
            if (t.Kind == TargetKind.RecycleBin)
            {
                long before = recycleBin.Size();
                recycleBin.Empty();
                long after = recycleBin.Size();
                return before > after ? before - after : 0;
            }

            long b = Measure(t);
            if (t.Paths == null) return 0;

            foreach (string dir in t.Paths)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                string[] entries;
                try { entries = Directory.GetFileSystemEntries(dir); }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(dir) + ": " + ex.Message);
                    continue;
                }

                foreach (string e in entries)
                {
                    if (t.Filter != null && !t.Filter(e)) continue;
                    if (IsReparse(e)) continue;
                    if (t.MinAgeMinutes > 0 && HasFresh(e, t.MinAgeMinutes, 2)) continue;
                    try { DeleteEntry(e); }
                    catch (Exception ex) { errors.Add(Path.GetFileName(e) + ": " + ex.Message); }
                }
            }

            long a = Measure(t);
            return b > a ? b - a : 0;
        }

        static void DeleteEntry(string path)
        {
            if (Directory.Exists(path))
            {
                ClearReadOnly(path, 0);
                Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }

        static void ClearReadOnly(string dir, int depth)
        {
            if (depth > 64) return;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir))
                {
                    try
                    {
                        FileAttributes at = File.GetAttributes(f);
                        if ((at & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, at & ~FileAttributes.ReadOnly);
                    }
                    catch { }
                }
                foreach (string d in Directory.EnumerateDirectories(dir))
                {
                    if (IsReparse(d)) continue;
                    ClearReadOnly(d, depth + 1);
                }
            }
            catch { }
        }
    }
}
