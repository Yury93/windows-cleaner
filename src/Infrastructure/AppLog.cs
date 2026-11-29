using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WindowsCleaner
{
    /// <summary>
    /// Append-only log in the program data folder. Never throws.
    /// </summary>
    static class AppLog
    {
        public static void Text(string text)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                File.AppendAllText(AppPaths.LogFile,
                    DateTime.Now.ToString("s") + "  " + text + Environment.NewLine);
            }
            catch { }
        }

        public static void Error(Exception ex)
        {
            Text(ex == null ? "unknown error" : ex.ToString());
        }

        public static void Lines(List<string> lines)
        {
            if (lines == null || lines.Count == 0) return;
            StringBuilder sb = new StringBuilder();
            int n = Math.Min(lines.Count, 200);
            for (int i = 0; i < n; i++) sb.AppendLine(lines[i]);
            Text(sb.ToString());
        }
    }
}
