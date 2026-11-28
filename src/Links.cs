// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TodoTray
{
    /// Кликабельные ссылки в тексте задач.
    static class Links
    {
        static readonly Regex UrlRx = new Regex(@"\b(?:(?:https?|ftp|file)://|mailto:|www\.)[^\s<>""«»]+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex AllowedRx = new Regex(@"^(?:https?|ftp|file)://|^mailto:", RegexOptions.IgnoreCase);

        public static void Open(string url)
        {
            var u = (url ?? "").Trim();
            if (u.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) u = "http://" + u;
            if (!AllowedRx.IsMatch(u)) return;
            try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось открыть ссылку:\n" + u + "\n\n" + ex.Message, "Ссылка",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public sealed class Found
        {
            public int Index, Length;
            public string Url;
        }

        public static List<Found> Find(string text)
        {
            var res = new List<Found>();
            if (string.IsNullOrEmpty(text)) return res;
            foreach (Match m in UrlRx.Matches(text))
            {
                var url = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '\'');
                if (url.Length > 0) res.Add(new Found { Index = m.Index, Length = url.Length, Url = url });
            }
            return res;
        }

        /// Размечает ссылки в LinkLabel (по умолчанию LinkLabel делает ссылкой весь текст — сбрасываем).
        public static void Apply(LinkLabel label, Func<bool> allow)
        {
            label.Links.Clear();
            foreach (var f in Find(label.Text))
                label.Links.Add(f.Index, f.Length, f.Url);
            label.LinkBehavior = LinkBehavior.HoverUnderline;
            label.LinkClicked += (s, e) =>
            {
                if (allow == null || allow()) Open(e.Link.LinkData as string);
            };
        }

        /// RichTextBox с распознаванием ссылок, вставкой только простого текста и контекстным меню.
        public static TextArea MakeTextArea(bool readOnly, Func<bool> allow)
        {
            var rtb = new TextArea
            {
                DetectUrls = true,
                ReadOnly = readOnly,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                WordWrap = true,
                AcceptsTab = false,
                BackColor = SystemColors.Window,
                Font = SystemFonts.MessageBoxFont,
            };
            rtb.LinkClicked += (s, e) =>
            {
                if (allow == null || allow()) Open(e.LinkText);
            };

            var menu = new ContextMenuStrip();
            ToolStripItem cut = null, paste = null;
            if (!readOnly) cut = menu.Items.Add("Вырезать", null, (s, e) => rtb.Cut());
            var copy = menu.Items.Add("Копировать", null, (s, e) => rtb.Copy());
            if (!readOnly) paste = menu.Items.Add("Вставить", null, (s, e) => rtb.PastePlain());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выделить всё", null, (s, e) => rtb.SelectAll());
            menu.Opening += (s, e) =>
            {
                bool sel = rtb.SelectionLength > 0;
                copy.Enabled = sel;
                if (cut != null) cut.Enabled = sel;
                if (paste != null) paste.Enabled = Clipboard.ContainsText();
            };
            rtb.ContextMenuStrip = menu;
            return rtb;
        }
    }

    sealed class TextArea : RichTextBox
    {
        public void PastePlain()
        {
            if (ReadOnly || !Clipboard.ContainsText()) return;
            SelectedText = Clipboard.GetText().Replace("\r\n", "\n");
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert))
            {
                PastePlain();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
