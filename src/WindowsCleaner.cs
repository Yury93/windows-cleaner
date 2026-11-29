using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowsCleaner
{
    enum TargetKind { Folder, RecycleBin }

    class Target
    {
        public string Id;
        public string Name;
        public string[] Paths;
        public bool NeedsAdmin;
        public TargetKind Kind = TargetKind.Folder;
        public Func<string, bool> Filter;
        public long Size;
        public int MinAgeMinutes;
        public bool AutoCheck = true;
    }

    static class Disk
    {
        public const long GB = 1073741824L;

        public static void Get(out long free, out long total)
        {
            string root = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrEmpty(root)) root = "C:\\";
            Get(root, out free, out total);
        }

        public static void Get(string root, out long free, out long total)
        {
            free = 0;
            total = 0;
            try
            {
                if (string.IsNullOrEmpty(root))
                {
                    root = Path.GetPathRoot(Environment.SystemDirectory);
                    if (string.IsNullOrEmpty(root)) root = "C:\\";
                }
                DriveInfo d = new DriveInfo(root);
                free = d.AvailableFreeSpace;
                total = d.TotalSize;
            }
            catch { }
        }

        public static string Fmt(long bytes)
        {
            double b = bytes;
            if (b >= GB) return string.Format("{0:0.0} ГБ", b / GB);
            if (b >= 1048576.0) return string.Format("{0:0} МБ", b / 1048576.0);
            if (b >= 1024.0) return string.Format("{0:0} КБ", b / 1024.0);
            return bytes + " Б";
        }
    }

    static class Recycle
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string pszRootPath, ref RBINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint flags);

        static string Root()
        {
            string r = Path.GetPathRoot(Environment.SystemDirectory);
            return string.IsNullOrEmpty(r) ? "C:\\" : r;
        }

        public static long Size()
        {
            try
            {
                RBINFO i = new RBINFO();
                i.cbSize = Marshal.SizeOf(typeof(RBINFO));
                if (SHQueryRecycleBin(Root(), ref i) == 0) return i.i64Size;
            }
            catch { }
            return 0;
        }

        public static void Empty()
        {
            try { SHEmptyRecycleBin(IntPtr.Zero, Root(), 7); }
            catch { }
        }
    }

    static class Memory
    {
        [StructLayout(LayoutKind.Sequential)]
        class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("psapi.dll")]
        static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("ntdll.dll")]
        static extern int NtSetSystemInformation(int infoClass, IntPtr info, int length);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool LookupPrivilegeValue(string system, string name, out LUID luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES newState, uint len, IntPtr prev, IntPtr retLen);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        struct LUID { public uint LowPart; public int HighPart; }

        [StructLayout(LayoutKind.Sequential)]
        struct LUID_AND_ATTRIBUTES { public LUID Luid; public uint Attributes; }

        [StructLayout(LayoutKind.Sequential)]
        struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public LUID_AND_ATTRIBUTES Privilege; }

        const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
        const uint TOKEN_QUERY = 0x8;
        const uint SE_PRIVILEGE_ENABLED = 0x2;
        const int SystemMemoryListInformation = 0x50;
        const int MemoryPurgeStandbyList = 4;

        public class ProcInfo
        {
            public string Name;
            public int Pid;
            public long Working;
        }

        public static void Status(out long total, out long avail, out int load)
        {
            total = 0;
            avail = 0;
            load = 0;
            try
            {
                MEMORYSTATUSEX m = new MEMORYSTATUSEX();
                m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(m))
                {
                    total = (long)m.ullTotalPhys;
                    avail = (long)m.ullAvailPhys;
                    load = (int)m.dwMemoryLoad;
                }
            }
            catch { }
        }

        public static int TrimWorkingSets()
        {
            int done = 0;
            int self = Process.GetCurrentProcess().Id;
            try
            {
                Process[] ps = Process.GetProcesses();
                foreach (Process p in ps)
                {
                    try
                    {
                        if (p.Id == self || p.Id <= 4) continue;
                        if (EmptyWorkingSet(p.Handle)) done++;
                    }
                    catch { }
                }
            }
            catch { }
            try { EmptyWorkingSet(GetCurrentProcess()); }
            catch { }
            return done;
        }

        static bool EnablePrivilege(string name)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token)) return false;
                LUID luid;
                if (!LookupPrivilegeValue(null, name, out luid)) return false;
                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                tp.PrivilegeCount = 1;
                tp.Privilege.Luid = luid;
                tp.Privilege.Attributes = SE_PRIVILEGE_ENABLED;
                return AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { return false; }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        public static bool PurgeStandby()
        {
            try
            {
                EnablePrivilege("SeProfileSingleProcessPrivilege");
                IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
                Marshal.WriteInt32(ptr, MemoryPurgeStandbyList);
                int st = NtSetSystemInformation(SystemMemoryListInformation, ptr, sizeof(int));
                Marshal.FreeHGlobal(ptr);
                return st == 0;
            }
            catch { return false; }
        }

        public static List<ProcInfo> TopProcesses(int n)
        {
            List<ProcInfo> all = new List<ProcInfo>();
            try
            {
                Process[] ps = Process.GetProcesses();
                foreach (Process p in ps)
                {
                    try
                    {
                        ProcInfo pi = new ProcInfo();
                        pi.Name = p.ProcessName;
                        pi.Pid = p.Id;
                        pi.Working = p.WorkingSet64;
                        all.Add(pi);
                    }
                    catch { }
                }
            }
            catch { }
            all.Sort(delegate(ProcInfo a, ProcInfo b) { return b.Working.CompareTo(a.Working); });
            if (all.Count > n) all.RemoveRange(n, all.Count - n);
            return all;
        }
    }

    static class SystemInfo
    {
        public static void Pagefile(out double fileGB, out double allocGB, out double currentGB, out double peakGB, out bool autoManaged)
        {
            fileGB = 0;
            allocGB = 0;
            currentGB = 0;
            peakGB = 0;
            autoManaged = false;

            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory);
                FileInfo fi = new FileInfo(Path.Combine(root, "pagefile.sys"));
                if (fi.Exists) fileGB = fi.Length / 1073741824.0;
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT AllocatedBaseSize, CurrentUsage, PeakUsage FROM Win32_PageFileUsage"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        allocGB = Convert.ToDouble(o["AllocatedBaseSize"]) / 1024.0;
                        currentGB = Convert.ToDouble(o["CurrentUsage"]) / 1024.0;
                        peakGB = Convert.ToDouble(o["PeakUsage"]) / 1024.0;
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        autoManaged = Convert.ToBoolean(o["AutomaticManagedPagefile"]);
                        break;
                    }
                }
            }
            catch { }
        }

        public static long HiberfilBytes()
        {
            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory);
                FileInfo fi = new FileInfo(Path.Combine(root, "hiberfil.sys"));
                return fi.Exists ? fi.Length : 0;
            }
            catch { return 0; }
        }

        public static long PagefileBytes()
        {
            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory);
                FileInfo fi = new FileInfo(Path.Combine(root, "pagefile.sys"));
                return fi.Exists ? fi.Length : 0;
            }
            catch { return 0; }
        }
    }

    static class History
    {
        static string Dir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsCleaner");
        }

        static string FilePath()
        {
            return Path.Combine(Dir(), "history.csv");
        }

        public static void Save(List<Target> targets, long pagefileBytes, long hiberfilBytes)
        {
            try
            {
                Directory.CreateDirectory(Dir());
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                string f = FilePath();
                if (File.Exists(f))
                {
                    string[] lines = File.ReadAllLines(f);
                    int from = Math.Max(0, lines.Length - 50);
                    for (int i = from; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith(today + ",")) return;
                    }
                }

                StringBuilder sb = new StringBuilder();
                foreach (Target t in targets) sb.AppendLine(today + "," + t.Id + "," + t.Size);
                sb.AppendLine(today + ",pagefile," + pagefileBytes);
                sb.AppendLine(today + ",hiberfil," + hiberfilBytes);
                File.AppendAllText(f, sb.ToString());
            }
            catch { }
        }

        public static string GrowthText(List<Target> targets, int days)
        {
            try
            {
                string f = FilePath();
                if (!File.Exists(f)) return "История: данных пока нет.";

                DateTime targetDate = DateTime.Now.Date.AddDays(-days);
                Dictionary<DateTime, Dictionary<string, long>> byDate = new Dictionary<DateTime, Dictionary<string, long>>();
                foreach (string line in File.ReadAllLines(f))
                {
                    string[] p = line.Split(',');
                    if (p.Length != 3) continue;
                    DateTime d;
                    if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                    long v;
                    if (!long.TryParse(p[2], out v)) continue;
                    if (!byDate.ContainsKey(d)) byDate[d] = new Dictionary<string, long>();
                    byDate[d][p[1]] = v;
                }

                DateTime? best = null;
                foreach (DateTime d in byDate.Keys)
                {
                    if (d <= targetDate && (best == null || d > best.Value)) best = d;
                }
                if (best == null) return "История: нет записи старше " + days + " дней.";

                Dictionary<string, long> baseline = byDate[best.Value];
                long totalDelta = 0;
                string topName = null;
                long topDelta = 0;

                foreach (Target t in targets)
                {
                    long old;
                    if (!baseline.TryGetValue(t.Id, out old)) continue;
                    long delta = t.Size - old;
                    totalDelta += delta;
                    if (delta > topDelta) { topDelta = delta; topName = t.Name; }
                }

                long oldPf, oldHib;
                if (baseline.TryGetValue("pagefile", out oldPf)) totalDelta += SystemInfo.PagefileBytes() - oldPf;
                if (baseline.TryGetValue("hiberfil", out oldHib)) totalDelta += SystemInfo.HiberfilBytes() - oldHib;

                string sign = totalDelta >= 0 ? "+" : "-";
                string top = topName == null ? "" : " · больше всего: " + topName + " +" + Disk.Fmt(topDelta);
                return string.Format("За {0} дней ({1}): {2}{3}{4}", days, best.Value.ToString("dd.MM"), sign, Disk.Fmt(Math.Abs(totalDelta)), top);
            }
            catch { return "История: ошибка чтения."; }
        }
    }

    class LeftItem
    {
        public string Path;
        public long Size;
        public DateTime Modified;
    }

    static class Leftovers
    {
        public const long MinSize = 100L * 1024 * 1024;

        public static string SnapDir()
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsCleaner", "snapshots");
            Directory.CreateDirectory(d);
            return d;
        }

        public static List<string> Roots()
        {
            List<string> r = new List<string>();
            Add(r, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            Add(r, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            Add(r, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            Add(r, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            Add(r, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs)) Add(r, Path.Combine(docs, "My Games"));
            foreach (string sa in Steam.Libraries()) Add(r, Path.Combine(sa, "common"));
            return r;
        }

        static void Add(List<string> list, string p)
        {
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !list.Contains(p)) list.Add(p);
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

        public static List<string> CurrentDirs(Func<bool> cancelled)
        {
            List<string> all = new List<string>();
            foreach (string root in Roots())
            {
                if (cancelled()) break;
                Walk(root, 1, 6, all, cancelled);
            }
            return all;
        }

        public static string SnapFile(DateTime d)
        {
            return Path.Combine(SnapDir(), "snap-" + d.ToString("yyyy-MM-dd") + ".txt");
        }

        public static void TakeSnapshot(Func<bool> cancelled)
        {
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

        public static List<DateTime> SnapshotDates()
        {
            List<DateTime> res = new List<DateTime>();
            try
            {
                foreach (string f in Directory.GetFiles(SnapDir(), "snap-*.txt"))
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

        public static List<LeftItem> NewSince(DateTime date, Func<bool> cancelled)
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
                if (size < MinSize) continue;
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

        public static List<LeftItem> BigFolders(Func<bool> cancelled)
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
                        if (size < MinSize) continue;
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

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        public static bool ToRecycleBin(List<string> paths)
        {
            if (paths == null || paths.Count == 0) return false;
            try
            {
                SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
                op.wFunc = 3;
                op.pFrom = string.Join("\0", paths.ToArray()) + "\0\0";
                op.fFlags = 0x40 | 0x10 | 0x400;
                return SHFileOperation(ref op) == 0;
            }
            catch { return false; }
        }
    }

    static class Steam
    {
        public static List<string> Libraries()
        {
            List<string> res = new List<string>();
            try
            {
                string steamPath = null;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null) steamPath = k.GetValue("SteamPath") as string;
                }
                if (string.IsNullOrEmpty(steamPath))
                {
                    string[] roots = new string[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
                    };
                    foreach (string r in roots)
                    {
                        if (string.IsNullOrEmpty(r)) continue;
                        string c = Path.Combine(r, "Steam");
                        if (Directory.Exists(c)) { steamPath = c; break; }
                    }
                }
                if (string.IsNullOrEmpty(steamPath)) return res;

                steamPath = steamPath.Replace('/', '\\');
                Add(steamPath, res);

                string vdf = Path.Combine(steamPath, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    string[] lines = File.ReadAllLines(vdf);
                    foreach (string line in lines)
                    {
                        int i = line.IndexOf("\"path\"", StringComparison.OrdinalIgnoreCase);
                        if (i < 0) continue;
                        int q1 = line.IndexOf('"', i + 6);
                        if (q1 < 0) continue;
                        int q2 = line.IndexOf('"', q1 + 1);
                        if (q2 <= q1) continue;
                        string p = line.Substring(q1 + 1, q2 - q1 - 1).Replace("\\\\", "\\");
                        Add(p, res);
                    }
                }
            }
            catch { }
            return res;
        }

        static void Add(string libRoot, List<string> res)
        {
            try
            {
                string sa = Path.Combine(libRoot, "steamapps");
                if (Directory.Exists(sa) && !res.Contains(sa)) res.Add(sa);
            }
            catch { }
        }
    }

    static class Catalog
    {
        public static List<Target> Create()
        {
            List<Target> list = new List<Target>();
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

            Target rec = new Target();
            rec.Id = "recycle";
            rec.Name = "Корзина";
            rec.Kind = TargetKind.RecycleBin;
            rec.Paths = new string[0];
            list.Add(rec);

            Target tTemp = Folder("temp", "Временные файлы приложений", new string[] { Path.GetTempPath() }, false, null);
            tTemp.MinAgeMinutes = 30;
            list.Add(tTemp);
            Target tWinTemp = Folder("wintemp", "Временные файлы Windows", new string[] { Path.Combine(win, "Temp") }, true, null);
            tWinTemp.MinAgeMinutes = 30;
            list.Add(tWinTemp);
            list.Add(Folder("wupdate", "Кэш обновлений Windows", new string[] { Path.Combine(win, @"SoftwareDistribution\Download") }, true, null));
            list.Add(Folder("do", "Кэш оптимизации доставки", new string[] { Path.Combine(win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache") }, true, null));
            list.Add(Folder("thumbs", "Кэш эскизов проводника", new string[] { Path.Combine(local, @"Microsoft\Windows\Explorer") }, false, IsThumb));
            list.Add(Folder("crash", "Дампы и отчёты о сбоях", new string[] { Path.Combine(local, "CrashDumps"), Path.Combine(local, @"Microsoft\Windows\WER") }, false, null));
            Target tNpm = Folder("npm", "Кэш npm", new string[] { Path.Combine(local, "npm-cache") }, false, null);
            tNpm.AutoCheck = false;
            list.Add(tNpm);
            Target tPip = Folder("pip", "Кэш pip", new string[] { Path.Combine(local, @"pip\Cache") }, false, null);
            tPip.AutoCheck = false;
            list.Add(tPip);
            list.Add(Folder("nvidia", "Установщики NVIDIA", new string[] { Path.Combine(common, @"NVIDIA Corporation\Downloader") }, true, null));

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Target tPnpm = Folder("pnpm", "Кэш pnpm", new string[] { Path.Combine(local, @"pnpm\store") }, false, null);
            tPnpm.AutoCheck = false;
            list.Add(tPnpm);
            Target tYarn = Folder("yarn", "Кэш Yarn", new string[] { Path.Combine(local, @"Yarn\Cache") }, false, null);
            tYarn.AutoCheck = false;
            list.Add(tYarn);
            Target tGradle = Folder("gradle", "Кэш Gradle", new string[] { Path.Combine(userProfile, @".gradle\caches") }, false, null);
            tGradle.AutoCheck = false;
            list.Add(tGradle);
            Target tNuget = Folder("nuget", "Кэш NuGet", new string[] { Path.Combine(userProfile, @".nuget\packages") }, false, null);
            tNuget.AutoCheck = false;
            list.Add(tNuget);
            Target tMaven = Folder("maven", "Кэш Maven", new string[] { Path.Combine(userProfile, @".m2\repository") }, false, null);
            tMaven.AutoCheck = false;
            list.Add(tMaven);
            Target tCargo = Folder("cargo", "Кэш Cargo", new string[] { Path.Combine(userProfile, @".cargo\registry") }, false, null);
            tCargo.AutoCheck = false;
            list.Add(tCargo);

            List<string> steam = Steam.Libraries();
            for (int i = 0; i < steam.Count; i++)
            {
                string sa = steam[i];
                Target sd = Folder("steamdl" + i, "Steam: незавершённые загрузки", new string[] { Path.Combine(sa, "downloading") }, false, null);
                sd.MinAgeMinutes = 30;
                sd.AutoCheck = false;
                list.Add(sd);
                list.Add(Folder("steamsc" + i, "Steam: кэш шейдеров", new string[] { Path.Combine(sa, "shadercache") }, false, null));
            }

            return list;
        }

        static bool IsThumb(string path)
        {
            string n = Path.GetFileName(path).ToLowerInvariant();
            return n.StartsWith("thumbcache_") || n.StartsWith("iconcache_");
        }

        static Target Folder(string id, string name, string[] paths, bool admin, Func<string, bool> filter)
        {
            Target t = new Target();
            t.Id = id;
            t.Name = name;
            t.Paths = paths;
            t.NeedsAdmin = admin;
            t.Filter = filter;
            t.Kind = TargetKind.Folder;
            return t;
        }
    }

    static class Cleaner
    {
        public static long Measure(Target t)
        {
            if (t.Kind == TargetKind.RecycleBin) return Recycle.Size();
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

        public static long Clean(Target t, List<string> errors)
        {
            if (t.Kind == TargetKind.RecycleBin)
            {
                long before = Recycle.Size();
                Recycle.Empty();
                long after = Recycle.Size();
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

    class MainForm : Form
    {
        ListView list;
        Label lblDisk;
        Label lblFree;
        Label lblStatus;
        ProgressBar bar;
        Button btnScan;
        Button btnClean;
        ComboBox driveBox;

        Label lblRam;
        Label lblRamInfo;
        Label lblRamStatus;
        ProgressBar ramBar;
        ListView procList;
        Button btnRefresh;
        Button btnTrim;
        Button btnStandby;

        List<Target> targets;
        bool scanning;
        TabControl tabs;
        Button btnCancel;
        volatile bool cancelFlag;

        Label lblSysPage;
        Label lblSysHib;
        Label lblSysNote;
        Label lblSysGrowth;
        Button btnPagefile;
        Button btnHiber;
        Button btnRestore;
        Button btnDism;
        Button btnStorage;
        Button btnCleanmgr;
        Button btnReport;

        ListView leftList;
        ComboBox leftDates;
        Button btnSnapshot;
        Button btnCompare;
        Button btnBig;
        Button btnDeleteLeft;
        Button btnLeftCancel;
        Label lblLeftStatus;
        Label lblLeftWarn;
        volatile bool leftCancel;
        ToolTip tip;

        public MainForm()
        {
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;

            Text = Program.WindowTitle;
            ClientSize = new Size(780, 560);
            MinimumSize = new Size(740, 480);
            StartPosition = FormStartPosition.CenterScreen;

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;

            TabPage diskPage = new TabPage("Диск");
            diskPage.UseVisualStyleBackColor = true;
            BuildDisk(diskPage);

            TabPage ramPage = new TabPage("Память");
            ramPage.UseVisualStyleBackColor = true;
            BuildRam(ramPage);

            TabPage sysPage = new TabPage("Система");
            sysPage.UseVisualStyleBackColor = true;
            BuildSys(sysPage);

            TabPage leftPage = new TabPage("Остатки");
            leftPage.UseVisualStyleBackColor = true;
            BuildLeft(leftPage);

            tabs.TabPages.Add(diskPage);
            tabs.TabPages.Add(ramPage);
            tabs.TabPages.Add(sysPage);
            tabs.TabPages.Add(leftPage);
            tabs.SelectedIndexChanged += delegate
            {
                if (tabs.SelectedIndex == 2) UpdateSys();
                if (tabs.SelectedIndex == 3) UpdateLeftDates();
            };
            Controls.Add(tabs);

            tip = new ToolTip();
            tip.AutoPopDelay = 12000;
            tip.InitialDelay = 300;
            tip.ReshowDelay = 100;
            tip.ShowAlways = true;
            SetupHints();
            lblRamStatus.Text = "Наведите на кнопку — появится подсказка.";

            Shown += delegate
            {
                UpdateDisk();
                UpdateRam();
                UpdateSys();
                FillProcesses();
                StartScan();
            };
        }

        void SetupHints()
        {
            tip.SetToolTip(btnScan, "Пересчитать размеры всех целей. Сканирование безопасное, ничего не удаляет.");
            tip.SetToolTip(btnCancel, "Прервать текущее сканирование или очистку.");
            tip.SetToolTip(btnClean, "Удалить только отмеченные строки. Появится подтверждение; занятые файлы пропускаются.");
            tip.SetToolTip(driveBox, "Диск для отображения свободного места. Сама очистка работает с системными кэшами.");

            tip.SetToolTip(btnRefresh, "Обновить список процессов и цифры по памяти.");
            tip.SetToolTip(btnTrim, "Попросить процессы отдать неиспользуемые страницы. Кратковременная мера, не ускоряет систему.");
            tip.SetToolTip(btnStandby, "Очистить standby-кэш Windows. Нужны права администратора; сразу после может быть чуть медленнее.");

            tip.SetToolTip(btnPagefile, "Открыть настройки виртуальной памяти Windows. Программа не меняет pagefile сама.");
            tip.SetToolTip(btnHiber, "Включить или отключить гибернацию. Отключение вернёт место hiberfil.sys, но выключит быстрый запуск.");
            tip.SetToolTip(btnRestore, "Открыть настройки защиты системы и точек восстановления.");
            tip.SetToolTip(btnDism, "Очистка компонентов Windows (DISM). Освобождает WinSxS, занимает 10–30 минут.");
            tip.SetToolTip(btnStorage, "Открыть Storage Sense — автоматическую очистку Windows.");
            tip.SetToolTip(btnCleanmgr, "Открыть встроенную «Очистку диска».");
            tip.SetToolTip(btnReport, "Сохранить TSV-отчёт: размеры целей, pagefile, hiberfil и рост за 7 дней.");

            tip.SetToolTip(btnSnapshot, "Запомнить текущее дерево папок. Потом «Сравнить» покажет новые папки.");
            tip.SetToolTip(btnCompare, "Показать папки, появившиеся после выбранного снимка, крупнее 100 МБ.");
            tip.SetToolTip(btnBig, "Показать крупные папки верхнего уровня без снимка.");
            tip.SetToolTip(btnLeftCancel, "Прервать текущий снимок или сравнение.");
            tip.SetToolTip(btnDeleteLeft, "Переместить отмеченные папки в корзину. Их можно восстановить.");
            tip.SetToolTip(leftDates, "Снимок, с которым сравнивать. Сделайте снимок перед установкой игры.");
        }

        void BuildDisk(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 82;
            top.Padding = new Padding(14, 10, 14, 8);

            lblDisk = new Label();
            lblDisk.AutoSize = true;
            lblDisk.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblDisk.Location = new Point(14, 10);

            lblFree = new Label();
            lblFree.AutoSize = true;
            lblFree.ForeColor = Color.DimGray;
            lblFree.Location = new Point(15, 38);

            bar = new ProgressBar();
            bar.Location = new Point(14, 62);
            bar.Height = 14;
            bar.Width = 700;

            driveBox = new ComboBox();
            driveBox.DropDownStyle = ComboBoxStyle.DropDownList;
            driveBox.Location = new Point(600, 8);
            driveBox.Size = new Size(110, 26);
            try
            {
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady) continue;
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        driveBox.Items.Add(d.RootDirectory.FullName);
                    }
                    catch { }
                }
                if (!string.IsNullOrEmpty(sysRoot)) driveBox.SelectedItem = sysRoot;
            }
            catch { }
            if (driveBox.SelectedIndex < 0 && driveBox.Items.Count > 0) driveBox.SelectedIndex = 0;
            driveBox.SelectedIndexChanged += delegate { UpdateDisk(); };

            top.Controls.Add(lblDisk);
            top.Controls.Add(lblFree);
            top.Controls.Add(bar);
            top.Controls.Add(driveBox);

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Padding = new Padding(14, 4, 14, 4);

            list = new ListView();
            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.MultiSelect = false;
            list.Columns.Add("Что можно очистить", 420);
            list.Columns.Add("Размер", 100, HorizontalAlignment.Right);
            list.Columns.Add("Права", 110);
            list.DoubleClick += delegate { OpenSelectedFolder(); };
            host.Controls.Add(list);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 58;
            bottom.Padding = new Padding(14, 10, 14, 10);

            lblStatus = new Label();
            lblStatus.AutoSize = false;
            lblStatus.Location = new Point(14, 14);
            lblStatus.Size = new Size(276, 34);
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;

            btnClean = new Button();
            btnClean.Text = "Очистить выбранное";
            btnClean.Size = new Size(160, 34);
            btnClean.Location = new Point(536, 10);
            btnClean.Click += delegate { CleanSelected(); };

            btnScan = new Button();
            btnScan.Text = "Сканировать";
            btnScan.Size = new Size(120, 34);
            btnScan.Location = new Point(408, 10);
            btnScan.Click += delegate { StartScan(); };

            btnCancel = new Button();
            btnCancel.Text = "Отмена";
            btnCancel.Size = new Size(100, 34);
            btnCancel.Location = new Point(300, 10);
            btnCancel.Enabled = false;
            btnCancel.Click += delegate { cancelFlag = true; };

            bottom.Controls.Add(lblStatus);
            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(btnScan);
            bottom.Controls.Add(btnClean);

            page.Controls.Add(host);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void BuildRam(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 82;
            top.Padding = new Padding(14, 10, 14, 8);

            lblRam = new Label();
            lblRam.AutoSize = true;
            lblRam.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblRam.Location = new Point(14, 10);

            lblRamInfo = new Label();
            lblRamInfo.AutoSize = true;
            lblRamInfo.ForeColor = Color.DimGray;
            lblRamInfo.Location = new Point(15, 38);

            ramBar = new ProgressBar();
            ramBar.Location = new Point(14, 62);
            ramBar.Height = 14;
            ramBar.Width = 700;

            top.Controls.Add(lblRam);
            top.Controls.Add(lblRamInfo);
            top.Controls.Add(ramBar);

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Padding = new Padding(14, 4, 14, 4);

            procList = new ListView();
            procList.Dock = DockStyle.Fill;
            procList.View = View.Details;
            procList.FullRowSelect = true;
            procList.HideSelection = false;
            procList.MultiSelect = false;
            procList.Columns.Add("Процесс", 430);
            procList.Columns.Add("Память", 110, HorizontalAlignment.Right);
            host.Controls.Add(procList);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 58;
            bottom.Padding = new Padding(14, 10, 14, 10);

            lblRamStatus = new Label();
            lblRamStatus.AutoSize = false;
            lblRamStatus.Location = new Point(14, 14);
            lblRamStatus.Size = new Size(190, 34);
            lblRamStatus.TextAlign = ContentAlignment.MiddleLeft;

            btnStandby = new Button();
            btnStandby.Text = "Очистить standby";
            btnStandby.Size = new Size(190, 34);
            btnStandby.Location = new Point(496, 10);
            btnStandby.Click += delegate { PurgeStandby(); };

            btnTrim = new Button();
            btnTrim.Text = "Освободить ОЗУ";
            btnTrim.Size = new Size(150, 34);
            btnTrim.Location = new Point(338, 10);
            btnTrim.Click += delegate { TrimMemory(); };

            btnRefresh = new Button();
            btnRefresh.Text = "Обновить";
            btnRefresh.Size = new Size(110, 34);
            btnRefresh.Location = new Point(220, 10);
            btnRefresh.Click += delegate { FillProcesses(); UpdateRam(); };

            bottom.Controls.Add(lblRamStatus);
            bottom.Controls.Add(btnRefresh);
            bottom.Controls.Add(btnTrim);
            bottom.Controls.Add(btnStandby);

            page.Controls.Add(host);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void BuildSys(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 122;
            top.Padding = new Padding(14, 10, 14, 8);

            lblSysPage = new Label();
            lblSysPage.AutoSize = true;
            lblSysPage.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblSysPage.Location = new Point(14, 10);

            lblSysHib = new Label();
            lblSysHib.AutoSize = true;
            lblSysHib.Location = new Point(14, 38);

            lblSysNote = new Label();
            lblSysNote.AutoSize = false;
            lblSysNote.Location = new Point(14, 64);
            lblSysNote.Size = new Size(700, 26);
            lblSysNote.ForeColor = Color.DimGray;
            lblSysNote.Text = "Резервы Windows. Здесь только просмотр и переход в штатные настройки — без скрытых изменений.";

            lblSysGrowth = new Label();
            lblSysGrowth.AutoSize = false;
            lblSysGrowth.Location = new Point(14, 90);
            lblSysGrowth.Size = new Size(700, 24);
            lblSysGrowth.ForeColor = Color.DarkSlateGray;

            top.Controls.Add(lblSysPage);
            top.Controls.Add(lblSysHib);
            top.Controls.Add(lblSysNote);
            top.Controls.Add(lblSysGrowth);

            Label explain = new Label();
            explain.Dock = DockStyle.Fill;
            explain.Padding = new Padding(18, 14, 18, 14);
            explain.Text =
                "Что можно сделать:\r\n\r\n" +
                "• Файл подкачки — посмотреть размер и открыть настройки. Не урезайте его без анализа пика и лимита памяти.\r\n" +
                "• Гибернация — отключить, чтобы вернуть hiberfil.sys. Вместе с ней отключится быстрый запуск.\r\n" +
                "• Очистка компонентов Windows (DISM) — освобождает WinSxS; обычно 10–30 минут.\r\n" +
                "• Storage Sense и «Очистка диска» — штатные средства Windows.\r\n" +
                "• Точки восстановления — посмотреть и настроить квоту.";

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 100;
            bottom.Padding = new Padding(14, 10, 14, 10);

            btnPagefile = new Button();
            btnPagefile.Text = "Настройки подкачки";
            btnPagefile.Location = new Point(14, 10);
            btnPagefile.Size = new Size(210, 34);

            btnHiber = new Button();
            btnHiber.Text = "Гибернация";
            btnHiber.Location = new Point(232, 10);
            btnHiber.Size = new Size(190, 34);

            btnRestore = new Button();
            btnRestore.Text = "Точки восстановления";
            btnRestore.Location = new Point(430, 10);
            btnRestore.Size = new Size(200, 34);

            btnDism = new Button();
            btnDism.Text = "Очистка компонентов (DISM)";
            btnDism.Location = new Point(14, 52);
            btnDism.Size = new Size(210, 34);

            btnStorage = new Button();
            btnStorage.Text = "Storage Sense";
            btnStorage.Location = new Point(232, 52);
            btnStorage.Size = new Size(190, 34);

            btnCleanmgr = new Button();
            btnCleanmgr.Text = "Очистка диска";
            btnCleanmgr.Location = new Point(430, 52);
            btnCleanmgr.Size = new Size(150, 34);

            btnReport = new Button();
            btnReport.Text = "Отчёт";
            btnReport.Location = new Point(590, 52);
            btnReport.Size = new Size(100, 34);
            btnReport.Click += delegate { ExportReport(); };

            btnPagefile.Click += delegate { StartElevated("SystemPropertiesPerformance.exe", ""); };
            btnHiber.Click += delegate { ToggleHibernation(); };
            btnRestore.Click += delegate { StartElevated("SystemPropertiesProtection.exe", ""); };
            btnDism.Click += delegate { StartDism(); };
            btnStorage.Click += delegate { OpenLink("ms-settings:storagesense"); };
            btnCleanmgr.Click += delegate { OpenLink("cleanmgr.exe"); };

            bottom.Controls.Add(btnPagefile);
            bottom.Controls.Add(btnHiber);
            bottom.Controls.Add(btnRestore);
            bottom.Controls.Add(btnDism);
            bottom.Controls.Add(btnStorage);
            bottom.Controls.Add(btnCleanmgr);
            bottom.Controls.Add(btnReport);

            page.Controls.Add(explain);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void UpdateSys()
        {
            double fileGB, allocGB, curGB, peakGB;
            bool auto;
            SystemInfo.Pagefile(out fileGB, out allocGB, out curGB, out peakGB, out auto);
            lblSysPage.Text = string.Format(
                "Файл подкачки: {0:0.0} ГБ на диске · выделено {1:0.0} · занято {2:0.0} · пик {3:0.0} · {4}",
                fileGB, allocGB, curGB, peakGB, auto ? "авто" : "вручную");

            long hib = SystemInfo.HiberfilBytes();
            lblSysHib.Text = hib > 0
                ? "Гибернация включена: hiberfil.sys " + Disk.Fmt(hib)
                : "Гибернация отключена: hiberfil.sys отсутствует";
            btnHiber.Text = hib > 0 ? "Отключить гибернацию" : "Включить гибернацию";
            lblSysGrowth.Text = History.GrowthText(targets == null ? new List<Target>() : targets, 7);
        }

        void ToggleHibernation()
        {
            long hib = SystemInfo.HiberfilBytes();
            bool on = hib > 0;
            string msg = on
                ? "Отключить гибернацию и вернуть " + Disk.Fmt(hib) + "?\r\n\r\nВместе с ней отключится быстрый запуск."
                : "Включить гибернацию?\r\n\r\nОна снова начнёт занимать место на диске. Быстрый запуск сам не включится.";
            if (MessageBox.Show(this, msg, "Гибернация", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            StartElevated("powercfg.exe", on ? "/h off" : "/h on");

            Thread th = new Thread(delegate()
            {
                Thread.Sleep(2000);
                try { BeginInvoke(new MethodInvoker(UpdateSys)); }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void StartDism()
        {
            string msg = "Очистка компонентов Windows может занять 10–30 минут и требует прав администратора.\r\n\r\n" +
                         "Откроется отдельное окно с прогрессом. Продолжить?";
            if (MessageBox.Show(this, msg, "DISM", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/k Dism.exe /Online /Cleanup-Image /StartComponentCleanup");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
            }
            catch { }
        }

        static void StartElevated(string file, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
            }
            catch { }
        }

        static void OpenLink(string target)
        {
            try { Process.Start(target); }
            catch { }
        }

        void ExportReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Windows Cleaner report");
            sb.AppendLine("Generated\t" + DateTime.Now.ToString("s"));

            long free, total;
            Disk.Get(out free, out total);
            sb.AppendLine("Free bytes\t" + free);
            sb.AppendLine("Total bytes\t" + total);
            sb.AppendLine("Id\tName\tSize\tNeedsAdmin");
            if (targets != null)
            {
                foreach (Target t in targets)
                    sb.AppendLine(string.Format("{0}\t{1}\t{2}\t{3}", t.Id, t.Name, t.Size, t.NeedsAdmin));
            }

            double fileGB, allocGB, curGB, peakGB;
            bool auto;
            SystemInfo.Pagefile(out fileGB, out allocGB, out curGB, out peakGB, out auto);
            sb.AppendLine(string.Format("PagefileFileGB\t{0:0.0}", fileGB));
            sb.AppendLine(string.Format("PagefileAllocGB\t{0:0.0}", allocGB));
            sb.AppendLine(string.Format("PagefileCurrentGB\t{0:0.0}", curGB));
            sb.AppendLine(string.Format("PagefilePeakGB\t{0:0.0}", peakGB));
            sb.AppendLine("PagefileAuto\t" + auto);
            sb.AppendLine("HiberfilBytes\t" + SystemInfo.HiberfilBytes());
            sb.AppendLine(History.GrowthText(targets == null ? new List<Target>() : targets, 7));

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "TSV (*.tsv)|*.tsv|All files (*.*)|*.*";
                dlg.FileName = "WindowsCleaner-report-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".tsv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                    lblSysNote.Text = "Отчёт сохранён: " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Отчёт", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void BuildLeft(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 74;
            top.Padding = new Padding(14, 8, 14, 6);

            lblLeftWarn = new Label();
            lblLeftWarn.AutoSize = true;
            lblLeftWarn.ForeColor = Color.DarkOrange;
            lblLeftWarn.Location = new Point(14, 8);

            lblLeftStatus = new Label();
            lblLeftStatus.AutoSize = true;
            lblLeftStatus.Location = new Point(14, 38);
            lblLeftStatus.ForeColor = Color.DimGray;

            top.Controls.Add(lblLeftWarn);
            top.Controls.Add(lblLeftStatus);

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Padding = new Padding(14, 4, 14, 4);

            leftList = new ListView();
            leftList.Dock = DockStyle.Fill;
            leftList.View = View.Details;
            leftList.FullRowSelect = true;
            leftList.HideSelection = false;
            leftList.MultiSelect = true;
            leftList.Columns.Add("Папка", 500);
            leftList.Columns.Add("Размер", 100, HorizontalAlignment.Right);
            leftList.Columns.Add("Изменена", 110);
            leftList.DoubleClick += delegate { OpenLeftSelected(); };
            host.Controls.Add(leftList);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 100;
            bottom.Padding = new Padding(14, 10, 14, 10);

            leftDates = new ComboBox();
            leftDates.DropDownStyle = ComboBoxStyle.DropDownList;
            leftDates.Location = new Point(14, 10);
            leftDates.Size = new Size(150, 26);

            btnSnapshot = new Button();
            btnSnapshot.Text = "Снимок";
            btnSnapshot.Location = new Point(174, 10);
            btnSnapshot.Size = new Size(110, 34);
            btnSnapshot.Click += delegate { TakeSnapshot(); };

            btnCompare = new Button();
            btnCompare.Text = "Сравнить";
            btnCompare.Location = new Point(294, 10);
            btnCompare.Size = new Size(120, 34);
            btnCompare.Click += delegate { CompareSnapshot(); };

            btnBig = new Button();
            btnBig.Text = "Крупные папки";
            btnBig.Location = new Point(424, 10);
            btnBig.Size = new Size(150, 34);
            btnBig.Click += delegate { ShowBigFolders(); };

            btnLeftCancel = new Button();
            btnLeftCancel.Text = "Отмена";
            btnLeftCancel.Location = new Point(584, 10);
            btnLeftCancel.Size = new Size(100, 34);
            btnLeftCancel.Enabled = false;
            btnLeftCancel.Click += delegate { leftCancel = true; };

            btnDeleteLeft = new Button();
            btnDeleteLeft.Text = "Удалить в корзину";
            btnDeleteLeft.Location = new Point(14, 52);
            btnDeleteLeft.Size = new Size(200, 34);
            btnDeleteLeft.Click += delegate { DeleteLeftSelected(); };

            Label note = new Label();
            note.AutoSize = false;
            note.Location = new Point(226, 58);
            note.Size = new Size(480, 24);
            note.ForeColor = Color.DimGray;
            note.Text = "Удаление идёт в корзину — можно восстановить. Сохранения проверяйте глазами.";

            bottom.Controls.Add(leftDates);
            bottom.Controls.Add(btnSnapshot);
            bottom.Controls.Add(btnCompare);
            bottom.Controls.Add(btnBig);
            bottom.Controls.Add(btnLeftCancel);
            bottom.Controls.Add(btnDeleteLeft);
            bottom.Controls.Add(note);

            page.Controls.Add(host);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void SetLeftBusy(bool busy)
        {
            btnSnapshot.Enabled = !busy;
            btnCompare.Enabled = !busy;
            btnBig.Enabled = !busy;
            btnDeleteLeft.Enabled = !busy;
            btnLeftCancel.Enabled = busy;
        }

        void UpdateLeftDates()
        {
            leftDates.Items.Clear();
            List<DateTime> dates = Leftovers.SnapshotDates();
            foreach (DateTime d in dates) leftDates.Items.Add(d.ToString("yyyy-MM-dd"));
            if (leftDates.Items.Count > 0) leftDates.SelectedIndex = leftDates.Items.Count - 1;

            string[] names = new string[] { "qbittorrent", "utorrent", "transmission", "deluge" };
            lblLeftWarn.Text = "";
            foreach (string n in names)
            {
                if (Process.GetProcessesByName(n).Length > 0)
                {
                    lblLeftWarn.Text = "Торрент-клиент запущен: сначала уберите раздачу, иначе папка вернётся.";
                    break;
                }
            }
        }

        void TakeSnapshot()
        {
            leftCancel = false;
            SetLeftBusy(true);
            lblLeftStatus.Text = "Делаю снимок папок…";

            Thread th = new Thread(delegate()
            {
                try { Leftovers.TakeSnapshot(delegate { return leftCancel; }); }
                catch { }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        bool cancelled = leftCancel;
                        leftCancel = false;
                        SetLeftBusy(false);
                        UpdateLeftDates();
                        lblLeftStatus.Text = cancelled ? "Снимок отменён." : "Снимок сохранён.";
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void CompareSnapshot()
        {
            if (leftDates.SelectedItem == null)
            {
                lblLeftStatus.Text = "Сначала сделайте снимок.";
                return;
            }
            DateTime date;
            if (!DateTime.TryParseExact(leftDates.SelectedItem.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return;

            leftCancel = false;
            SetLeftBusy(true);
            lblLeftStatus.Text = "Сравниваю с " + leftDates.SelectedItem + "…";

            Thread th = new Thread(delegate()
            {
                List<LeftItem> res = null;
                try { res = Leftovers.NewSince(date, delegate { return leftCancel; }); }
                catch { }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        bool cancelled = leftCancel;
                        leftCancel = false;
                        SetLeftBusy(false);
                        if (res != null) FillLeft(res);
                        if (cancelled) lblLeftStatus.Text = "Сравнение отменено.";
                        else if (res == null) lblLeftStatus.Text = "Ошибка сканирования.";
                        else lblLeftStatus.Text = "Новых папок крупнее 100 МБ: " + res.Count + ".";
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void ShowBigFolders()
        {
            leftCancel = false;
            SetLeftBusy(true);
            lblLeftStatus.Text = "Считаю крупные папки…";

            Thread th = new Thread(delegate()
            {
                List<LeftItem> res = null;
                try { res = Leftovers.BigFolders(delegate { return leftCancel; }); }
                catch { }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        bool cancelled = leftCancel;
                        leftCancel = false;
                        SetLeftBusy(false);
                        if (res != null) FillLeft(res);
                        if (cancelled) lblLeftStatus.Text = "Отменено.";
                        else if (res == null) lblLeftStatus.Text = "Ошибка сканирования.";
                        else lblLeftStatus.Text = "Крупных папок: " + res.Count + ".";
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void FillLeft(List<LeftItem> items)
        {
            leftList.BeginUpdate();
            leftList.Items.Clear();
            foreach (LeftItem it in items)
            {
                ListViewItem li = new ListViewItem(it.Path);
                li.SubItems.Add(Disk.Fmt(it.Size));
                li.SubItems.Add(it.Modified == DateTime.MinValue ? "" : it.Modified.ToString("dd.MM.yyyy"));
                li.Tag = it;
                leftList.Items.Add(li);
            }
            leftList.EndUpdate();
        }

        void OpenLeftSelected()
        {
            if (leftList.SelectedItems.Count == 0) return;
            LeftItem it = (LeftItem)leftList.SelectedItems[0].Tag;
            try { Process.Start("explorer.exe", "\"" + it.Path + "\""); }
            catch { }
        }

        void DeleteLeftSelected()
        {
            if (leftList.SelectedItems.Count == 0)
            {
                lblLeftStatus.Text = "Выберите папки в списке.";
                return;
            }

            List<string> paths = new List<string>();
            long total = 0;
            foreach (ListViewItem li in leftList.SelectedItems)
            {
                LeftItem it = (LeftItem)li.Tag;
                paths.Add(it.Path);
                total += it.Size;
            }

            string msg = "Переместить в корзину " + paths.Count + " папок на " + Disk.Fmt(total) + "?\r\n\r\n" +
                         "Папки с сохранениями лучше не удалять. Восстановить можно из корзины.";
            if (MessageBox.Show(this, msg, "Остатки", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            bool ok = Leftovers.ToRecycleBin(paths);
            if (!ok)
            {
                lblLeftStatus.Text = "Не удалось переместить (занято или нет прав).";
                return;
            }

            List<ListViewItem> remove = new List<ListViewItem>();
            foreach (ListViewItem li in leftList.SelectedItems) remove.Add(li);
            foreach (ListViewItem li in remove) li.Remove();
            lblLeftStatus.Text = "Перемещено в корзину: " + remove.Count + ".";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            scanning = false;
            base.OnFormClosing(e);
        }

        void StartScan()
        {
            if (scanning) return;
            scanning = true;
            cancelFlag = false;
            btnScan.Enabled = false;
            btnClean.Enabled = false;
            btnCancel.Enabled = true;
            lblStatus.Text = "Сканирую…";
            if (targets == null) targets = Catalog.Create();
            List<Target> snapshot = targets;

            Thread th = new Thread(delegate()
            {
                foreach (Target t in snapshot)
                {
                    if (cancelFlag) break;
                    try { t.Size = Cleaner.Measure(t); }
                    catch { t.Size = 0; }
                }
                try { BeginInvoke(new MethodInvoker(FillList)); }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void FillList()
        {
            list.BeginUpdate();
            list.Items.Clear();
            int marked = 0;
            long markedBytes = 0;
            foreach (Target t in targets)
            {
                ListViewItem it = new ListViewItem(t.Name);
                it.SubItems.Add(Disk.Fmt(t.Size));
                it.SubItems.Add(t.NeedsAdmin ? "нужен админ" : "");
                it.Tag = t;
                it.Checked = t.AutoCheck && t.Size >= 50L * 1024 * 1024;
                if (it.Checked) { marked++; markedBytes += t.Size; }
                list.Items.Add(it);
            }
            list.EndUpdate();

            bool cancelled = cancelFlag;
            cancelFlag = false;
            scanning = false;
            btnScan.Enabled = true;
            btnClean.Enabled = true;
            btnCancel.Enabled = false;
            UpdateDisk();
            History.Save(targets, SystemInfo.PagefileBytes(), SystemInfo.HiberfilBytes());
            if (lblSysGrowth != null) lblSysGrowth.Text = History.GrowthText(targets, 7);
            if (cancelled) lblStatus.Text = "Сканирование отменено. Отмечено " + marked + " мест.";
            else lblStatus.Text = string.Format("Готово. Отмечено {0} мест на {1}.", marked, Disk.Fmt(markedBytes));
        }

        void CleanSelected()
        {
            List<Target> sel = new List<Target>();
            long total = 0;
            foreach (ListViewItem it in list.Items)
            {
                if (!it.Checked) continue;
                Target t = (Target)it.Tag;
                sel.Add(t);
                total += t.Size;
            }
            if (sel.Count == 0)
            {
                MessageBox.Show(this, "Ничего не выбрано.", "Windows Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string q = string.Format(
                "Удалить данные из {0} мест, освободится примерно {1}?\n\n" +
                "Файлы, которые сейчас заняты программами, останутся на месте — это нормально.",
                sel.Count, Disk.Fmt(total));
            if (MessageBox.Show(this, q, "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            List<Target> user = new List<Target>();
            List<Target> admin = new List<Target>();
            foreach (Target t in sel)
            {
                if (t.NeedsAdmin) admin.Add(t);
                else user.Add(t);
            }

            btnClean.Enabled = false;
            btnScan.Enabled = false;
            btnCancel.Enabled = true;
            cancelFlag = false;
            lblStatus.Text = "Очищаю…";

            Thread th = new Thread(delegate()
            {
                long freed = 0;
                List<string> errors = new List<string>();
                foreach (Target t in user)
                {
                    if (cancelFlag) break;
                    try { freed += Cleaner.Clean(t, errors); }
                    catch (Exception ex) { errors.Add(t.Name + ": " + ex.Message); }
                }
                if (!cancelFlag && admin.Count > 0)
                {
                    long e = Program.RunElevatedClean(JoinIds(admin));
                    if (e > 0) freed += e;
                }
                long result = freed;
                int skipped = errors.Count;
                if (skipped > 0) Program.LogLines(errors);
                try { BeginInvoke(new MethodInvoker(delegate { AfterClean(result, skipped); })); }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void AfterClean(long freed, int skipped)
        {
            bool cancelled = cancelFlag;
            cancelFlag = false;
            btnScan.Enabled = true;
            btnClean.Enabled = true;
            btnCancel.Enabled = false;
            UpdateDisk();
            string msg;
            if (cancelled) msg = "Отменено. Освобождено " + Disk.Fmt(freed) + ".";
            else if (freed > 0) msg = "Освобождено " + Disk.Fmt(freed) + ".";
            else msg = "Готово. Освободить нечего.";
            if (skipped > 0)
                msg += "\r\nПропущено файлов: " + skipped + " (заняты или нет прав). Подробности в log.txt.";
            MessageBox.Show(this, msg, "Windows Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            StartScan();
        }

        static string JoinIds(List<Target> items)
        {
            StringBuilder sb = new StringBuilder();
            foreach (Target t in items)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(t.Id);
            }
            return sb.ToString();
        }

        void OpenSelectedFolder()
        {
            if (list.SelectedItems.Count == 0) return;
            Target t = (Target)list.SelectedItems[0].Tag;
            if (t.Kind == TargetKind.RecycleBin)
            {
                try { Process.Start("explorer.exe", "shell:RecycleBinFolder"); }
                catch { }
                return;
            }
            if (t.Paths != null)
            {
                foreach (string p in t.Paths)
                {
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p))
                    {
                        try { Process.Start("explorer.exe", "\"" + p + "\""); }
                        catch { }
                        return;
                    }
                }
            }
            MessageBox.Show(this, "Папки нет на диске.", "Windows Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void UpdateDisk()
        {
            long free, total;
            string root = driveBox != null && driveBox.SelectedItem != null ? driveBox.SelectedItem.ToString() : null;
            if (string.IsNullOrEmpty(root)) Disk.Get(out free, out total);
            else Disk.Get(root, out free, out total);
            int freePct = total > 0 ? (int)(free * 100L / total) : 0;
            int usedPct = 100 - freePct;

            lblDisk.Text = "Свободно " + Disk.Fmt(free) + " из " + Disk.Fmt(total);
            lblFree.Text = string.Format("Занято {0}%  ·  свободно {1}%", usedPct, freePct);
            bar.Value = Math.Max(0, Math.Min(100, usedPct));
        }

        void UpdateRam()
        {
            long total, avail;
            int load;
            Memory.Status(out total, out avail, out load);
            lblRam.Text = "ОЗУ: занято " + Disk.Fmt(total - avail) + " из " + Disk.Fmt(total);
            lblRamInfo.Text = string.Format("Свободно {0}  ·  загрузка {1}%", Disk.Fmt(avail), load);
            ramBar.Value = Math.Max(0, Math.Min(100, load));
        }

        void FillProcesses()
        {
            procList.BeginUpdate();
            procList.Items.Clear();
            List<Memory.ProcInfo> ps = Memory.TopProcesses(14);
            foreach (Memory.ProcInfo p in ps)
            {
                ListViewItem it = new ListViewItem(p.Name + "  (" + p.Pid + ")");
                it.SubItems.Add(Disk.Fmt(p.Working));
                procList.Items.Add(it);
            }
            procList.EndUpdate();
        }

        void TrimMemory()
        {
            btnTrim.Enabled = false;
            lblRamStatus.Text = "Освобождаю рабочую память…";

            Thread th = new Thread(delegate()
            {
                long total, before;
                int load;
                Memory.Status(out total, out before, out load);
                int n = Memory.TrimWorkingSets();
                Thread.Sleep(500);
                long total2, after;
                int load2;
                Memory.Status(out total2, out after, out load2);
                long gained = after - before;
                if (gained < 0) gained = 0;

                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        btnTrim.Enabled = true;
                        lblRamStatus.Text = string.Format("Процессов обработано: {0}. Свободно +{1}.", n, Disk.Fmt(gained));
                        FillProcesses();
                        UpdateRam();
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void PurgeStandby()
        {
            DialogResult r = MessageBox.Show(this,
                "Очистка standby-списка возвращает в оборот кэш Windows.\n\n" +
                "Это освободит часть ОЗУ, но системе придётся заново читать файлы с диска — " +
                "сразу после может стать чуть медленнее. Windows и сам управляет памятью, " +
                "так что это скорее косметическая мера.\n\nПродолжить?",
                "Очистить standby-список", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            btnStandby.Enabled = false;
            lblRamStatus.Text = "Запрашиваю права администратора…";

            Thread th = new Thread(delegate()
            {
                long freed = Program.RunElevatedRam();
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        btnStandby.Enabled = true;
                        if (freed < 0)
                        {
                            lblRamStatus.Text = "Не удалось: отменено или нет прав администратора.";
                        }
                        else
                        {
                            lblRamStatus.Text = "Standby очищен. Свободно +" + Disk.Fmt(freed) + ".";
                            UpdateRam();
                            FillProcesses();
                        }
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

    }

    static class Program
    {
        public const string WindowTitle = "Windows Cleaner — диск и память";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [STAThread]
        static void Main(string[] args)
        {
            string scanOut = Arg(args, "--scan");
            if (!string.IsNullOrEmpty(scanOut))
            {
                ScanToFile(scanOut);
                return;
            }

            if (Arg(args, "--selftest") != null)
            {
                Environment.Exit(SelfTest());
                return;
            }

            string adminIds = Arg(args, "--admin-clean");
            if (adminIds != null)
            {
                AdminClean(adminIds, Arg(args, "--out"));
                return;
            }

            if (Arg(args, "--admin-ram") != null)
            {
                AdminRam(Arg(args, "--out"));
                return;
            }

            bool created;
            using (Mutex m = new Mutex(true, "WindowsCleaner_SingleInstance", out created))
            {
                if (!created)
                {
                    IntPtr h = FindWindow(null, WindowTitle);
                    if (h != IntPtr.Zero)
                    {
                        ShowWindow(h, 9);
                        SetForegroundWindow(h);
                    }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { LogError(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { LogError(e.ExceptionObject as Exception); };
                try { Application.Run(new MainForm()); }
                catch (Exception ex) { LogError(ex); throw; }
            }
        }

        static string Arg(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == name) return i + 1 < args.Length ? args[i + 1] : "";
            }
            return null;
        }

        static void LogText(string text)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsCleaner");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "log.txt"),
                    DateTime.Now.ToString("s") + "  " + text + Environment.NewLine);
            }
            catch { }
        }

        public static void LogError(Exception ex)
        {
            LogText(ex == null ? "unknown error" : ex.ToString());
        }

        public static void LogLines(List<string> lines)
        {
            if (lines == null || lines.Count == 0) return;
            StringBuilder sb = new StringBuilder();
            int n = Math.Min(lines.Count, 200);
            for (int i = 0; i < n; i++) sb.AppendLine(lines[i]);
            LogText(sb.ToString());
        }

        static int SelfTest()
        {
            string root = Path.Combine(Path.GetTempPath(), "wc_selftest_" + Guid.NewGuid().ToString("N"));
            int code = 0;
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "a", "b"));
                File.WriteAllText(Path.Combine(root, "a", "b", "x.txt"), "x");

                Target t = new Target();
                t.Id = "test";
                t.Name = "test";
                t.Kind = TargetKind.Folder;
                t.Paths = new string[] { root };

                long freed = Cleaner.Clean(t, new List<string>());
                if (freed <= 0) code = 1;
                if (Directory.GetFileSystemEntries(root).Length != 0) code = 1;
            }
            catch { code = 1; }
            finally
            {
                try { Directory.Delete(root, true); }
                catch { }
            }
            return code;
        }

        static void ScanToFile(string path)
        {
            List<Target> targets = Catalog.Create();
            StringBuilder sb = new StringBuilder();
            foreach (Target t in targets)
            {
                long s = 0;
                try { s = Cleaner.Measure(t); }
                catch { }
                sb.AppendLine(t.Id + "\t" + s + "\t" + t.Name);
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static void AdminClean(string ids, string outPath)
        {
            List<Target> targets = Catalog.Create();
            string[] wanted = ids.Split(',');
            long total = 0;
            StringBuilder sb = new StringBuilder();

            foreach (Target t in targets)
            {
                bool match = false;
                foreach (string w in wanted) { if (w == t.Id) { match = true; break; } }
                if (!match) continue;

                List<string> errors = new List<string>();
                long f = 0;
                try { f = Cleaner.Clean(t, errors); }
                catch { }
                total += f;
                sb.AppendLine("OK\t" + t.Id + "\t" + f + "\t" + errors.Count);
            }

            sb.AppendLine("TOTAL\t" + total);
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        }

        static void AdminRam(string outPath)
        {
            long total, before;
            int load;
            Memory.Status(out total, out before, out load);

            bool ok = Memory.PurgeStandby();
            Thread.Sleep(600);

            long total2, after;
            int load2;
            Memory.Status(out total2, out after, out load2);

            long gained = after - before;
            if (gained < 0) gained = 0;
            if (!ok) gained = -1;

            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, "TOTAL\t" + gained + "\n", Encoding.UTF8);
        }

        static long ReadTotal(string path)
        {
            long v = -1;
            try
            {
                if (File.Exists(path))
                {
                    string[] lines = File.ReadAllLines(path);
                    foreach (string l in lines)
                    {
                        if (l.StartsWith("TOTAL\t")) long.TryParse(l.Substring(6), out v);
                    }
                    File.Delete(path);
                }
            }
            catch { }
            return v;
        }

        public static long RunElevatedClean(string ids)
        {
            string resultPath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "admin-result.txt");
            try { if (File.Exists(resultPath)) File.Delete(resultPath); }
            catch { }

            ProcessStartInfo psi = new ProcessStartInfo(
                Application.ExecutablePath,
                "--admin-clean " + ids + " --out \"" + resultPath + "\"");
            psi.Verb = "runas";
            psi.UseShellExecute = true;

            try
            {
                Process p = Process.Start(psi);
                if (!p.WaitForExit(10 * 60 * 1000))
                {
                    try { p.Kill(); }
                    catch { }
                    return -1;
                }
            }
            catch { return -1; }

            return ReadTotal(resultPath);
        }

        public static long RunElevatedRam()
        {
            string resultPath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "admin-ram.txt");
            try { if (File.Exists(resultPath)) File.Delete(resultPath); }
            catch { }

            ProcessStartInfo psi = new ProcessStartInfo(
                Application.ExecutablePath,
                "--admin-ram --out \"" + resultPath + "\"");
            psi.Verb = "runas";
            psi.UseShellExecute = true;

            try
            {
                Process p = Process.Start(psi);
                if (!p.WaitForExit(10 * 60 * 1000))
                {
                    try { p.Kill(); }
                    catch { }
                    return -1;
                }
            }
            catch { return -1; }

            return ReadTotal(resultPath);
        }
    }
}
