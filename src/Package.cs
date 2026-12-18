using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Storage;

namespace HyperShot
{
    /// <summary>
    /// Differences when HyperShot runs from the MSIX package (Microsoft Store) instead of the installer:
    /// files live in the package's own folders, and autostart is the package's StartupTask instead of the Run key.
    /// </summary>
    internal static class Package
    {
        /// <summary>Id of the windows.startupTask extension in installer\msix\AppxManifest.xml.</summary>
        public const string StartupTaskId = "HyperShotStartup";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);

        private static int packaged = -1;

        /// <summary>true when the process has package identity (installed from the MSIX package).</summary>
        public static bool IsPackaged
        {
            get
            {
                if (packaged < 0)
                {
                    packaged = 0;
                    try
                    {
                        int len = 0;
                        // APPMODEL_ERROR_NO_PACKAGE (15700) for an ordinary exe; ERROR_INSUFFICIENT_BUFFER (122) when packaged
                        if (GetCurrentPackageFullName(ref len, null) == 122) packaged = 1;
                    }
                    catch (Exception) { }
                }
                return packaged == 1;
            }
        }

        /// <summary>
        /// Folder for settings.ini. Packaged apps get their writes to %APPDATA% redirected into a hidden per-package
        /// copy that Notepad cannot see, so the package keeps its settings in its LocalState folder instead.
        /// </summary>
        public static string DataDir()
        {
            string classic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HyperShot");
            if (!IsPackaged) return classic;
            try
            {
                string dir = ApplicationData.Current.LocalFolder.Path;
                // first start of the Store version: take over the settings of an installer version, if there is one
                string src = Path.Combine(classic, "settings.ini"), dst = Path.Combine(dir, "settings.ini");
                if (!File.Exists(dst) && File.Exists(src)) File.Copy(src, dst);
                return dir;
            }
            catch (Exception) { return classic; }
        }

        /// <summary>Folder for temporary files that the browser opens (help page, image search upload page).</summary>
        public static string TempDir()
        {
            if (IsPackaged)
            {
                try { return ApplicationData.Current.TemporaryFolder.Path; }
                catch (Exception) { }
            }
            return Path.GetTempPath();
        }

        // ------------------------------------------------------------------ autostart (packaged only)

        private static StartupTask GetTask()
        {
            return Wait(StartupTask.GetAsync(StartupTaskId));
        }

        public static bool StartupEnabled()
        {
            try
            {
                StartupTaskState s = GetTask().State;
                return s == StartupTaskState.Enabled || s == StartupTaskState.EnabledByPolicy;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Turns autostart on or off; returns false if Windows refused (the user turned it off in Task Manager).</summary>
        public static bool SetStartup(bool on)
        {
            StartupTask t = GetTask();
            if (!on)
            {
                t.Disable();
                return true;
            }
            StartupTaskState s = Wait(t.RequestEnableAsync());
            return s == StartupTaskState.Enabled || s == StartupTaskState.EnabledByPolicy;
        }

        /// <summary>Blocks until a WinRT operation finishes (its completion runs on a worker thread, not the UI one).</summary>
        private static T Wait<T>(IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            op.Completed = new AsyncOperationCompletedHandler<T>(delegate(IAsyncOperation<T> o, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                    else tcs.TrySetResult(o.GetResults());
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });
            try { return tcs.Task.Result; }
            catch (AggregateException ex) { throw ex.InnerException; }
        }
    }
}
