using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace WorkLog
{
    static class Util
    {
        /// <summary>45 → "45分", 125 → "2時間05分"</summary>
        public static string FormatMinutes(double minutes)
        {
            int m = (int)Math.Round(Math.Abs(minutes));
            if (m < 60) return m + "分";
            return (m / 60) + "時間" + (m % 60).ToString("00") + "分";
        }

        public static string FormatSpan(TimeSpan t)
        {
            return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }

        public static string FormatSpanShort(TimeSpan t)
        {
            return string.Format("{0}:{1:00}", (int)t.TotalHours, t.Minutes);
        }

        public static string CleanTask(string s)
        {
            if (s == null) return "";
            return s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
        }

        public static string Truncate(string s, int max)
        {
            if (s.Length <= max) return s;
            return s.Substring(0, max - 1) + "…";
        }

        /// <summary>
        /// 見積の入力を分に変換する。"30" "30分" "1.5h" "1時間" "１h30" (全角可) などを受け付ける。
        /// 空欄は null (見積なし)。解釈できなければ false。
        /// </summary>
        public static bool TryParseEstimate(string input, out int? minutes)
        {
            minutes = null;
            string s = (input ?? "").Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant().Replace(" ", "");
            if (s.Length == 0) return true;

            s = s.Replace("時間", "h").Replace("分", "").Replace("min", "").Replace("m", "");
            double total;
            int hi = s.IndexOf('h');
            if (hi >= 0)
            {
                double h, m = 0;
                if (!double.TryParse(s.Substring(0, hi), NumberStyles.Float, CultureInfo.InvariantCulture, out h)) return false;
                string rest = s.Substring(hi + 1);
                if (rest.Length > 0 && !double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out m)) return false;
                total = h * 60 + m;
            }
            else if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out total)) return false;

            if (total <= 0 || total > 24 * 60) return false;
            minutes = (int)Math.Round(total);
            return true;
        }

        /// <summary>トレイ用の時計アイコンを描く (外部アイコンファイル不要にするため)。</summary>
        public static Icon MakeIcon(Color color)
        {
            using (var bmp = new Bitmap(16, 16))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var b = new SolidBrush(color)) g.FillEllipse(b, 0.5f, 0.5f, 15f, 15f);
                    using (var p = new Pen(Color.White, 1.8f))
                    {
                        g.DrawLine(p, 8f, 8f, 8f, 3.5f);
                        g.DrawLine(p, 8f, 8f, 11.5f, 8f);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
