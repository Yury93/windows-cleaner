using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WindowsCleaner
{
    class LeftItem
    {
        public string Path;
        public long Size;
        public DateTime Modified;
    }

    /// <summary>
    /// Finds folders left behind by uninstalled programs: snapshots of the folder tree,
    /// comparison with the current state, and a scan for large folders.
    /// The snapshot folder and the roots are injected so tests can use temporary folders.
    /// </summary>
    class Leftovers
    {
        public const long MinSize = 100L * 1024 * 1024;

        readonly string snapDir;
        readonly Func<List<string>> rootsProvider;
        readonly long minSize;

        public Leftovers(string snapDir, Func<List<string>> rootsProvider)
            : this(snapDir, rootsProvider, MinSize)
        {
        }

        public Leftovers(string snapDir, Func<List<string>> rootsProvider, long minSize)
        {
            this.snapDir = snapDir;
            this.rootsProvider = rootsProvider;
            this.minSize = minSize;
        }

        public static List<string> DefaultRoots()
        {
            List<string> r = new List<string>();
            AddExisting(r, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddExisting(r, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            AddExisting(r, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            AddExisting(r, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            AddExisting(r, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs)) AddExisting(r, Path.Combine(docs, "My Games"));
            foreach (string sa in Steam.Libraries()) AddExisting(r, Path.Combine(sa, "common"));
            return r;
        }

        static void AddExisting(List<string> list, string p)
        {
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !list.Contains(p)) list.Add(p);
        }

        void EnsureSnapDir()
        {
            Directory.CreateDirectory(snapDir);
        }

        List<string> Roots()
        {
            return rootsProvider();
        }

        static bool SkipName(string path)
        {
            string n = Path.GetFileName(path);
            return string.Equals(n, "WindowsApps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(n, "WindowsCleaner", StringComparison.OrdinalIgnoreCase)
                || string.Equals(n, "Temp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(n, "CrashDumps", StringComparison.OrdinalIgnoreCase);
        }

        static void Walk(string dir, int depth, int maxDepth, List<string> outList, Func<bool> cancelled)
        {
            if (depth > maxDepth || cancelled()) return;
            try
            {
                foreach (string d in Directory.EnumerateDirectories(dir))
                {
                    if (cancelled()) return;
                    try
                    {
                        if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch { continue; }
                    if (SkipName(d)) continue;
                    outList.Add(d);
                    Walk(d, depth + 1, maxDepth, outList, cancelled);
                }
            }
            catch { }
        }

        public List<string> CurrentDirs(Func<bool> cancelled)
        {
            List<string> all = new List<string>();
            foreach (string root in Roots())
            {
                if (cancelled()) break;
                Walk(root, 1, 6, all, cancelled);
            }
            return all;
        }

        public string SnapFile(DateTime d)
        {
            return Path.Combine(snapDir, "snap-" + d.ToString("yyyy-MM-dd") + ".txt");
        }

        public void TakeSnapshot(Func<bool> cancelled)
        {
            EnsureSnapDir();
            string f = SnapFile(DateTime.Now);
            if (File.Exists(f)) return;
            List<string> dirs = CurrentDirs(cancelled);
            StringBuilder sb = new StringBuilder();
            foreach (string d in dirs)
            {
                if (cancelled()) return;
                sb.AppendLine(d);
            }
            File.WriteAllText(f, sb.ToString(), Encoding.UTF8);
        }

        public List<DateTime> SnapshotDates()
        {
            List<DateTime> res = new List<DateTime>();
            try
            {
                EnsureSnapDir();
                foreach (string f in Directory.GetFiles(snapDir, "snap-*.txt"))
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    DateTime d;
                    if (name.Length > 5 && DateTime.TryParseExact(name.Substring(5), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                        res.Add(d);
                }
            }
            catch { }
            res.Sort();
            return res;
        }

        public List<LeftItem> NewSince(DateTime date, Func<bool> cancelled)
        {
            string f = SnapFile(date);
            Dictionary<string, bool> old = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(f))
            {
                foreach (string line in File.ReadAllLines(f))
                {
                    if (!string.IsNullOrWhiteSpace(line)) old[line.Trim()] = true;
                }
            }

            List<string> current = CurrentDirs(cancelled);
            List<string> fresh = new List<string>();
            foreach (string d in current)
            {
                if (cancelled()) break;
                if (!old.ContainsKey(d)) fresh.Add(d);
            }

            List<string> top = new List<string>();
            foreach (string d in fresh)
            {
                bool nested = false;
                foreach (string t in top)
                {
                    if (d.StartsWith(t + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { nested = true; break; }
                }
                if (!nested) top.Add(d);
            }

            List<LeftItem> res = new List<LeftItem>();
            foreach (string d in top)
            {
                if (cancelled()) break;
                long size = Measure(d, 0);
                if (size < minSize) continue;
                LeftItem it = new LeftItem();
                it.Path = d;
                it.Size = size;
                try { it.Modified = Directory.GetLastWriteTime(d); }
                catch { it.Modified = DateTime.MinValue; }
                res.Add(it);
            }
            res.Sort(delegate(LeftItem a, LeftItem b) { return b.Size.CompareTo(a.Size); });
            return res;
        }

        public List<LeftItem> BigFolders(Func<bool> cancelled)
        {
            List<LeftItem> res = new List<LeftItem>();
            foreach (string root in Roots())
            {
                if (cancelled()) break;
                try
                {
                    foreach (string d in Directory.EnumerateDirectories(root))
                    {
                        if (cancelled()) break;
                        try
                        {
                            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                        }
                        catch { continue; }
                        if (SkipName(d)) continue;
                        long size = Measure(d, 0);
                        if (size < minSize) continue;
                        LeftItem it = new LeftItem();
                        it.Path = d;
                        it.Size = size;
                        try { it.Modified = Directory.GetLastWriteTime(d); }
                        catch { it.Modified = DateTime.MinValue; }
                        res.Add(it);
                    }
                }
                catch { }
            }
            res.Sort(delegate(LeftItem a, LeftItem b) { return b.Size.CompareTo(a.Size); });
            if (res.Count > 100) res.RemoveRange(100, res.Count - 100);
            return res;
        }

        static long Measure(string dir, int depth)
        {
            long total = 0;
            if (depth > 64) return 0;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir))
                {
                    try { total += new FileInfo(f).Length; }
                    catch { }
                }
                foreach (string d in Directory.EnumerateDirectories(dir))
                {
                    try
                    {
                        if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch { continue; }
                    total += Measure(d, depth + 1);
                }
            }
            catch { }
            return total;
        }

        public static bool ToRecycleBin(List<string> paths)
        {
            if (paths == null || paths.Count == 0) return false;
            try
            {
                ShellNative.SHFILEOPSTRUCT op = new ShellNative.SHFILEOPSTRUCT();
                op.wFunc = 3;
                op.pFrom = string.Join("\0", paths.ToArray()) + "\0\0";
                op.fFlags = 0x40 | 0x10 | 0x400;
                return ShellNative.SHFileOperation(ref op) == 0;
            }
            catch { return false; }
        }
    }
}
