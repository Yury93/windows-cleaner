using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WindowsCleaner
{
    partial class MainForm
    {
        void BuildSys(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 122;
            top.Padding = new Padding(14, 10, 14, 8);

            lblSysPage = new Label();
            lblSysPage.AutoSize = true;
            lblSysPage.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblSysPage.Location = new Point(14, 10);

            lblSysHib = new Label();
            lblSysHib.AutoSize = true;
            lblSysHib.Location = new Point(14, 38);

            lblSysNote = new Label();
            lblSysNote.AutoSize = false;
            lblSysNote.Location = new Point(14, 64);
            lblSysNote.Size = new Size(700, 26);
            lblSysNote.ForeColor = Color.DimGray;
            lblSysNote.Text = "Резервы Windows. Здесь только просмотр и переход в штатные настройки — без скрытых изменений.";

            lblSysGrowth = new Label();
            lblSysGrowth.AutoSize = false;
            lblSysGrowth.Location = new Point(14, 90);
            lblSysGrowth.Size = new Size(700, 24);
            lblSysGrowth.ForeColor = Color.DarkSlateGray;

            top.Controls.Add(lblSysPage);
            top.Controls.Add(lblSysHib);
            top.Controls.Add(lblSysNote);
            top.Controls.Add(lblSysGrowth);

            Label explain = new Label();
            explain.Dock = DockStyle.Fill;
            explain.Padding = new Padding(18, 14, 18, 14);
            explain.Text =
                "Что можно сделать:\r\n\r\n" +
                "• Файл подкачки — посмотреть размер и открыть настройки. Не урезайте его без анализа пика и лимита памяти.\r\n" +
                "• Гибернация — отключить, чтобы вернуть hiberfil.sys. Вместе с ней отключится быстрый запуск.\r\n" +
                "• Очистка компонентов Windows (DISM) — освобождает WinSxS; обычно 10–30 минут.\r\n" +
                "• Storage Sense и «Очистка диска» — штатные средства Windows.\r\n" +
                "• Точки восстановления — посмотреть и настроить квоту.";

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 100;
            bottom.Padding = new Padding(14, 10, 14, 10);

            btnPagefile = new Button();
            btnPagefile.Text = "Настройки подкачки";
            btnPagefile.Location = new Point(14, 10);
            btnPagefile.Size = new Size(210, 34);

            btnHiber = new Button();
            btnHiber.Text = "Гибернация";
            btnHiber.Location = new Point(232, 10);
            btnHiber.Size = new Size(190, 34);

            btnRestore = new Button();
            btnRestore.Text = "Точки восстановления";
            btnRestore.Location = new Point(430, 10);
            btnRestore.Size = new Size(200, 34);

            btnDism = new Button();
            btnDism.Text = "Очистка компонентов (DISM)";
            btnDism.Location = new Point(14, 52);
            btnDism.Size = new Size(210, 34);

            btnStorage = new Button();
            btnStorage.Text = "Storage Sense";
            btnStorage.Location = new Point(232, 52);
            btnStorage.Size = new Size(190, 34);

            btnCleanmgr = new Button();
            btnCleanmgr.Text = "Очистка диска";
            btnCleanmgr.Location = new Point(430, 52);
            btnCleanmgr.Size = new Size(150, 34);

            btnReport = new Button();
            btnReport.Text = "Отчёт";
            btnReport.Location = new Point(590, 52);
            btnReport.Size = new Size(100, 34);
            btnReport.Click += delegate { ExportReport(); };

            btnPagefile.Click += delegate { StartElevated("SystemPropertiesPerformance.exe", ""); };
            btnHiber.Click += delegate { ToggleHibernation(); };
            btnRestore.Click += delegate { StartElevated("SystemPropertiesProtection.exe", ""); };
            btnDism.Click += delegate { StartDism(); };
            btnStorage.Click += delegate { OpenLink("ms-settings:storagesense"); };
            btnCleanmgr.Click += delegate { OpenLink("cleanmgr.exe"); };

            bottom.Controls.Add(btnPagefile);
            bottom.Controls.Add(btnHiber);
            bottom.Controls.Add(btnRestore);
            bottom.Controls.Add(btnDism);
            bottom.Controls.Add(btnStorage);
            bottom.Controls.Add(btnCleanmgr);
            bottom.Controls.Add(btnReport);

            page.Controls.Add(explain);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void UpdateSys()
        {
            double fileGB, allocGB, curGB, peakGB;
            bool auto;
            SystemInfo.Pagefile(out fileGB, out allocGB, out curGB, out peakGB, out auto);
            lblSysPage.Text = string.Format(
                "Файл подкачки: {0:0.0} ГБ на диске · выделено {1:0.0} · занято {2:0.0} · пик {3:0.0} · {4}",
                fileGB, allocGB, curGB, peakGB, auto ? "авто" : "вручную");

            long hib = SystemInfo.HiberfilBytes();
            lblSysHib.Text = hib > 0
                ? "Гибернация включена: hiberfil.sys " + Disk.Fmt(hib)
                : "Гибернация отключена: hiberfil.sys отсутствует";
            btnHiber.Text = hib > 0 ? "Отключить гибернацию" : "Включить гибернацию";
            lblSysGrowth.Text = history.GrowthText(targets == null ? new List<Target>() : targets, 7, SystemInfo.PagefileBytes(), SystemInfo.HiberfilBytes());
        }

        void ToggleHibernation()
        {
            long hib = SystemInfo.HiberfilBytes();
            bool on = hib > 0;
            string msg = on
                ? "Отключить гибернацию и вернуть " + Disk.Fmt(hib) + "?\r\n\r\nВместе с ней отключится быстрый запуск."
                : "Включить гибернацию?\r\n\r\nОна снова начнёт занимать место на диске. Быстрый запуск сам не включится.";
            if (MessageBox.Show(this, msg, "Гибернация", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            StartElevated("powercfg.exe", on ? "/h off" : "/h on");

            Thread th = new Thread(delegate()
            {
                Thread.Sleep(2000);
                try { BeginInvoke(new MethodInvoker(UpdateSys)); }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void StartDism()
        {
            string msg = "Очистка компонентов Windows может занять 10–30 минут и требует прав администратора.\r\n\r\n" +
                         "Откроется отдельное окно с прогрессом. Продолжить?";
            if (MessageBox.Show(this, msg, "DISM", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/k Dism.exe /Online /Cleanup-Image /StartComponentCleanup");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
            }
            catch { }
        }

        static void StartElevated(string file, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
            }
            catch { }
        }

        static void OpenLink(string target)
        {
            try { Process.Start(target); }
            catch { }
        }

        void ExportReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Windows Cleaner report");
            sb.AppendLine("Generated\t" + DateTime.Now.ToString("s"));

            long free, total;
            Disk.Get(out free, out total);
            sb.AppendLine("Free bytes\t" + free);
            sb.AppendLine("Total bytes\t" + total);
            sb.AppendLine("Id\tName\tSize\tNeedsAdmin");
            if (targets != null)
            {
                foreach (Target t in targets)
                    sb.AppendLine(string.Format("{0}\t{1}\t{2}\t{3}", t.Id, t.Name, t.Size, t.NeedsAdmin));
            }

            double fileGB, allocGB, curGB, peakGB;
            bool auto;
            SystemInfo.Pagefile(out fileGB, out allocGB, out curGB, out peakGB, out auto);
            sb.AppendLine(string.Format("PagefileFileGB\t{0:0.0}", fileGB));
            sb.AppendLine(string.Format("PagefileAllocGB\t{0:0.0}", allocGB));
            sb.AppendLine(string.Format("PagefileCurrentGB\t{0:0.0}", curGB));
            sb.AppendLine(string.Format("PagefilePeakGB\t{0:0.0}", peakGB));
            sb.AppendLine("PagefileAuto\t" + auto);
            sb.AppendLine("HiberfilBytes\t" + SystemInfo.HiberfilBytes());
            sb.AppendLine(history.GrowthText(targets == null ? new List<Target>() : targets, 7, SystemInfo.PagefileBytes(), SystemInfo.HiberfilBytes()));

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "TSV (*.tsv)|*.tsv|All files (*.*)|*.*";
                dlg.FileName = "WindowsCleaner-report-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".tsv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                    lblSysNote.Text = "Отчёт сохранён: " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Отчёт", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
