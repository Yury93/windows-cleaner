using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WindowsCleaner
{
    /// <summary>
    /// Entry point: command-line modes (--scan, --selftest, --admin-clean, --admin-ram)
    /// and the main window. Business logic lives in Core, file/elevation helpers in Infrastructure.
    /// </summary>
    static class Program
    {
        public const string WindowTitle = "Windows Cleaner — диск и память";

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
                    IntPtr h = User32Native.FindWindow(null, WindowTitle);
                    if (h != IntPtr.Zero)
                    {
                        User32Native.ShowWindow(h, 9);
                        User32Native.SetForegroundWindow(h);
                    }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { AppLog.Error(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { AppLog.Error(e.ExceptionObject as Exception); };
                try { Application.Run(new MainForm()); }
                catch (Exception ex) { AppLog.Error(ex); throw; }
            }
        }

        internal static string Arg(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == name) return i + 1 < args.Length ? args[i + 1] : "";
            }
            return null;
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

                Cleaner cleaner = new Cleaner(new ShellRecycleBin());
                long freed = cleaner.Clean(t, new List<string>());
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
            Cleaner cleaner = new Cleaner(new ShellRecycleBin());
            StringBuilder sb = new StringBuilder();
            foreach (Target t in targets)
            {
                long s = 0;
                try { s = cleaner.Measure(t); }
                catch { }
                sb.AppendLine(t.Id + "\t" + s + "\t" + t.Name);
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static void AdminClean(string ids, string outPath)
        {
            List<Target> targets = Catalog.Create();
            Cleaner cleaner = new Cleaner(new ShellRecycleBin());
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
                try { f = cleaner.Clean(t, errors); }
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
    }
}
