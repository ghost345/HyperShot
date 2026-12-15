using System;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("HyperShot")]
[assembly: System.Reflection.AssemblyProduct("HyperShot")]
[assembly: System.Reflection.AssemblyDescription("Screenshots with offline text recognition")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace HyperShot
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try { Settings.Load(); } catch (Exception) { } // interface language for the messages below
            bool created;
            using (Mutex mutex = new Mutex(true, "HyperShot_SingleInstance_5B1E7C", out created))
            {
                if (!created)
                {
                    MessageBox.Show(L.T("HyperShot is already running — its icon is in the tray.", "HyperShot уже запущен — его значок в трее."), "HyperShot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Native.EnableDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(e.Exception.ToString(), L.T("HyperShot — error", "HyperShot — ошибка"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                Application.Run(new TrayApp());
                GC.KeepAlive(mutex);
            }
        }
    }
}
