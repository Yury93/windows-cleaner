using System;
using System.IO;
using System.Management;

namespace WindowsCleaner
{
    /// <summary>
    /// Windows system reserves: page file and hibernation file.
    /// </summary>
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
}
