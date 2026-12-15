using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>Settings window: hotkeys, screenshots, recognition, video. Writes into the same settings.ini.</summary>
    internal sealed class SettingsForm : Form
    {
        private readonly Settings settings;
        private readonly float S;
        private readonly Font uiFont;

        private HotkeyBox hkCapture, hkText, hkVideo;
        private CheckBox cbAutostart;
        private ComboBox cbUiLang;
        private CheckBox cbAsk;
        private TextBox tbFolder, tbPattern;
        private NumericUpDown nuPen;
        private ComboBox cbLang, cbEngine;
        private CheckBox cbTextKeep, cbUpscale, cbJoin;
        private TextBox tbVFolder, tbVPattern;
        private NumericUpDown nuFps, nuCountdown;
        private CheckBox cbCursor, cbSysAudio, cbMic;

        /// <summary>Autostart value chosen in the window (applied by the caller).</summary>
        public bool Autostart { get { return cbAutostart.Checked; } }

        private sealed class Item
        {
            public readonly string Value, Text;
            public Item(string value, string text) { Value = value; Text = text; }
            public override string ToString() { return Text; }
        }

        public SettingsForm(Settings settings, bool autostart)
        {
            this.settings = settings;
            S = Native.ScaleAt(Cursor.Position);
            uiFont = new Font("Segoe UI", 12f * S, GraphicsUnit.Pixel);

            Text = L.T("HyperShot — settings", "HyperShot — настройки");
            Font = uiFont;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Px(580), Px(400));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            TabControl tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(Px(12), Px(5));

            // ---- general
            TableLayoutPanel t = NewTable(tabs, L.T("General", "Общие"));
            hkCapture = new HotkeyBox(settings.HotkeyCapture);
            hkText = new HotkeyBox(settings.HotkeyText);
            hkVideo = new HotkeyBox(settings.HotkeyVideo);
            AddRow(t, L.T("Capture region", "Снимок области"), hkCapture);
            AddRow(t, L.T("Recognise text", "Распознать текст"), hkText);
            AddRow(t, L.T("Record video", "Запись видео"), hkVideo);
            AddNote(t, L.T("Click a box and press the key combination. Backspace removes the key.", "Щёлкните в поле и нажмите сочетание клавиш. Backspace — убрать клавишу."));
            cbUiLang = Combo();
            cbUiLang.Items.Add(new Item("en", "English"));
            cbUiLang.Items.Add(new Item("ru", "Русский"));
            Select(cbUiLang, settings.UiLanguage);
            AddRow(t, L.T("Interface language", "Язык интерфейса"), cbUiLang);
            cbAutostart = AddCheck(t, L.T("Start with Windows", "Запускать вместе с Windows"), autostart);

            // ---- screenshots
            t = NewTable(tabs, L.T("Screenshots", "Снимки"));
            cbAsk = AddCheck(t, L.T("Ask where to save (otherwise save straight to the folder)", "Спрашивать, куда сохранять (иначе сразу в папку)"), settings.AskWhereToSave);
            tbFolder = new TextBox();
            tbFolder.Text = settings.EffectiveSaveFolder;
            AddRow(t, L.T("Folder", "Папка"), FolderPicker(tbFolder));
            tbPattern = new TextBox();
            tbPattern.Text = settings.FileNamePattern;
            AddRow(t, L.T("File name", "Имя файла"), tbPattern);
            AddNote(t, L.T("{0:yyyy-MM-dd_HH-mm-ss} is replaced with the date and time.", "{0:yyyy-MM-dd_HH-mm-ss} заменяется датой и временем."));
            nuPen = Num(0, 60, settings.PenWidth);
            AddRow(t, L.T("Line thickness, px", "Толщина линии, px"), nuPen);
            AddNote(t, L.T("0 — chosen from the monitor scale.", "0 — подбирается по масштабу монитора."));

            // ---- recognition
            t = NewTable(tabs, L.T("Recognition", "Распознавание"));
            cbLang = Combo();
            cbLang.Items.Add(new Item("auto", OcrService.AutoLabel()));
            foreach (OcrLanguageInfo l in OcrService.AvailableLanguages()) cbLang.Items.Add(new Item(l.Tag, l.Name));
            Select(cbLang, settings.OcrLanguage);
            AddRow(t, L.T("Language", "Язык"), cbLang);
            cbEngine = Combo();
            cbEngine.Items.Add(new Item("auto", L.T("PaddleOCR + Windows (recommended)", "PaddleOCR + Windows (рекомендуется)")));
            cbEngine.Items.Add(new Item("paddle", L.T("PaddleOCR only", "Только PaddleOCR")));
            cbEngine.Items.Add(new Item("windows", L.T("Windows OCR only", "Только Windows OCR")));
            Select(cbEngine, settings.OcrEngines);
            AddRow(t, L.T("Engine", "Движок"), cbEngine);
            if (OcrService.PaddleStatus != null) AddNote(t, L.T("PaddleOCR is unavailable: ", "PaddleOCR недоступен: ") + OcrService.PaddleStatus);
            cbTextKeep = AddCheck(t, L.T("Show recognised text over the screenshot (", "Показывать распознанный текст поверх снимка (") + settings.HotkeyText + ")", settings.TextModeKeepOpen);
            cbUpscale = AddCheck(t, L.T("Enlarge small text before recognition", "Увеличивать мелкий текст перед распознаванием"), settings.OcrUpscale);
            cbJoin = AddCheck(t, L.T("Join lines into paragraphs when copying", "Склеивать строки в абзацы при копировании"), settings.OcrJoinLines);

            // ---- video
            t = NewTable(tabs, L.T("Video", "Видео"));
            tbVFolder = new TextBox();
            tbVFolder.Text = settings.EffectiveVideoFolder;
            AddRow(t, L.T("Folder", "Папка"), FolderPicker(tbVFolder));
            tbVPattern = new TextBox();
            tbVPattern.Text = settings.VideoFileNamePattern;
            AddRow(t, L.T("File name", "Имя файла"), tbVPattern);
            nuFps = Num(5, 60, settings.VideoFps);
            AddRow(t, L.T("Frames per second", "Кадров в секунду"), nuFps);
            nuCountdown = Num(0, 10, settings.VideoCountdown);
            AddRow(t, L.T("Countdown before recording, s", "Отсчёт перед записью, с"), nuCountdown);
            cbCursor = AddCheck(t, L.T("Show the mouse pointer", "Показывать курсор мыши"), settings.VideoCursor);
            cbSysAudio = AddCheck(t, L.T("Record system sound (what the speakers play)", "Записывать системный звук (то, что играет в колонках)"), settings.VideoSystemAudio);
            cbMic = AddCheck(t, L.T("Record the microphone", "Записывать микрофон"), settings.VideoMicrophone);
            AddNote(t, L.T("Sound can also be switched on and off with the buttons shown before recording.", "Звук можно включать и выключать кнопками на панели перед началом записи."));

            // ---- buttons
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = Px(48);
            bottom.Padding = new Padding(Px(10));
            Button ok = new Button();
            ok.Text = "OK";
            ok.Width = Px(96);
            ok.Dock = DockStyle.Right;
            ok.Click += delegate { if (Apply()) { DialogResult = DialogResult.OK; Close(); } };
            Button cancel = new Button();
            cancel.Text = L.T("Cancel", "Отмена");
            cancel.Width = Px(96);
            cancel.Dock = DockStyle.Right;
            cancel.DialogResult = DialogResult.Cancel;
            Panel spacer = new Panel();
            spacer.Width = Px(8);
            spacer.Dock = DockStyle.Right;
            LinkLabel ini = new LinkLabel();
            ini.Text = L.T("Open settings.ini (search engines and more)", "Открыть settings.ini (поисковики и прочее)");
            ini.AutoSize = true;
            ini.Dock = DockStyle.Left;
            ini.Padding = new Padding(0, Px(6), 0, 0);
            ini.LinkClicked += delegate
            {
                settings.Save();
                try { System.Diagnostics.Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""); } catch (Exception) { }
            };
            bottom.Controls.Add(ini);
            bottom.Controls.Add(ok);
            bottom.Controls.Add(spacer);
            bottom.Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(tabs);
            Controls.Add(bottom);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            uiFont.Dispose();
        }

        private int Px(float v) { return (int)Math.Round(v * S); }

        // ------------------------------------------------------------------ apply

        private bool Apply()
        {
            HotkeyBox[] boxes = new HotkeyBox[] { hkCapture, hkText, hkVideo };
            string[] names = new string[] { L.T("Capture region", "Снимок области"), L.T("Recognise text", "Распознать текст"), L.T("Record video", "Запись видео") };
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].Text.Length == 0)
                {
                    if (i < 2) { Warn(L.T("“", "Для «") + names[i] + L.T("” needs a key.", "» нужна клавиша.")); return false; }
                    continue;
                }
                for (int j = 0; j < i; j++)
                    if (string.Equals(boxes[i].Text, boxes[j].Text, StringComparison.OrdinalIgnoreCase))
                    {
                        Warn("«" + names[i] + L.T("” and “", "» и «") + names[j] + L.T("” use the same key.", "» назначены на одну клавишу."));
                        return false;
                    }
            }
            settings.HotkeyCapture = hkCapture.Text;
            settings.HotkeyText = hkText.Text;
            settings.HotkeyVideo = hkVideo.Text;
            settings.UiLanguage = ((Item)cbUiLang.SelectedItem).Value;
            L.Ru = settings.UiLanguage == "ru";

            settings.AskWhereToSave = cbAsk.Checked;
            settings.SaveFolder = SameAsDefault(tbFolder.Text.Trim(), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HyperShot"));
            if (tbPattern.Text.Trim().Length > 0) settings.FileNamePattern = tbPattern.Text.Trim();
            settings.PenWidth = (int)nuPen.Value;

            settings.OcrLanguage = ((Item)cbLang.SelectedItem).Value;
            settings.OcrEngines = ((Item)cbEngine.SelectedItem).Value;
            settings.TextModeKeepOpen = cbTextKeep.Checked;
            settings.OcrUpscale = cbUpscale.Checked;
            settings.OcrJoinLines = cbJoin.Checked;

            settings.VideoFolder = SameAsDefault(tbVFolder.Text.Trim(), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "HyperShot"));
            if (tbVPattern.Text.Trim().Length > 0) settings.VideoFileNamePattern = tbVPattern.Text.Trim();
            settings.VideoFps = (int)nuFps.Value;
            settings.VideoCountdown = (int)nuCountdown.Value;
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

        // ------------------------------------------------------------------ layout helpers

        private TableLayoutPanel NewTable(TabControl tabs, string title)
        {
            TabPage page = new TabPage(title);
            page.UseVisualStyleBackColor = true;
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.AutoScroll = true;
            t.Padding = new Padding(Px(14), Px(12), Px(14), Px(8));
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            page.Controls.Add(t);
            tabs.TabPages.Add(page);
            return t;
        }

        private void AddRow(TableLayoutPanel t, string label, Control c)
        {
            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, Px(6), Px(14), Px(6));
            c.Anchor = c is NumericUpDown ? AnchorStyles.Left : AnchorStyles.Left | AnchorStyles.Right;
            c.Margin = new Padding(0, Px(4), 0, Px(4));
            int row = t.RowCount;
            t.RowCount = row + 1;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(l, 0, row);
            t.Controls.Add(c, 1, row);
        }

        private void AddWide(TableLayoutPanel t, Control c)
        {
            int row = t.RowCount;
            t.RowCount = row + 1;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(c, 0, row);
            t.SetColumnSpan(c, 2);
        }

        private CheckBox AddCheck(TableLayoutPanel t, string text, bool value)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Checked = value;
            cb.AutoSize = true;
            cb.Margin = new Padding(0, Px(6), 0, Px(4));
            AddWide(t, cb);
            return cb;
        }

        private void AddNote(TableLayoutPanel t, string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(Px(520), 0);
            l.ForeColor = SystemColors.GrayText;
            l.Margin = new Padding(0, 0, 0, Px(8));
            AddWide(t, l);
        }

        private NumericUpDown Num(int min, int max, int value)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Value = Math.Max(min, Math.Min(max, value));
            n.Width = Px(80);
            return n;
        }

        private ComboBox Combo()
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            return c;
        }

        private static void Select(ComboBox c, string value)
        {
            for (int i = 0; i < c.Items.Count; i++)
                if (string.Equals(((Item)c.Items[i]).Value, value, StringComparison.OrdinalIgnoreCase)) { c.SelectedIndex = i; return; }
            if (c.Items.Count > 0) c.SelectedIndex = 0;
        }

        private Control FolderPicker(TextBox tb)
        {
            TableLayoutPanel p = new TableLayoutPanel();
            p.ColumnCount = 2;
            p.RowCount = 1;
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            p.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            p.AutoSize = true;
            p.Margin = Padding.Empty;
            tb.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            tb.Margin = new Padding(0, 0, Px(6), 0);
            Button b = new Button();
            b.Text = L.T("Browse…", "Обзор…");
            b.AutoSize = true;
            b.Margin = Padding.Empty;
            b.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = tb.Text;
                    d.ShowNewFolderButton = true;
                    if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.SelectedPath;
                }
            };
            p.Controls.Add(tb, 0, 0);
            p.Controls.Add(b, 1, 0);
            return p;
        }
    }

    /// <summary>Text box that records a key combination, in the format Settings.TryParseHotkey reads.</summary>
    internal sealed class HotkeyBox : TextBox
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vk);

        public HotkeyBox(string value)
        {
            Text = value ?? "";
            ShortcutsEnabled = false;
            ReadOnly = true;
            BackColor = SystemColors.Window;
            Cursor = Cursors.Hand;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            if ((key == Keys.Tab && mods == Keys.None) || (key == Keys.Escape && mods == Keys.None) || (key == Keys.Enter && mods == Keys.None))
                return base.ProcessCmdKey(ref msg, keyData);
            if (msg.Msg == 0x0100 /* WM_KEYDOWN */ || msg.Msg == 0x0104 /* WM_SYSKEYDOWN */)
            {
                Record(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            // PrintScreen never arrives as a key-down
            if (e.KeyCode == Keys.PrintScreen) { Record(e.KeyData); e.Handled = true; }
            base.OnKeyUp(e);
        }

        private void Record(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            if ((key == Keys.Back || key == Keys.Delete) && mods == Keys.None) { Text = ""; return; }
            if (key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return;
            Text = Format(key, (mods & Keys.Control) != 0, (mods & Keys.Alt) != 0, (mods & Keys.Shift) != 0,
                GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0);
            SelectionLength = 0;
        }

        internal static string Format(Keys key, bool ctrl, bool alt, bool shift, bool win)
        {
            List<string> parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            if (win) parts.Add("Win");
            parts.Add(key == Keys.PrintScreen ? "PrintScreen" : key.ToString());
            return string.Join("+", parts.ToArray());
        }
    }
}
