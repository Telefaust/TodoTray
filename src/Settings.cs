// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TodoTray
{
    /// Настройки конкретной машины (%APPDATA%\TodoTray\settings.ini) — не синхронизируются.
    sealed class Settings
    {
        public string DataFile = "";
        public Rectangle? Bounds;
        public bool ShowDone;

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TodoTray"); } }
        static string IniPath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static string DefaultDataFile { get { return Path.Combine(Program.AppDir, "todo.json"); } }

        public static string Resolve(string p)
        {
            p = (p ?? "").Trim().Trim('"');
            if (p.Length == 0) return DefaultDataFile;
            p = Environment.ExpandEnvironmentVariables(p);
            return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(Program.AppDir, p));
        }

        public string ResolveDataFile() { return Resolve(DataFile); }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(IniPath)) return s;
                foreach (var line in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var k = line.Substring(0, eq).Trim();
                    var v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "DataFile": s.DataFile = v; break;
                        case "ShowDone": s.ShowDone = v == "1"; break;
                        case "Bounds":
                            var p = v.Split(',');
                            int x, y, w, h;
                            if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y)
                                && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) && w > 50 && h > 50)
                                s.Bounds = new Rectangle(x, y, w, h);
                            break;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var lines = new List<string>
                {
                    "DataFile=" + DataFile,
                    "ShowDone=" + (ShowDone ? "1" : "0"),
                };
                if (Bounds.HasValue)
                {
                    var b = Bounds.Value;
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "Bounds={0},{1},{2},{3}", b.X, b.Y, b.Width, b.Height));
                }
                File.WriteAllLines(IniPath, lines, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "TodoTray";

        static string Command { get { return "\"" + Application.ExecutablePath + "\" /tray"; } }

        static string Current()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k == null ? null : k.GetValue(Name) as string;
        }

        public static bool IsEnabled
        {
            get { try { return Current() != null; } catch { return false; } }
        }

        public static void Set(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Name, Command);
                else k.DeleteValue(Name, false);
            }
        }

        /// Если exe перенесли — обновить путь в автозапуске.
        public static void Refresh()
        {
            try
            {
                var cur = Current();
                if (cur != null && !string.Equals(cur, Command, StringComparison.OrdinalIgnoreCase)) Set(true);
            }
            catch { }
        }
    }

    static class Fmt
    {
        public static readonly CultureInfo Ru = new CultureInfo("ru-RU");
        public static readonly string[] WeekdayNames = { "понедельник", "вторник", "среда", "четверг", "пятница", "суббота", "воскресенье" };
        static readonly string[] WeekdayShort = { "пн", "вт", "ср", "чт", "пт", "сб", "вс" };
        public static readonly string[] MonthNames = { "январь", "февраль", "март", "апрель", "май", "июнь", "июль", "август", "сентябрь", "октябрь", "ноябрь", "декабрь" };
        static readonly string[] MonthGen = { "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" };

        public static int IsoWeekday(DateTime d) { return ((int)d.DayOfWeek + 6) % 7 + 1; }

        public static string When(DateTime t, DateTime now)
        {
            var hm = t.ToString("HH:mm", CultureInfo.InvariantCulture);
            var d = t.Date;
            var today = now.Date;
            if (d == today) return "сегодня " + hm;
            if (d == today.AddDays(1)) return "завтра " + hm;
            if (d == today.AddDays(-1)) return "вчера " + hm;
            var s = WeekdayShort[IsoWeekday(t) - 1] + ", " + t.Day + " " + MonthGen[t.Month - 1];
            if (t.Year != now.Year) s += " " + t.Year;
            return s + " " + hm;
        }

        public static string RepeatText(TaskItem t)
        {
            switch (t.Repeat)
            {
                case RepeatKind.Daily: return "ежедневно";
                case RepeatKind.Weekly: return "еженедельно (" + WeekdayShort[t.Weekday - 1] + ")";
                case RepeatKind.Monthly: return "ежемесячно, " + t.Day + "-го";
                case RepeatKind.Yearly: return "ежегодно, " + t.Day + " " + MonthGen[t.Month - 1];
            }
            return "";
        }

        public static string Line(TaskItem t, DateTime? due, DateTime now)
        {
            var parts = new List<string>();
            if (!t.IsRecurring && t.Done)
                parts.Add("выполнено" + (t.DoneAt.HasValue ? " " + When(t.DoneAt.Value, now) : ""));
            else if (due == null) parts.Add("без срока");
            else parts.Add(When(due.Value, now));
            if (t.IsRecurring) parts.Add(RepeatText(t));
            if (!t.IsClosed && t.SnoozeUntil.HasValue && t.SnoozeUntil.Value > now)
                parts.Add("отложено до " + When(t.SnoozeUntil.Value, now));
            return string.Join(" · ", parts);
        }
    }
}
