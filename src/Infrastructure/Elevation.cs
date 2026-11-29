using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace WindowsCleaner
{
    /// <summary>
    /// Starts the program again elevated (via UAC) to clean system caches or the standby list,
    /// and reads back the result the elevated copy wrote to a file.
    /// </summary>
    static class Elevation
    {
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

        internal static long ReadTotal(string path)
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
    }
}
