using System;
using System.IO;

namespace WindowsCleaner
{
    /// <summary>
    /// Free space of a drive and human-readable byte formatting.
    /// </summary>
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
}
