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
        void BuildDisk(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 82;
            top.Padding = new Padding(14, 10, 14, 8);

            lblDisk = new Label();
            lblDisk.AutoSize = true;
            lblDisk.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblDisk.Location = new Point(14, 10);

            lblFree = new Label();
            lblFree.AutoSize = true;
            lblFree.ForeColor = Color.DimGray;
            lblFree.Location = new Point(15, 38);

            bar = new ProgressBar();
            bar.Location = new Point(14, 62);
            bar.Height = 14;
            bar.Width = 700;

            driveBox = new ComboBox();
            driveBox.DropDownStyle = ComboBoxStyle.DropDownList;
            driveBox.Location = new Point(600, 8);
            driveBox.Size = new Size(110, 26);
            try
            {
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady) continue;
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        driveBox.Items.Add(d.RootDirectory.FullName);
                    }
                    catch { }
                }
                if (!string.IsNullOrEmpty(sysRoot)) driveBox.SelectedItem = sysRoot;
            }
            catch { }
            if (driveBox.SelectedIndex < 0 && driveBox.Items.Count > 0) driveBox.SelectedIndex = 0;
            driveBox.SelectedIndexChanged += delegate { UpdateDisk(); };

            top.Controls.Add(lblDisk);
            top.Controls.Add(lblFree);
            top.Controls.Add(bar);
            top.Controls.Add(driveBox);

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Padding = new Padding(14, 4, 14, 4);

            list = new ListView();
            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.MultiSelect = false;
            list.Columns.Add("Что можно очистить", 420);
            list.Columns.Add("Размер", 100, HorizontalAlignment.Right);
            list.Columns.Add("Права", 110);
            list.DoubleClick += delegate { OpenSelectedFolder(); };
            host.Controls.Add(list);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 58;
            bottom.Padding = new Padding(14, 10, 14, 10);

            lblStatus = new Label();
            lblStatus.AutoSize = false;
            lblStatus.Location = new Point(14, 14);
            lblStatus.Size = new Size(276, 34);
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;

            btnClean = new Button();
            btnClean.Text = "Очистить выбранное";
            btnClean.Size = new Size(160, 34);
            btnClean.Location = new Point(536, 10);
            btnClean.Click += delegate { CleanSelected(); };

            btnScan = new Button();
            btnScan.Text = "Сканировать";
            btnScan.Size = new Size(120, 34);
            btnScan.Location = new Point(408, 10);
            btnScan.Click += delegate { StartScan(); };

            btnCancel = new Button();
            btnCancel.Text = "Отмена";
            btnCancel.Size = new Size(100, 34);
            btnCancel.Location = new Point(300, 10);
            btnCancel.Enabled = false;
            btnCancel.Click += delegate { cancelFlag = true; };

            bottom.Controls.Add(lblStatus);
            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(btnScan);
            bottom.Controls.Add(btnClean);

            page.Controls.Add(host);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void StartScan()
        {
            if (scanning) return;
            scanning = true;
            cancelFlag = false;
            btnScan.Enabled = false;
            btnClean.Enabled = false;
            btnCancel.Enabled = true;
            lblStatus.Text = "Сканирую…";
            if (targets == null) targets = Catalog.Create();
            List<Target> snapshot = targets;

            Thread th = new Thread(delegate()
            {
                foreach (Target t in snapshot)
                {
                    if (cancelFlag) break;
                    try { t.Size = cleaner.Measure(t); }
                    catch { t.Size = 0; }
                }
                try { BeginInvoke(new MethodInvoker(FillList)); }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void FillList()
        {
            list.BeginUpdate();
            list.Items.Clear();
            int marked = 0;
            long markedBytes = 0;
            foreach (Target t in targets)
            {
                ListViewItem it = new ListViewItem(t.Name);
                it.SubItems.Add(Disk.Fmt(t.Size));
                it.SubItems.Add(t.NeedsAdmin ? "нужен админ" : "");
                it.Tag = t;
                it.Checked = t.AutoCheck && t.Size >= 50L * 1024 * 1024;
                if (it.Checked) { marked++; markedBytes += t.Size; }
                list.Items.Add(it);
            }
            list.EndUpdate();

            bool cancelled = cancelFlag;
            cancelFlag = false;
            scanning = false;
            btnScan.Enabled = true;
            btnClean.Enabled = true;
            btnCancel.Enabled = false;
            UpdateDisk();
            history.Save(targets, SystemInfo.PagefileBytes(), SystemInfo.HiberfilBytes());
            if (lblSysGrowth != null) lblSysGrowth.Text = history.GrowthText(targets, 7, SystemInfo.PagefileBytes(), SystemInfo.HiberfilBytes());
            if (cancelled) lblStatus.Text = "Сканирование отменено. Отмечено " + marked + " мест.";
            else lblStatus.Text = string.Format("Готово. Отмечено {0} мест на {1}.", marked, Disk.Fmt(markedBytes));
        }

        void CleanSelected()
        {
            List<Target> sel = new List<Target>();
            long total = 0;
            foreach (ListViewItem it in list.Items)
            {
                if (!it.Checked) continue;
                Target t = (Target)it.Tag;
                sel.Add(t);
                total += t.Size;
            }
            if (sel.Count == 0)
            {
                MessageBox.Show(this, "Ничего не выбрано.", "Windows Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string q = string.Format(
                "Удалить данные из {0} мест, освободится примерно {1}?\n\n" +
                "Файлы, которые сейчас заняты программами, останутся на месте — это нормально.",
                sel.Count, Disk.Fmt(total));
            if (MessageBox.Show(this, q, "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            List<Target> user = new List<Target>();
            List<Target> admin = new List<Target>();
            foreach (Target t in sel)
            {
                if (t.NeedsAdmin) admin.Add(t);
                else user.Add(t);
            }

            btnClean.Enabled = false;
            btnScan.Enabled = false;
            btnCancel.Enabled = true;
            cancelFlag = false;
            lblStatus.Text = "Очищаю…";

            Thread th = new Thread(delegate()
            {
                long freed = 0;
                List<string> errors = new List<string>();
                foreach (Target t in user)
                {
                    if (cancelFlag) break;
                    try { freed += cleaner.Clean(t, errors); }
                    catch (Exception ex) { errors.Add(t.Name + ": " + ex.Message); }
                }
                if (!cancelFlag && admin.Count > 0)
                {
                    long e = Elevation.RunElevatedClean(JoinIds(admin));
                    if (e > 0) freed += e;
                }
                long result = freed;
                int skipped = errors.Count;
                if (skipped > 0) AppLog.Lines(errors);
                try { BeginInvoke(new MethodInvoker(delegate { AfterClean(result, skipped); })); }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void AfterClean(long freed, int skipped)
        {
            bool cancelled = cancelFlag;
            cancelFlag = false;
            btnScan.Enabled = true;
            btnClean.Enabled = true;
            btnCancel.Enabled = false;
            UpdateDisk();
            string msg;
            if (cancelled) msg = "Отменено. Освобождено " + Disk.Fmt(freed) + ".";
            else if (freed > 0) msg = "Освобождено " + Disk.Fmt(freed) + ".";
            else msg = "Готово. Освободить нечего.";
            if (skipped > 0)
                msg += "\r\nПропущено файлов: " + skipped + " (заняты или нет прав). Подробности в log.txt.";
            MessageBox.Show(this, msg, "Windows Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            StartScan();
        }

        static string JoinIds(List<Target> items)
        {
            StringBuilder sb = new StringBuilder();
            foreach (Target t in items)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(t.Id);
            }
            return sb.ToString();
        }

        void OpenSelectedFolder()
        {
            if (list.SelectedItems.Count == 0) return;
            Target t = (Target)list.SelectedItems[0].Tag;
            if (t.Kind == TargetKind.RecycleBin)
            {
                try { Process.Start("explorer.exe", "shell:RecycleBinFolder"); }
                catch { }
                return;
            }
            if (t.Paths != null)
            {
                foreach (string p in t.Paths)
                {
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p))
                    {
                        try { Process.Start("explorer.exe", "\"" + p + "\""); }
                        catch { }
                        return;
                    }
                }
            }
            MessageBox.Show(this, "Папки нет на диске.", "Windows Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void UpdateDisk()
        {
            long free, total;
            string root = driveBox != null && driveBox.SelectedItem != null ? driveBox.SelectedItem.ToString() : null;
            if (string.IsNullOrEmpty(root)) Disk.Get(out free, out total);
            else Disk.Get(root, out free, out total);
            int freePct = total > 0 ? (int)(free * 100L / total) : 0;
            int usedPct = 100 - freePct;

            lblDisk.Text = "Свободно " + Disk.Fmt(free) + " из " + Disk.Fmt(total);
            lblFree.Text = string.Format("Занято {0}%  ·  свободно {1}%", usedPct, freePct);
            bar.Value = Math.Max(0, Math.Min(100, usedPct));
        }
    }
}
