// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TodoTray
{
    sealed class MainForm : Form
    {
        enum Group { Overdue, Today, NoDate, Week, Month, Later, Done }

        sealed class Row
        {
            public Group G;
            public string Header;
            public TaskItem T;
            public DateTime? Due;
            public override string ToString() { return T != null ? T.Title : Header; }
        }

        static readonly string[] GroupNames = { "Просрочено", "Сегодня", "Без срока", "На неделе", "В этом месяце", "Позже", "Выполнено" };
        static readonly Color OverdueColor = Color.FromArgb(196, 32, 32);
        static readonly Color TodayColor = Color.FromArgb(40, 110, 220);
        const TextFormatFlags TextFlags = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        const int EM_SETCUEBANNER = 0x1501;

        readonly Store store;
        readonly Settings settings;
        readonly ListBox list = new ListBox();
        readonly TextBox quick = new TextBox();
        readonly CheckBox showDone = new CheckBox();
        readonly Label status = new Label();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Timer timer = new Timer();
        readonly ContextMenuStrip itemMenu = new ContextMenuStrip();
        readonly ToolStripMenuItem miDone;
        readonly ToolTip tips = new ToolTip();
        readonly Dictionary<string, ReminderForm> reminders = new Dictionary<string, ReminderForm>();
        readonly Font fTitle, fTitleDone, fTitleLink, fTitleDoneLink, fSmall, fHeader;
        static readonly Color LinkColor = Color.FromArgb(0, 102, 204);
        const TextFormatFlags SegFlags = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        // ссылки в названиях: индекс строки -> прямоугольники относительно начала строки
        readonly Dictionary<int, List<KeyValuePair<Rectangle, string>>> linkRects = new Dictionary<int, List<KeyValuePair<Rectangle, string>>>();
        readonly Icon icoNormal, icoAlert;
        List<Row> rows = new List<Row>();
        bool exiting, dialogOpen;
        string lastMinute;
        int ticks, prevIndex = -1;

        public MainForm(Store store, Settings settings)
        {
            this.store = store;
            this.settings = settings;

            Text = "Задачи";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            int u = Font.Height;
            MinimumSize = new Size(u * 16, u * 18);
            Icon = Program.AppIcon(SystemInformation.IconSize);
            icoNormal = Program.AppIcon(SystemInformation.SmallIconSize);
            icoAlert = Program.AlertIcon(SystemInformation.SmallIconSize);

            fTitle = new Font(Font.FontFamily, Font.SizeInPoints + 1f);
            fTitleDone = new Font(fTitle, FontStyle.Strikeout);
            fTitleLink = new Font(fTitle, FontStyle.Underline);
            fTitleDoneLink = new Font(fTitle, FontStyle.Strikeout | FontStyle.Underline);
            fSmall = new Font(Font.FontFamily, Font.SizeInPoints - 0.5f);
            fHeader = new Font(Font.FontFamily, Font.SizeInPoints - 0.5f, FontStyle.Bold);

            // --- верхняя панель: быстрое добавление, «+», меню ---
            var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 1, Padding = new Padding(4, 4, 4, 2) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            quick.Dock = DockStyle.Fill;
            quick.Margin = new Padding(0, 1, 4, 0);
            quick.KeyDown += Quick_KeyDown;
            quick.HandleCreated += (s, e) => SendMessage(quick.Handle, EM_SETCUEBANNER, (IntPtr)1, "Новая задача (Enter)");
            int bh = quick.PreferredHeight + 2;
            var bAdd = new Button { Text = "+", Size = new Size(bh, bh), Margin = new Padding(0, 0, 2, 0) };
            var bMenu = new Button { Text = "≡", Size = new Size(bh, bh), Margin = Padding.Empty };
            tips.SetToolTip(bAdd, "Новая задача (Ins, Ctrl+N)");
            tips.SetToolTip(bMenu, "Меню");
            bAdd.Click += (s, e) => NewTask(quick.Text.Trim());
            var appMenu = new ContextMenuStrip();
            appMenu.Items.Add("Настройки…", null, (s, e) => OpenSettings());
            appMenu.Items.Add(new ToolStripSeparator());
            appMenu.Items.Add("Выход", null, (s, e) => ExitApp());
            bMenu.Click += (s, e) => appMenu.Show(bMenu, new Point(0, bMenu.Height));
            top.Controls.Add(quick, 0, 0);
            top.Controls.Add(bAdd, 1, 0);
            top.Controls.Add(bMenu, 2, 0);

            // --- нижняя панель ---
            var bottom = new Panel { Dock = DockStyle.Bottom, Padding = new Padding(6, 2, 4, 2) };
            showDone.Text = "Показывать выполненные";
            showDone.AutoSize = true;
            showDone.Dock = DockStyle.Left;
            showDone.Checked = settings.ShowDone;
            showDone.CheckedChanged += (s, e) =>
            {
                settings.ShowDone = showDone.Checked;
                settings.Save();
                RebuildList();
            };
            bottom.Controls.Add(showDone);
            bottom.Height = showDone.PreferredSize.Height + 6;

            status.Dock = DockStyle.Bottom;
            status.AutoSize = false;
            status.Height = u * 2 + 4;
            status.ForeColor = OverdueColor;
            status.Padding = new Padding(6, 2, 6, 2);
            status.AutoEllipsis = true;
            status.Visible = false;

            // --- список ---
            list.Dock = DockStyle.Fill;
            list.BorderStyle = BorderStyle.None;
            list.DrawMode = DrawMode.OwnerDrawVariable;
            list.IntegralHeight = false;
            list.MeasureItem += List_MeasureItem;
            list.DrawItem += List_DrawItem;
            list.KeyDown += List_KeyDown;
            list.MouseDoubleClick += List_MouseDoubleClick;
            list.MouseUp += List_MouseUp;
            list.MouseMove += (s, e) =>
            {
                var c = LinkAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
                if (list.Cursor != c) list.Cursor = c;
            };
            list.MouseLeave += (s, e) => list.Cursor = Cursors.Default;
            list.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var url = LinkAt(e.Location);
                if (url != null) Links.Open(url);
            };
            list.SelectedIndexChanged += List_SelectedIndexChanged;
            list.SizeChanged += (s, e) => list.Invalidate();

            miDone = new ToolStripMenuItem("Выполнено", null, (s, e) => { var t = SelectedTask(); if (t != null) ToggleDone(t); });
            itemMenu.Items.Add(miDone);
            itemMenu.Items.Add("Открыть…", null, (s, e) => { var t = SelectedTask(); if (t != null) EditTask(t); });
            itemMenu.Items.Add(new ToolStripSeparator());
            itemMenu.Items.Add("Удалить", null, (s, e) => { var t = SelectedTask(); if (t != null) DeleteTask(t); });

            Controls.Add(list);
            Controls.Add(status);
            Controls.Add(bottom);
            Controls.Add(top);

            // --- трей ---
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Показать", null, (s, e) => ShowMain());
            trayMenu.Items.Add("Новая задача…", null, (s, e) => NewTask(null));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Настройки…", null, (s, e) => OpenSettings());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Выход", null, (s, e) => ExitApp());
            tray.ContextMenuStrip = trayMenu;
            tray.Icon = icoNormal;
            tray.Text = "Задачи";
            tray.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (Visible && WindowState != FormWindowState.Minimized) HideMain(); else ShowMain();
            };
            tray.Visible = true;

            // --- геометрия ---
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(u * 26, wa.Width - 32);
            var b = settings.Bounds ?? new Rectangle(wa.Right - w - 16, wa.Top + 40, w, Math.Min(wa.Height - 80, u * 45));
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(b)))
                b = new Rectangle(wa.Right - w - 16, wa.Top + 40, w, Math.Min(wa.Height - 80, u * 45));
            Bounds = b;

            // --- данные ---
            store.DataChanged += (s, e) => AfterChange(null);
            store.Load();
            store.MergeConflicts();
            store.Poll();
            RebuildList();
            UpdateStatus();

            timer.Interval = 5000;
            timer.Tick += (s, e) => OnTick();
            timer.Start();
        }

        // ================= таймер, напоминания =================

        void OnTick()
        {
            store.Poll();
            if (++ticks % 6 == 0) store.MergeConflicts();
            var m = DateTime.Now.ToString("yyyyMMddHHmm");
            if (m != lastMinute) { lastMinute = m; RebuildList(); }
            CheckReminders();
            UpdateStatus();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BeginInvoke((Action)CheckReminders);
        }

        void CheckReminders()
        {
            var now = DateTime.Now;
            bool changed = false;
            bool shown = false;
            foreach (var t in store.Tasks.ToList())
            {
                if (!t.NeedsReminder(now) || reminders.ContainsKey(t.Id)) continue;
                var due = t.Due(now).Value;
                var key = t.ReminderKey(due);
                changed |= t.MarkReminderShown(due);
                ShowReminder(t, key);
                shown = true;
            }
            if (changed) store.Save();
            if (shown) RebuildList();
        }

        void ShowReminder(TaskItem t, string key)
        {
            var due = t.Due(DateTime.Now).Value;
            var when = (t.IsRecurring ? Fmt.RepeatText(t) + " · " : "Срок: ") + Fmt.When(due, DateTime.Now);
            var f = new ReminderForm(t, key, when, reminders.Count);
            f.DoneClicked += rf =>
            {
                var task = store.Find(rf.TaskId);
                if (task != null && !task.IsClosed)
                {
                    task.DismissReminder(rf.Key);
                    task.MarkDone(DateTime.Now);
                    store.Save();
                }
                rf.ForceClose();
                AfterChange(null);
            };
            f.SnoozeClicked += (rf, span) =>
            {
                var task = store.Find(rf.TaskId);
                if (task != null)
                {
                    task.DismissReminder(rf.Key);
                    task.SnoozeReminder(DateTime.Now + span);
                    store.Save();
                }
                rf.ForceClose();
                AfterChange(null);
            };
            f.OpenClicked += rf =>
            {
                var task = store.Find(rf.TaskId);
                if (task != null)
                {
                    task.DismissReminder(rf.Key);
                    store.Save();
                }
                rf.ForceClose();
                AfterChange(null);
                if (task != null) { ShowMain(); EditTask(task); }
            };
            f.FormClosed += (s, e) =>
            {
                reminders.Remove(f.TaskId);
                if (!f.ClosedByUser) return;
                var task = store.Find(f.TaskId);
                if (task == null) return;
                task.DismissReminder(f.Key);
                store.Save();
            };
            reminders[t.Id] = f;
            f.Show();
        }

        /// Закрыть обработанные напоминания и окна, срок которых уже изменился.
        void CheckReminderWindows()
        {
            var now = DateTime.Now;
            foreach (var kv in reminders.ToList())
            {
                var t = store.Find(kv.Key);
                if (t == null || !t.IsReminderOpen(kv.Value.Key, now))
                    kv.Value.ForceClose();
            }
        }

        void AfterChange(string selectId)
        {
            RebuildList();
            if (selectId != null) SelectTask(selectId);
            CheckReminderWindows();
            UpdateStatus();
        }

        void UpdateStatus()
        {
            var err = store.Error;
            status.Visible = err != null;
            if (err != null && status.Text != err)
            {
                status.Text = err;
                tips.SetToolTip(status, err);
            }
        }

        // ================= список =================

        void RebuildList()
        {
            var now = DateTime.Now;
            var nextMonday = now.Date.AddDays(8 - Fmt.IsoWeekday(now));
            var nextMonth = new DateTime(now.Year, now.Month, 1).AddMonths(1);
            var sel = SelectedTask();
            var selId = sel != null ? sel.Id : null;
            int topIndex = list.TopIndex;

            var items = new List<Row>();
            foreach (var t in store.Tasks)
            {
                if (t.Deleted) continue;
                var r = new Row { T = t, Due = t.Due(now) };
                if (!t.IsRecurring && t.Done)
                {
                    if (!showDone.Checked) continue;
                    r.G = Group.Done;
                }
                else if (r.Due == null) r.G = Group.NoDate;
                else if (r.Due.Value <= now) r.G = Group.Overdue;
                else if (r.Due.Value.Date == now.Date) r.G = Group.Today;
                else if (r.Due.Value < nextMonday) r.G = Group.Week;
                else if (r.Due.Value < nextMonth) r.G = Group.Month;
                else r.G = Group.Later;
                items.Add(r);
            }
            items.Sort(CompareRows);

            var newRows = new List<Row>();
            Group? g = null;
            foreach (var r in items)
            {
                if (g != r.G)
                {
                    g = r.G;
                    newRows.Add(new Row { G = r.G, Header = GroupNames[(int)r.G] });
                }
                newRows.Add(r);
            }

            list.BeginUpdate();
            rows = newRows;
            linkRects.Clear();
            list.Items.Clear();
            foreach (var r in rows) list.Items.Add(r);
            int idx = selId == null ? -1 : rows.FindIndex(r => r.T != null && r.T.Id == selId);
            if (idx >= 0) list.SelectedIndex = idx;
            if (rows.Count > 0) list.TopIndex = Math.Min(topIndex, rows.Count - 1);
            list.EndUpdate();

            int overdue = items.Count(r => r.G == Group.Overdue);
            int today = items.Count(r => r.G == Group.Today);
            tray.Icon = overdue > 0 ? icoAlert : icoNormal;
            var tip = "Задачи";
            if (overdue > 0 || today > 0)
            {
                var parts = new List<string>();
                if (overdue > 0) parts.Add("просрочено " + overdue);
                if (today > 0) parts.Add("сегодня " + today);
                tip += ": " + string.Join(", ", parts);
            }
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        static int CompareRows(Row a, Row b)
        {
            int c = a.G.CompareTo(b.G);
            if (c != 0) return c;
            switch (a.G)
            {
                case Group.Done:
                    c = Nullable.Compare(b.T.DoneAt, a.T.DoneAt);
                    break;
                case Group.NoDate:
                    c = a.T.Created.CompareTo(b.T.Created);
                    break;
                default:
                    c = Nullable.Compare(a.Due, b.Due);
                    break;
            }
            return c != 0 ? c : string.Compare(a.T.Title, b.T.Title, StringComparison.CurrentCultureIgnoreCase);
        }

        TaskItem SelectedTask()
        {
            int i = list.SelectedIndex;
            return i >= 0 && i < rows.Count ? rows[i].T : null;
        }

        void SelectTask(string id)
        {
            int idx = rows.FindIndex(r => r.T != null && r.T.Id == id);
            if (idx >= 0) list.SelectedIndex = idx;
        }

        void List_SelectedIndexChanged(object sender, EventArgs e)
        {
            int idx = list.SelectedIndex;
            if (idx >= 0 && idx < rows.Count && rows[idx].T == null)
            {
                // заголовок группы не выбирается — перескакиваем в сторону движения
                int dir = idx < prevIndex ? -1 : 1;
                int n = idx + dir;
                if (n < 0 || n >= rows.Count || rows[n].T == null) n = idx - dir;
                if (n >= 0 && n < rows.Count && rows[n].T != null) { list.SelectedIndex = n; return; }
                list.SelectedIndex = -1;
            }
            prevIndex = list.SelectedIndex;
        }

        void List_MeasureItem(object sender, MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= rows.Count) return;
            int u = Font.Height;
            e.ItemHeight = rows[e.Index].T == null
                ? fHeader.Height + u * 2 / 3 + 4
                : fTitle.Height + fSmall.Height + u * 2 / 3 + 2;
        }

        void List_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= rows.Count) return;
            var r = rows[e.Index];
            var g = e.Graphics;
            var b = e.Bounds;
            int pad = Font.Height / 2;

            if (r.T == null)
            {
                g.FillRectangle(SystemBrushes.Window, b);
                var tr = new Rectangle(b.X + pad, b.Y, b.Width - 2 * pad, b.Height - 3);
                TextRenderer.DrawText(g, r.Header.ToUpperInvariant(), fHeader, tr,
                    r.G == Group.Overdue ? OverdueColor : SystemColors.GrayText, TextFlags | TextFormatFlags.Bottom);
                return;
            }

            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(sel ? SystemColors.Highlight : SystemColors.Window))
                g.FillRectangle(bg, b);
            Color fore = sel ? SystemColors.HighlightText
                : r.G == Group.Overdue ? OverdueColor
                : r.G == Group.Done ? SystemColors.GrayText
                : SystemColors.WindowText;
            Color sub = sel ? SystemColors.HighlightText : SystemColors.GrayText;
            if (!sel && (r.G == Group.Overdue || r.G == Group.Today))
                using (var br = new SolidBrush(r.G == Group.Overdue ? OverdueColor : TodayColor))
                    g.FillRectangle(br, b.X, b.Y + 3, 3, b.Height - 6);

            int y = b.Y + pad / 3 + 1;
            var titleRect = new Rectangle(b.X + pad, y, b.Width - pad * 2, fTitle.Height);
            var found = Links.Find(r.T.Title);
            if (found.Count == 0)
            {
                TextRenderer.DrawText(g, r.T.Title, r.G == Group.Done ? fTitleDone : fTitle, titleRect, fore, TextFlags);
                linkRects.Remove(e.Index);
            }
            else
            {
                Color lc = sel ? SystemColors.HighlightText : r.G == Group.Done ? SystemColors.GrayText : LinkColor;
                linkRects[e.Index] = DrawTitleWithLinks(g, r.T.Title, found, titleRect, b.Location,
                    r.G == Group.Done ? fTitleDone : fTitle, r.G == Group.Done ? fTitleDoneLink : fTitleLink, fore, lc);
            }
            TextRenderer.DrawText(g, Fmt.Line(r.T, r.Due, DateTime.Now), fSmall,
                new Rectangle(b.X + pad, y + fTitle.Height, b.Width - pad * 2, fSmall.Height), sub, TextFlags);
            using (var p = new Pen(SystemColors.ControlLight))
                g.DrawLine(p, b.X + pad, b.Bottom - 1, b.Right - pad, b.Bottom - 1);
        }

        /// Рисует название по сегментам (текст/ссылка), обрезая многоточием по ширине. Возвращает зоны ссылок.
        static List<KeyValuePair<Rectangle, string>> DrawTitleWithLinks(Graphics g, string text, List<Links.Found> found,
            Rectangle rect, Point origin, Font font, Font linkFont, Color fore, Color linkColor)
        {
            var hits = new List<KeyValuePair<Rectangle, string>>();
            var segs = new List<KeyValuePair<string, string>>(); // текст, url|null
            int pos = 0;
            foreach (var f in found)
            {
                if (f.Index > pos) segs.Add(new KeyValuePair<string, string>(text.Substring(pos, f.Index - pos), null));
                segs.Add(new KeyValuePair<string, string>(text.Substring(f.Index, f.Length), f.Url));
                pos = f.Index + f.Length;
            }
            if (pos < text.Length) segs.Add(new KeyValuePair<string, string>(text.Substring(pos), null));

            int x = rect.X;
            foreach (var s in segs)
            {
                bool isLink = s.Value != null;
                var fnt = isLink ? linkFont : font;
                int w = TextRenderer.MeasureText(g, s.Key, fnt, new Size(int.MaxValue, rect.Height), SegFlags).Width;
                bool last = x + w > rect.Right;
                var r = new Rectangle(x, rect.Y, last ? rect.Right - x : w, rect.Height);
                if (r.Width <= 0) break;
                TextRenderer.DrawText(g, s.Key, fnt, r, isLink ? linkColor : fore,
                    last ? SegFlags | TextFormatFlags.EndEllipsis : SegFlags);
                if (isLink)
                    hits.Add(new KeyValuePair<Rectangle, string>(new Rectangle(r.X - origin.X, r.Y - origin.Y, r.Width, r.Height), s.Value));
                if (last) break;
                x += w;
            }
            return hits;
        }

        string LinkAt(Point p)
        {
            int i = RowAt(p);
            List<KeyValuePair<Rectangle, string>> hits;
            if (i < 0 || !linkRects.TryGetValue(i, out hits)) return null;
            var b = list.GetItemRectangle(i);
            foreach (var h in hits)
            {
                var r = h.Key;
                r.Offset(b.Location);
                if (r.Contains(p)) return h.Value;
            }
            return null;
        }

        int RowAt(Point p)
        {
            int i = list.IndexFromPoint(p);
            if (i < 0 || i >= rows.Count || !list.GetItemRectangle(i).Contains(p)) return -1;
            return i;
        }

        void List_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || LinkAt(e.Location) != null) return;
            int i = RowAt(e.Location);
            if (i < 0) NewTask(null);
            else if (rows[i].T != null) EditTask(rows[i].T);
        }

        void List_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            int i = RowAt(e.Location);
            if (i < 0 || rows[i].T == null) return;
            list.SelectedIndex = i;
            var t = rows[i].T;
            miDone.Text = !t.IsRecurring && t.Done ? "Вернуть в работу" : "Выполнено";
            itemMenu.Show(list, e.Location);
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            var t = SelectedTask();
            switch (e.KeyCode)
            {
                case Keys.Enter:
                    if (t != null) EditTask(t);
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Space:
                    if (t != null) ToggleDone(t);
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Delete:
                    if (t != null) DeleteTask(t);
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Insert:
                    NewTask(null);
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Escape:
                    HideMain();
                    e.SuppressKeyPress = true;
                    break;
            }
        }

        void Quick_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                var text = quick.Text.Trim();
                if (e.Control) { NewTask(text); return; }
                if (text.Length == 0) return;
                var t = TaskItem.CreateNew();
                t.Title = text;
                store.Tasks.Add(t);
                store.Save();
                quick.Clear();
                AfterChange(t.Id);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                if (quick.TextLength > 0) quick.Clear(); else HideMain();
            }
            else if (e.KeyCode == Keys.Down && rows.Count > 0)
            {
                e.SuppressKeyPress = true;
                list.Focus();
                int i = rows.FindIndex(r => r.T != null);
                if (i >= 0) list.SelectedIndex = i;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.N)) { NewTask(quick.Text.Trim()); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ================= действия =================

        IWin32Window DialogOwner { get { return Visible ? this : null; } }

        void NewTask(string title)
        {
            if (dialogOpen) { ShowMain(); return; }
            dialogOpen = true;
            try
            {
                using (var dlg = new TaskDialog(null, string.IsNullOrEmpty(title) ? null : title))
                {
                    if (dlg.ShowDialog(DialogOwner) != DialogResult.OK) return;
                    store.Tasks.Add(dlg.Result);
                    store.Save();
                    if (!string.IsNullOrEmpty(title) && quick.Text.Trim() == title) quick.Clear();
                    AfterChange(dlg.Result.Id);
                }
            }
            finally { dialogOpen = false; }
        }

        void EditTask(TaskItem t)
        {
            if (dialogOpen) { ShowMain(); return; }
            dialogOpen = true;
            try
            {
                using (var dlg = new TaskDialog(t, null))
                {
                    var res = dlg.ShowDialog(DialogOwner);
                    if (res == DialogResult.Abort)
                    {
                        t.Deleted = true;
                        t.Touch();
                        store.Save();
                        AfterChange(null);
                    }
                    else if (res == DialogResult.OK)
                    {
                        store.Save();
                        AfterChange(t.Id);
                    }
                }
            }
            finally { dialogOpen = false; }
        }

        void DeleteTask(TaskItem t)
        {
            if (MessageBox.Show(DialogOwner, "Удалить задачу «" + t.Title + "»?", "Удаление",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            int idx = list.SelectedIndex;
            t.Deleted = true;
            t.Touch();
            store.Save();
            AfterChange(null);
            if (rows.Count > 0)
            {
                idx = Math.Min(Math.Max(idx, 0), rows.Count - 1);
                if (rows[idx].T == null && idx + 1 < rows.Count) idx++;
                if (rows[idx].T != null) list.SelectedIndex = idx;
            }
        }

        void ToggleDone(TaskItem t)
        {
            if (!t.IsRecurring && t.Done) t.Undone();
            else t.MarkDone(DateTime.Now);
            store.Save();
            AfterChange(t.Id);
        }

        void OpenSettings()
        {
            if (dialogOpen) { ShowMain(); return; }
            dialogOpen = true;
            try
            {
                using (var dlg = new SettingsForm(settings.DataFile, AutoStart.IsEnabled))
                {
                    if (dlg.ShowDialog(DialogOwner) != DialogResult.OK) return;
                    try { AutoStart.Set(dlg.AutoStartEnabled); }
                    catch (Exception ex) { MessageBox.Show(DialogOwner, "Не удалось изменить автозапуск: " + ex.Message, "Настройки"); }

                    string newPath;
                    try { newPath = Settings.Resolve(dlg.DataFile); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(DialogOwner, "Неверный путь: " + ex.Message, "Настройки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (!string.Equals(newPath, store.FilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        bool merge;
                        if (File.Exists(newPath))
                        {
                            var r = MessageBox.Show(DialogOwner,
                                "Файл уже существует.\n\nДа — объединить его с текущими задачами.\nНет — загрузить только задачи из этого файла.",
                                "Файл данных", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                            if (r == DialogResult.Cancel) return;
                            merge = r == DialogResult.Yes;
                        }
                        else
                        {
                            var r = MessageBox.Show(DialogOwner,
                                "Файл не существует.\n\nДа — создать его и перенести туда текущие задачи.\nНет — начать с пустого списка.",
                                "Файл данных", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                            if (r == DialogResult.Cancel) return;
                            merge = r == DialogResult.Yes;
                        }
                        foreach (var f in reminders.Values.ToList()) f.ForceClose();
                        store.SwitchTo(newPath, merge);
                    }
                    settings.DataFile = dlg.DataFile;
                    settings.Save();
                    AfterChange(null);
                }
            }
            finally { dialogOpen = false; }
        }

        // ================= окно, трей, выход =================

        public void ShowMain()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void HideMain()
        {
            SaveBounds();
            Hide();
        }

        void SaveBounds()
        {
            var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (r.Width > 50 && r.Height > 50)
            {
                settings.Bounds = r;
                settings.Save();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && Visible)
                BeginInvoke((Action)(() =>
                {
                    Hide();
                    WindowState = FormWindowState.Normal;
                }));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideMain();
                return;
            }
            if (!exiting) Shutdown();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            Application.ExitThread();
        }

        void Shutdown()
        {
            exiting = true;
            SaveBounds();
            timer.Stop();
            foreach (var f in reminders.Values.ToList()) f.ForceClose();
            store.Poll();
            tray.Visible = false;
            tray.Dispose();
        }

        void ExitApp()
        {
            Shutdown();
            Close();
            Application.ExitThread();
        }
    }
}
