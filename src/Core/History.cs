using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WindowsCleaner
{
    /// <summary>
    /// Daily sizes of cleanup targets, kept in history.csv, and the growth summary.
    /// The storage folder is injected so tests do not touch the user's data.
    /// </summary>
    class History
    {
        readonly string dir;

        public History(string dir)
        {
            this.dir = dir;
        }

        string FilePath()
        {
            return Path.Combine(dir, "history.csv");
        }

        public void Save(List<Target> targets, long pagefileBytes, long hiberfilBytes)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                string f = FilePath();
                if (File.Exists(f))
                {
                    string[] lines = File.ReadAllLines(f);
                    int from = Math.Max(0, lines.Length - 50);
                    for (int i = from; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith(today + ",")) return;
                    }
                }

                StringBuilder sb = new StringBuilder();
                foreach (Target t in targets) sb.AppendLine(today + "," + t.Id + "," + t.Size);
                sb.AppendLine(today + ",pagefile," + pagefileBytes);
                sb.AppendLine(today + ",hiberfil," + hiberfilBytes);
                File.AppendAllText(f, sb.ToString());
            }
            catch { }
        }

        public string GrowthText(List<Target> targets, int days, long currentPagefileBytes, long currentHiberfilBytes)
        {
            try
            {
                string f = FilePath();
                if (!File.Exists(f)) return "История: данных пока нет.";

                DateTime targetDate = DateTime.Now.Date.AddDays(-days);
                Dictionary<DateTime, Dictionary<string, long>> byDate = new Dictionary<DateTime, Dictionary<string, long>>();
                foreach (string line in File.ReadAllLines(f))
                {
                    string[] p = line.Split(',');
                    if (p.Length != 3) continue;
                    DateTime d;
                    if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                    long v;
                    if (!long.TryParse(p[2], out v)) continue;
                    if (!byDate.ContainsKey(d)) byDate[d] = new Dictionary<string, long>();
                    byDate[d][p[1]] = v;
                }

                DateTime? best = null;
                foreach (DateTime d in byDate.Keys)
                {
                    if (d <= targetDate && (best == null || d > best.Value)) best = d;
                }
                if (best == null) return "История: нет записи старше " + days + " дней.";

                Dictionary<string, long> baseline = byDate[best.Value];
                long totalDelta = 0;
                string topName = null;
                long topDelta = 0;

                foreach (Target t in targets)
                {
                    long old;
                    if (!baseline.TryGetValue(t.Id, out old)) continue;
                    long delta = t.Size - old;
                    totalDelta += delta;
                    if (delta > topDelta) { topDelta = delta; topName = t.Name; }
                }

                long oldPf, oldHib;
                if (baseline.TryGetValue("pagefile", out oldPf)) totalDelta += currentPagefileBytes - oldPf;
                if (baseline.TryGetValue("hiberfil", out oldHib)) totalDelta += currentHiberfilBytes - oldHib;

                string sign = totalDelta >= 0 ? "+" : "-";
                string top = topName == null ? "" : " · больше всего: " + topName + " +" + Disk.Fmt(topDelta);
                return string.Format("За {0} дней ({1}): {2}{3}{4}", days, best.Value.ToString("dd.MM"), sign, Disk.Fmt(Math.Abs(totalDelta)), top);
            }
            catch { return "История: ошибка чтения."; }
        }
    }
}
