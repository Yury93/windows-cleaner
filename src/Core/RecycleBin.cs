using System;
using System.IO;
using System.Runtime.InteropServices;

namespace WindowsCleaner
{
    /// <summary>
    /// Abstraction over the recycle bin so cleanup logic can be tested without touching it.
    /// </summary>
    interface IRecycleBin
    {
        long Size();
        void Empty();
    }

    /// <summary>
    /// The real recycle bin of the system drive.
    /// </summary>
    class ShellRecycleBin : IRecycleBin
    {
        static string Root()
        {
            string r = Path.GetPathRoot(Environment.SystemDirectory);
            return string.IsNullOrEmpty(r) ? "C:\\" : r;
        }

        public long Size()
        {
            try
            {
                ShellNative.RBINFO i = new ShellNative.RBINFO();
                i.cbSize = Marshal.SizeOf(typeof(ShellNative.RBINFO));
                if (ShellNative.SHQueryRecycleBin(Root(), ref i) == 0) return i.i64Size;
            }
            catch { }
            return 0;
        }

        public void Empty()
        {
            try { ShellNative.SHEmptyRecycleBin(IntPtr.Zero, Root(), 7); }
            catch { }
        }
    }
}
