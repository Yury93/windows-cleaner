using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace WindowsCleaner
{
    /// <summary>
    /// Finds Steam library folders (each returns the "steamapps" folder).
    /// </summary>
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
}
