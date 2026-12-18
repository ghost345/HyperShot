using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HyperShot
{
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action<int> HotkeyPressed;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && HotkeyPressed != null)
                HotkeyPressed(m.WParam.ToInt32());
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            DestroyHandle();
        }
    }

    internal sealed class TrayApp : ApplicationContext, IOverlayHost
    {
        private const int HotkeyCaptureId = 1;
        private const int HotkeyTextId = 2;
        private const int HotkeyVideoId = 3;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        private Settings settings;
        private readonly NotifyIcon tray;
        private readonly HotkeyWindow hotkeys;
        private readonly Icon appIcon;
        private CaptureOverlay overlay;
        private RecordingSession recording;
        private string balloonClickPath;   // file to show in Explorer when the balloon is clicked

        public Icon AppIcon { get { return appIcon; } }

        public TrayApp()
        {
            settings = Settings.Load();
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { appIcon = SystemIcons.Application; }

            hotkeys = new HotkeyWindow();
            hotkeys.HotkeyPressed += OnHotkey;

            tray = new NotifyIcon();
            tray.Icon = TrayIcon(false);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            tray.Text = "HyperShot";
            tray.Visible = true;
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                if (recording != null) recording.Stop();
                else StartCapture(false);
            };
            tray.BalloonTipClicked += delegate
            {
                string p = balloonClickPath;
                if (p == null) return;
                try
                {
                    if (p.StartsWith("ms-settings:")) Process.Start(p);
                    else Process.Start("explorer.exe", "/select,\"" + p + "\"");
                }
                catch (Exception) { }
            };
            // settings.ini edited by hand (link in the settings window) is picked up within two seconds
            settingsStamp = SettingsStamp();
            settingsWatch.Interval = 2000;
            settingsWatch.Tick += delegate { CheckSettingsFile(); };
            settingsWatch.Start();
            tray.ContextMenuStrip = ThemedMenu.Create();
            tray.ContextMenuStrip.Opening += delegate { BuildMenu(); };
            BuildMenu();

            if (!ReportHotkeys(RegisterHotkeys()) && !WarnSnippingTool())
                Balloon(L.T("HyperShot is running", "HyperShot запущен"), KeyName(settings.HotkeyCapture) + L.T(" — screenshot · ", " — снимок · ") + KeyName(settings.HotkeyText) + L.T(" — text", " — текст")
                    + (settings.HotkeyVideo.Length > 0 ? " · " + KeyName(settings.HotkeyVideo) + L.T(" — video", " — видео") : ""), ToolTipIcon.Info);
        }

        /// <summary>Hotkey as shown to the user: PrintScreen is written PrtScr.</summary>
        public static string KeyName(string hotkey)
        {
            return (hotkey ?? "").Replace("PrintScreen", "PrtScr");
        }

        // ------------------------------------------------------------------ tray icon and theme

        private bool trayRecording;

        /// <summary>Monochrome glyph matching the taskbar theme; with a red dot while recording.</summary>
        private static Icon TrayIcon(bool rec)
        {
            string name = "HyperShot.tray-" + (Theme.TaskbarLight ? "light" : "dark") + (rec ? "-rec" : "") + ".ico";
            try
            {
                using (Stream st = typeof(TrayApp).Assembly.GetManifestResourceStream(name))
                    if (st != null) return new Icon(st, SystemInformation.SmallIconSize);
            }
            catch (Exception) { }
            return SystemIcons.Application;
        }

        private void SetTrayRecording(bool rec)
        {
            trayRecording = rec;
            Icon old = tray.Icon;
            tray.Icon = TrayIcon(rec);
            if (old != null && old != SystemIcons.Application) old.Dispose();
            tray.Text = rec ? L.T("HyperShot — recording (click to stop)", "HyperShot — идёт запись (нажмите, чтобы остановить)") : "HyperShot";
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // WM_SETTINGCHANGE "ImmersiveColorSet": light/dark mode of Windows or of the taskbar changed
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
            Theme.Apply(settings.Theme);
            SetTrayRecording(trayRecording);
        }

        /// <summary>Shows the «key is taken» notification; returns true if there was a problem.</summary>
        private bool ReportHotkeys(string failed)
        {
            if (failed == null) return false;
            Balloon(failed + L.T(" is used by another app", " занята другой программой"),
                L.T("Choose another key in Settings → General.", "Выберите другую клавишу: Настройки → Основные.") + hotkeyHint, ToolTipIcon.Warning);
            return true;
        }

        private string hotkeyHint = "";

        /// <summary>
        /// Windows 11 gives the bare PrtScr key to the Snipping Tool ("Use the Print screen key to open screen capture",
        /// on by default). Registering the key can still succeed, so nothing fails, but the key never reaches HyperShot.
        /// Shows a notice that opens the right Windows settings page; returns true if it was shown.
        /// </summary>
        private bool WarnSnippingTool()
        {
            bool bare = false;
            foreach (string h in new string[] { settings.HotkeyCapture, settings.HotkeyText, settings.HotkeyVideo })
                bare |= string.Equals((h ?? "").Trim(), "PrintScreen", StringComparison.OrdinalIgnoreCase);
            if (!bare || !SnippingToolOwnsPrintScreen()) return false;
            Balloon(L.T("PrtScr opens the Snipping Tool", "PrtScr открывает «Ножницы»"),
                L.T("Windows takes the key. Click here and turn off “Use the Print screen key to open screen capture”.",
                    "Windows забирает клавишу. Нажмите здесь и выключите «Использовать клавишу Print Screen для запуска функции создания фрагментов экрана»."),
                ToolTipIcon.Warning);
            balloonClickPath = "ms-settings:easeofaccess-keyboard";
            return true;
        }

        internal static bool SnippingToolOwnsPrintScreen()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard", false))
                {
                    object v = k == null ? null : k.GetValue("PrintScreenKeyForSnippingEnabled");
                    if (v is int) return (int)v != 0;
                }
                // not set: on by default in Windows 11 (build 22000 and later), off in Windows 10
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    int build;
                    return k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out build) && build >= 22000;
                }
            }
            catch (Exception) { return false; }
        }

        // ------------------------------------------------------------------ hotkeys

        private string RegisterHotkeys()
        {
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyCaptureId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyTextId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyVideoId);
            List<string> problems = new List<string>();
            RegisterOne(HotkeyCaptureId, settings.HotkeyCapture, problems);
            RegisterOne(HotkeyTextId, settings.HotkeyText, problems);
            if (!string.IsNullOrEmpty(settings.HotkeyVideo)) RegisterOne(HotkeyVideoId, settings.HotkeyVideo, problems);
            hotkeyHint = "";
            if (problems.Count == 0) return null;
            string msg = string.Join(", ", problems.ToArray());
            if (msg.Contains("PrtScr"))
                hotkeyHint = L.T("\r\nOr turn off in Windows: Accessibility → Keyboard → “Use the Print screen key to open screen capture”.", "\r\nИли отключите в Windows: Специальные возможности → Клавиатура → «Использовать клавишу Print Screen…».");
            return msg;
        }

        private void RegisterOne(int id, string text, List<string> problems)
        {
            uint mods;
            Keys key;
            if (!Settings.TryParseHotkey(text, out mods, out key))
            {
                problems.Add(KeyName(text) + L.T(" (not recognised)", " (не распознано)"));
                return;
            }
            if (!Native.RegisterHotKey(hotkeys.Handle, id, mods | Native.MOD_NOREPEAT, (uint)key))
                problems.Add(KeyName(text));
        }

        private void OnHotkey(int id)
        {
            if (id == HotkeyCaptureId) StartCapture(false);
            else if (id == HotkeyTextId) StartCapture(true);
            else if (id == HotkeyVideoId) ToggleVideo();
        }

        // ------------------------------------------------------------------ video

        /// <summary>Video hotkey: select a region, or stop the running recording.</summary>
        public void ToggleVideo()
        {
            if (recording != null) { recording.Stop(); return; }
            StartCapture(false, true);
        }

        public void StartRecording(Rectangle screenRect)
        {
            if (recording != null)
            {
                Balloon(L.T("Already recording", "Запись уже идёт"), L.T("Stop it with the Stop button or ", "Остановите её кнопкой «Стоп» или ") + KeyName(settings.HotkeyVideo), ToolTipIcon.Info);
                return;
            }
            // the H.264 encoder needs a sensible minimum size
            Rectangle r = screenRect;
            if (r.Width < 64) r.Inflate((64 - r.Width + 1) / 2, 0);
            if (r.Height < 64) r.Inflate(0, (64 - r.Height + 1) / 2);
            r.Intersect(SystemInformation.VirtualScreen);

            string folder = settings.EffectiveVideoFolder;
            string name;
            try { name = string.Format(settings.VideoFileNamePattern, DateTime.Now); }
            catch (FormatException) { name = "Video_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"); }
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            string path;
            try
            {
                Directory.CreateDirectory(folder);
                path = UniquePath(Path.Combine(folder, name + ".mp4"));
            }
            catch (Exception ex)
            {
                Balloon(L.T("Could not start recording", "Не удалось начать запись"), ex.Message, ToolTipIcon.Error);
                return;
            }

            recording = new RecordingSession(r, path, settings);
            recording.Completed += OnRecordingCompleted;
            RecordingBar.VideoHotkey = settings.HotkeyVideo;
            SetTrayRecording(true);
            recording.Start();
        }

        private void OnRecordingCompleted(RecordingSession s, string path, Exception error)
        {
            if (recording == s) recording = null;
            SetTrayRecording(false);
            if (error != null)
            {
                Balloon(L.T("Couldn’t save the video", "Не удалось сохранить видео"), error.Message.TrimEnd('.') + L.T(". Nothing was deleted.", ". Ничего не удалено."), ToolTipIcon.Error);
                return;
            }
            if (path == null) return; // cancelled
            bool copied = false;
            try
            {
                System.Collections.Specialized.StringCollection files = new System.Collections.Specialized.StringCollection();
                files.Add(path);
                Clipboard.SetFileDropList(files);
                copied = true;
            }
            catch (Exception) { }
            string warn = s.Warnings;
            TimeSpan d = s.Duration;
            string len = string.Format("{0:00}:{1:00}:{2:00}", (int)d.TotalHours, d.Minutes, d.Seconds);
            Balloon(L.T("Video saved · ", "Видео сохранено · ") + len,
                (copied ? L.T("The file is on the clipboard — paste it into a chat. ", "Файл в буфере обмена — вставьте его в чат. ") : Path.GetFileName(path) + ". ")
                + L.T("Click to open the folder.", "Нажмите, чтобы открыть папку.")
                + (warn.Length > 0 ? L.T("\r\nSound not recorded: ", "\r\nЗвук не записан: ") + warn : ""), ToolTipIcon.Info);
            balloonClickPath = path;
        }

        // ------------------------------------------------------------------ capture

        public void StartCapture(bool textMode)
        {
            StartCapture(textMode, false);
        }

        public void StartCapture(bool textMode, bool video)
        {
            if (overlay != null && !overlay.IsDisposed)
            {
                overlay.Activate();
                return;
            }
            Rectangle vs = SystemInformation.VirtualScreen;
            Bitmap shot;
            try
            {
                shot = CaptureScreen(vs);
            }
            catch (Exception ex)
            {
                Balloon(L.T("Could not take a screenshot", "Не удалось сделать снимок"), ex.Message, ToolTipIcon.Error);
                return;
            }
            overlay = new CaptureOverlay(this, settings, shot, vs, textMode);
            overlay.VideoMode = video;
            overlay.FormClosed += delegate
            {
                overlay = null;
                settings.Save(); // remembers colour / width
            };
            overlay.Show();
        }

        private static Bitmap CaptureScreen(Rectangle vs)
        {
            using (Bitmap raw = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(raw))
                    g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
                // PArgb with opaque alpha is the fastest format for repeated DrawImage on the overlay.
                Bitmap p = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(p))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(raw, 0, 0);
                }
                return p;
            }
        }

        // ------------------------------------------------------------------ IOverlayHost

        public void CopyImage(Bitmap bmp)
        {
            try
            {
                DataObject d = new DataObject();
                d.SetImage(bmp);
                MemoryStream png = new MemoryStream();
                bmp.Save(png, ImageFormat.Png);
                d.SetData("PNG", false, png);
                Clipboard.SetDataObject(d, true, 10, 100);
            }
            catch (Exception ex)
            {
                Balloon(L.T("Could not copy", "Не удалось скопировать"), ex.Message, ToolTipIcon.Error);
            }
        }

        public bool SaveImage(Bitmap bmp)
        {
            string folder = settings.EffectiveSaveFolder;
            string name;
            try { name = string.Format(settings.FileNamePattern, DateTime.Now); }
            catch (FormatException) { name = "Screenshot_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"); }
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');

            if (!settings.AskWhereToSave)
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    string path = UniquePath(Path.Combine(folder, name + ".png"));
                    bmp.Save(path, ImageFormat.Png);
                    Balloon(L.T("Screenshot saved", "Снимок сохранён"), Path.GetFileName(path) + L.T(". Click to open the folder.", ". Нажмите, чтобы открыть папку."), ToolTipIcon.Info);
                    balloonClickPath = path;
                    return true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "HyperShot", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
            }

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = L.T("Save screenshot", "Сохранить снимок");
                dlg.Filter = "PNG (*.png)|*.png|JPEG (*.jpg)|*.jpg|BMP (*.bmp)|*.bmp";
                dlg.FileName = name + ".png";
                try { Directory.CreateDirectory(folder); } catch (Exception) { }
                dlg.InitialDirectory = folder;
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                using (Form owner = TopmostOwner())
                {
                    if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                }
                try
                {
                    string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                    if (ext == ".jpg" || ext == ".jpeg") SaveJpeg(bmp, dlg.FileName);
                    else if (ext == ".bmp") bmp.Save(dlg.FileName, ImageFormat.Bmp);
                    else bmp.Save(dlg.FileName, ImageFormat.Png);
                    string dir = Path.GetDirectoryName(dlg.FileName);
                    if (!string.Equals(dir, settings.SaveFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        settings.SaveFolder = dir;
                        settings.Save();
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "HyperShot", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
            }
        }

        private static Form TopmostOwner()
        {
            Form f = new Form();
            f.FormBorderStyle = FormBorderStyle.None;
            f.ShowInTaskbar = false;
            f.TopMost = true;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = Cursor.Position;
            f.Size = new Size(1, 1);
            f.Opacity = 0;
            f.Show();
            f.Activate();
            return f;
        }

        private static void SaveJpeg(Bitmap bmp, string path)
        {
            ImageCodecInfo codec = null;
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (c.FormatID == ImageFormat.Jpeg.Guid) codec = c;
            using (EncoderParameters ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                bmp.Save(path, codec, ep);
            }
        }

        private static string UniquePath(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), n = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(dir, n + " (" + i + ")" + ext);
                if (!File.Exists(p)) return p;
            }
        }

        public void SearchImage(Bitmap bmp, SearchEngine engine)
        {
            try { ImageSearch.Search(bmp, engine); }
            catch (Exception ex) { Balloon(L.T("Could not open the search", "Не удалось открыть поиск"), ex.Message, ToolTipIcon.Error); }
        }

        public void Notify(string title, string text)
        {
            Balloon(title, text, ToolTipIcon.None);
        }

        public static bool SetClipboardText(string text)
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), true, 5, 50);
                    return true;
                }
                catch (ExternalException) { System.Threading.Thread.Sleep(50); }
            }
            return false;
        }

        // ------------------------------------------------------------------ tray menu

        private void BuildMenu()
        {
            ContextMenuStrip m = tray.ContextMenuStrip;
            m.Items.Clear();
            m.MinimumSize = new Size(ScalePx(340), 0);
            if (recording != null)
            {
                ToolStripMenuItem stop = new ToolStripMenuItem(L.T("Stop recording", "Остановить запись"), ThemedMenu.RecDot(), delegate { if (recording != null) recording.Stop(); });
                stop.ShortcutKeyDisplayString = KeyName(settings.HotkeyVideo);
                stop.Font = new Font(m.Font, FontStyle.Bold);
                m.Items.Add(stop);
                m.Items.Add(new ToolStripSeparator());
            }
            ToolStripMenuItem cap = new ToolStripMenuItem(L.T("Capture region", "Снимок области"), null, delegate { StartCapture(false); });
            cap.ShortcutKeyDisplayString = KeyName(settings.HotkeyCapture);
            m.Items.Add(cap);
            ToolStripMenuItem txt = new ToolStripMenuItem(L.T("Recognise text", "Распознать текст"), null, delegate { StartCapture(true); });
            txt.ShortcutKeyDisplayString = KeyName(settings.HotkeyText);
            m.Items.Add(txt);
            ToolStripMenuItem vid = new ToolStripMenuItem(L.T("Record region video", "Видео области"), null, delegate { ToggleVideo(); });
            vid.ShortcutKeyDisplayString = KeyName(settings.HotkeyVideo);
            vid.Enabled = recording == null;
            m.Items.Add(vid);
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem langMenu = new ToolStripMenuItem(L.T("Recognition language", "Язык распознавания"));
            AddLang(langMenu, "auto", OcrService.AutoLabel());
            List<OcrLanguageInfo> langs = OcrService.AvailableLanguages();
            foreach (OcrLanguageInfo l in langs) AddLang(langMenu, l.Tag, l.Name);
            langMenu.DropDownItems.Add(new ToolStripSeparator());
            langMenu.DropDownItems.Add(L.T("How to add a language…", "Как добавить язык…"), null, delegate { ShowLanguageHelp(); });
            m.Items.Add(langMenu);

            ToolStripMenuItem engMenu = new ToolStripMenuItem(L.T("Recognition engine", "Движок распознавания"));
            string paddle = OcrService.PaddleStatus;
            AddEngine(engMenu, "auto", L.T("PaddleOCR + Windows (recommended)", "PaddleOCR + Windows (рекомендуется)"), paddle == null);
            AddEngine(engMenu, "paddle", L.T("PaddleOCR only", "Только PaddleOCR"), paddle == null);
            AddEngine(engMenu, "windows", L.T("Windows OCR only", "Только Windows OCR"), true);
            if (paddle != null)
            {
                engMenu.DropDownItems.Add(new ToolStripSeparator());
                ToolStripMenuItem info = new ToolStripMenuItem("PaddleOCR: " + paddle);
                info.Enabled = false;
                engMenu.DropDownItems.Add(info);
            }
            m.Items.Add(engMenu);

            ToolStripMenuItem textWin = new ToolStripMenuItem(KeyName(settings.HotkeyText) + L.T(": show text over the screenshot", ": текст поверх снимка"));
            textWin.Checked = settings.TextModeKeepOpen;
            textWin.Click += delegate { settings.TextModeKeepOpen = !settings.TextModeKeepOpen; settings.Save(); };
            m.Items.Add(textWin);

            ToolStripMenuItem ask = new ToolStripMenuItem(L.T("Ask where to save", "Спрашивать, куда сохранять"));
            ask.Checked = settings.AskWhereToSave;
            ask.Click += delegate { settings.AskWhereToSave = !settings.AskWhereToSave; settings.Save(); };
            m.Items.Add(ask);
            m.Items.Add(new ToolStripSeparator());

            m.Items.Add(L.T("Open screenshots folder", "Открыть папку снимков"), null, delegate { OpenFolder(settings.EffectiveSaveFolder); });
            m.Items.Add(L.T("Open videos folder", "Открыть папку видео"), null, delegate { OpenFolder(settings.EffectiveVideoFolder); });
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem auto = new ToolStripMenuItem(L.T("Start with Windows", "Запускать с Windows"));
            auto.Checked = IsAutostart();
            auto.Click += delegate { SetAutostart(!IsAutostart()); };
            m.Items.Add(auto);
            m.Items.Add(L.T("Settings…", "Настройки…"), null, delegate { ShowSettings(); });
            m.Items.Add(L.T("How to use…", "Как пользоваться…"), null, delegate
            {
                try { Help.Show(settings); }
                catch (Exception ex) { Balloon(L.T("Could not open the help", "Не удалось открыть справку"), ex.Message, ToolTipIcon.Warning); }
            });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("Exit", "Выход"), null, delegate { ExitThread(); });
        }

        private readonly Timer settingsWatch = new Timer();
        private DateTime settingsStamp;

        private static DateTime SettingsStamp()
        {
            try { return File.Exists(Settings.FilePath) ? File.GetLastWriteTimeUtc(Settings.FilePath) : DateTime.MinValue; }
            catch (Exception) { return DateTime.MinValue; }
        }

        private void CheckSettingsFile()
        {
            DateTime now = SettingsStamp();
            if (now == settingsStamp) return;
            if (overlay != null || (settingsForm != null && !settingsForm.IsDisposed)) return; // later, when nothing uses them
            settingsStamp = now;
            Settings fresh = Settings.Load();
            bool keys = fresh.HotkeyCapture != settings.HotkeyCapture || fresh.HotkeyText != settings.HotkeyText || fresh.HotkeyVideo != settings.HotkeyVideo;
            settings = fresh;
            SetTrayRecording(trayRecording);
            if (keys) ReportHotkeys(RegisterHotkeys());
        }

        private static void OpenFolder(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception) { }
        }

        private static int ScalePx(int v)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                return (int)Math.Round(v * g.DpiX / 96f);
        }

        private SettingsForm settingsForm;

        public void ShowSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed) { settingsForm.Activate(); return; }
            // global hotkeys are released while the window is open, so that they can be typed into it
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyCaptureId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyTextId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyVideoId);
            bool wasAuto = IsAutostart();
            bool ok = false;
            int page = 0;
            Point at = Point.Empty;
            while (true)
            {
                // a language or theme change closes the window with Reopen: open it again, redrawn, at the same place
                using (settingsForm = new SettingsForm(settings, wasAuto, page, at))
                {
                    ok |= settingsForm.ShowDialog() == DialogResult.OK;
                    if (settingsForm.DialogResult == DialogResult.OK && settingsForm.Autostart != wasAuto)
                    {
                        SetAutostart(settingsForm.Autostart);
                        wasAuto = settingsForm.Autostart;
                    }
                    if (!settingsForm.Reopen) break;
                    page = settingsForm.Page;
                    at = settingsForm.Location;
                }
            }
            if (ok) SetTrayRecording(trayRecording); // theme may have changed
            if (!ReportHotkeys(RegisterHotkeys()) && !WarnSnippingTool() && ok)
                Balloon(L.T("Settings saved", "Настройки сохранены"), KeyName(settings.HotkeyCapture) + " / " + KeyName(settings.HotkeyText)
                    + (settings.HotkeyVideo.Length > 0 ? " / " + KeyName(settings.HotkeyVideo) : ""), ToolTipIcon.Info);
            settingsForm = null;
        }

        private void AddEngine(ToolStripMenuItem parent, string mode, string name, bool enabled)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(name);
            it.Checked = string.Equals(settings.OcrEngines, mode, StringComparison.OrdinalIgnoreCase);
            it.Enabled = enabled;
            it.Click += delegate { settings.OcrEngines = mode; settings.Save(); };
            parent.DropDownItems.Add(it);
        }

        private void AddLang(ToolStripMenuItem parent, string tag, string name)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(name);
            it.Checked = string.Equals(settings.OcrLanguage, tag, StringComparison.OrdinalIgnoreCase);
            it.Click += delegate { settings.OcrLanguage = tag; settings.Save(); };
            parent.DropDownItems.Add(it);
        }

        private static void ShowLanguageHelp()
        {
            MessageBox.Show(
                L.T("HyperShot uses the offline recognition engine built into Windows.\r\n\r\n", "HyperShot использует встроенный в Windows офлайн-движок распознавания.\r\n\r\n") +
                L.T("To add a language: Settings → Time & language → Language & region → the language → “…” → Language options → ", "Язык добавляется так: Параметры → Время и язык → Язык и регион → нужный язык → «…» → Языковые параметры → ") +
                L.T("“Optical character recognition” (usually installed with the language).\r\n\r\n", "«Оптическое распознавание символов» (обычно ставится вместе с языком).\r\n\r\n") +
                L.T("Or in PowerShell as administrator:\r\n", "Или в PowerShell от имени администратора:\r\n") +
                "Add-WindowsCapability -Online -Name \"Language.OCR~~~ru-RU~0.0.1.0\"\r\n" +
                "Add-WindowsCapability -Online -Name \"Language.OCR~~~en-US~0.0.1.0\"\r\n\r\n" +
                L.T("Available ones: Get-WindowsCapability -Online | ? Name -like 'Language.OCR*'\r\n\r\n", "Список доступных: Get-WindowsCapability -Online | ? Name -like 'Language.OCR*'\r\n\r\n") +
                L.T("Restart HyperShot after installing.", "После установки перезапустите HyperShot."),
                L.T("HyperShot — recognition languages", "HyperShot — языки распознавания"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static bool IsAutostart()
        {
            if (Package.IsPackaged) return Package.StartupEnabled();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    object v = k == null ? null : k.GetValue("HyperShot");
                    return v != null && v.ToString().IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch (Exception) { return false; }
        }

        private static void SetAutostart(bool on)
        {
            try
            {
                if (Package.IsPackaged)
                {
                    if (!Package.SetStartup(on))
                        MessageBox.Show(L.T("Windows has autostart for HyperShot turned off. Turn it on in Task Manager → Startup apps.",
                            "В Windows автозапуск HyperShot выключен. Включите его в Диспетчере задач → Автозагрузка."),
                            "HyperShot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("HyperShot", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("HyperShot", false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "HyperShot", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Balloon(string title, string text, ToolTipIcon icon)
        {
            balloonClickPath = null;
            tray.BalloonTipTitle = title;
            tray.BalloonTipText = string.IsNullOrEmpty(text) ? " " : text;
            tray.BalloonTipIcon = icon;
            tray.ShowBalloonTip(4000);
        }

        protected override void ExitThreadCore()
        {
            settingsWatch.Stop();
            if (recording != null)
            {
                RecordingSession r = recording;
                recording = null;
                try { r.StopAndWait(); } catch (Exception) { } // closes the MP4 properly
            }
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyCaptureId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyTextId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyVideoId);
            hotkeys.Dispose();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            tray.Visible = false;
            tray.Dispose();
            settings.Save();
            base.ExitThreadCore();
        }
    }
}
