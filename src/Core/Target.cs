using System;

namespace WindowsCleaner
{
    enum TargetKind { Folder, RecycleBin }

    /// <summary>
    /// One cleanup destination: a set of folders (optionally filtered) or the recycle bin.
    /// </summary>
    class Target
    {
        public string Id;
        public string Name;
        public string[] Paths;
        public bool NeedsAdmin;
        public TargetKind Kind = TargetKind.Folder;
        public Func<string, bool> Filter;
        public long Size;
        public int MinAgeMinutes;
        public bool AutoCheck = true;
    }
}
