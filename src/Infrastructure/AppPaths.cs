using System;
using System.IO;

namespace WindowsCleaner
{
    /// <summary>
    /// Well-known folders the program writes to.
    /// </summary>
    static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsCleaner");
            }
        }

        public static string SnapshotsDir
        {
            get { return Path.Combine(DataDir, "snapshots"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(DataDir, "log.txt"); }
        }
    }
}
