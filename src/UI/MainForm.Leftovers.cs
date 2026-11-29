using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace WindowsCleaner
{
    partial class MainForm
    {
        void BuildLeft(TabPage page)
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 74;
            top.Padding = new Padding(14, 8, 14, 6);

            lblLeftWarn = new Label();
            lblLeftWarn.AutoSize = true;
            lblLeftWarn.ForeColor = Color.DarkOrange;
            lblLeftWarn.Location = new Point(14, 8);

            lblLeftStatus = new Label();
            lblLeftStatus.AutoSize = true;
            lblLeftStatus.Location = new Point(14, 38);
            lblLeftStatus.ForeColor = Color.DimGray;

            top.Controls.Add(lblLeftWarn);
            top.Controls.Add(lblLeftStatus);

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Padding = new Padding(14, 4, 14, 4);

            leftList = new ListView();
            leftList.Dock = DockStyle.Fill;
            leftList.View = View.Details;
            leftList.FullRowSelect = true;
            leftList.HideSelection = false;
            leftList.MultiSelect = true;
            leftList.Columns.Add("Папка", 500);
            leftList.Columns.Add("Размер", 100, HorizontalAlignment.Right);
            leftList.Columns.Add("Изменена", 110);
            leftList.DoubleClick += delegate { OpenLeftSelected(); };
            host.Controls.Add(leftList);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 100;
            bottom.Padding = new Padding(14, 10, 14, 10);

            leftDates = new ComboBox();
            leftDates.DropDownStyle = ComboBoxStyle.DropDownList;
            leftDates.Location = new Point(14, 10);
            leftDates.Size = new Size(150, 26);

            btnSnapshot = new Button();
            btnSnapshot.Text = "Снимок";
            btnSnapshot.Location = new Point(174, 10);
            btnSnapshot.Size = new Size(110, 34);
            btnSnapshot.Click += delegate { TakeSnapshot(); };

            btnCompare = new Button();
            btnCompare.Text = "Сравнить";
            btnCompare.Location = new Point(294, 10);
            btnCompare.Size = new Size(120, 34);
            btnCompare.Click += delegate { CompareSnapshot(); };

            btnBig = new Button();
            btnBig.Text = "Крупные папки";
            btnBig.Location = new Point(424, 10);
            btnBig.Size = new Size(150, 34);
            btnBig.Click += delegate { ShowBigFolders(); };

            btnLeftCancel = new Button();
            btnLeftCancel.Text = "Отмена";
            btnLeftCancel.Location = new Point(584, 10);
            btnLeftCancel.Size = new Size(100, 34);
            btnLeftCancel.Enabled = false;
            btnLeftCancel.Click += delegate { leftCancel = true; };

            btnDeleteLeft = new Button();
            btnDeleteLeft.Text = "Удалить в корзину";
            btnDeleteLeft.Location = new Point(14, 52);
            btnDeleteLeft.Size = new Size(200, 34);
            btnDeleteLeft.Click += delegate { DeleteLeftSelected(); };

            Label note = new Label();
            note.AutoSize = false;
            note.Location = new Point(226, 58);
            note.Size = new Size(480, 24);
            note.ForeColor = Color.DimGray;
            note.Text = "Удаление идёт в корзину — можно восстановить. Сохранения проверяйте глазами.";

            bottom.Controls.Add(leftDates);
            bottom.Controls.Add(btnSnapshot);
            bottom.Controls.Add(btnCompare);
            bottom.Controls.Add(btnBig);
            bottom.Controls.Add(btnLeftCancel);
            bottom.Controls.Add(btnDeleteLeft);
            bottom.Controls.Add(note);

            page.Controls.Add(host);
            page.Controls.Add(top);
            page.Controls.Add(bottom);
        }

        void SetLeftBusy(bool busy)
        {
            btnSnapshot.Enabled = !busy;
            btnCompare.Enabled = !busy;
            btnBig.Enabled = !busy;
            btnDeleteLeft.Enabled = !busy;
            btnLeftCancel.Enabled = busy;
        }

        void UpdateLeftDates()
        {
            leftDates.Items.Clear();
            List<DateTime> dates = leftovers.SnapshotDates();
            foreach (DateTime d in dates) leftDates.Items.Add(d.ToString("yyyy-MM-dd"));
            if (leftDates.Items.Count > 0) leftDates.SelectedIndex = leftDates.Items.Count - 1;

            string[] names = new string[] { "qbittorrent", "utorrent", "transmission", "deluge" };
            lblLeftWarn.Text = "";
            foreach (string n in names)
            {
                if (Process.GetProcessesByName(n).Length > 0)
                {
                    lblLeftWarn.Text = "Торрент-клиент запущен: сначала уберите раздачу, иначе папка вернётся.";
                    break;
                }
            }
        }

        void TakeSnapshot()
        {
            leftCancel = false;
            SetLeftBusy(true);
            lblLeftStatus.Text = "Делаю снимок папок…";

            Thread th = new Thread(delegate()
            {
                try { leftovers.TakeSnapshot(delegate { return leftCancel; }); }
                catch { }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        bool cancelled = leftCancel;
                        leftCancel = false;
                        SetLeftBusy(false);
                        UpdateLeftDates();
                        lblLeftStatus.Text = cancelled ? "Снимок отменён." : "Снимок сохранён.";
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void CompareSnapshot()
        {
            if (leftDates.SelectedItem == null)
            {
                lblLeftStatus.Text = "Сначала сделайте снимок.";
                return;
            }
            DateTime date;
            if (!DateTime.TryParseExact(leftDates.SelectedItem.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return;

            leftCancel = false;
            SetLeftBusy(true);
            lblLeftStatus.Text = "Сравниваю с " + leftDates.SelectedItem + "…";

            Thread th = new Thread(delegate()
            {
                List<LeftItem> res = null;
                try { res = leftovers.NewSince(date, delegate { return leftCancel; }); }
                catch { }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        bool cancelled = leftCancel;
                        leftCancel = false;
                        SetLeftBusy(false);
                        if (res != null) FillLeft(res);
                        if (cancelled) lblLeftStatus.Text = "Сравнение отменено.";
                        else if (res == null) lblLeftStatus.Text = "Ошибка сканирования.";
                        else lblLeftStatus.Text = "Новых папок крупнее 100 МБ: " + res.Count + ".";
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void ShowBigFolders()
        {
            leftCancel = false;
            SetLeftBusy(true);
            lblLeftStatus.Text = "Считаю крупные папки…";

            Thread th = new Thread(delegate()
            {
                List<LeftItem> res = null;
                try { res = leftovers.BigFolders(delegate { return leftCancel; }); }
                catch { }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        bool cancelled = leftCancel;
                        leftCancel = false;
                        SetLeftBusy(false);
                        if (res != null) FillLeft(res);
                        if (cancelled) lblLeftStatus.Text = "Отменено.";
                        else if (res == null) lblLeftStatus.Text = "Ошибка сканирования.";
                        else lblLeftStatus.Text = "Крупных папок: " + res.Count + ".";
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void FillLeft(List<LeftItem> items)
        {
            leftList.BeginUpdate();
            leftList.Items.Clear();
            foreach (LeftItem it in items)
            {
                ListViewItem li = new ListViewItem(it.Path);
                li.SubItems.Add(Disk.Fmt(it.Size));
                li.SubItems.Add(it.Modified == DateTime.MinValue ? "" : it.Modified.ToString("dd.MM.yyyy"));
                li.Tag = it;
                leftList.Items.Add(li);
            }
            leftList.EndUpdate();
        }

        void OpenLeftSelected()
        {
            if (leftList.SelectedItems.Count == 0) return;
            LeftItem it = (LeftItem)leftList.SelectedItems[0].Tag;
            try { Process.Start("explorer.exe", "\"" + it.Path + "\""); }
            catch { }
        }

        void DeleteLeftSelected()
        {
            if (leftList.SelectedItems.Count == 0)
            {
                lblLeftStatus.Text = "Выберите папки в списке.";
                return;
            }

            List<string> paths = new List<string>();
            long total = 0;
            foreach (ListViewItem li in leftList.SelectedItems)
            {
                LeftItem it = (LeftItem)li.Tag;
                paths.Add(it.Path);
                total += it.Size;
            }

            string msg = "Переместить в корзину " + paths.Count + " папок на " + Disk.Fmt(total) + "?\r\n\r\n" +
                         "Папки с сохранениями лучше не удалять. Восстановить можно из корзины.";
            if (MessageBox.Show(this, msg, "Остатки", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            bool ok = Leftovers.ToRecycleBin(paths);
            if (!ok)
            {
                lblLeftStatus.Text = "Не удалось переместить (занято или нет прав).";
                return;
            }

            List<ListViewItem> remove = new List<ListViewItem>();
            foreach (ListViewItem li in leftList.SelectedItems) remove.Add(li);
            foreach (ListViewItem li in remove) li.Remove();
            lblLeftStatus.Text = "Перемещено в корзину: " + remove.Count + ".";
        }
    }
}
