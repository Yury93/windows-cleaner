using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WindowsCleaner
{
    /// <summary>
    /// Physical memory status, per-process working sets and the standby list.
    /// </summary>
    static class Memory
    {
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
                MemoryNative.MemoryStatusEx m = new MemoryNative.MemoryStatusEx();
                m.dwLength = (uint)Marshal.SizeOf(typeof(MemoryNative.MemoryStatusEx));
                if (MemoryNative.GlobalMemoryStatusEx(m))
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
                        if (MemoryNative.EmptyWorkingSet(p.Handle)) done++;
                    }
                    catch { }
                }
            }
            catch { }
            try { MemoryNative.EmptyWorkingSet(MemoryNative.GetCurrentProcess()); }
            catch { }
            return done;
        }

        public static bool PurgeStandby()
        {
            try
            {
                MemoryNative.EnablePrivilege("SeProfileSingleProcessPrivilege");
                IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
                Marshal.WriteInt32(ptr, MemoryNative.MemoryPurgeStandbyList);
                int st = MemoryNative.NtSetSystemInformation(MemoryNative.SystemMemoryListInformation, ptr, sizeof(int));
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
}
