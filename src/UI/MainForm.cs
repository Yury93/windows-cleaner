using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace WindowsCleaner
{
    /// <summary>
    /// Main window. Each tab lives in its own partial file; this file holds shared state,
    /// services and the layout of the window itself.
    /// </summary>
    partial class MainForm : Form
    {
        // Services
        readonly Cleaner cleaner = new Cleaner(new ShellRecycleBin());
        readonly History history = new History(AppPaths.DataDir);
        readonly Leftovers leftovers = new Leftovers(AppPaths.SnapshotsDir, Leftovers.DefaultRoots);

        // Disk tab
        ListView list;
        Label lblDisk;
        Label lblFree;
        Label lblStatus;
        ProgressBar bar;
        Button btnScan;
        Button btnClean;
        ComboBox driveBox;

        List<Target> targets;
        bool scanning;
        TabControl tabs;
        Button btnCancel;
        volatile bool cancelFlag;

        // Memory tab
        Label lblRam;
        Label lblRamInfo;
        Label lblRamStatus;
        ProgressBar ramBar;
        ListView procList;
        Button btnRefresh;
        Button btnTrim;
        Button btnStandby;

        // System tab
        Label lblSysPage;
        Label lblSysHib;
        Label lblSysNote;
        Label lblSysGrowth;
        Button btnPagefile;
        Button btnHiber;
        Button btnRestore;
        Button btnDism;
        Button btnStorage;
        Button btnCleanmgr;
        Button btnReport;

        // Leftovers tab
        ListView leftList;
        ComboBox leftDates;
        Button btnSnapshot;
        Button btnCompare;
        Button btnBig;
        Button btnDeleteLeft;
        Button btnLeftCancel;
        Label lblLeftStatus;
        Label lblLeftWarn;
        volatile bool leftCancel;

        ToolTip tip;

        public MainForm()
        {
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;

            Text = Program.WindowTitle;
            ClientSize = new Size(780, 560);
            MinimumSize = new Size(740, 480);
            StartPosition = FormStartPosition.CenterScreen;

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;

            TabPage diskPage = new TabPage("Диск");
            diskPage.UseVisualStyleBackColor = true;
            BuildDisk(diskPage);

            TabPage ramPage = new TabPage("Память");
            ramPage.UseVisualStyleBackColor = true;
            BuildRam(ramPage);

            TabPage sysPage = new TabPage("Система");
            sysPage.UseVisualStyleBackColor = true;
            BuildSys(sysPage);

            TabPage leftPage = new TabPage("Остатки");
            leftPage.UseVisualStyleBackColor = true;
            BuildLeft(leftPage);

            tabs.TabPages.Add(diskPage);
            tabs.TabPages.Add(ramPage);
            tabs.TabPages.Add(sysPage);
            tabs.TabPages.Add(leftPage);
            tabs.SelectedIndexChanged += delegate
            {
                if (tabs.SelectedIndex == 2) UpdateSys();
                if (tabs.SelectedIndex == 3) UpdateLeftDates();
            };
            Controls.Add(tabs);

            tip = new ToolTip();
            tip.AutoPopDelay = 12000;
            tip.InitialDelay = 300;
            tip.ReshowDelay = 100;
            tip.ShowAlways = true;
            SetupHints();
            lblRamStatus.Text = "Наведите на кнопку — появится подсказка.";

            Shown += delegate
            {
                UpdateDisk();
                UpdateRam();
                UpdateSys();
                FillProcesses();
                StartScan();
            };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            scanning = false;
            base.OnFormClosing(e);
        }
    }
}
