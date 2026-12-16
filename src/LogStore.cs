using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WorkLog
{
    /// <summary>記録済みの作業1件。</summary>
    public class LogEntry
    {
        public DateTime Start;
        public DateTime End;
        public double ActualMinutes;
        public int? EstimateMinutes;
        public string Task;
    }

    /// <summary>作業内容ごとの集計。</summary>
    public class TaskStats
    {
        public string Task;
        public int Count;
        public double Total;
        public double Avg;
        public double Min;
        public double Max;
        public double? AvgEstimate;
        public double? Ratio;        // 実績 / 見積 (見積ありの記録のみ)
        public DateTime LastUsed;
    }

    /// <summary>計測中の作業 (異常終了に備えてファイルに保存する)。</summary>
    public class RunState
    {
        public string Task;
        public int? Estimate;
        public DateTime Start;
        public double PausedMs;
        public DateTime? PauseStart;
        public DateTime LastAlive;
    }

    public static class LogStore
    {
        public static readonly string DataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
        public static readonly string LogPath = Path.Combine(DataDir, "worklog.csv");
        public static readonly string StatePath = Path.Combine(DataDir, "current.txt");
        public static readonly string SettingsPath = Path.Combine(DataDir, "settings.txt");

        const string Header = "日付,開始,終了,実績(分),見積(分),作業内容";
        const string DateTimeFmt = "yyyy-MM-dd HH:mm:ss";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Encoding Utf8Bom = new UTF8Encoding(true);

        public static void EnsureDir()
        {
            Directory.CreateDirectory(DataDir);
        }

        // ---------------------------------------------------------------- ログ (CSV)

        public static void Append(LogEntry e)
        {
            EnsureDir();
            var sb = new StringBuilder();
            if (!File.Exists(LogPath) || new FileInfo(LogPath).Length == 0) sb.AppendLine(Header);
            sb.AppendLine(ToCsvLine(e));

            while (true)
            {
                try
                {
                    // BOM はファイル先頭 (位置0) のときだけ書かれる → Excel で文字化けしない
                    using (var fs = new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.Read))
                    using (var w = new StreamWriter(fs, Utf8Bom))
                    {
                        w.Write(sb.ToString());
                    }
                    return;
                }
                catch (IOException)
                {
                    var r = MessageBox.Show(
                        "worklog.csv に書き込めません。Excel などで開いている場合は閉じてから「再試行」を押してください。\n\n" +
                        "「キャンセル」を押すと data フォルダに別ファイルとして保存します。",
                        "WorkLog", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
                    if (r != DialogResult.Retry)
                    {
                        string alt = Path.Combine(DataDir, "worklog_pending_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                        File.WriteAllText(alt, Header + Environment.NewLine + ToCsvLine(e) + Environment.NewLine, Utf8Bom);
                        return;
                    }
                }
            }
        }

        static string ToCsvLine(LogEntry e)
        {
            return string.Join(",", new[]
            {
                e.Start.ToString("yyyy-MM-dd", Inv),
                e.Start.ToString(DateTimeFmt, Inv),
                e.End.ToString(DateTimeFmt, Inv),
                e.ActualMinutes.ToString("0.0", Inv),
                e.EstimateMinutes.HasValue ? e.EstimateMinutes.Value.ToString(Inv) : "",
                Quote(e.Task)
            });
        }

        static string Quote(string s)
        {
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public static List<LogEntry> ReadAll()
        {
            var list = new List<LogEntry>();
            if (!File.Exists(LogPath)) return list;

            string text = ReadText(LogPath);
            foreach (var raw in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = SplitCsv(raw);
                if (f.Count < 6) continue;
                DateTime start, end;
                double actual;
                if (!TryParseDate(f[1], out start) || !TryParseDate(f[2], out end)) continue; // ヘッダ行・壊れた行は無視
                if (!double.TryParse(f[3].Trim(), NumberStyles.Float, Inv, out actual)) continue;
                int est;
                var e = new LogEntry
                {
                    Start = start,
                    End = end,
                    ActualMinutes = actual,
                    EstimateMinutes = int.TryParse(f[4].Trim(), NumberStyles.Integer, Inv, out est) ? (int?)est : null,
                    Task = f[5].Trim()
                };
                if (e.Task.Length > 0) list.Add(e);
            }
            return list;
        }

        /// <summary>UTF-8 (BOM有無) を基本に、Excel が Shift_JIS で保存し直した場合も読めるようにする。</summary>
        static string ReadText(string path)
        {
            byte[] b;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                b = new byte[fs.Length];
                int read = 0;
                while (read < b.Length)
                {
                    int n = fs.Read(b, read, b.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
            }
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
                return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            try
            {
                return new UTF8Encoding(false, true).GetString(b);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(932).GetString(b);
            }
        }

        static bool TryParseDate(string s, out DateTime d)
        {
            s = s.Trim();
            return DateTime.TryParseExact(s, DateTimeFmt, Inv, DateTimeStyles.None, out d)
                || DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)
                || DateTime.TryParse(s, Inv, DateTimeStyles.None, out d);
        }

        static List<string> SplitCsv(string line)
        {
            var r = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else q = false;
                    }
                    else sb.Append(c);
                }
                else
                {
                    if (c == '"') q = true;
                    else if (c == ',') { r.Add(sb.ToString()); sb.Clear(); }
                    else sb.Append(c);
                }
            }
            r.Add(sb.ToString());
            return r;
        }

        // ---------------------------------------------------------------- 集計

        public static Dictionary<string, TaskStats> ComputeStats(IEnumerable<LogEntry> entries)
        {
            var dict = new Dictionary<string, TaskStats>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in entries.GroupBy(x => x.Task, StringComparer.OrdinalIgnoreCase))
            {
                var items = g.ToList();
                var withEst = items.Where(x => x.EstimateMinutes.HasValue && x.EstimateMinutes.Value > 0).ToList();
                var s = new TaskStats
                {
                    Task = items.OrderByDescending(x => x.End).First().Task,
                    Count = items.Count,
                    Total = items.Sum(x => x.ActualMinutes),
                    Min = items.Min(x => x.ActualMinutes),
                    Max = items.Max(x => x.ActualMinutes),
                    LastUsed = items.Max(x => x.End)
                };
                s.Avg = s.Total / s.Count;
                if (withEst.Count > 0)
                {
                    s.AvgEstimate = withEst.Average(x => (double)x.EstimateMinutes.Value);
                    s.Ratio = withEst.Sum(x => x.ActualMinutes) / withEst.Sum(x => (double)x.EstimateMinutes.Value);
                }
                dict[g.Key] = s;
            }
            return dict;
        }

        /// <summary>見積ありの記録全体で、実績が見積の何倍だったか。</summary>
        public static double? OverallRatio(IEnumerable<LogEntry> entries, out int count)
        {
            var withEst = entries.Where(x => x.EstimateMinutes.HasValue && x.EstimateMinutes.Value > 0).ToList();
            count = withEst.Count;
            if (count == 0) return null;
            return withEst.Sum(x => x.ActualMinutes) / withEst.Sum(x => (double)x.EstimateMinutes.Value);
        }

        // ---------------------------------------------------------------- 計測中の状態

        public static void SaveState(RunState s)
        {
            try
            {
                EnsureDir();
                var lines = new[]
                {
                    "task=" + s.Task,
                    "estimate=" + (s.Estimate.HasValue ? s.Estimate.Value.ToString(Inv) : ""),
                    "start=" + s.Start.Ticks.ToString(Inv),
                    "pausedMs=" + s.PausedMs.ToString("R", Inv),
                    "pauseStart=" + (s.PauseStart.HasValue ? s.PauseStart.Value.Ticks.ToString(Inv) : ""),
                    "lastAlive=" + s.LastAlive.Ticks.ToString(Inv)
                };
                File.WriteAllLines(StatePath, lines, new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static RunState LoadState()
        {
            try
            {
                if (!File.Exists(StatePath)) return null;
                var kv = ReadKeyValues(StatePath);
                string task, v;
                if (!kv.TryGetValue("task", out task) || task.Trim().Length == 0) return null;
                var s = new RunState { Task = task.Trim() };
                int est;
                if (kv.TryGetValue("estimate", out v) && int.TryParse(v, NumberStyles.Integer, Inv, out est)) s.Estimate = est;
                long t;
                if (!kv.TryGetValue("start", out v) || !long.TryParse(v, NumberStyles.Integer, Inv, out t)) return null;
                s.Start = new DateTime(t);
                double ms;
                if (kv.TryGetValue("pausedMs", out v) && double.TryParse(v, NumberStyles.Float, Inv, out ms)) s.PausedMs = ms;
                if (kv.TryGetValue("pauseStart", out v) && long.TryParse(v, NumberStyles.Integer, Inv, out t)) s.PauseStart = new DateTime(t);
                s.LastAlive = (kv.TryGetValue("lastAlive", out v) && long.TryParse(v, NumberStyles.Integer, Inv, out t)) ? new DateTime(t) : s.Start;
                return s;
            }
            catch (IOException) { return null; }
        }

        public static void ClearState()
        {
            try { if (File.Exists(StatePath)) File.Delete(StatePath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---------------------------------------------------------------- 設定

        public static Dictionary<string, string> LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath)) return ReadKeyValues(SettingsPath);
            }
            catch (IOException) { }
            return new Dictionary<string, string>();
        }

        public static void SaveSettings(Dictionary<string, string> settings)
        {
            try
            {
                EnsureDir();
                File.WriteAllLines(SettingsPath, settings.Select(p => p.Key + "=" + p.Value).ToArray(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static Dictionary<string, string> ReadKeyValues(string path)
        {
            var d = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int i = line.IndexOf('=');
                if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1);
            }
            return d;
        }
    }
}
