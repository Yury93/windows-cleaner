using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace WindowsCleaner
{
    partial class MainForm
    {
        void BuildRam(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 82;
            top.Padding = new Padding(14, 10, 14, 8);

            lblRam = new Label();
            lblRam.AutoSize = true;
            lblRam.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblRam.Location = new Point(14, 10);

            lblRamInfo = new Label();
            lblRamInfo.AutoSize = true;
            lblRamInfo.ForeColor = Color.DimGray;
            lblRamInfo.Location = new Point(15, 38);

            ramBar = new ProgressBar();
            ramBar.Location = new Point(14, 62);
            ramBar.Height = 14;
            ramBar.Width = 700;

            top.Controls.Add(lblRam);
            top.Controls.Add(lblRamInfo);
            top.Controls.Add(ramBar);

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Padding = new Padding(14, 4, 14, 4);

            procList = new ListView();
            procList.Dock = DockStyle.Fill;
            procList.View = View.Details;
            procList.FullRowSelect = true;
            procList.HideSelection = false;
            procList.MultiSelect = false;
            procList.Columns.Add("Процесс", 430);
            procList.Columns.Add("Память", 110, HorizontalAlignment.Right);
            host.Controls.Add(procList);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 58;
            bottom.Padding = new Padding(14, 10, 14, 10);

            lblRamStatus = new Label();
            lblRamStatus.AutoSize = false;
            lblRamStatus.Location = new Point(14, 14);
            lblRamStatus.Size = new Size(190, 34);
            lblRamStatus.TextAlign = ContentAlignment.MiddleLeft;

            btnStandby = new Button();
            btnStandby.Text = "Очистить standby";
            btnStandby.Size = new Size(190, 34);
            btnStandby.Location = new Point(496, 10);
            btnStandby.Click += delegate { PurgeStandby(); };

            btnTrim = new Button();
            btnTrim.Text = "Освободить ОЗУ";
            btnTrim.Size = new Size(150, 34);
            btnTrim.Location = new Point(338, 10);
            btnTrim.Click += delegate { TrimMemory(); };

            btnRefresh = new Button();
            btnRefresh.Text = "Обновить";
            btnRefresh.Size = new Size(110, 34);
            btnRefresh.Location = new Point(220, 10);
            btnRefresh.Click += delegate { FillProcesses(); UpdateRam(); };

            bottom.Controls.Add(lblRamStatus);
            bottom.Controls.Add(btnRefresh);
            bottom.Controls.Add(btnTrim);
            bottom.Controls.Add(btnStandby);

            page.Controls.Add(host);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void UpdateRam()
        {
            long total, avail;
            int load;
            Memory.Status(out total, out avail, out load);
            lblRam.Text = "ОЗУ: занято " + Disk.Fmt(total - avail) + " из " + Disk.Fmt(total);
            lblRamInfo.Text = string.Format("Свободно {0}  ·  загрузка {1}%", Disk.Fmt(avail), load);
            ramBar.Value = Math.Max(0, Math.Min(100, load));
        }

        void FillProcesses()
        {
            procList.BeginUpdate();
            procList.Items.Clear();
            List<Memory.ProcInfo> ps = Memory.TopProcesses(14);
            foreach (Memory.ProcInfo p in ps)
            {
                ListViewItem it = new ListViewItem(p.Name + "  (" + p.Pid + ")");
                it.SubItems.Add(Disk.Fmt(p.Working));
                procList.Items.Add(it);
            }
            procList.EndUpdate();
        }

        void TrimMemory()
        {
            btnTrim.Enabled = false;
            lblRamStatus.Text = "Освобождаю рабочую память…";

            Thread th = new Thread(delegate()
            {
                long total, before;
                int load;
                Memory.Status(out total, out before, out load);
                int n = Memory.TrimWorkingSets();
                Thread.Sleep(500);
                long total2, after;
                int load2;
                Memory.Status(out total2, out after, out load2);
                long gained = after - before;
                if (gained < 0) gained = 0;

                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        btnTrim.Enabled = true;
                        lblRamStatus.Text = string.Format("Процессов обработано: {0}. Свободно +{1}.", n, Disk.Fmt(gained));
                        FillProcesses();
                        UpdateRam();
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void PurgeStandby()
        {
            DialogResult r = MessageBox.Show(this,
                "Очистка standby-списка возвращает в оборот кэш Windows.\n\n" +
                "Это освободит часть ОЗУ, но системе придётся заново читать файлы с диска — " +
                "сразу после может стать чуть медленнее. Windows и сам управляет памятью, " +
                "так что это скорее косметическая мера.\n\nПродолжить?",
                "Очистить standby-список", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            btnStandby.Enabled = false;
            lblRamStatus.Text = "Запрашиваю права администратора…";

            Thread th = new Thread(delegate()
            {
                long freed = Elevation.RunElevatedRam();
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        btnStandby.Enabled = true;
                        if (freed < 0)
                        {
                            lblRamStatus.Text = "Не удалось: отменено или нет прав администратора.";
                        }
                        else
                        {
                            lblRamStatus.Text = "Standby очищен. Свободно +" + Disk.Fmt(freed) + ".";
                            UpdateRam();
                            FillProcesses();
                        }
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }
    }
}
