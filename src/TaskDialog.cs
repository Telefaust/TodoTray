// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace TodoTray
{
    /// Просмотр/редактирование задачи. DialogResult: OK — сохранено, Abort — удалить.
    sealed class TaskDialog : Form
    {
        static readonly string[] Kinds = { "Разовая, без срока", "Разовая, со сроком", "Ежедневно", "Еженедельно", "Ежемесячно", "Ежегодно" };

        readonly TaskItem task;
        readonly TextBox title = new TextBox();
        readonly TextArea desc = Links.MakeTextArea(false, null);
        readonly ComboBox kind = new ComboBox();
        readonly ComboBox weekday = new ComboBox();
        readonly ComboBox month = new ComboBox();
        readonly NumericUpDown day = new NumericUpDown();
        readonly DateTimePicker date = new DateTimePicker();
        readonly DateTimePicker time = new DateTimePicker();
        readonly TableLayoutPanel table = new TableLayoutPanel();
        readonly Dictionary<Control, Label> labels = new Dictionary<Control, Label>();

        public TaskItem Result { get; private set; }

        public TaskDialog(TaskItem t, string presetTitle)
        {
            task = t;
            Text = t == null ? "Новая задача" : "Задача";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Program.AppIcon(SystemInformation.IconSize);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MinimizeBox = false;
            KeyPreview = true;
            int u = Font.Height;
            ClientSize = new Size(u * 28, u * 26);
            MinimumSize = new Size(u * 22, u * 20);

            table.Dock = DockStyle.Fill;
            table.ColumnCount = 2;
            table.Padding = new Padding(u / 2);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            kind.DropDownStyle = ComboBoxStyle.DropDownList;
            kind.Items.AddRange(Kinds);
            kind.Width = u * 13;
            weekday.DropDownStyle = ComboBoxStyle.DropDownList;
            weekday.Items.AddRange(Fmt.WeekdayNames);
            weekday.Width = u * 10;
            month.DropDownStyle = ComboBoxStyle.DropDownList;
            month.Items.AddRange(Fmt.MonthNames);
            month.Width = u * 10;
            day.Minimum = 1;
            day.Maximum = 31;
            day.Width = u * 4;
            date.Format = DateTimePickerFormat.Custom;
            date.CustomFormat = "dd.MM.yyyy, dddd";
            date.Width = u * 13;
            time.Format = DateTimePickerFormat.Custom;
            time.CustomFormat = "HH:mm";
            time.ShowUpDown = true;
            time.Width = u * 5;

            AddRow("Название:", title, false);
            AddRow("Повтор:", kind, false);
            AddRow("День недели:", weekday, false);
            AddRow("Число:", day, false);
            AddRow("Месяц:", month, false);
            AddRow("Дата:", date, false);
            AddRow("Время:", time, false);
            AddRow("Описание:", desc, true);

            var buttons = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 4, Padding = new Padding(u / 2, 0, u / 2, u / 2) };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var bDel = new Button { Text = "Удалить", AutoSize = true, Visible = t != null };
            var bOk = new Button { Text = "OK", AutoSize = true };
            var bCancel = new Button { Text = "Отмена", AutoSize = true, DialogResult = DialogResult.Cancel };
            bDel.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "Удалить задачу?", "Удаление", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    DialogResult = DialogResult.Abort;
            };
            bOk.Click += (s, e) => Ok();
            buttons.Controls.Add(bDel, 0, 0);
            buttons.Controls.Add(bOk, 2, 0);
            buttons.Controls.Add(bCancel, 3, 0);
            AcceptButton = bOk;
            CancelButton = bCancel;

            Controls.Add(table);
            Controls.Add(buttons);

            // значения
            var now = DateTime.Now;
            var def = now.Date.AddHours(now.Hour + 1);
            kind.SelectedIndex = 0;
            title.Text = presetTitle ?? "";
            date.Value = def.Date;
            time.Value = def;
            weekday.SelectedIndex = Fmt.IsoWeekday(now) - 1;
            day.Value = now.Day;
            month.SelectedIndex = now.Month - 1;
            if (t != null)
            {
                title.Text = t.Title;
                desc.Text = (t.Description ?? "").Replace("\r\n", "\n");
                if (t.IsRecurring)
                {
                    kind.SelectedIndex = (int)t.Repeat + 1;
                    time.Value = DateTime.Today.AddHours(t.Hour).AddMinutes(t.Minute);
                    weekday.SelectedIndex = t.Weekday - 1;
                    month.SelectedIndex = t.Month - 1;
                    day.Value = t.Day;
                }
                else if (t.Deadline.HasValue)
                {
                    kind.SelectedIndex = 1;
                    date.Value = t.Deadline.Value.Date;
                    time.Value = t.Deadline.Value;
                }
            }
            kind.SelectedIndexChanged += (s, e) => UpdateVisibility();
            month.SelectedIndexChanged += (s, e) => UpdateVisibility();
            UpdateVisibility();
        }

        void AddRow(string caption, Control c, bool fill)
        {
            int row = table.RowCount;
            table.RowCount = row + 1;
            table.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            var l = new Label
            {
                Text = caption,
                AutoSize = true,
                Anchor = fill ? AnchorStyles.Top | AnchorStyles.Left : AnchorStyles.Left,
                Margin = new Padding(3, fill ? 6 : 3, 8, 3),
            };
            if (fill) c.Dock = DockStyle.Fill;
            else if (c == title) c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            else c.Anchor = AnchorStyles.Left;
            table.Controls.Add(l, 0, row);
            table.Controls.Add(c, 1, row);
            labels[c] = l;
        }

        void SetVis(Control c, bool v)
        {
            c.Visible = v;
            labels[c].Visible = v;
        }

        void UpdateVisibility()
        {
            int k = kind.SelectedIndex;
            SetVis(date, k == 1);
            SetVis(time, k >= 1);
            SetVis(weekday, k == 3);
            SetVis(day, k == 4 || k == 5);
            SetVis(month, k == 5);
            day.Maximum = k == 5 && month.SelectedIndex >= 0 ? DateTime.DaysInMonth(2000, month.SelectedIndex + 1) : 31;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            title.Focus();
            title.SelectionStart = title.TextLength;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter)) { Ok(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void Ok()
        {
            if (title.Text.Trim().Length == 0)
            {
                MessageBox.Show(this, "Введите название задачи.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                title.Focus();
                return;
            }
            var t = task ?? TaskItem.CreateNew();
            string oldRule = task != null ? task.RuleSignature() : null;

            t.Title = title.Text.Trim();
            t.Description = desc.Text.Replace("\r\n", "\n").Replace("\r", "\n").TrimEnd();
            int k = kind.SelectedIndex;
            t.Repeat = k <= 1 ? RepeatKind.None : (RepeatKind)(k - 1);
            var tod = time.Value.TimeOfDay;
            t.Hour = tod.Hours;
            t.Minute = tod.Minutes;
            t.Deadline = k == 1 ? date.Value.Date + new TimeSpan(t.Hour, t.Minute, 0) : (DateTime?)null;
            t.Weekday = weekday.SelectedIndex + 1;
            t.Day = (int)day.Value;
            t.Month = month.SelectedIndex + 1;
            // изменили правило повтора — прошедшие повторы не считаются пропущенными
            if (t.IsRecurring && t.RuleSignature() != oldRule) t.DoneUntil = DateTime.Now;
            t.Touch();
            Result = t;
            DialogResult = DialogResult.OK;
        }
    }
}
