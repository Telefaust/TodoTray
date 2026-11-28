// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace TodoTray
{
    sealed class SettingsForm : Form
    {
        readonly TextBox path = new TextBox();
        readonly CheckBox auto = new CheckBox();

        public string DataFile { get { return path.Text.Trim(); } }
        public bool AutoStartEnabled { get { return auto.Checked; } }

        public SettingsForm(string dataFile, bool autoStart)
        {
            Text = "Настройки";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Program.AppIcon(SystemInformation.IconSize);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            int u = Font.Height;

            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(u / 2), Location = Point.Empty };
            var l1 = new Label { Text = "Файл данных:", AutoSize = true, Margin = new Padding(3, 3, 3, 0) };
            t.Controls.Add(l1, 0, 0);
            t.SetColumnSpan(l1, 2);

            path.Width = u * 26;
            path.Text = dataFile;
            path.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            t.Controls.Add(path, 0, 1);
            var bBrowse = new Button { Text = "Обзор…", AutoSize = true };
            bBrowse.Click += (s, e) => Browse();
            t.Controls.Add(bBrowse, 1, 1);

            var hint = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(u * 32, 0),
                ForeColor = SystemColors.GrayText,
                Text = "Пусто — todo.json в папке программы:\r\n" + Settings.DefaultDataFile +
                       "\r\nМожно использовать переменные окружения, например\r\n%USERPROFILE%\\Nextcloud\\todo.json",
                Margin = new Padding(3, 0, 3, u / 2),
            };
            t.Controls.Add(hint, 0, 2);
            t.SetColumnSpan(hint, 2);

            auto.Text = "Запускать при входе в Windows (свёрнутым в трей)";
            auto.AutoSize = true;
            auto.Checked = autoStart;
            auto.Margin = new Padding(3, 3, 3, u / 2);
            t.Controls.Add(auto, 0, 3);
            t.SetColumnSpan(auto, 2);

            var flow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
            var bCancel = new Button { Text = "Отмена", AutoSize = true, DialogResult = DialogResult.Cancel };
            var bOk = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK };
            flow.Controls.Add(bCancel);
            flow.Controls.Add(bOk);
            t.Controls.Add(flow, 0, 4);
            t.SetColumnSpan(flow, 2);

            AcceptButton = bOk;
            CancelButton = bCancel;
            Controls.Add(t);
        }

        void Browse()
        {
            string cur;
            try { cur = Settings.Resolve(path.Text); } catch { cur = Settings.DefaultDataFile; }
            using (var dlg = new SaveFileDialog
            {
                Title = "Файл данных",
                Filter = "JSON (*.json)|*.json|Все файлы (*.*)|*.*",
                OverwritePrompt = false,
                CheckFileExists = false,
                FileName = Path.GetFileName(cur),
                InitialDirectory = Directory.Exists(Path.GetDirectoryName(cur)) ? Path.GetDirectoryName(cur) : Program.AppDir,
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) path.Text = dlg.FileName;
            }
        }
    }
}
