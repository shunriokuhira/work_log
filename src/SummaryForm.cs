using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WorkLog
{
    public class SummaryForm : Form
    {
        ComboBox cmbRange;
        DataGridView gridStats, gridLog, gridDaily;
        Label lblInfo;

        static readonly string[] Ranges = { "今日", "昨日", "過去7日", "過去30日", "全期間" };

        public SummaryForm()
        {
            Text = "WorkLog 集計";
            Font = new Font("Meiryo UI", 9F);
            Size = new Size(820, 520);
            StartPosition = FormStartPosition.CenterScreen;

            var top = new Panel { Dock = DockStyle.Top, Height = 38 };
            top.Controls.Add(new Label { Text = "期間", Location = new Point(10, 11), AutoSize = true });
            cmbRange = new ComboBox { Location = new Point(46, 8), Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbRange.Items.AddRange(Ranges);
            cmbRange.SelectedIndex = 2;
            cmbRange.SelectedIndexChanged += delegate { ReloadData(); };
            top.Controls.Add(cmbRange);

            var btnReload = new Button { Text = "再読込", Location = new Point(168, 7), Size = new Size(70, 25) };
            btnReload.Click += delegate { ReloadData(); };
            top.Controls.Add(btnReload);

            var btnCsv = new Button { Text = "CSVを開く (Excel)", Location = new Point(250, 7), Size = new Size(130, 25) };
            btnCsv.Click += delegate
            {
                if (File.Exists(LogStore.LogPath)) Process.Start(LogStore.LogPath);
                else MessageBox.Show(this, "まだ記録がありません。", "WorkLog");
            };
            top.Controls.Add(btnCsv);

            var btnFolder = new Button { Text = "フォルダを開く", Location = new Point(388, 7), Size = new Size(110, 25) };
            btnFolder.Click += delegate
            {
                LogStore.EnsureDir();
                Process.Start("explorer.exe", "\"" + LogStore.DataDir + "\"");
            };
            top.Controls.Add(btnFolder);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            gridStats = MakeGrid();
            gridLog = MakeGrid();
            gridDaily = MakeGrid();
            tabs.TabPages.Add(MakeTab("作業別集計", gridStats));
            tabs.TabPages.Add(MakeTab("日別合計", gridDaily));
            tabs.TabPages.Add(MakeTab("記録一覧", gridLog));

            lblInfo = new Label { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 6, 8, 4) };

            Controls.Add(tabs);
            Controls.Add(top);
            Controls.Add(lblInfo);
        }

        static TabPage MakeTab(string title, Control c)
        {
            var p = new TabPage(title);
            p.Controls.Add(c);
            return p;
        }

        static DataGridView MakeGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None
            };
            g.DataBindingComplete += delegate
            {
                foreach (DataGridViewColumn c in g.Columns)
                {
                    if (c.ValueType == typeof(double))
                    {
                        c.DefaultCellStyle.Format = c.HeaderText.Contains("倍") ? "0.00" : "0.0";
                        c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    }
                    else if (c.ValueType == typeof(int))
                    {
                        c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    }
                    if (c.HeaderText == "作業内容")
                    {
                        c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                        c.MinimumWidth = 200;
                    }
                }
            };
            return g;
        }

        public void ReloadData()
        {
            List<LogEntry> all;
            try
            {
                all = LogStore.ReadAll();
            }
            catch (IOException ex)
            {
                lblInfo.Text = "読み込みに失敗しました: " + ex.Message;
                return;
            }

            DateTime today = DateTime.Today;
            DateTime from = DateTime.MinValue, to = DateTime.MaxValue;
            switch (cmbRange.SelectedIndex)
            {
                case 0: from = today; break;
                case 1: from = today.AddDays(-1); to = today; break;
                case 2: from = today.AddDays(-6); break;
                case 3: from = today.AddDays(-29); break;
            }
            var list = all.Where(e => e.Start >= from && e.Start < to).OrderBy(e => e.Start).ToList();

            // ---- 作業別
            var st = new DataTable();
            st.Columns.Add("作業内容", typeof(string));
            st.Columns.Add("回数", typeof(int));
            st.Columns.Add("合計(分)", typeof(double));
            st.Columns.Add("平均(分)", typeof(double));
            st.Columns.Add("最短(分)", typeof(double));
            st.Columns.Add("最長(分)", typeof(double));
            st.Columns.Add("平均見積(分)", typeof(double));
            st.Columns.Add("実績/見積(倍)", typeof(double));
            foreach (var s in LogStore.ComputeStats(list).Values.OrderByDescending(x => x.Total))
            {
                st.Rows.Add(s.Task, s.Count, s.Total, s.Avg, s.Min, s.Max,
                    s.AvgEstimate.HasValue ? (object)s.AvgEstimate.Value : DBNull.Value,
                    s.Ratio.HasValue ? (object)s.Ratio.Value : DBNull.Value);
            }
            gridStats.DataSource = st;

            // ---- 日別
            var dt = new DataTable();
            dt.Columns.Add("日付", typeof(string));
            dt.Columns.Add("件数", typeof(int));
            dt.Columns.Add("合計(分)", typeof(double));
            dt.Columns.Add("合計", typeof(string));
            dt.Columns.Add("最初の開始", typeof(string));
            dt.Columns.Add("最後の終了", typeof(string));
            foreach (var g in list.GroupBy(e => e.Start.Date).OrderByDescending(g => g.Key))
            {
                double total = g.Sum(e => e.ActualMinutes);
                dt.Rows.Add(g.Key.ToString("yyyy-MM-dd (ddd)"), g.Count(), total, Util.FormatMinutes(total),
                    g.Min(e => e.Start).ToString("HH:mm"), g.Max(e => e.End).ToString("HH:mm"));
            }
            gridDaily.DataSource = dt;

            // ---- 記録一覧
            var lt = new DataTable();
            lt.Columns.Add("日付", typeof(string));
            lt.Columns.Add("開始", typeof(string));
            lt.Columns.Add("終了", typeof(string));
            lt.Columns.Add("実績(分)", typeof(double));
            lt.Columns.Add("見積(分)", typeof(int));
            lt.Columns.Add("差(分)", typeof(double));
            lt.Columns.Add("作業内容", typeof(string));
            foreach (var e in list.AsEnumerable().Reverse())
            {
                lt.Rows.Add(e.Start.ToString("yyyy-MM-dd"), e.Start.ToString("HH:mm"), e.End.ToString("HH:mm"), e.ActualMinutes,
                    e.EstimateMinutes.HasValue ? (object)e.EstimateMinutes.Value : DBNull.Value,
                    e.EstimateMinutes.HasValue ? (object)(e.ActualMinutes - e.EstimateMinutes.Value) : DBNull.Value,
                    e.Task);
            }
            gridLog.DataSource = lt;

            // ---- 概要
            double sum = list.Sum(e => e.ActualMinutes);
            int n;
            var ratio = LogStore.OverallRatio(list, out n);
            lblInfo.Text = string.Format("{0}：合計 {1}（{2}件）", Ranges[cmbRange.SelectedIndex], Util.FormatMinutes(sum), list.Count) +
                (ratio.HasValue
                    ? string.Format("\n見積ありの {0} 件では、実績は見積の {1:0.00} 倍でした。次の見積はこの倍率を掛けると現実に近づきます。", n, ratio.Value)
                    : "\n見積を入れて記録すると、見積と実績の倍率がここに表示されます。");
        }
    }
}
