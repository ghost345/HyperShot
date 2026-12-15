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
            tray.Icon = appIcon;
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
                try { Process.Start("explorer.exe", "/select,\"" + p + "\""); } catch (Exception) { }
            };
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Opening += delegate { BuildMenu(); };
            BuildMenu();

            string failed = RegisterHotkeys();
            if (failed != null)
                Balloon(L.T("Hotkey is taken", "Горячая клавиша занята"), failed, ToolTipIcon.Warning);
            else
                Balloon(L.T("HyperShot is running", "HyperShot запущен"), settings.HotkeyCapture + L.T(" — capture a region\r\n", " — снимок области\r\n") + settings.HotkeyText + L.T(" — recognise text\r\n", " — распознать текст\r\n") + settings.HotkeyVideo + L.T(" — record video", " — запись видео"), ToolTipIcon.Info);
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
            if (problems.Count == 0) return null;
            string msg = string.Join(", ", problems.ToArray()) + L.T(" could not be registered.", " не удалось назначить.");
            if (settings.HotkeyCapture.ToLowerInvariant().Contains("print") || settings.HotkeyText.ToLowerInvariant().Contains("print")
                || settings.HotkeyVideo.ToLowerInvariant().Contains("print"))
                msg += L.T("\r\nTurn off in Windows: Settings → Accessibility → Keyboard → “Use the Print screen key to open screen capture”, then choose “Reload settings”.", "\r\nОтключите в Windows: Параметры → Специальные возможности → Клавиатура → «Использовать клавишу Print Screen для запуска функции создания фрагмента экрана», затем «Перечитать настройки».");
            return msg;
        }

        private void RegisterOne(int id, string text, List<string> problems)
        {
            uint mods;
            Keys key;
            if (!Settings.TryParseHotkey(text, out mods, out key))
            {
                problems.Add("«" + text + L.T("» (not recognised)", "» (не распознано)"));
                return;
            }
            if (!Native.RegisterHotKey(hotkeys.Handle, id, mods | Native.MOD_NOREPEAT, (uint)key))
                problems.Add("«" + text + "»");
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
                Balloon(L.T("Already recording", "Запись уже идёт"), L.T("Stop it with the Stop button or ", "Остановите её кнопкой «Стоп» или ") + settings.HotkeyVideo, ToolTipIcon.Info);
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
            tray.Text = L.T("HyperShot — recording (click to stop)", "HyperShot — идёт запись (клик — стоп)");
            recording.Start();
        }

        private void OnRecordingCompleted(RecordingSession s, string path, Exception error)
        {
            if (recording == s) recording = null;
            tray.Text = "HyperShot";
            if (error != null)
            {
                Balloon(L.T("Video was not recorded", "Видео не записано"), error.Message, ToolTipIcon.Error);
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
            Balloon(L.T("Video saved", "Видео сохранено"), Path.GetFileName(path) + (warn.Length > 0 ? L.T("\r\nSound not recorded: ", "\r\nЗвук не записан: ") + warn : "") + (copied ? L.T("\r\nThe file is on the clipboard: Ctrl+V pastes it into a chat or folder.", "\r\nФайл в буфере обмена: Ctrl+V вставит его в чат или папку.") : "")
                + L.T("\r\nClick to show it in its folder.", "\r\nНажмите, чтобы показать в папке."), ToolTipIcon.Info);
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
                    Balloon(L.T("Screenshot saved", "Снимок сохранён"), path, ToolTipIcon.Info);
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
            if (recording != null)
            {
                ToolStripMenuItem stop = new ToolStripMenuItem(L.T("Stop recording", "Остановить запись"), null, delegate { if (recording != null) recording.Stop(); });
                stop.ShortcutKeyDisplayString = settings.HotkeyVideo;
                stop.Font = new Font(stop.Font, FontStyle.Bold);
                m.Items.Add(stop);
                m.Items.Add(new ToolStripSeparator());
            }
            ToolStripMenuItem cap = new ToolStripMenuItem(L.T("Capture region", "Снимок области"), null, delegate { StartCapture(false); });
            cap.ShortcutKeyDisplayString = settings.HotkeyCapture;
            cap.Font = new Font(cap.Font, FontStyle.Bold);
            m.Items.Add(cap);
            ToolStripMenuItem txt = new ToolStripMenuItem(L.T("Recognise text", "Распознать текст"), null, delegate { StartCapture(true); });
            txt.ShortcutKeyDisplayString = settings.HotkeyText;
            m.Items.Add(txt);
            ToolStripMenuItem vid = new ToolStripMenuItem(L.T("Record region video", "Записать видео области"), null, delegate { ToggleVideo(); });
            vid.ShortcutKeyDisplayString = settings.HotkeyVideo;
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

            ToolStripMenuItem textWin = new ToolStripMenuItem(settings.HotkeyText + L.T(": show text over the screenshot", ": показывать текст поверх снимка"));
            textWin.Checked = settings.TextModeKeepOpen;
            textWin.Click += delegate { settings.TextModeKeepOpen = !settings.TextModeKeepOpen; settings.Save(); };
            m.Items.Add(textWin);

            ToolStripMenuItem ask = new ToolStripMenuItem(L.T("Ask where to save", "Спрашивать, куда сохранять"));
            ask.Checked = settings.AskWhereToSave;
            ask.Click += delegate { settings.AskWhereToSave = !settings.AskWhereToSave; settings.Save(); };
            m.Items.Add(ask);

            m.Items.Add(L.T("Open screenshots folder", "Открыть папку со снимками"), null, delegate
            {
                try
                {
                    Directory.CreateDirectory(settings.EffectiveSaveFolder);
                    Process.Start("explorer.exe", "\"" + settings.EffectiveSaveFolder + "\"");
                }
                catch (Exception) { }
            });
            m.Items.Add(L.T("Open videos folder", "Открыть папку с видео"), null, delegate
            {
                try
                {
                    Directory.CreateDirectory(settings.EffectiveVideoFolder);
                    Process.Start("explorer.exe", "\"" + settings.EffectiveVideoFolder + "\"");
                }
                catch (Exception) { }
            });
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem auto = new ToolStripMenuItem(L.T("Start with Windows", "Запускать вместе с Windows"));
            auto.Checked = IsAutostart();
            auto.Click += delegate { SetAutostart(!IsAutostart()); };
            m.Items.Add(auto);
            m.Items.Add(L.T("Settings…", "Настройки…"), null, delegate { ShowSettings(); });
            m.Items.Add(L.T("Reload settings", "Перечитать настройки"), null, delegate
            {
                settings = Settings.Load();
                string failed = RegisterHotkeys();
                if (failed != null) Balloon(L.T("Hotkey is taken", "Горячая клавиша занята"), failed, ToolTipIcon.Warning);
                else Balloon(L.T("Settings applied", "Настройки применены"), settings.HotkeyCapture + " / " + settings.HotkeyText + " / " + settings.HotkeyVideo, ToolTipIcon.Info);
            });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L.T("Exit", "Выход"), null, delegate { ExitThread(); });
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
            using (settingsForm = new SettingsForm(settings, wasAuto))
            {
                bool ok = settingsForm.ShowDialog() == DialogResult.OK;
                if (ok && settingsForm.Autostart != wasAuto) SetAutostart(settingsForm.Autostart);
                string failed = RegisterHotkeys();
                if (failed != null) Balloon(L.T("Hotkey is taken", "Горячая клавиша занята"), failed, ToolTipIcon.Warning);
                else if (ok) Balloon(L.T("Settings saved", "Настройки сохранены"), settings.HotkeyCapture + " / " + settings.HotkeyText
                    + (settings.HotkeyVideo.Length > 0 ? " / " + settings.HotkeyVideo : ""), ToolTipIcon.Info);
            }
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
            tray.Visible = false;
            tray.Dispose();
            settings.Save();
            base.ExitThreadCore();
        }
    }
}
