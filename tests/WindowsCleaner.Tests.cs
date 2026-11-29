using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace WindowsCleaner.Tests
{
    /// <summary>
    /// Dependency-free test runner for the built-in .NET Framework compiler.
    /// Run with tests\run-tests.ps1 (also used by CI).
    /// Every test works in temporary folders and never touches the real caches or recycle bin.
    /// </summary>
    static class TestRunner
    {
        static int _passed;
        static int _failed;
        static readonly List<string> _failures = new List<string>();

        [STAThread]
        static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;

            Run("Disk.Fmt formats bytes", FmtUnits);
            Run("Program.Arg parses command line", ArgParsing);
            Run("AppPaths points to LocalAppData", AppPathsAreSane);
            Run("Catalog has unique and complete targets", CatalogIsWellFormed);

            Run("Cleaner.Measure sums nested files", CleanerMeasureSumsFiles);
            Run("Cleaner.Measure respects filter", CleanerMeasureRespectsFilter);
            Run("Cleaner.Clean removes entries and reports freed bytes", CleanerCleanRemovesEntries);
            Run("Cleaner.Clean deletes read-only files", CleanerCleanDeletesReadOnly);
            Run("Cleaner.Clean keeps files younger than MinAgeMinutes", CleanerCleanKeepsFreshFiles);
            Run("Cleaner.Clean respects filter", CleanerCleanRespectsFilter);
            Run("Cleaner uses the injected recycle bin", CleanerUsesInjectedRecycleBin);

            Run("History.Save writes one record per day", HistorySaveOncePerDay);
            Run("History.GrowthText reports growth since baseline", HistoryGrowthCalculatesDelta);
            Run("History.GrowthText handles empty history", HistoryGrowthWithoutData);
            Run("History.GrowthText handles missing baseline", HistoryGrowthWithoutOldRecord);

            Run("Leftovers snapshot and NewSince", LeftoversSnapshotAndNewSince);
            Run("Leftovers ignores nested and skipped folders", LeftoversIgnoresNestedAndSkippedNames);
            Run("Leftovers.BigFolders lists large top-level folders", LeftoversBigFolders);
            Run("Leftovers.ToRecycleBin rejects empty lists", LeftoversToRecycleBinRejectsEmpty);

            Run("Memory.Status returns sane values", MemoryStatusIsSane);
            Run("Memory.TopProcesses is limited and sorted", MemoryTopProcessesLimitedAndSorted);
            Run("SystemInfo sizes are non-negative", SystemInfoSizesAreNonNegative);
            Run("Steam libraries that exist are returned", SteamLibrariesAreExistingDirs);
            Run("Elevation.ReadTotal reads and deletes result file", ElevationReadsTotalFile);

            Console.WriteLine();
            if (_failures.Count > 0)
            {
                Console.WriteLine("Failures:");
                foreach (string f in _failures) Console.WriteLine("  - " + f);
                Console.WriteLine();
            }
            Console.WriteLine(string.Format("Tests: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                _failures.Add(name + ": " + ex.Message);
                Console.WriteLine("FAIL  " + name + " — " + ex.Message);
            }
        }

        static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static void Eq(object expected, object actual, string what)
        {
            if (!object.Equals(expected, actual))
                throw new Exception(what + ": expected <" + expected + ">, got <" + actual + ">");
        }

        // ---------- temp helpers ----------

        static string NewTempDir()
        {
            string p = Path.Combine(Path.GetTempPath(), "wc_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(p);
            return p;
        }

        static void RemoveDir(string p)
        {
            try { Directory.Delete(p, true); }
            catch { }
        }

        static string WriteFile(string path, int bytes)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, new byte[bytes]);
            return path;
        }

        static Target FolderTarget(string id, string name, string[] paths)
        {
            Target t = new Target();
            t.Id = id;
            t.Name = name;
            t.Kind = TargetKind.Folder;
            t.Paths = paths;
            return t;
        }

        class FakeRecycleBin : IRecycleBin
        {
            public long Value;
            public int EmptyCalls;

            public long Size()
            {
                return Value;
            }

            public void Empty()
            {
                EmptyCalls++;
                Value = 0;
            }
        }

        // ---------- tests ----------

        static void FmtUnits()
        {
            Eq("1023 Б", Disk.Fmt(1023), "bytes");
            Eq("1 КБ", Disk.Fmt(1024), "kb");
            Eq("2 КБ", Disk.Fmt(2048), "kb rounding");
            Eq("1 МБ", Disk.Fmt(1048576), "mb");
            Eq("1.5 ГБ", Disk.Fmt(1610612736L), "gb");
        }

        static void ArgParsing()
        {
            Eq("out.txt", Program.Arg(new string[] { "--scan", "out.txt" }, "--scan"), "value");
            Eq("", Program.Arg(new string[] { "--selftest" }, "--selftest"), "flag without value");
            Eq(null, Program.Arg(new string[] { "--scan", "x" }, "--other"), "absent");
        }

        static void AppPathsAreSane()
        {
            Assert(AppPaths.DataDir.EndsWith("WindowsCleaner", StringComparison.OrdinalIgnoreCase), "DataDir: " + AppPaths.DataDir);
            Assert(AppPaths.SnapshotsDir.EndsWith("snapshots", StringComparison.OrdinalIgnoreCase), "SnapshotsDir: " + AppPaths.SnapshotsDir);
            Assert(AppPaths.LogFile.EndsWith("log.txt", StringComparison.OrdinalIgnoreCase), "LogFile: " + AppPaths.LogFile);
        }

        static void CatalogIsWellFormed()
        {
            List<Target> targets = Catalog.Create();
            Assert(targets.Count >= 14, "expected at least 14 targets, got " + targets.Count);

            Dictionary<string, Target> byId = new Dictionary<string, Target>();
            bool hasAdmin = false;
            foreach (Target t in targets)
            {
                Assert(!string.IsNullOrEmpty(t.Id), "target with empty id");
                Assert(!string.IsNullOrEmpty(t.Name), "target " + t.Id + " has no name");
                Assert(!byId.ContainsKey(t.Id), "duplicate id " + t.Id);
                byId[t.Id] = t;
                if (t.NeedsAdmin) hasAdmin = true;

                if (t.Kind == TargetKind.Folder)
                {
                    Assert(t.Paths != null && t.Paths.Length > 0, "folder target " + t.Id + " has no paths");
                    foreach (string p in t.Paths) Assert(!string.IsNullOrEmpty(p), "empty path in " + t.Id);
                }
            }

            Assert(byId.ContainsKey("recycle"), "missing recycle target");
            Eq(TargetKind.RecycleBin, byId["recycle"].Kind, "recycle kind");
            Assert(byId.ContainsKey("temp"), "missing temp target");
            Eq(30, byId["temp"].MinAgeMinutes, "temp min age");
            Assert(byId["temp"].AutoCheck, "temp should be auto-checked");
            Assert(byId.ContainsKey("npm") && !byId["npm"].AutoCheck, "npm should not be auto-checked");
            Assert(byId.ContainsKey("pip") && !byId["pip"].AutoCheck, "pip should not be auto-checked");
            Assert(hasAdmin, "at least one target should need admin");
        }

        static void CleanerMeasureSumsFiles()
        {
            string root = NewTempDir();
            try
            {
                WriteFile(Path.Combine(root, "a.txt"), 10);
                WriteFile(Path.Combine(root, "sub", "b.txt"), 20);
                WriteFile(Path.Combine(root, "sub", "deep", "c.txt"), 30);

                Cleaner cleaner = new Cleaner(new FakeRecycleBin());
                Eq(60L, cleaner.Measure(FolderTarget("t", "t", new string[] { root })), "measured size");
            }
            finally { RemoveDir(root); }
        }

        static void CleanerMeasureRespectsFilter()
        {
            string root = NewTempDir();
            try
            {
                WriteFile(Path.Combine(root, "thumbcache_1.db"), 10);
                WriteFile(Path.Combine(root, "other.txt"), 20);
                WriteFile(Path.Combine(root, "sub", "iconcache_2.db"), 30);

                Target t = FolderTarget("thumbs", "thumbs", new string[] { root });
                t.Filter = delegate(string path)
                {
                    string n = Path.GetFileName(path).ToLowerInvariant();
                    return n.StartsWith("thumbcache_") || n.StartsWith("iconcache_");
                };

                Cleaner cleaner = new Cleaner(new FakeRecycleBin());
                Eq(40L, cleaner.Measure(t), "filtered size");
            }
            finally { RemoveDir(root); }
        }

        static void CleanerCleanRemovesEntries()
        {
            string root = NewTempDir();
            try
            {
                WriteFile(Path.Combine(root, "a.txt"), 10);
                WriteFile(Path.Combine(root, "sub", "b.txt"), 20);

                Cleaner cleaner = new Cleaner(new FakeRecycleBin());
                long freed = cleaner.Clean(FolderTarget("t", "t", new string[] { root }), new List<string>());

                Eq(30L, freed, "freed bytes");
                Eq(0, Directory.GetFileSystemEntries(root).Length, "root should be empty");
            }
            finally { RemoveDir(root); }
        }

        static void CleanerCleanDeletesReadOnly()
        {
            string root = NewTempDir();
            try
            {
                string f = WriteFile(Path.Combine(root, "locked.txt"), 25);
                File.SetAttributes(f, FileAttributes.ReadOnly);

                Cleaner cleaner = new Cleaner(new FakeRecycleBin());
                List<string> errors = new List<string>();
                long freed = cleaner.Clean(FolderTarget("t", "t", new string[] { root }), errors);

                Eq(25L, freed, "freed bytes");
                Assert(!File.Exists(f), "read-only file should be deleted");
                Eq(0, errors.Count, "no errors expected");
            }
            finally { RemoveDir(root); }
        }

        static void CleanerCleanKeepsFreshFiles()
        {
            string root = NewTempDir();
            try
            {
                string oldFile = WriteFile(Path.Combine(root, "old.tmp"), 40);
                string freshFile = WriteFile(Path.Combine(root, "fresh.tmp"), 50);
                File.SetLastWriteTime(oldFile, DateTime.Now.AddHours(-2));

                Target t = FolderTarget("t", "t", new string[] { root });
                t.MinAgeMinutes = 30;

                Cleaner cleaner = new Cleaner(new FakeRecycleBin());
                long freed = cleaner.Clean(t, new List<string>());

                Eq(40L, freed, "only the old file should be freed");
                Assert(!File.Exists(oldFile), "old file should be deleted");
                Assert(File.Exists(freshFile), "fresh file must be kept");
            }
            finally { RemoveDir(root); }
        }

        static void CleanerCleanRespectsFilter()
        {
            string root = NewTempDir();
            try
            {
                string cache = WriteFile(Path.Combine(root, "thumbcache_1.db"), 10);
                string keep = WriteFile(Path.Combine(root, "keep.txt"), 10);

                Target t = FolderTarget("thumbs", "thumbs", new string[] { root });
                t.Filter = delegate(string path)
                {
                    return Path.GetFileName(path).StartsWith("thumbcache_");
                };

                Cleaner cleaner = new Cleaner(new FakeRecycleBin());
                long freed = cleaner.Clean(t, new List<string>());

                Eq(10L, freed, "freed bytes");
                Assert(!File.Exists(cache), "filtered file should be deleted");
                Assert(File.Exists(keep), "unfiltered file must be kept");
            }
            finally { RemoveDir(root); }
        }

        static void CleanerUsesInjectedRecycleBin()
        {
            FakeRecycleBin bin = new FakeRecycleBin();
            bin.Value = 100;

            Target t = new Target();
            t.Id = "recycle";
            t.Name = "Корзина";
            t.Kind = TargetKind.RecycleBin;

            Cleaner cleaner = new Cleaner(bin);
            Eq(100L, cleaner.Measure(t), "measured recycle bin");
            Eq(100L, cleaner.Clean(t, new List<string>()), "freed recycle bin");
            Eq(1, bin.EmptyCalls, "empty calls");
            Eq(0L, bin.Value, "recycle bin should be empty");
        }

        static void HistorySaveOncePerDay()
        {
            string dir = NewTempDir();
            try
            {
                History h = new History(dir);
                List<Target> targets = new List<Target>();
                targets.Add(FolderTarget("a", "A", new string[] { "x" }));
                targets.Add(FolderTarget("b", "B", new string[] { "y" }));
                targets[0].Size = 111;
                targets[1].Size = 222;

                h.Save(targets, 10, 20);
                string file = Path.Combine(dir, "history.csv");
                Assert(File.Exists(file), "history.csv should exist");
                int lines = File.ReadAllLines(file).Length;
                Eq(4, lines, "first save lines (2 targets + pagefile + hiberfil)");

                h.Save(targets, 999, 999);
                Eq(lines, File.ReadAllLines(file).Length, "second save on the same day must not append");
            }
            finally { RemoveDir(dir); }
        }

        static void HistoryGrowthCalculatesDelta()
        {
            string dir = NewTempDir();
            try
            {
                string oldDate = DateTime.Now.Date.AddDays(-10).ToString("yyyy-MM-dd");
                string today = DateTime.Now.Date.ToString("yyyy-MM-dd");
                string file = Path.Combine(dir, "history.csv");
                File.WriteAllText(file,
                    oldDate + ",temp,104857600\r\n" +
                    oldDate + ",pagefile,0\r\n" +
                    oldDate + ",hiberfil,0\r\n" +
                    today + ",temp,209715200\r\n");

                List<Target> targets = new List<Target>();
                Target t = FolderTarget("temp", "Temp", new string[] { "x" });
                t.Size = 209715200L;
                targets.Add(t);

                History h = new History(dir);
                string text = h.GrowthText(targets, 7, 0, 0);

                Assert(text.StartsWith("За 7 дней"), "unexpected text: " + text);
                Assert(text.Contains("+100 МБ"), "expected +100 МБ in: " + text);
                Assert(text.Contains("больше всего: Temp"), "expected top target in: " + text);
            }
            finally { RemoveDir(dir); }
        }

        static void HistoryGrowthWithoutData()
        {
            string dir = NewTempDir();
            try
            {
                History h = new History(dir);
                Eq("История: данных пока нет.", h.GrowthText(new List<Target>(), 7, 0, 0), "empty history text");
            }
            finally { RemoveDir(dir); }
        }

        static void HistoryGrowthWithoutOldRecord()
        {
            string dir = NewTempDir();
            try
            {
                string today = DateTime.Now.Date.ToString("yyyy-MM-dd");
                File.WriteAllText(Path.Combine(dir, "history.csv"), today + ",temp,1\r\n");

                History h = new History(dir);
                Eq("История: нет записи старше 7 дней.", h.GrowthText(new List<Target>(), 7, 0, 0), "missing baseline text");
            }
            finally { RemoveDir(dir); }
        }

        static void LeftoversSnapshotAndNewSince()
        {
            string baseDir = NewTempDir();
            try
            {
                string roots = Path.Combine(baseDir, "Roots");
                Directory.CreateDirectory(roots);
                string snapDir = Path.Combine(baseDir, "snaps");

                Leftovers lo = new Leftovers(snapDir, delegate { return new List<string> { roots }; }, 1024);

                WriteFile(Path.Combine(roots, "GameA", "a.bin"), 2048);
                lo.TakeSnapshot(delegate { return false; });
                Eq(1, lo.SnapshotDates().Count, "one snapshot should be recorded");

                WriteFile(Path.Combine(roots, "GameB", "b.bin"), 2048);

                List<LeftItem> items = lo.NewSince(DateTime.Now, delegate { return false; });
                Eq(1, items.Count, "one new folder expected");
                Eq(Path.Combine(roots, "GameB"), items[0].Path, "new folder path");
                Eq(2048L, items[0].Size, "new folder size");
            }
            finally { RemoveDir(baseDir); }
        }

        static void LeftoversIgnoresNestedAndSkippedNames()
        {
            string baseDir = NewTempDir();
            try
            {
                string roots = Path.Combine(baseDir, "Roots");
                Directory.CreateDirectory(roots);
                string snapDir = Path.Combine(baseDir, "snaps");

                Leftovers lo = new Leftovers(snapDir, delegate { return new List<string> { roots }; }, 1024);
                lo.TakeSnapshot(delegate { return false; });

                WriteFile(Path.Combine(roots, "GameC", "c.bin"), 2048);
                WriteFile(Path.Combine(roots, "GameC", "Inner", "d.bin"), 2048);
                WriteFile(Path.Combine(roots, "Temp", "t.bin"), 2048);
                WriteFile(Path.Combine(roots, "WindowsApps", "w.bin"), 2048);

                List<LeftItem> items = lo.NewSince(DateTime.Now, delegate { return false; });
                Eq(1, items.Count, "only the top-level game folder expected");
                Eq(Path.Combine(roots, "GameC"), items[0].Path, "path");
                Eq(4096L, items[0].Size, "size should include nested files");
            }
            finally { RemoveDir(baseDir); }
        }

        static void LeftoversBigFolders()
        {
            string baseDir = NewTempDir();
            try
            {
                string roots = Path.Combine(baseDir, "Roots");
                Directory.CreateDirectory(roots);
                Leftovers lo = new Leftovers(Path.Combine(baseDir, "snaps"), delegate { return new List<string> { roots }; }, 1024);

                WriteFile(Path.Combine(roots, "Small", "s.bin"), 100);
                WriteFile(Path.Combine(roots, "Big1", "a.bin"), 2048);
                WriteFile(Path.Combine(roots, "Big2", "b.bin"), 4096);

                List<LeftItem> items = lo.BigFolders(delegate { return false; });
                Eq(2, items.Count, "small folder should be filtered out");
                Eq(Path.Combine(roots, "Big2"), items[0].Path, "largest first");
                Eq(4096L, items[0].Size, "largest size");
                Eq(Path.Combine(roots, "Big1"), items[1].Path, "second folder");
            }
            finally { RemoveDir(baseDir); }
        }

        static void LeftoversToRecycleBinRejectsEmpty()
        {
            Assert(!Leftovers.ToRecycleBin(null), "null should be rejected");
            Assert(!Leftovers.ToRecycleBin(new List<string>()), "empty list should be rejected");
        }

        static void MemoryStatusIsSane()
        {
            long total, avail;
            int load;
            Memory.Status(out total, out avail, out load);

            Assert(total > 0, "total memory should be positive");
            Assert(avail >= 0 && avail <= total, "available memory out of range");
            Assert(load >= 0 && load <= 100, "load out of range: " + load);
        }

        static void MemoryTopProcessesLimitedAndSorted()
        {
            List<Memory.ProcInfo> ps = Memory.TopProcesses(3);
            Assert(ps.Count <= 3, "got more than 3 processes");
            for (int i = 0; i < ps.Count; i++)
            {
                Assert(!string.IsNullOrEmpty(ps[i].Name), "process name is empty");
                Assert(ps[i].Working >= 0, "negative working set");
                if (i > 0) Assert(ps[i - 1].Working >= ps[i].Working, "processes are not sorted by memory");
            }
        }

        static void SystemInfoSizesAreNonNegative()
        {
            Assert(SystemInfo.HiberfilBytes() >= 0, "negative hiberfil size");
            Assert(SystemInfo.PagefileBytes() >= 0, "negative pagefile size");
        }

        static void SteamLibrariesAreExistingDirs()
        {
            List<string> libs = Steam.Libraries();
            foreach (string lib in libs)
            {
                Assert(!string.IsNullOrEmpty(lib), "empty steam library");
                Assert(Directory.Exists(lib), "steam library does not exist: " + lib);
            }
        }

        static void ElevationReadsTotalFile()
        {
            string file = Path.Combine(Path.GetTempPath(), "wc_total_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(file, "OK\ttemp\t5\t0\r\nTOTAL\t123\r\n", Encoding.UTF8);
                Eq(123L, Elevation.ReadTotal(file), "parsed total");
                Assert(!File.Exists(file), "result file should be deleted after reading");
                Eq(-1L, Elevation.ReadTotal(file), "missing file should give -1");
            }
            finally
            {
                try { File.Delete(file); }
                catch { }
            }
        }
    }
}
