// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Media;
using System.Windows.Forms;

namespace TodoTray
{
    /// Окно напоминания. Первую секунду после отрисовки ввод игнорируется.
    sealed class ReminderForm : Form
    {
        const int LockMs = 1000;
        const int WM_SYSCOMMAND = 0x0112, SC_CLOSE = 0xF060;

        public readonly string TaskId;
        public readonly string Key;
        public event Action<ReminderForm> DoneClicked;
        public event Action<ReminderForm> OpenClicked;
        public event Action<ReminderForm, TimeSpan> SnoozeClicked;

        readonly List<Button> buttons = new List<Button>();
        readonly Button bOk;
        readonly int stack;
        bool locked = true;

        public ReminderForm(TaskItem t, string key, string when, int stack)
        {
            TaskId = t.Id;
            Key = key;
            this.stack = stack;
            Text = "Напоминание";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Program.AppIcon(SystemInformation.IconSize);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            int u = Font.Height;
            int w = u * 28;
            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 1,
                Padding = new Padding(u, u * 2 / 3, u, u / 2),
                Location = Point.Empty,
                MinimumSize = new Size(w + 2 * u, 0),
            };
            var lTitle = new LinkLabel
            {
                Text = t.Title,
                AutoSize = true,
                MaximumSize = new Size(w, 0),
                Font = new Font(Font.FontFamily, Font.SizeInPoints + 4f, FontStyle.Bold),
                UseMnemonic = false,
                TabStop = false,
                Margin = new Padding(0, 0, 0, u / 3),
            };
            Links.Apply(lTitle, () => !locked);
            layout.Controls.Add(lTitle);
            layout.Controls.Add(new Label
            {
                Text = when,
                AutoSize = true,
                MaximumSize = new Size(w, 0),
                ForeColor = SystemColors.GrayText,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, u / 2),
            });
            if (!string.IsNullOrWhiteSpace(t.Description))
            {
                var desc = Links.MakeTextArea(true, () => !locked);
                desc.Text = t.Description.Replace("\r\n", "\n");
                desc.Size = new Size(w, u * 7);
                desc.TabStop = false;
                desc.Margin = new Padding(0, 0, 0, u / 2);
                layout.Controls.Add(desc);
            }

            var flow = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Right,
            };
            var bDone = MakeButton(flow, "Выполнено");
            var bSnooze = MakeButton(flow, "Отложить ▾");
            var bOpen = MakeButton(flow, "Открыть");
            bOk = MakeButton(flow, "Закрыть");
            layout.Controls.Add(flow);
            Controls.Add(layout);

            var menu = new ContextMenuStrip();
            AddSnooze(menu, "5 минут", 5);
            AddSnooze(menu, "15 минут", 15);
            AddSnooze(menu, "30 минут", 30);
            AddSnooze(menu, "1 час", 60);
            AddSnooze(menu, "3 часа", 180);
            AddSnooze(menu, "1 день", 1440);

            bDone.Click += (s, e) => { var h = DoneClicked; if (h != null) h(this); };
            bOpen.Click += (s, e) => { var h = OpenClicked; if (h != null) h(this); };
            bSnooze.Click += (s, e) => menu.Show(bSnooze, new Point(0, bSnooze.Height));
            bOk.Click += (s, e) => Close();
        }

        Button MakeButton(FlowLayoutPanel flow, string text)
        {
            var b = new Button { Text = text, AutoSize = true, Enabled = false, Margin = new Padding(4, 0, 0, 0) };
            buttons.Add(b);
            flow.Controls.Add(b);
            return b;
        }

        void AddSnooze(ContextMenuStrip menu, string text, int minutes)
        {
            menu.Items.Add(text, null, (s, e) =>
            {
                var h = SnoozeClicked;
                if (h != null) h(this, TimeSpan.FromMinutes(minutes));
            });
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var wa = Screen.PrimaryScreen.WorkingArea;
            int off = (stack % 8) * Font.Height * 2;
            Location = new Point(
                Math.Max(wa.Left, wa.Left + (wa.Width - Width) / 2 + off),
                Math.Max(wa.Top, wa.Top + (wa.Height - Height) / 3 + off));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Refresh();
            Activate();
            SystemSounds.Exclamation.Play();
            var tm = new Timer { Interval = LockMs };
            tm.Tick += (s, a) =>
            {
                tm.Stop();
                tm.Dispose();
                locked = false;
                foreach (var b in buttons) b.Enabled = true;
                bOk.Focus();
            };
            tm.Start();
        }

        public void ForceClose()
        {
            forceClosing = true;
            locked = false;
            Close();
        }

        bool forceClosing;
        public bool ClosedByUser { get; private set; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (locked) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (locked && m.Msg == WM_SYSCOMMAND && ((int)m.WParam & 0xFFF0) == SC_CLOSE) return;
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (locked && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
            ClosedByUser = !e.Cancel && !forceClosing && e.CloseReason == CloseReason.UserClosing;
        }
    }
}
