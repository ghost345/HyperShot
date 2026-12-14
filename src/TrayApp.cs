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
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        private Settings settings;
        private readonly NotifyIcon tray;
        private readonly HotkeyWindow hotkeys;
        private readonly Icon appIcon;
        private CaptureOverlay overlay;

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
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) StartCapture(false); };
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Opening += delegate { BuildMenu(); };
            BuildMenu();

            string failed = RegisterHotkeys();
            if (failed != null)
                Balloon("Горячая клавиша занята", failed, ToolTipIcon.Warning);
            else
                Balloon("HyperShot запущен", settings.HotkeyCapture + " — снимок области\r\n" + settings.HotkeyText + " — распознать текст", ToolTipIcon.Info);
        }

        // ------------------------------------------------------------------ hotkeys

        private string RegisterHotkeys()
        {
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyCaptureId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyTextId);
            List<string> problems = new List<string>();
            RegisterOne(HotkeyCaptureId, settings.HotkeyCapture, problems);
            RegisterOne(HotkeyTextId, settings.HotkeyText, problems);
            if (problems.Count == 0) return null;
            string msg = string.Join(", ", problems.ToArray()) + " не удалось назначить.";
            if (settings.HotkeyCapture.ToLowerInvariant().Contains("print") || settings.HotkeyText.ToLowerInvariant().Contains("print"))
                msg += "\r\nОтключите в Windows: Параметры → Специальные возможности → Клавиатура → «Использовать клавишу Print Screen для запуска функции создания фрагмента экрана», затем «Перечитать настройки».";
            return msg;
        }

        private void RegisterOne(int id, string text, List<string> problems)
        {
            uint mods;
            Keys key;
            if (!Settings.TryParseHotkey(text, out mods, out key))
            {
                problems.Add("«" + text + "» (не распознано)");
                return;
            }
            if (!Native.RegisterHotKey(hotkeys.Handle, id, mods | Native.MOD_NOREPEAT, (uint)key))
                problems.Add("«" + text + "»");
        }

        private void OnHotkey(int id)
        {
            if (id == HotkeyCaptureId) StartCapture(false);
            else if (id == HotkeyTextId) StartCapture(true);
        }

        // ------------------------------------------------------------------ capture

        public void StartCapture(bool textMode)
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
                Balloon("Не удалось сделать снимок", ex.Message, ToolTipIcon.Error);
                return;
            }
            overlay = new CaptureOverlay(this, settings, shot, vs, textMode);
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
                Balloon("Не удалось скопировать", ex.Message, ToolTipIcon.Error);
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
                    Balloon("Снимок сохранён", path, ToolTipIcon.Info);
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
                dlg.Title = "Сохранить снимок";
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
            catch (Exception ex) { Balloon("Не удалось открыть поиск", ex.Message, ToolTipIcon.Error); }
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
            ToolStripMenuItem cap = new ToolStripMenuItem("Снимок области", null, delegate { StartCapture(false); });
            cap.ShortcutKeyDisplayString = settings.HotkeyCapture;
            cap.Font = new Font(cap.Font, FontStyle.Bold);
            m.Items.Add(cap);
            ToolStripMenuItem txt = new ToolStripMenuItem("Распознать текст", null, delegate { StartCapture(true); });
            txt.ShortcutKeyDisplayString = settings.HotkeyText;
            m.Items.Add(txt);
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem langMenu = new ToolStripMenuItem("Язык распознавания");
            AddLang(langMenu, "auto", OcrService.AutoLabel());
            List<OcrLanguageInfo> langs = OcrService.AvailableLanguages();
            foreach (OcrLanguageInfo l in langs) AddLang(langMenu, l.Tag, l.Name);
            langMenu.DropDownItems.Add(new ToolStripSeparator());
            langMenu.DropDownItems.Add("Как добавить язык…", null, delegate { ShowLanguageHelp(); });
            m.Items.Add(langMenu);

            ToolStripMenuItem engMenu = new ToolStripMenuItem("Движок распознавания");
            string paddle = OcrService.PaddleStatus;
            AddEngine(engMenu, "auto", "PaddleOCR + Windows (рекомендуется)", paddle == null);
            AddEngine(engMenu, "paddle", "Только PaddleOCR", paddle == null);
            AddEngine(engMenu, "windows", "Только Windows OCR", true);
            if (paddle != null)
            {
                engMenu.DropDownItems.Add(new ToolStripSeparator());
                ToolStripMenuItem info = new ToolStripMenuItem("PaddleOCR: " + paddle);
                info.Enabled = false;
                engMenu.DropDownItems.Add(info);
            }
            m.Items.Add(engMenu);

            ToolStripMenuItem textWin = new ToolStripMenuItem(settings.HotkeyText + ": показывать текст поверх снимка");
            textWin.Checked = settings.TextModeKeepOpen;
            textWin.Click += delegate { settings.TextModeKeepOpen = !settings.TextModeKeepOpen; settings.Save(); };
            m.Items.Add(textWin);

            ToolStripMenuItem ask = new ToolStripMenuItem("Спрашивать, куда сохранять");
            ask.Checked = settings.AskWhereToSave;
            ask.Click += delegate { settings.AskWhereToSave = !settings.AskWhereToSave; settings.Save(); };
            m.Items.Add(ask);

            m.Items.Add("Открыть папку со снимками", null, delegate
            {
                try
                {
                    Directory.CreateDirectory(settings.EffectiveSaveFolder);
                    Process.Start("explorer.exe", "\"" + settings.EffectiveSaveFolder + "\"");
                }
                catch (Exception) { }
            });
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem auto = new ToolStripMenuItem("Запускать вместе с Windows");
            auto.Checked = IsAutostart();
            auto.Click += delegate { SetAutostart(!IsAutostart()); };
            m.Items.Add(auto);
            m.Items.Add("Настройки (settings.ini)", null, delegate
            {
                settings.Save();
                try { Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""); } catch (Exception) { }
            });
            m.Items.Add("Перечитать настройки", null, delegate
            {
                settings = Settings.Load();
                string failed = RegisterHotkeys();
                if (failed != null) Balloon("Горячая клавиша занята", failed, ToolTipIcon.Warning);
                else Balloon("Настройки применены", settings.HotkeyCapture + " / " + settings.HotkeyText, ToolTipIcon.Info);
            });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Выход", null, delegate { ExitThread(); });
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
                "HyperShot использует встроенный в Windows офлайн-движок распознавания.\r\n\r\n" +
                "Язык добавляется так: Параметры → Время и язык → Язык и регион → нужный язык → «…» → Языковые параметры → " +
                "«Оптическое распознавание символов» (обычно ставится вместе с языком).\r\n\r\n" +
                "Или в PowerShell от имени администратора:\r\n" +
                "Add-WindowsCapability -Online -Name \"Language.OCR~~~ru-RU~0.0.1.0\"\r\n" +
                "Add-WindowsCapability -Online -Name \"Language.OCR~~~en-US~0.0.1.0\"\r\n\r\n" +
                "Список доступных: Get-WindowsCapability -Online | ? Name -like 'Language.OCR*'\r\n\r\n" +
                "После установки перезапустите HyperShot.",
                "HyperShot — языки распознавания", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            tray.BalloonTipTitle = title;
            tray.BalloonTipText = string.IsNullOrEmpty(text) ? " " : text;
            tray.BalloonTipIcon = icon;
            tray.ShowBalloonTip(4000);
        }

        protected override void ExitThreadCore()
        {
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyCaptureId);
            Native.UnregisterHotKey(hotkeys.Handle, HotkeyTextId);
            hotkeys.Dispose();
            tray.Visible = false;
            tray.Dispose();
            settings.Save();
            base.ExitThreadCore();
        }
    }
}
