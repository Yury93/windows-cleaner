using System;
using System.Collections.Generic;
using System.IO;

namespace WindowsCleaner
{
    /// <summary>
    /// Builds the list of known safe cleanup targets.
    /// </summary>
    static class Catalog
    {
        public static List<Target> Create()
        {
            List<Target> list = new List<Target>();
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

            Target rec = new Target();
            rec.Id = "recycle";
            rec.Name = "Корзина";
            rec.Kind = TargetKind.RecycleBin;
            rec.Paths = new string[0];
            list.Add(rec);

            Target tTemp = Folder("temp", "Временные файлы приложений", new string[] { Path.GetTempPath() }, false, null);
            tTemp.MinAgeMinutes = 30;
            list.Add(tTemp);
            Target tWinTemp = Folder("wintemp", "Временные файлы Windows", new string[] { Path.Combine(win, "Temp") }, true, null);
            tWinTemp.MinAgeMinutes = 30;
            list.Add(tWinTemp);
            list.Add(Folder("wupdate", "Кэш обновлений Windows", new string[] { Path.Combine(win, @"SoftwareDistribution\Download") }, true, null));
            list.Add(Folder("do", "Кэш оптимизации доставки", new string[] { Path.Combine(win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache") }, true, null));
            list.Add(Folder("thumbs", "Кэш эскизов проводника", new string[] { Path.Combine(local, @"Microsoft\Windows\Explorer") }, false, IsThumb));
            list.Add(Folder("crash", "Дампы и отчёты о сбоях", new string[] { Path.Combine(local, "CrashDumps"), Path.Combine(local, @"Microsoft\Windows\WER") }, false, null));
            Target tNpm = Folder("npm", "Кэш npm", new string[] { Path.Combine(local, "npm-cache") }, false, null);
            tNpm.AutoCheck = false;
            list.Add(tNpm);
            Target tPip = Folder("pip", "Кэш pip", new string[] { Path.Combine(local, @"pip\Cache") }, false, null);
            tPip.AutoCheck = false;
            list.Add(tPip);
            list.Add(Folder("nvidia", "Установщики NVIDIA", new string[] { Path.Combine(common, @"NVIDIA Corporation\Downloader") }, true, null));

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Target tPnpm = Folder("pnpm", "Кэш pnpm", new string[] { Path.Combine(local, @"pnpm\store") }, false, null);
            tPnpm.AutoCheck = false;
            list.Add(tPnpm);
            Target tYarn = Folder("yarn", "Кэш Yarn", new string[] { Path.Combine(local, @"Yarn\Cache") }, false, null);
            tYarn.AutoCheck = false;
            list.Add(tYarn);
            Target tGradle = Folder("gradle", "Кэш Gradle", new string[] { Path.Combine(userProfile, @".gradle\caches") }, false, null);
            tGradle.AutoCheck = false;
            list.Add(tGradle);
            Target tNuget = Folder("nuget", "Кэш NuGet", new string[] { Path.Combine(userProfile, @".nuget\packages") }, false, null);
            tNuget.AutoCheck = false;
            list.Add(tNuget);
            Target tMaven = Folder("maven", "Кэш Maven", new string[] { Path.Combine(userProfile, @".m2\repository") }, false, null);
            tMaven.AutoCheck = false;
            list.Add(tMaven);
            Target tCargo = Folder("cargo", "Кэш Cargo", new string[] { Path.Combine(userProfile, @".cargo\registry") }, false, null);
            tCargo.AutoCheck = false;
            list.Add(tCargo);

            List<string> steam = Steam.Libraries();
            for (int i = 0; i < steam.Count; i++)
            {
                string sa = steam[i];
                Target sd = Folder("steamdl" + i, "Steam: незавершённые загрузки", new string[] { Path.Combine(sa, "downloading") }, false, null);
                sd.MinAgeMinutes = 30;
                sd.AutoCheck = false;
                list.Add(sd);
                list.Add(Folder("steamsc" + i, "Steam: кэш шейдеров", new string[] { Path.Combine(sa, "shadercache") }, false, null));
            }

            return list;
        }

        static bool IsThumb(string path)
        {
            string n = Path.GetFileName(path).ToLowerInvariant();
            return n.StartsWith("thumbcache_") || n.StartsWith("iconcache_");
        }

        static Target Folder(string id, string name, string[] paths, bool admin, Func<string, bool> filter)
        {
            Target t = new Target();
            t.Id = id;
            t.Name = name;
            t.Paths = paths;
            t.NeedsAdmin = admin;
            t.Filter = filter;
            t.Kind = TargetKind.Folder;
            return t;
        }
    }
}
