using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WorkLog
{
    public class MainForm : Form
    {
        // ---- 設定値
        const int MinRecordSeconds = 30;      // これ未満の計測は誤操作とみなして記録しない
        const int AwayThresholdMinutes = 5;   // これ以上PCを離れていたら除外するか確認する
        const string HotKeyText = "Ctrl+Alt+L";

        // ---- グローバルホットキー
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        const int WM_HOTKEY = 0x0312;
        const int HotKeyId = 1;
        const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2;
        bool hotKeyRegistered;

        // ---- UI
        ComboBox cmbTask;
        TextBox txtEstimate;
        Button btnStart, btnPause, btnStop, btnSummary;
        CheckBox chkTopMost;
        Label lblHint, lblCurrent, lblElapsed, lblEstStatus, lblMessage;
        NotifyIcon tray;
        ContextMenuStrip trayMenu;
        Timer timer;
        Icon iconIdle, iconRun, iconPause, currentIcon;
        SummaryForm summaryForm;

        // ---- 状態
        RunState state;                       // null = 待機中
        List<LogEntry> entries = new List<LogEntry>();
        Dictionary<string, TaskStats> stats = new Dictionary<string, TaskStats>(StringComparer.OrdinalIgnoreCase);
        DateTime logLastWrite = DateTime.MinValue;
        double? hintMinutes;
        bool exiting, overNotified, hideTipShown;
        int lastHourNotified, tickCount;
        DateTime? awayStart;

        public MainForm()
        {
            iconIdle = Util.MakeIcon(Color.FromArgb(120, 120, 120));
            iconRun = Util.MakeIcon(Color.FromArgb(46, 139, 87));
            iconPause = Util.MakeIcon(Color.FromArgb(218, 145, 30));

            BuildUi();
            BuildTray();
            LoadSettings();
            ReloadLog(true);

            timer = new Timer { Interval = 1000 };
            timer.Tick += OnTick;
            timer.Start();
        }

        // ================================================================ UI 構築

        void BuildUi()
        {
            SuspendLayout();
            Text = "WorkLog";
            Font = new Font("Meiryo UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(380, 236);
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Icon = iconIdle;

            Controls.Add(new Label { Text = "作業内容", Location = new Point(10, 10), AutoSize = true });

            cmbTask = new ComboBox
            {
                Location = new Point(10, 28), Width = 272,
                DropDownStyle = ComboBoxStyle.DropDown,
                AutoCompleteMode = AutoCompleteMode.Suggest,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                MaxDropDownItems = 15
            };
            cmbTask.TextChanged += delegate { UpdateHint(); };
            cmbTask.KeyDown += OnInputKeyDown;
            Controls.Add(cmbTask);

            Controls.Add(new Label { Text = "見積", Location = new Point(10, 59), AutoSize = true });
            txtEstimate = new TextBox { Location = new Point(46, 56), Width = 70 };
            txtEstimate.KeyDown += OnInputKeyDown;
            Controls.Add(txtEstimate);
            Controls.Add(new Label { Text = "例: 30 / 1.5h (空欄可)", Location = new Point(122, 59), AutoSize = true, ForeColor = Color.Gray });

            btnStart = new Button { Text = "開始", Location = new Point(290, 27), Size = new Size(80, 52) };
            btnStart.Click += delegate { StartFromInput(); };
            Controls.Add(btnStart);

            lblHint = new Label { Location = new Point(10, 84), Size = new Size(360, 32), ForeColor = Color.FromArgb(60, 90, 140) };
            lblHint.Click += delegate
            {
                if (hintMinutes.HasValue) txtEstimate.Text = Math.Max(1, Math.Round(hintMinutes.Value)).ToString(CultureInfo.InvariantCulture);
            };
            Controls.Add(lblHint);

            Controls.Add(new Label { Location = new Point(10, 119), Size = new Size(360, 2), BorderStyle = BorderStyle.Fixed3D });

            lblCurrent = new Label { Location = new Point(10, 127), Size = new Size(360, 20), Font = new Font(Font, FontStyle.Bold), AutoEllipsis = true };
            Controls.Add(lblCurrent);

            lblElapsed = new Label { Location = new Point(8, 147), Size = new Size(190, 40), Font = new Font("Consolas", 24F, FontStyle.Bold) };
            Controls.Add(lblElapsed);

            lblEstStatus = new Label { Location = new Point(205, 151), Size = new Size(170, 36) };
            Controls.Add(lblEstStatus);

            btnPause = new Button { Text = "一時停止", Location = new Point(10, 190), Size = new Size(80, 26) };
            btnPause.Click += delegate { TogglePause(); };
            Controls.Add(btnPause);

            btnStop = new Button { Text = "終了・記録", Location = new Point(95, 190), Size = new Size(85, 26) };
            btnStop.Click += delegate { StopAndRecord(DateTime.Now); };
            Controls.Add(btnStop);

            btnSummary = new Button { Text = "集計", Location = new Point(220, 190), Size = new Size(60, 26) };
            btnSummary.Click += delegate { ShowSummary(); };
            Controls.Add(btnSummary);

            chkTopMost = new CheckBox { Text = "最前面", Location = new Point(292, 194), AutoSize = true };
            chkTopMost.CheckedChanged += delegate { TopMost = chkTopMost.Checked; };
            Controls.Add(chkTopMost);

            lblMessage = new Label { Location = new Point(10, 218), Size = new Size(360, 16), ForeColor = Color.Gray, AutoEllipsis = true };
            Controls.Add(lblMessage);

            ResumeLayout(false);
        }

        void BuildTray()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                BuildTrayMenu();
                e.Cancel = false;
            };

            tray = new NotifyIcon { Icon = iconIdle, Text = "WorkLog", Visible = true, ContextMenuStrip = trayMenu };
            currentIcon = iconIdle;
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ToggleWindow();
            };
            tray.BalloonTipClicked += delegate { ShowWindow(); };
        }

        void BuildTrayMenu()
        {
            trayMenu.Items.Clear();
            trayMenu.Items.Add("ウィンドウを表示 (" + HotKeyText + ")", null, delegate { ShowWindow(); });
            trayMenu.Items.Add(new ToolStripSeparator());

            if (state != null)
            {
                var cur = new ToolStripMenuItem("計測中: " + Util.Truncate(state.Task, 30) + "  " + Util.FormatSpan(Elapsed(DateTime.Now)));
                cur.Enabled = false;
                trayMenu.Items.Add(cur);
                trayMenu.Items.Add(state.PauseStart.HasValue ? "再開" : "一時停止", null, delegate { TogglePause(); });
                trayMenu.Items.Add("終了して記録", null, delegate { StopAndRecord(DateTime.Now); });
                trayMenu.Items.Add(new ToolStripSeparator());
            }

            var recent = RecentTasks(8);
            if (recent.Count > 0)
            {
                var head = new ToolStripMenuItem(state != null ? "最近の作業に切り替え" : "最近の作業を開始");
                head.Enabled = false;
                trayMenu.Items.Add(head);
                foreach (var t in recent)
                {
                    string task = t;
                    trayMenu.Items.Add("    " + Util.Truncate(task, 40), null, delegate { StartTask(task, null); });
                }
                trayMenu.Items.Add(new ToolStripSeparator());
            }

            trayMenu.Items.Add("集計...", null, delegate { ShowSummary(); });
            trayMenu.Items.Add("データフォルダを開く", null, delegate { OpenDataFolder(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("WorkLog を終了", null, delegate { ExitApp(); });
        }

        // ================================================================ ライフサイクル

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            RecoverState();
            UpdateView();
            cmbTask.Focus();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            hotKeyRegistered = RegisterHotKey(Handle, HotKeyId, MOD_CONTROL | MOD_ALT, (uint)Keys.L);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotKeyRegistered) UnregisterHotKey(Handle, HotKeyId);
            hotKeyRegistered = false;
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotKeyId)
            {
                ToggleWindow();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && !cmbTask.DroppedDown)
            {
                Hide();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                // × ボタンではトレイに格納するだけ
                e.Cancel = true;
                Hide();
                if (!hideTipShown)
                {
                    tray.ShowBalloonTip(4000, "WorkLog", "タスクトレイで動作中です。" + HotKeyText + " で呼び出せます。\n終了はトレイアイコンの右クリックメニューから。", ToolTipIcon.Info);
                    hideTipShown = true;
                }
                return;
            }
            if (state != null)
            {
                // シャットダウン等: 計測中のまま保存し、次回起動時に扱いを確認する
                state.LastAlive = DateTime.Now;
                LogStore.SaveState(state);
            }
            SaveSettings();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            timer.Stop();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        void ExitApp()
        {
            if (state != null)
            {
                ShowWindow();
                var r = MessageBox.Show(this,
                    "『" + state.Task + "』を計測中です。\n\n" +
                    "はい：今の時刻で終了・記録してから閉じる\n" +
                    "いいえ：計測中のまま閉じる（次回起動時に続きから再開できます）\n" +
                    "キャンセル：閉じない",
                    "WorkLog", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.Yes) StopAndRecord(DateTime.Now);
            }
            exiting = true;
            Close();
        }

        // ================================================================ 計測

        void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                if (sender == cmbTask && cmbTask.DroppedDown) cmbTask.DroppedDown = false;
                e.SuppressKeyPress = true;
                StartFromInput();
            }
        }

        void StartFromInput()
        {
            string task = Util.CleanTask(cmbTask.Text);
            if (task.Length == 0)
            {
                ShowMessage("作業内容を入力してください");
                cmbTask.Focus();
                return;
            }
            int? est;
            if (!Util.TryParseEstimate(txtEstimate.Text, out est))
            {
                ShowMessage("見積は「30」「1.5h」「1時間30分」のように入力してください");
                txtEstimate.Focus();
                txtEstimate.SelectAll();
                return;
            }
            StartTask(task, est);
            cmbTask.Text = "";
            txtEstimate.Text = "";
            cmbTask.Focus();
        }

        /// <summary>作業を開始する。計測中なら前の作業を記録してから切り替える。</summary>
        void StartTask(string task, int? estimate)
        {
            var now = DateTime.Now;
            if (state != null) StopAndRecord(now);

            state = new RunState { Task = task, Estimate = estimate, Start = now, LastAlive = now };
            overNotified = false;
            lastHourNotified = 0;
            LogStore.SaveState(state);
            ShowMessage(now.ToString("HH:mm") + " 開始: " + task);
            UpdateView();
        }

        void StopAndRecord(DateTime end)
        {
            if (state == null) return;
            var s = state;
            double minutes = Elapsed(end).TotalMinutes;
            state = null;
            LogStore.ClearState();

            if (minutes * 60 < MinRecordSeconds)
            {
                ShowMessage(MinRecordSeconds + "秒未満のため記録しませんでした: " + s.Task);
            }
            else
            {
                var e = new LogEntry
                {
                    Start = s.Start,
                    End = end,
                    ActualMinutes = Math.Round(minutes, 1),
                    EstimateMinutes = s.Estimate,
                    Task = s.Task
                };
                LogStore.Append(e);
                ReloadLog(true);
                string diff = "";
                if (s.Estimate.HasValue)
                {
                    double d = minutes - s.Estimate.Value;
                    diff = "（見積" + (d >= 0 ? "より +" : "より -") + Util.FormatMinutes(d) + "）";
                }
                ShowMessage("記録: " + s.Task + " " + Util.FormatMinutes(minutes) + diff);
            }
            UpdateView();
        }

        void TogglePause()
        {
            if (state == null) return;
            var now = DateTime.Now;
            if (state.PauseStart.HasValue)
            {
                state.PausedMs += Math.Max(0, (now - state.PauseStart.Value).TotalMilliseconds);
                state.PauseStart = null;
            }
            else
            {
                state.PauseStart = now;
            }
            state.LastAlive = now;
            LogStore.SaveState(state);
            UpdateView();
        }

        TimeSpan Elapsed(DateTime now)
        {
            if (state == null) return TimeSpan.Zero;
            var paused = TimeSpan.FromMilliseconds(state.PausedMs);
            if (state.PauseStart.HasValue && now > state.PauseStart.Value) paused += now - state.PauseStart.Value;
            var t = now - state.Start - paused;
            return t < TimeSpan.Zero ? TimeSpan.Zero : t;
        }

        void OnTick(object sender, EventArgs e)
        {
            if (state == null) return;
            var now = DateTime.Now;
            UpdateRunningView(now);

            if (!state.PauseStart.HasValue)
            {
                var el = Elapsed(now);
                if (state.Estimate.HasValue && !overNotified && el.TotalMinutes > state.Estimate.Value)
                {
                    overNotified = true;
                    tray.ShowBalloonTip(8000, "見積時間を超えました",
                        "『" + state.Task + "』見積 " + Util.FormatMinutes(state.Estimate.Value) + " を超過しました。", ToolTipIcon.Warning);
                }
                int hours = (int)el.TotalHours;
                if (hours >= 1 && hours > lastHourNotified)
                {
                    lastHourNotified = hours;
                    if (!(state.Estimate.HasValue && !overNotified))
                    {
                        tray.ShowBalloonTip(8000, "計測中: " + hours + "時間経過",
                            "『" + state.Task + "』を計測中です。\n別の作業に移っていたら切り替えてください。", ToolTipIcon.Info);
                    }
                }
            }

            // 30秒ごとに生存時刻を保存 (PCが落ちた場合の復元用)
            if (++tickCount % 30 == 0)
            {
                state.LastAlive = now;
                LogStore.SaveState(state);
            }
        }

        void RecoverState()
        {
            var s = LogStore.LoadState();
            if (s == null) return;
            state = s;

            ShowWindow();
            var r = MessageBox.Show(this, string.Format(
                "前回の作業が終了されていません。\n\n作業：{0}\n開始：{1:M/d HH:mm}\n最終確認：{2:M/d HH:mm}\n\n" +
                "はい：最終確認時刻で終了して記録する\n" +
                "いいえ：このまま計測を続ける\n" +
                "キャンセル：記録せずに破棄する",
                s.Task, s.Start, s.LastAlive),
                "WorkLog - 前回の作業", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

            if (r == DialogResult.Yes)
            {
                StopAndRecord(s.LastAlive > s.Start ? s.LastAlive : s.Start);
            }
            else if (r == DialogResult.No)
            {
                var el = Elapsed(DateTime.Now);
                lastHourNotified = (int)el.TotalHours;
                overNotified = s.Estimate.HasValue && el.TotalMinutes > s.Estimate.Value;
            }
            else
            {
                state = null;
                LogStore.ClearState();
                ShowMessage("前回の作業を破棄しました: " + s.Task);
            }
        }

        // ---- 離席 (ロック / スリープ) の検出

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) BeginInvoke((Action)BeginAway);
            else if (e.Reason == SessionSwitchReason.SessionUnlock) BeginInvoke((Action)EndAway);
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) BeginInvoke((Action)BeginAway);
            else if (e.Mode == PowerModes.Resume) BeginInvoke((Action)EndAway);
        }

        void BeginAway()
        {
            if (!awayStart.HasValue) awayStart = DateTime.Now;
            if (state != null)
            {
                state.LastAlive = DateTime.Now;
                LogStore.SaveState(state);
            }
        }

        void EndAway()
        {
            if (!awayStart.HasValue) return;
            var from = awayStart.Value;
            awayStart = null;
            if (state == null || state.PauseStart.HasValue || from < state.Start) return;

            var now = DateTime.Now;
            var away = now - from;
            if (away.TotalMinutes < AwayThresholdMinutes) return;

            ShowWindow();
            var r = MessageBox.Show(this, string.Format(
                "PCから離れていた時間があります。\n{0:HH:mm} 〜 {1:HH:mm}（{2}）\n\nこの時間を『{3}』の作業時間から除外しますか？",
                from, now, Util.FormatMinutes(away.TotalMinutes), state.Task),
                "WorkLog - 離席の確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes && state != null)
            {
                state.PausedMs += away.TotalMilliseconds;
                state.LastAlive = DateTime.Now;
                LogStore.SaveState(state);
                ShowMessage("離席時間 " + Util.FormatMinutes(away.TotalMinutes) + " を除外しました");
                UpdateView();
            }
        }

        // ================================================================ 表示

        void UpdateView()
        {
            bool running = state != null;
            btnStart.Text = running ? "切替" : "開始";
            btnPause.Enabled = running;
            btnStop.Enabled = running;
            btnPause.Text = running && state.PauseStart.HasValue ? "再開" : "一時停止";

            if (!running)
            {
                lblCurrent.Text = "待機中 ― 作業内容を入力して Enter";
                lblCurrent.ForeColor = Color.Gray;
                lblElapsed.Text = "--:--:--";
                lblElapsed.ForeColor = Color.Silver;
                lblEstStatus.Text = "";
                SetIcon(iconIdle);
                SetTrayText("WorkLog: 待機中");
            }
            else
            {
                UpdateRunningView(DateTime.Now);
            }
            UpdateHint();
        }

        void UpdateRunningView(DateTime now)
        {
            var el = Elapsed(now);
            bool paused = state.PauseStart.HasValue;
            bool over = state.Estimate.HasValue && el.TotalMinutes > state.Estimate.Value;

            lblCurrent.Text = (paused ? "［一時停止中］" : "▶ ") + state.Task;
            lblCurrent.ForeColor = paused ? Color.FromArgb(180, 110, 0) : Color.FromArgb(30, 100, 60);
            lblElapsed.Text = Util.FormatSpan(el);
            lblElapsed.ForeColor = paused ? Color.Gray : (over ? Color.Firebrick : Color.FromArgb(30, 30, 30));

            if (state.Estimate.HasValue)
            {
                double rem = state.Estimate.Value - el.TotalMinutes;
                lblEstStatus.Text = "見積 " + Util.FormatMinutes(state.Estimate.Value) + "\n" +
                                    (rem >= 0 ? "残り " + Util.FormatMinutes(rem) : "超過 " + Util.FormatMinutes(rem));
                lblEstStatus.ForeColor = rem < 0 ? Color.Firebrick : Color.DimGray;
            }
            else
            {
                lblEstStatus.Text = "見積なし\n開始 " + state.Start.ToString("HH:mm");
                lblEstStatus.ForeColor = Color.DimGray;
            }

            SetIcon(paused ? iconPause : iconRun);
            SetTrayText((paused ? "停止中 " : "") + Util.FormatSpanShort(el) + " " + state.Task);
        }

        void UpdateHint()
        {
            string t = Util.CleanTask(cmbTask.Text);
            TaskStats s;
            hintMinutes = null;
            lblHint.Cursor = Cursors.Default;

            if (t.Length > 0 && stats.TryGetValue(t, out s))
            {
                hintMinutes = s.Avg;
                string ratio = s.Ratio.HasValue ? string.Format("／見積の {0:0.00} 倍かかる傾向", s.Ratio.Value) : "";
                lblHint.Text = string.Format("過去{0}回：平均 {1}（{2}〜{3}）{4}\n→ クリックで平均を見積に入力",
                    s.Count, Util.FormatMinutes(s.Avg), Util.FormatMinutes(s.Min), Util.FormatMinutes(s.Max), ratio);
                lblHint.Cursor = Cursors.Hand;
            }
            else if (t.Length > 0)
            {
                lblHint.Text = "はじめての作業です（同じ名前で記録すると次回から過去実績が出ます）";
            }
            else
            {
                int n;
                var ratio = LogStore.OverallRatio(entries, out n);
                lblHint.Text = ratio.HasValue
                    ? string.Format("これまでの実績は見積の平均 {0:0.00} 倍（見積あり {1} 件）", ratio.Value, n)
                    : "見積を入れて記録すると、見積と実績のズレが分かるようになります";
            }
        }

        void SetIcon(Icon icon)
        {
            if (currentIcon == icon) return;
            currentIcon = icon;
            tray.Icon = icon;
            Icon = icon;
        }

        void SetTrayText(string text)
        {
            tray.Text = Util.Truncate(text, 63); // NotifyIcon.Text は 63 文字まで
        }

        void ShowMessage(string msg)
        {
            lblMessage.Text = msg;
        }

        void ShowWindow()
        {
            ReloadLog(false);
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            cmbTask.Focus();
            cmbTask.SelectAll();
        }

        void ToggleWindow()
        {
            if (Visible && WindowState != FormWindowState.Minimized && ContainsFocus) Hide();
            else ShowWindow();
        }

        void ShowSummary()
        {
            if (summaryForm == null || summaryForm.IsDisposed) summaryForm = new SummaryForm();
            summaryForm.ReloadData();
            if (!summaryForm.Visible) summaryForm.Show();
            if (summaryForm.WindowState == FormWindowState.Minimized) summaryForm.WindowState = FormWindowState.Normal;
            summaryForm.Activate();
        }

        void OpenDataFolder()
        {
            LogStore.EnsureDir();
            Process.Start("explorer.exe", "\"" + LogStore.DataDir + "\"");
        }

        // ================================================================ データ

        /// <summary>ログを読み直す。force=false のときはファイルが更新された場合だけ (Excel で編集された場合など)。</summary>
        void ReloadLog(bool force)
        {
            try
            {
                var lw = File.Exists(LogStore.LogPath) ? File.GetLastWriteTime(LogStore.LogPath) : DateTime.MinValue;
                if (!force && lw == logLastWrite) return;
                logLastWrite = lw;
                entries = LogStore.ReadAll();
            }
            catch (IOException ex)
            {
                ShowMessage("ログの読み込みに失敗: " + ex.Message);
                return;
            }
            stats = LogStore.ComputeStats(entries);

            string text = cmbTask.Text;
            cmbTask.BeginUpdate();
            cmbTask.Items.Clear();
            cmbTask.Items.AddRange(RecentTasks(40).ToArray());
            cmbTask.EndUpdate();
            cmbTask.Text = text;
            UpdateHint();
        }

        List<string> RecentTasks(int max)
        {
            return stats.Values.OrderByDescending(s => s.LastUsed).Take(max).Select(s => s.Task).ToList();
        }

        void LoadSettings()
        {
            var st = LogStore.LoadSettings();
            string v;
            int x, y;
            var wa = Screen.PrimaryScreen.WorkingArea;
            var loc = new Point(wa.Right - Width - 20, wa.Bottom - Height - 20);
            if (st.TryGetValue("x", out v) && int.TryParse(v, out x) && st.TryGetValue("y", out v) && int.TryParse(v, out y))
            {
                var p = new Point(x, y);
                if (Screen.AllScreens.Any(sc => sc.WorkingArea.Contains(new Rectangle(p, new Size(60, 30))))) loc = p;
            }
            Location = loc;
            chkTopMost.Checked = !st.TryGetValue("topmost", out v) || v == "1"; // 既定は最前面
            hideTipShown = st.TryGetValue("hideTipShown", out v) && v == "1";
        }

        void SaveSettings()
        {
            var st = new Dictionary<string, string>();
            var loc = WindowState == FormWindowState.Normal ? Location : RestoreBounds.Location;
            st["x"] = loc.X.ToString(CultureInfo.InvariantCulture);
            st["y"] = loc.Y.ToString(CultureInfo.InvariantCulture);
            st["topmost"] = chkTopMost.Checked ? "1" : "0";
            st["hideTipShown"] = hideTipShown ? "1" : "0";
            LogStore.SaveSettings(st);
        }
    }
}
