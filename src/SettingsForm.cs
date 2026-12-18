using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>
    /// Settings window (spec 5.8): navigation on the left, custom-drawn rows on the right, footer with OK / Cancel.
    /// Writes into the same settings.ini.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private readonly Settings settings;
        private readonly float S;
        private readonly Font uiFont;
        private readonly List<Panel> pages = new List<Panel>();
        private readonly List<Label> rowLabels = new List<Label>();
        private readonly List<Control> rightCol = new List<Control>();
        private Panel page;
        private int y;

        private SHotkey hkCapture, hkText, hkVideo;
        private SToggle cbAutostart;
        private SCombo cbUiLang, cbTheme;
        private SCheck cbAsk;
        private SField tbFolder, nuPen;
        private SCombo cbRedact, cbVQuality, cbTrProvider, cbTrTo;
        private SField tbTrKey;
        private readonly Dictionary<string, string> trKeys = new Dictionary<string, string>();
        private string trShown;
        private SCombo cbLang;
        private SCheck rbAuto, rbPaddle, rbWindows, rbOnline;
        private SField tbOnlineKey;
        private SCheck cbTextKeep, cbUpscale, cbJoin;
        private SField tbVFolder, nuFps, nuCountdown;
        private SCheck cbCursor, cbSysAudio, cbMic;

        /// <summary>
        /// The language or theme was changed: the settings are already saved and the caller opens the window again
        /// at <see cref="Page"/>, so the change shows at once.
        /// </summary>
        public bool Reopen;
        public int Page { get { return nav.Selected; } }
        private readonly SNav nav;

        /// <summary>Autostart value chosen in the window (applied by the caller).</summary>
        public bool Autostart { get { return cbAutostart.Checked; } }

        private const int LabelW = 150, Gap = 12, ControlW = 260, Left0 = 24, MinW = 640, MinH = 460;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public SettingsForm(Settings settings, bool autostart) : this(settings, autostart, 0, Point.Empty) { }

        public SettingsForm(Settings settings, bool autostart, int startPage, Point location)
        {
            this.settings = settings;
            S = Native.ScaleAt(Cursor.Position);
            uiFont = Ui.Font(13 * S, false);
            Theme t = Theme.Current;

            Text = L.T("HyperShot Settings", "Настройки HyperShot");
            Font = uiFont;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = t.PanelOpaque;
            ForeColor = t.Text;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            nav = new SNav(S);
            nav.Dock = DockStyle.Left;
            nav.Width = Px(160);
            nav.Add("capture", L.T("General", "Основные"));
            nav.Add("save", L.T("Screenshots", "Снимки"));
            nav.Add("ocr", L.T("Recognition", "Распознавание"));
            nav.Add("video", L.T("Video", "Видео"));

            // ---- general
            NewPage();
            Section(L.T("Hotkeys", "Горячие клавиши"));
            hkCapture = new SHotkey(S, settings.HotkeyCapture, Px(ControlW));
            hkText = new SHotkey(S, settings.HotkeyText, Px(ControlW));
            hkVideo = new SHotkey(S, settings.HotkeyVideo, Px(ControlW));
            Row(L.T("Capture region", "Снимок области"), hkCapture);
            Row(L.T("Recognise text", "Распознать текст"), hkText);
            Row(L.T("Record video", "Запись видео"), hkVideo);
            Note(L.T("Click a field and press the keys. Backspace clears the field.", "Щёлкните в поле и нажмите клавиши. Backspace очищает поле."));
            Section(L.T("Interface", "Интерфейс"));
            cbUiLang = new SCombo(S, Px(ControlW));
            cbUiLang.Add("auto", L.T("Windows language", "Язык Windows"));
            foreach (string[] l in L.Languages) cbUiLang.Add(l[0], l[1]);
            cbUiLang.Select(settings.UiLanguage);
            cbUiLang.SelectedChanged += delegate { ApplyNow(); };
            Row(L.T("Language", "Язык"), cbUiLang);
            cbTheme = new SCombo(S, Px(ControlW));
            cbTheme.Add("system", L.T("System", "Как в Windows"));
            cbTheme.Add("dark", L.T("Dark", "Тёмная"));
            cbTheme.Add("light", L.T("Light", "Светлая"));
            cbTheme.Select(settings.Theme);
            cbTheme.SelectedChanged += delegate { ApplyNow(); };
            Row(L.T("Theme", "Тема"), cbTheme);
            cbAutostart = new SToggle(S, autostart);
            Row(L.T("Start with Windows", "Запускать с Windows"), cbAutostart);

            // ---- screenshots
            NewPage();
            Section(L.T("Saving", "Сохранение"));
            cbAsk = Check(L.T("Ask where to save (otherwise save straight to the folder)", "Спрашивать, куда сохранять (иначе сразу в папку)"), settings.AskWhereToSave);
            tbFolder = FolderRow(L.T("Folder", "Папка"), settings.EffectiveSaveFolder);
            Section(L.T("Drawing", "Рисование"));
            nuPen = new SField(S, settings.PenWidth.ToString(), Px(80));
            Row(L.T("Line thickness, px", "Толщина линии, px"), nuPen);
            Note(L.T("0 — chosen from the monitor scale.", "0 — по масштабу монитора."));
            cbRedact = new SCombo(S, Px(ControlW));
            foreach (RedactEffect e in RedactShape.All) cbRedact.Add(e.ToString().ToLowerInvariant(), RedactShape.Name(e));
            cbRedact.Select(RedactShape.Parse(settings.RedactEffect).ToString().ToLowerInvariant());
            Row(L.T("Hide effect", "Эффект скрытия"), cbRedact);
            Note(L.T("Hide tool (B). The mouse wheel switches the effect while drawing.", "Инструмент «Скрыть» (B). Колесо мыши меняет эффект прямо при рисовании."));

            // ---- recognition
            NewPage();
            Section(L.T("Recognition", "Распознавание"));
            cbLang = new SCombo(S, Px(ControlW));
            cbLang.Add("auto", OcrService.AutoLabel());
            foreach (OcrLanguageInfo l in OcrService.AvailableLanguages()) cbLang.Add(l.Tag, l.Name);
            cbLang.Select(settings.OcrLanguage);
            Row(L.T("Language", "Язык"), cbLang);
            List<SCheck> engines = new List<SCheck>();
            bool paddleOk = OcrService.PaddleStatus == null;
            string eng = (settings.OcrEngines ?? "auto").ToLowerInvariant();
            rbAuto = Radio(engines, "PaddleOCR + Windows", L.T("more accurate", "точнее"), eng == "auto");
            rbPaddle = Radio(engines, L.T("PaddleOCR only", "Только PaddleOCR"), null, eng == "paddle");
            rbWindows = Radio(engines, L.T("Windows only", "Только Windows"), L.T("faster", "быстрее"), eng == "windows");
            rbOnline = Radio(engines, "Google Cloud Vision", L.T("online", "онлайн"), eng == OnlineOcr.Mode);
            if (!paddleOk) { rbAuto.Enabled = rbPaddle.Enabled = false; }
            RadioRows(L.T("Engine", "Движок"), engines);
            if (!paddleOk) Note(L.T("PaddleOCR is unavailable: ", "PaddleOCR недоступен: ") + OcrService.PaddleStatus);
            tbOnlineKey = new SField(S, settings.OnlineOcrKey, Px(ControlW));
            tbOnlineKey.Box.UseSystemPasswordChar = true;
            Row(L.T("API key", "Ключ API"), tbOnlineKey);
            Note0(L.T("Reads handwriting too. The selected area is sent to Google; on errors the offline engine is used. The key stays in settings.ini.",
                "Читает и рукописный текст. Выделенная область отправляется в Google; при ошибке работает офлайн-движок. Ключ хранится в settings.ini."), Left0);
            Section(L.T("Translation", "Перевод"));
            cbTrProvider = new SCombo(S, Px(ControlW));
            foreach (string p in Translator.Providers) cbTrProvider.Add(p, Translator.ProviderName(p));
            cbTrProvider.Select((settings.TranslateProvider ?? "off").ToLowerInvariant());
            if (cbTrProvider.Value == null) cbTrProvider.Select("off");
            Row(L.T("Service", "Сервис"), cbTrProvider);
            trKeys["google"] = settings.GoogleTranslateKey;
            trKeys["deepl"] = settings.DeepLKey;
            trKeys["claude"] = settings.ClaudeKey;
            trShown = cbTrProvider.Value;
            tbTrKey = new SField(S, trShown != null && trKeys.ContainsKey(trShown) ? trKeys[trShown] : "", Px(ControlW));
            tbTrKey.Box.UseSystemPasswordChar = true;
            tbTrKey.Enabled = trKeys.ContainsKey(trShown ?? "");
            Row(L.T("API key", "Ключ API"), tbTrKey);
            cbTrProvider.SelectedChanged += delegate
            {
                if (trShown != null && trKeys.ContainsKey(trShown)) trKeys[trShown] = tbTrKey.Text.Trim();
                trShown = cbTrProvider.Value;
                tbTrKey.Enabled = trKeys.ContainsKey(trShown ?? "");
                tbTrKey.Text = tbTrKey.Enabled ? trKeys[trShown] : "";
            };
            cbTrTo = new SCombo(S, Px(ControlW));
            cbTrTo.Add("auto", L.T("Interface language", "Язык интерфейса"));
            foreach (string[] l in Translator.Languages) cbTrTo.Add(l[0], L.T(l[1], l[2]));
            cbTrTo.Select((settings.TranslateTo ?? "auto").ToLowerInvariant());
            if (cbTrTo.Value == null) cbTrTo.Select("auto");
            Row(L.T("Translate into", "Переводить на"), cbTrTo);
            Note0(L.T("T in the text view (or the language menu) shows the translation in place of the text and copies it; T again — the original. Only the text is sent to the service. For Google an empty key means the Vision key above. Keys stay in settings.ini.",
                "T в режиме текста (или меню языка) показывает перевод на месте текста и копирует его; ещё раз T — оригинал. В сервис отправляется только текст. Для Google пустой ключ = ключ Vision выше. Ключи хранятся в settings.ini."), Left0);
            Section(L.T("Behaviour", "Поведение"));
            cbTextKeep = Check(L.T("Show the text over the screenshot (", "Показывать текст поверх снимка (") + TrayApp.KeyName(settings.HotkeyText) + ")", settings.TextModeKeepOpen);
            cbUpscale = Check(L.T("Enlarge small text before recognition", "Увеличивать мелкий текст перед распознаванием"), settings.OcrUpscale);
            cbJoin = Check(L.T("Join lines when copying", "Склеивать строки при копировании"), settings.OcrJoinLines);

            // ---- video
            NewPage();
            Section(L.T("File", "Файл"));
            tbVFolder = FolderRow(L.T("Folder", "Папка"), settings.EffectiveVideoFolder);
            Section(L.T("Recording", "Запись"));
            cbVQuality = new SCombo(S, Px(ControlW));
            cbVQuality.Add("0", L.T("Auto (≈ 6 Mbit/s at 1080p)", "Авто (≈ 6 Мбит/с при 1080p)"));
            int[] rates = { 2, 4, 8, 12, 16, 25, 40 };
            string[] hints = { L.T("small files", "маленькие файлы"), L.T("good", "хорошее"), L.T("high", "высокое"), "", L.T("very high", "очень высокое"), "", L.T("maximum", "максимальное") };
            bool listed = settings.VideoBitrate == 0;
            for (int i = 0; i < rates.Length; i++)
            {
                cbVQuality.Add(rates[i].ToString(), rates[i] + L.T(" Mbit/s", " Мбит/с") + (hints[i].Length > 0 ? " — " + hints[i] : ""));
                listed |= rates[i] == settings.VideoBitrate;
            }
            if (!listed) cbVQuality.Add(settings.VideoBitrate.ToString(), settings.VideoBitrate + L.T(" Mbit/s", " Мбит/с"));
            cbVQuality.Select(settings.VideoBitrate.ToString());
            Row(L.T("Quality", "Качество"), cbVQuality);
            Note(L.T("Bitrate: 1 minute at 8 Mbit/s ≈ 60 MB.", "Битрейт: минута при 8 Мбит/с ≈ 60 МБ."));
            nuFps = new SField(S, settings.VideoFps.ToString(), Px(80));
            Row(L.T("Frames per second", "Кадров в секунду"), nuFps);
            nuCountdown = new SField(S, settings.VideoCountdown.ToString(), Px(80));
            Row(L.T("Countdown, s", "Отсчёт, с"), nuCountdown);
            cbCursor = Check(L.T("Show the mouse pointer", "Показывать курсор мыши"), settings.VideoCursor);
            cbSysAudio = Check(L.T("Record system sound (what the speakers play)", "Записывать звук системы (то, что играет в колонках)"), settings.VideoSystemAudio);
            cbMic = Check(L.T("Record the microphone", "Записывать микрофон"), settings.VideoMicrophone);
            Note0(L.T("Sound can also be switched with the buttons shown before recording.", "Звук можно переключать и кнопками перед началом записи."), Left0);

            // ---- footer
            Footer footer = new Footer(S);
            footer.Dock = DockStyle.Bottom;
            footer.Height = Px(52);
            SButton ok = new SButton(S, "OK", true);
            SButton cancel = new SButton(S, L.T("Cancel", "Отмена"), false);
            footer.Resize += delegate
            {
                cancel.Location = new Point(footer.Width - Px(16) - cancel.Width, (footer.Height - cancel.Height) / 2);
                ok.Location = new Point(cancel.Left - Px(8) - ok.Width, cancel.Top);
            };
            ok.Click += delegate { if (Apply()) { DialogResult = DialogResult.OK; Close(); } };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            LinkLabel ini = new LinkLabel();
            ini.Text = L.T("Open settings.ini (search engines and more)", "Открыть settings.ini (поисковики и др.)");
            ini.Font = Ui.Font(12 * S, false);
            ini.AutoSize = true;
            ini.LinkBehavior = LinkBehavior.HoverUnderline;
            ini.LinkColor = ini.ActiveLinkColor = ini.VisitedLinkColor = t.SelectedText;
            ini.BackColor = t.PanelOpaque;
            ini.Location = new Point(Px(16), (footer.Height - ini.PreferredHeight) / 2);
            ini.LinkClicked += delegate
            {
                settings.Save();
                try { System.Diagnostics.Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""); } catch (Exception) { }
            };
            footer.Controls.Add(ini);
            footer.Controls.Add(ok);
            footer.Controls.Add(cancel);

            FitLayout(footer.Height, ok.Width + cancel.Width + Px(24) + ini.PreferredWidth + Px(32));
            foreach (Panel pg in pages) Controls.Add(pg);
            Controls.Add(nav);
            Controls.Add(footer);
            nav.SelectedChanged += ShowPage;
            if (startPage > 0 && startPage < pages.Count) nav.Selected = startPage; else ShowPage(0);
            if (!location.IsEmpty)
            {
                Rectangle wa = Screen.FromPoint(location).WorkingArea;
                StartPosition = FormStartPosition.Manual;
                Location = new Point(Math.Max(wa.Left, Math.Min(location.X, wa.Right - Width)),
                    Math.Max(wa.Top, Math.Min(location.Y, wa.Bottom - Height)));
            }
            KeyPreview = true;
            ActiveControl = nav;
        }

        /// <summary>Language and theme apply at once: save everything and let the caller reopen the window.</summary>
        private void ApplyNow()
        {
            if (!Apply()) return;
            Reopen = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>
        /// Sizes the window from what the pages really hold. Text widths depend on the font and on the Windows
        /// display scale, so the label column grows to the longest label and the window grows to the widest
        /// and tallest page, up to the size of the screen (then the page scrolls).
        /// </summary>
        private void FitLayout(int footerH, int footerW)
        {
            int labelW = Px(LabelW);
            foreach (Label l in rowLabels) labelW = Math.Max(labelW, l.PreferredWidth + Px(4));
            int shift = labelW - Px(LabelW);
            if (shift > 0)
            {
                foreach (Label l in rowLabels) l.Width = labelW;
                foreach (Control c in rightCol) c.Left += shift;
            }
            int w = 0, h = 0;
            foreach (Panel pg in pages)
                foreach (Control c in pg.Controls)
                {
                    w = Math.Max(w, c.Right);
                    h = Math.Max(h, c.Bottom);
                }
            w = Math.Max(Math.Max(w + Px(Left0), Px(MinW) - nav.Width), footerW - nav.Width);
            h = Math.Max(h + Px(20), Px(MinH) - footerH);
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int maxW = wa.Width - Px(24), maxH = wa.Height - Px(48);
            int cw = Math.Min(nav.Width + w, maxW), ch = Math.Min(h + footerH, maxH);
            // a page that is cut in height gets a vertical scroll bar; leave room for it
            if (ch < h + footerH) cw = Math.Min(cw + SystemInformation.VerticalScrollBarWidth, maxW);
            ClientSize = new Size(cw, ch);
        }

        private void ShowPage(int i)
        {
            for (int k = 0; k < pages.Count; k++) pages[k].Visible = k == i;
            pages[i].BringToFront();
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessDialogKey(keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = Theme.Current.Light ? 0 : 1;
                DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, 4);
            }
            catch (Exception) { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            uiFont.Dispose();
        }

        private int Px(float v) { return (int)Math.Round(v * S); }

        /// <summary>Footer: 1 px border on top.</summary>
        private sealed class Footer : Panel
        {
            private readonly float s;
            public Footer(float scale) { s = scale; DoubleBuffered = true; BackColor = Theme.Current.PanelOpaque; }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (SolidBrush b = new SolidBrush(Theme.Current.PanelBorder))
                    e.Graphics.FillRectangle(b, 0, 0, Width, Math.Max(1, (int)Math.Floor(s)));
            }
        }

        // ------------------------------------------------------------------ page builders

        private void NewPage()
        {
            page = new Panel();
            page.Dock = DockStyle.Fill;
            page.AutoScroll = true;
            page.BackColor = Theme.Current.PanelOpaque;
            page.Visible = false;
            pages.Add(page);
            y = Px(16);
        }

        private void Section(string title)
        {
            if (y > Px(20)) y += Px(8);
            Label l = new Label();
            l.Text = title.ToUpper();
            l.Font = Ui.Font(11 * S, true);
            l.ForeColor = Theme.Current.TextSecondary;
            l.AutoSize = true;
            l.Location = new Point(Px(Left0), y);
            page.Controls.Add(l);
            y += Px(26);
        }

        private Label RowLabel(string text, int controlHeight)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = uiFont;
            l.ForeColor = Theme.Current.Text;
            l.AutoSize = false;
            l.AutoEllipsis = true;
            l.Size = new Size(Px(LabelW), Px(30));
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Location = new Point(Px(Left0), y + (controlHeight - Px(30)) / 2);
            page.Controls.Add(l);
            rowLabels.Add(l);
            return l;
        }

        private void Row(string label, Control c)
        {
            int h = Math.Max(c.Height, Px(30));
            RowLabel(label, h);
            c.Location = new Point(Px(Left0 + LabelW + Gap), y + (h - c.Height) / 2);
            page.Controls.Add(c);
            rightCol.Add(c);
            y += h + Px(10);
        }

        private SField FolderRow(string label, string value)
        {
            SButton browse = new SButton(S, L.T("Browse…", "Обзор…"), false);
            browse.Height = Px(30);
            int fw = Px(ControlW) - Px(8) - browse.Width;
            SField f = new SField(S, value, fw);
            RowLabel(label, Px(30));
            int x = Px(Left0 + LabelW + Gap);
            f.Location = new Point(x, y);
            browse.Location = new Point(x + fw + Px(8), y);
            browse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = f.Text;
                    d.ShowNewFolderButton = true;
                    if (d.ShowDialog(this) == DialogResult.OK) f.Text = d.SelectedPath;
                }
            };
            page.Controls.Add(f);
            page.Controls.Add(browse);
            rightCol.Add(f);
            rightCol.Add(browse);
            y += Px(40);
            return f;
        }

        private SCheck Check(string text, bool value)
        {
            SCheck c = new SCheck(S, text, value, false, null);
            c.Location = new Point(Px(Left0), y);
            page.Controls.Add(c);
            y += c.Height + Px(8);
            return c;
        }

        private SCheck Radio(List<SCheck> group, string text, string hint, bool value)
        {
            SCheck c = new SCheck(S, text, value, true, hint);
            c.Group = group;
            group.Add(c);
            return c;
        }

        private void RadioRows(string label, List<SCheck> group)
        {
            bool any = false;
            foreach (SCheck c in group) any |= c.Checked;
            if (!any) group[0].Checked = true;
            RowLabel(label, Px(24));
            foreach (SCheck c in group)
            {
                c.Location = new Point(Px(Left0 + LabelW + Gap), y);
                page.Controls.Add(c);
                rightCol.Add(c);
                y += Px(26);
            }
            y += Px(6);
        }

        private void Note(string text) { Note0(text, Left0 + LabelW + Gap); }

        private void Note0(string text, int x)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Ui.Font(12 * S, false);
            l.ForeColor = Theme.Current.TextSecondary;
            l.AutoSize = false;
            int w = Px(Left0 + LabelW + Gap + ControlW) - Px(x);
            Size sz = TextRenderer.MeasureText(text, l.Font, new Size(w, 0), TextFormatFlags.WordBreak);
            l.Size = new Size(w, sz.Height + Px(2));
            l.Location = new Point(Px(x), y - Px(6));
            page.Controls.Add(l);
            if (x != Left0) rightCol.Add(l);
            y += l.Height + Px(6);
        }

        // ------------------------------------------------------------------ apply

        private bool Apply()
        {
            SHotkey[] boxes = new SHotkey[] { hkCapture, hkText, hkVideo };
            string[] names = new string[] { L.T("Capture region", "Снимок области"), L.T("Recognise text", "Распознать текст"), L.T("Record video", "Запись видео") };
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].Value.Length == 0)
                {
                    if (i < 2) { Warn(L.T("“", "Для «") + names[i] + L.T("” needs a key.", "» нужна клавиша.")); return false; }
                    continue;
                }
                for (int j = 0; j < i; j++)
                    if (string.Equals(boxes[i].Value, boxes[j].Value, StringComparison.OrdinalIgnoreCase))
                    {
                        Warn("«" + names[i] + L.T("” and “", "» и «") + names[j] + L.T("” use the same key.", "» назначены на одну клавишу."));
                        return false;
                    }
            }
            if (rbOnline.Checked && tbOnlineKey.Text.Trim().Length == 0)
            {
                Warn(L.T("Online recognition needs a Google Cloud Vision API key.", "Для онлайн-распознавания нужен ключ API Google Cloud Vision."));
                return false;
            }
            settings.HotkeyCapture = hkCapture.Value;
            settings.HotkeyText = hkText.Value;
            settings.HotkeyVideo = hkVideo.Value;
            settings.UiLanguage = cbUiLang.Value ?? "auto";
            L.Set(settings.UiLanguage);
            settings.Theme = cbTheme.Value ?? "system";
            Theme.Apply(settings.Theme);

            settings.AskWhereToSave = cbAsk.Checked;
            settings.SaveFolder = SameAsDefault(tbFolder.Text.Trim(), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HyperShot"));
            settings.PenWidth = nuPen.IntValue(0, 60, settings.PenWidth);
            settings.RedactEffect = cbRedact.Value ?? "blur";

            settings.OcrLanguage = cbLang.Value ?? "auto";
            settings.OcrEngines = rbOnline.Checked ? OnlineOcr.Mode : rbWindows.Checked ? "windows" : rbPaddle.Checked ? "paddle" : "auto";
            settings.OnlineOcrKey = tbOnlineKey.Text.Trim();
            settings.TextModeKeepOpen = cbTextKeep.Checked;
            settings.OcrUpscale = cbUpscale.Checked;
            settings.OcrJoinLines = cbJoin.Checked;
            if (trShown != null && trKeys.ContainsKey(trShown)) trKeys[trShown] = tbTrKey.Text.Trim();
            settings.TranslateProvider = cbTrProvider.Value ?? "off";
            settings.TranslateTo = cbTrTo.Value ?? "auto";
            settings.GoogleTranslateKey = trKeys["google"];
            settings.DeepLKey = trKeys["deepl"];
            settings.ClaudeKey = trKeys["claude"];

            settings.VideoFolder = SameAsDefault(tbVFolder.Text.Trim(), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "HyperShot"));
            int vb;
            if (int.TryParse(cbVQuality.Value ?? "0", out vb)) settings.VideoBitrate = Math.Max(0, Math.Min(100, vb));
            settings.VideoFps = nuFps.IntValue(5, 60, settings.VideoFps);
            settings.VideoCountdown = nuCountdown.IntValue(0, 10, settings.VideoCountdown);
            settings.VideoCursor = cbCursor.Checked;
            settings.VideoSystemAudio = cbSysAudio.Checked;
            settings.VideoMicrophone = cbMic.Checked;
            settings.Save();
            return true;
        }

        /// <summary>Keeps the setting empty (= default folder) when the default was left untouched.</summary>
        private static string SameAsDefault(string value, string def)
        {
            return string.Equals(value.TrimEnd('\\'), def.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? "" : value;
        }

        private void Warn(string text)
        {
            MessageBox.Show(this, text, "HyperShot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
