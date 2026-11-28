// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("TodoTray")]
[assembly: AssemblyDescription("Список задач с напоминаниями")]
[assembly: AssemblyProduct("TodoTray")]
[assembly: AssemblyCopyright("Copyright © Andrey \"Telefaust\" Bogachev")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace TodoTray
{
    static class Program
    {
        const string MutexName = @"Local\TodoTray.SingleInstance.7f3c2a91";
        const string ShowEventName = @"Local\TodoTray.Show.7f3c2a91";

        public static readonly string AppDir = Path.GetDirectoryName(Application.ExecutablePath);

        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            var mutex = new Mutex(true, MutexName, out first);
            if (!first)
            {
                // уже запущено — показать окно существующего экземпляра
                try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                return;
            }

            using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                var settings = Settings.Load();
                AutoStart.Refresh();
                var store = new Store(settings.ResolveDataFile());
                bool hidden = args.Any(a => a.Equals("/tray", StringComparison.OrdinalIgnoreCase)
                                         || a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

                var form = new MainForm(store, settings);
                var handle = form.Handle; // окно должно существовать для BeginInvoke даже при старте в трей
                ThreadPool.RegisterWaitForSingleObject(showEvent, (s, timedOut) =>
                {
                    try { form.BeginInvoke((Action)form.ShowMain); } catch { }
                }, null, -1, false);

                if (!hidden) form.Show();
                Application.Run();
            }
            GC.KeepAlive(mutex);
        }

        static Icon ResourceIcon(string name, Size size)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return s == null ? (Icon)SystemIcons.Application.Clone() : new Icon(s, size);
        }

        public static Icon AppIcon(Size size) { return ResourceIcon("TodoTray.app.ico", size); }

        /// Иконка трея с красной точкой — есть просроченные задачи. Готовый ресурс, без отрисовки в рантайме.
        public static Icon AlertIcon(Size size) { return ResourceIcon("TodoTray.app_alert.ico", size); }
    }
}
