// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TodoTray
{
    enum RepeatKind { None, Daily, Weekly, Monthly, Yearly }

    sealed class TaskItem
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string LocalFmt = "yyyy-MM-dd'T'HH:mm:ss";
        const string KeyFmt = "yyyy-MM-dd'T'HH:mm";
        const string UtcFmt = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        static readonly string[] LocalFormats = { LocalFmt, KeyFmt };
        static readonly string[] RepeatNames = { "none", "daily", "weekly", "monthly", "yearly" };
        static readonly HashSet<string> KnownKeys = new HashSet<string> {
            "id", "title", "description", "repeat", "deadline", "done", "doneAt", "time", "weekday", "day",
            "month", "doneUntil", "created", "modified", "deleted", "notified", "snoozeUntil", "stateModified",
            "snoozeId", "snoozedAt", "dismissedReminder", "dismissedAt" };

        // --- содержимое (сливается по Modified) ---
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public string Description = "";
        public RepeatKind Repeat = RepeatKind.None;
        public DateTime? Deadline;              // разовая: локальное время дедлайна
        public int Hour = 9, Minute;            // регулярная: время
        public int Weekday = 1;                 // 1 = пн ... 7 = вс
        public int Day = 1;                     // 1..31
        public int Month = 1;                   // 1..12
        public bool Done;                       // разовая
        public DateTime? DoneAt;                // разовая, локальное
        public DateTime DoneUntil;              // регулярная: все повторы <= этого момента обработаны
        public DateTime Created, Modified;      // UTC
        public bool Deleted;
        public Dictionary<string, object> Extra = new Dictionary<string, object>();

        // --- состояние напоминания (сливается по StateModified) ---
        public string Notified;                 // ключ повтора/дедлайна, для которого напоминание показано
        public DateTime? SnoozeUntil;           // локальное
        public string SnoozeId;                 // сохраняется и после показа отложенного напоминания
        public DateTime? SnoozedAt;             // UTC, приоритет действия над запоздавшим показом
        public DateTime StateModified;          // UTC
        public string DismissedReminder;
        public DateTime? DismissedAt;           // UTC, сливается отдельно от показа

        public bool IsRecurring { get { return Repeat != RepeatKind.None; } }
        public bool IsClosed { get { return Deleted || (!IsRecurring && Done); } }

        public static TaskItem CreateNew()
        {
            var utc = DateTime.UtcNow;
            return new TaskItem { Created = utc, Modified = utc, StateModified = utc, DoneUntil = DateTime.Now };
        }

        public static string Key(DateTime t) { return t.ToString(KeyFmt, Inv); }

        public void Touch() { Modified = DateTime.UtcNow; }
        public void TouchState() { StateModified = DateTime.UtcNow; }

        /// Момент дедлайна (разовая) или текущего повтора (регулярная); null — без срока.
        public DateTime? Due(DateTime now)
        {
            if (Deleted) return null;
            if (!IsRecurring) return Deadline;
            return CurrentOccurrence(now);
        }

        public bool NeedsReminder(DateTime now)
        {
            if (IsClosed) return false;
            var due = Due(now);
            if (due == null || due.Value > now) return false;
            if (DismissedReminder == ReminderKey(due.Value)) return false;
            if (Notified != Key(due.Value)) return true;
            return SnoozeUntil.HasValue && SnoozeUntil.Value <= now;
        }

        string SnoozeKey()
        {
            return SnoozeId ?? L(SnoozeUntil);
        }

        public string ReminderKey(DateTime due)
        {
            var occurrence = Key(due);
            var snooze = Notified == occurrence ? SnoozeKey() : null;
            return snooze == null ? occurrence : occurrence + "/" + snooze;
        }

        public bool MarkReminderShown(DateTime due)
        {
            var occurrence = Key(due);
            if (Notified == occurrence) return false;
            Notified = occurrence;
            SnoozeId = null;
            SnoozeUntil = null;
            TouchState();
            return true;
        }

        public bool IsReminderOpen(string reminderKey, DateTime now)
        {
            var due = Due(now);
            return !IsClosed && due.HasValue && ReminderKey(due.Value) == reminderKey &&
                DismissedReminder != reminderKey;
        }

        public void DismissReminder(string reminderKey)
        {
            DismissedReminder = reminderKey;
            DismissedAt = DateTime.UtcNow;
        }

        public void SnoozeReminder(DateTime until)
        {
            SnoozeId = Guid.NewGuid().ToString("N");
            SnoozeUntil = until;
            TouchState();
            SnoozedAt = StateModified;
        }

        public void MarkDone(DateTime now)
        {
            if (IsRecurring) DoneUntil = CurrentOccurrence(now);
            else { Done = true; DoneAt = now; }
            Touch();
            if (SnoozeUntil.HasValue) { SnoozeUntil = null; TouchState(); }
        }

        public void Undone()
        {
            if (IsRecurring) return;
            Done = false;
            DoneAt = null;
            Touch();
        }

        // --- повторы ---

        DateTime OccIn(DateTime d)
        {
            var tod = new TimeSpan(Hour, Minute, 0);
            switch (Repeat)
            {
                case RepeatKind.Daily:
                    return d.Date + tod;
                case RepeatKind.Weekly:
                    int dow = ((int)d.DayOfWeek + 6) % 7;
                    return d.Date.AddDays(Weekday - 1 - dow) + tod;
                case RepeatKind.Monthly:
                    return new DateTime(d.Year, d.Month, Math.Min(Day, DateTime.DaysInMonth(d.Year, d.Month))) + tod;
                case RepeatKind.Yearly:
                    return new DateTime(d.Year, Month, Math.Min(Day, DateTime.DaysInMonth(d.Year, Month))) + tod;
            }
            throw new InvalidOperationException("Задача не регулярная");
        }

        DateTime Shift(DateTime d, int k)
        {
            switch (Repeat)
            {
                case RepeatKind.Daily: return d.Date.AddDays(k);
                case RepeatKind.Weekly: return d.Date.AddDays(7 * k);
                case RepeatKind.Monthly: return new DateTime(d.Year, d.Month, 1).AddMonths(k);
                default: return new DateTime(d.Year, 1, 1).AddYears(k);
            }
        }

        /// Последний невыполненный прошедший повтор (пропущенные схлопываются в последний),
        /// иначе — ближайший будущий после DoneUntil.
        public DateTime CurrentOccurrence(DateTime now)
        {
            var last = OccIn(now);
            if (last > now) last = OccIn(Shift(now, -1));
            if (last > DoneUntil) return last;
            var from = DoneUntil > now ? DoneUntil : now;
            var next = OccIn(from);
            if (next <= from) next = OccIn(Shift(from, 1));
            return next;
        }

        public string RuleSignature()
        {
            return Repeat + "|" + Hour + ":" + Minute + "|" + Weekday + "|" + Day + "|" + Month;
        }

        // --- слияние ---

        public void CopyContentFrom(TaskItem o)
        {
            Title = o.Title; Description = o.Description; Repeat = o.Repeat; Deadline = o.Deadline;
            Hour = o.Hour; Minute = o.Minute; Weekday = o.Weekday; Day = o.Day; Month = o.Month;
            Done = o.Done; DoneAt = o.DoneAt; DoneUntil = o.DoneUntil;
            Created = o.Created; Modified = o.Modified; Deleted = o.Deleted;
            Extra = new Dictionary<string, object>(o.Extra);
        }

        public void CopyStateFrom(TaskItem o)
        {
            Notified = o.Notified; SnoozeUntil = o.SnoozeUntil; SnoozeId = o.SnoozeId; StateModified = o.StateModified;
            SnoozedAt = o.SnoozedAt;
        }

        // --- сериализация ---

        static string L(DateTime? t) { return t.HasValue ? t.Value.ToString(LocalFmt, Inv) : null; }
        static string U(DateTime t) { return t.ToUniversalTime().ToString(UtcFmt, Inv); }

        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object>();
            d["id"] = Id;
            d["title"] = Title;
            d["description"] = Description;
            d["repeat"] = RepeatNames[(int)Repeat];
            if (!IsRecurring)
            {
                d["deadline"] = Deadline.HasValue ? Deadline.Value.ToString(KeyFmt, Inv) : null;
                d["done"] = Done;
                d["doneAt"] = L(DoneAt);
            }
            else
            {
                d["time"] = Hour.ToString("00") + ":" + Minute.ToString("00");
                if (Repeat == RepeatKind.Weekly) d["weekday"] = Weekday;
                if (Repeat == RepeatKind.Monthly || Repeat == RepeatKind.Yearly) d["day"] = Day;
                if (Repeat == RepeatKind.Yearly) d["month"] = Month;
                d["doneUntil"] = L(DoneUntil);
            }
            d["created"] = U(Created);
            d["modified"] = U(Modified);
            if (Deleted) d["deleted"] = true;
            d["notified"] = Notified;
            d["snoozeUntil"] = L(SnoozeUntil);
            d["stateModified"] = U(StateModified);
            if (SnoozeId != null) d["snoozeId"] = SnoozeId;
            if (SnoozedAt.HasValue) d["snoozedAt"] = U(SnoozedAt.Value);
            if (DismissedReminder != null && DismissedAt.HasValue)
            {
                d["dismissedReminder"] = DismissedReminder;
                d["dismissedAt"] = U(DismissedAt.Value);
            }
            foreach (var kv in Extra)
                if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value;
            return d;
        }

        static object G(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }
        static string GS(Dictionary<string, object> d, string k) { return G(d, k) as string; }
        static int GI(Dictionary<string, object> d, string k, int def, int min, int max)
        {
            var v = G(d, k);
            if (!(v is double)) return def;
            return Math.Max(min, Math.Min(max, (int)(double)v));
        }
        static DateTime? GL(Dictionary<string, object> d, string k)
        {
            var s = GS(d, k);
            DateTime t;
            if (s != null && DateTime.TryParseExact(s, LocalFormats, Inv, DateTimeStyles.None, out t)) return t;
            return null;
        }
        static DateTime? GU(Dictionary<string, object> d, string k)
        {
            var s = GS(d, k);
            DateTime t;
            if (s != null && DateTime.TryParse(s, Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return t;
            return null;
        }

        public static TaskItem FromJson(Dictionary<string, object> d)
        {
            var t = new TaskItem();
            t.Id = GS(d, "id") ?? Guid.NewGuid().ToString("N");
            t.Title = GS(d, "title") ?? "";
            t.Description = GS(d, "description") ?? "";
            int ri = Array.IndexOf(RepeatNames, GS(d, "repeat") ?? "none");
            t.Repeat = ri < 0 ? RepeatKind.None : (RepeatKind)ri;
            t.Deadline = GL(d, "deadline");
            t.Done = G(d, "done") is bool && (bool)G(d, "done");
            t.DoneAt = GL(d, "doneAt");
            var time = GS(d, "time");
            if (time != null)
            {
                var p = time.Split(':');
                int h, m;
                if (p.Length >= 2 && int.TryParse(p[0], out h) && int.TryParse(p[1], out m))
                {
                    t.Hour = Math.Max(0, Math.Min(23, h));
                    t.Minute = Math.Max(0, Math.Min(59, m));
                }
            }
            t.Weekday = GI(d, "weekday", 1, 1, 7);
            t.Day = GI(d, "day", 1, 1, 31);
            t.Month = GI(d, "month", 1, 1, 12);
            t.Created = GU(d, "created") ?? DateTime.UtcNow;
            t.Modified = GU(d, "modified") ?? t.Created;
            t.DoneUntil = GL(d, "doneUntil") ?? t.Created.ToLocalTime();
            t.Deleted = G(d, "deleted") is bool && (bool)G(d, "deleted");
            t.Notified = GS(d, "notified");
            t.SnoozeUntil = GL(d, "snoozeUntil");
            t.StateModified = GU(d, "stateModified") ?? t.Created;
            t.SnoozeId = GS(d, "snoozeId");
            t.SnoozedAt = GU(d, "snoozedAt");
            t.DismissedReminder = GS(d, "dismissedReminder");
            t.DismissedAt = GU(d, "dismissedAt");
            foreach (var kv in d)
                if (!KnownKeys.Contains(kv.Key)) t.Extra[kv.Key] = kv.Value;
            return t;
        }
    }

    /// Файл данных: чтение, атомарная запись, слияние внешних изменений и файлов конфликтов.
    sealed class Store
    {
        const int FormatVersion = 1;
        static readonly TimeSpan TombstoneTtl = TimeSpan.FromDays(90);

        public readonly List<TaskItem> Tasks = new List<TaskItem>();
        Dictionary<string, object> extra = new Dictionary<string, object>();
        bool loadedOk, dirty;
        string seen;

        public string FilePath { get; private set; }
        public string Error { get; private set; }
        public event EventHandler DataChanged;

        public Store(string path) { FilePath = path; }

        public TaskItem Find(string id) { return Tasks.FirstOrDefault(t => t.Id == id); }

        string Stamp()
        {
            var fi = new FileInfo(FilePath);
            return fi.Exists ? fi.LastWriteTimeUtc.Ticks + ":" + fi.Length : null;
        }

        static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, new UTF8Encoding(false), true))
                return sr.ReadToEnd();
        }

        static List<TaskItem> ParseDoc(string text, out Dictionary<string, object> ex)
        {
            ex = new Dictionary<string, object>();
            var list = new List<TaskItem>();
            if (string.IsNullOrWhiteSpace(text)) return list;
            var root = Json.Parse(text) as Dictionary<string, object>;
            if (root == null) throw new FormatException("Корневой элемент — не объект");
            foreach (var kv in root)
                if (kv.Key != "version" && kv.Key != "tasks" && kv.Key != "format") ex[kv.Key] = kv.Value;
            object v;
            if (root.TryGetValue("tasks", out v) && v is List<object>)
                foreach (var o in (List<object>)v)
                {
                    var d = o as Dictionary<string, object>;
                    if (d != null) list.Add(TaskItem.FromJson(d));
                }
            return list;
        }

        string Serialize()
        {
            var root = new Dictionary<string, object>();
            root["format"] = "todotray";
            root["version"] = FormatVersion;
            root["tasks"] = Tasks.OrderBy(t => JsonTimestamp(t.Created)).ThenBy(t => t.Id, StringComparer.Ordinal)
                                 .Select(t => (object)t.ToJson()).ToList();
            foreach (var kv in extra)
                if (!root.ContainsKey(kv.Key)) root[kv.Key] = kv.Value;
            return Json.Write(root);
        }

        // JSON хранит UTC-метки только с точностью до миллисекунд.
        static long JsonTimestamp(DateTime value)
        {
            return value.ToUniversalTime().Ticks / TimeSpan.TicksPerMillisecond;
        }

        /// Сливает remote в Tasks. changed — локальные данные изменились; localAhead — у нас есть то, чего нет в remote.
        void MergeFrom(List<TaskItem> remote, out bool changed, out bool localAhead)
        {
            changed = false;
            localAhead = false;
            var ids = new HashSet<string>();
            foreach (var r in remote)
            {
                ids.Add(r.Id);
                var l = Find(r.Id);
                if (l == null) { Tasks.Add(r); changed = true; continue; }
                var remoteModified = JsonTimestamp(r.Modified);
                var localModified = JsonTimestamp(l.Modified);
                if (remoteModified > localModified) { l.CopyContentFrom(r); changed = true; }
                else if (localModified > remoteModified) localAhead = true;
                var stateOrder = JsonTimestamp(r.SnoozedAt ?? DateTime.MinValue)
                    .CompareTo(JsonTimestamp(l.SnoozedAt ?? DateTime.MinValue));
                if (stateOrder == 0)
                    stateOrder = JsonTimestamp(r.StateModified).CompareTo(JsonTimestamp(l.StateModified));
                if (stateOrder > 0) { l.CopyStateFrom(r); changed = true; }
                else if (stateOrder < 0) localAhead = true;
                var remoteDismissedAt = JsonTimestamp(r.DismissedAt ?? DateTime.MinValue);
                var localDismissedAt = JsonTimestamp(l.DismissedAt ?? DateTime.MinValue);
                var dismissalOrder = remoteDismissedAt.CompareTo(localDismissedAt);
                if (dismissalOrder == 0)
                    dismissalOrder = string.CompareOrdinal(r.DismissedReminder, l.DismissedReminder);
                if (dismissalOrder > 0)
                {
                    l.DismissedReminder = r.DismissedReminder;
                    l.DismissedAt = r.DismissedAt;
                    changed = true;
                }
                else if (dismissalOrder < 0) localAhead = true;
            }
            if (Tasks.Any(t => !ids.Contains(t.Id))) localAhead = true;
        }

        void RaiseChanged()
        {
            var h = DataChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void Load()
        {
            try
            {
                var st = Stamp();
                if (st == null)
                {
                    loadedOk = true;
                    Error = null;
                    seen = null;
                    if (Tasks.Count > 0) dirty = true;
                    return;
                }
                var text = ReadShared(FilePath);
                Dictionary<string, object> ex;
                var remote = ParseDoc(text, out ex);
                extra = ex;
                bool changed, ahead;
                MergeFrom(remote, out changed, out ahead);
                loadedOk = true;
                Error = null;
                seen = st;
                if (ahead) dirty = true;
                if (changed) RaiseChanged();
            }
            catch (Exception e)
            {
                Error = "Не удалось прочитать файл данных: " + e.Message;
            }
        }

        /// Вызывается по таймеру: подхватывает внешние изменения и дописывает несохранённое.
        public void Poll()
        {
            string st;
            try { st = Stamp(); } catch { st = seen; }
            if (!loadedOk || st != seen) Load();
            if (dirty) Save();
        }

        public void Save()
        {
            dirty = true;
            if (!loadedOk) return;
            try
            {
                var st = Stamp();
                if (st != null && st != seen)
                {
                    Load();          // файл изменили извне — сначала слить
                    if (Error != null) return;
                    st = seen;
                }
                var cut = DateTime.UtcNow - TombstoneTtl;
                Tasks.RemoveAll(t => t.Deleted && t.Modified < cut);

                var text = Serialize();
                if (st != null)
                {
                    var current = ReadShared(FilePath);
                    if (Stamp() != st) return; // Следующий Poll перечитает изменившийся файл.
                    if (string.Equals(text, current, StringComparison.Ordinal))
                    {
                        dirty = false;
                        Error = null;
                        return;
                    }
                }
                var dir = Path.GetDirectoryName(Path.GetFullPath(FilePath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var tmp = FilePath + ".~tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(FilePath))
                {
                    try { File.Replace(tmp, FilePath, null); }
                    catch
                    {
                        File.Copy(tmp, FilePath, true);
                        File.Delete(tmp);
                    }
                }
                else File.Move(tmp, FilePath);
                seen = Stamp();
                dirty = false;
                Error = null;
            }
            catch (Exception e)
            {
                Error = "Не удалось записать файл данных: " + e.Message;
            }
        }

        /// Вливает «конфликтные копии» Nextcloud/Dropbox/Syncthing и удаляет их.
        public void MergeConflicts()
        {
            if (!loadedOk) return;
            try
            {
                var full = Path.GetFullPath(FilePath);
                var dir = Path.GetDirectoryName(full);
                if (!Directory.Exists(dir)) return;
                var own = Path.GetFileName(full);
                var pattern = Path.GetFileNameWithoutExtension(full) + "*" + Path.GetExtension(full);
                bool any = false;
                foreach (var f in Directory.GetFiles(dir, pattern))
                {
                    var name = Path.GetFileName(f);
                    if (string.Equals(name, own, StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.IndexOf("conflict", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try
                    {
                        Dictionary<string, object> ex;
                        var remote = ParseDoc(ReadShared(f), out ex);
                        bool changed, ahead;
                        MergeFrom(remote, out changed, out ahead);
                        File.Delete(f);
                        any = true;
                    }
                    catch { }
                }
                if (any)
                {
                    Save();
                    RaiseChanged();
                }
            }
            catch { }
        }

        /// Переключение на другой файл. merge = true — текущие задачи сливаются с содержимым нового файла.
        public void SwitchTo(string path, bool merge)
        {
            FilePath = path;
            seen = null;
            loadedOk = false;
            Error = null;
            if (!merge)
            {
                Tasks.Clear();
                extra = new Dictionary<string, object>();
            }
            Load();
            if (merge) dirty = true;
            if (dirty) Save();
            RaiseChanged();
        }
    }
}
