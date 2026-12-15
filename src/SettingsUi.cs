using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>Base of the custom-drawn settings controls (spec 5.8): themed, double-buffered, scale-aware.</summary>
    internal abstract class SControl : Control
    {
        protected readonly float S;
        protected bool Hot, Down;

        protected SControl(float scale)
        {
            S = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected static Theme T { get { return Theme.Current; } }
        protected int Px(float v) { return (int)Math.Round(v * S); }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hot = false; Down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Down = true; Focus(); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Down = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected Graphics Prep(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.SetQuality(g);
            return g;
        }

        /// <summary>Field look: radius 6, 1 px border, accent-fill border and ring when focused.</summary>
        protected void DrawField(Graphics g, RectangleF r, bool focused)
        {
            RectangleF ri = RectangleF.Inflate(r, -Px(1), -Px(1));
            Ui.Fill(g, ri, 6 * S, T.Field);
            Ui.Stroke(g, ri, 6 * S, focused ? Theme.AccentFill : T.FieldBorder, Math.Max(1f, (float)Math.Floor(S)));
            if (focused) Ui.Stroke(g, r, 7 * S, Theme.AccentFill, Math.Max(1f, (float)Math.Floor(S)));
        }
    }

    /// <summary>Primary (accent-fill) or outline button.</summary>
    internal sealed class SButton : SControl
    {
        public bool Primary;

        public SButton(float scale, string text, bool primary) : base(scale)
        {
            Text = text;
            Primary = primary;
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            using (Graphics g = CreateGraphics())
            using (Font f = Ui.Font(13 * S, true))
                Size = new Size(Math.Max(Px(84), (int)Math.Ceiling(Ui.TextWidth(g, text, f) + 28 * S)), Px(32));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prep(e);
            RectangleF r = new RectangleF(0, 0, Width, Height);
            Color text;
            if (Primary)
            {
                Ui.Fill(g, r, 6 * S, Down ? Theme.AccentFillPressed : Hot ? Theme.AccentFillHover : Theme.AccentFill);
                text = Color.White;
            }
            else
            {
                if (Down) Ui.Fill(g, r, 6 * S, T.Pressed);
                else if (Hot) Ui.Fill(g, r, 6 * S, T.Hover);
                Ui.Stroke(g, r, 6 * S, T.FieldBorder, Math.Max(1f, (float)Math.Floor(S)));
                text = T.Text;
            }
            if (Focused && ShowFocusCues) Ui.Stroke(g, RectangleF.Inflate(r, -Px(2), -Px(2)), 5 * S, Primary ? Color.White : Theme.Accent, 1);
            using (Font f = Ui.Font(13 * S, Primary))
                Ui.Text(g, Text, f, text, (Width - Ui.TextWidth(g, Text, f)) / 2f, Height / 2f);
        }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }
    }

    /// <summary>Switch 36 × 20: accent-fill track when on, white knob Ø16.</summary>
    internal sealed class SToggle : SControl
    {
        private bool on;
        public bool Checked { get { return on; } set { on = value; Invalidate(); } }

        public SToggle(float scale, bool value) : base(scale)
        {
            on = value;
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Size = new Size(Px(36), Px(20));
        }

        protected override void OnClick(EventArgs e) { on = !on; Invalidate(); base.OnClick(e); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prep(e);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            if (on) Ui.Fill(g, r, r.Height / 2f, Hot ? Theme.AccentFillHover : Theme.AccentFill);
            else
            {
                Ui.Fill(g, r, r.Height / 2f, T.Field);
                Ui.Stroke(g, r, r.Height / 2f, T.FieldBorder, Math.Max(1f, (float)Math.Floor(S)));
            }
            float d = 16 * S, y = (Height - d) / 2f;
            float x = on ? Width - d - 2 * S : 2 * S;
            using (SolidBrush b = new SolidBrush(on ? Color.White : T.TextSecondary))
                g.FillEllipse(b, x, y, d, d);
            if (Focused && ShowFocusCues) Ui.Stroke(g, RectangleF.Inflate(r, -1, -1), r.Height / 2f, Theme.Accent, 1);
        }
    }

    /// <summary>Checkbox 16 (radius 4) or radio Ø16 with a label and an optional secondary hint.</summary>
    internal sealed class SCheck : SControl
    {
        private bool on;
        public readonly bool Radio;
        public string Hint;
        public List<SCheck> Group;   // radios that switch each other off
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                if (on && Group != null) foreach (SCheck c in Group) if (c != this) c.Checked = false;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public SCheck(float scale, string text, bool value, bool radio, string hint) : base(scale)
        {
            Text = text;
            on = value;
            Radio = radio;
            Hint = hint;
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            using (Graphics g = CreateGraphics())
            using (Font f = Ui.Font(13 * S, false))
            {
                float w = 16 * S + 10 * S + Ui.TextWidth(g, text, f) + (string.IsNullOrEmpty(hint) ? 0 : 6 * S + Ui.TextWidth(g, hint, f));
                Size = new Size((int)Math.Ceiling(w) + Px(4), Px(24));
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (Radio) Checked = true; else Checked = !Checked;
            base.OnClick(e);
        }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prep(e);
            float d = 16 * S, y = (Height - d) / 2f;
            RectangleF box = new RectangleF(Px(1), y, d, d);
            float lw = Math.Max(1f, (float)Math.Floor(S));
            if (Radio)
            {
                if (on)
                {
                    using (SolidBrush b = new SolidBrush(Theme.AccentFill)) g.FillEllipse(b, box);
                    float c = d - 10 * S;
                    using (SolidBrush w = new SolidBrush(Color.White)) g.FillEllipse(w, box.X + (d - c) / 2f, box.Y + (d - c) / 2f, c, c);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(T.Field)) g.FillEllipse(b, box);
                    using (Pen p = new Pen(Hot ? T.TextSecondary : T.FieldBorder, lw)) g.DrawEllipse(p, RectangleF.Inflate(box, -lw / 2, -lw / 2));
                }
            }
            else
            {
                if (on)
                {
                    Ui.Fill(g, box, 4 * S, Theme.AccentFill);
                    Icons.Draw(g, "check", RectangleF.Inflate(box, -1 * S, -1 * S), Color.White, Color.White);
                }
                else
                {
                    Ui.Fill(g, box, 4 * S, T.Field);
                    Ui.Stroke(g, box, 4 * S, Hot ? T.TextSecondary : T.FieldBorder, lw);
                }
            }
            float x = box.Right + 10 * S;
            using (Font f = Ui.Font(13 * S, false))
            {
                Ui.Text(g, Text, f, T.Text, x, Height / 2f);
                if (!string.IsNullOrEmpty(Hint))
                    Ui.Text(g, Hint, f, T.TextSecondary, x + Ui.TextWidth(g, Text, f) + 6 * S, Height / 2f);
            }
            if (Focused && ShowFocusCues)
                using (Pen p = new Pen(Theme.Accent, 1)) { p.DashStyle = DashStyle.Dot; g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }
        }
    }

    /// <summary>Text field: a borderless TextBox inside a drawn rounded frame.</summary>
    internal sealed class SField : SControl
    {
        public readonly TextBox Box = new TextBox();

        public SField(float scale, string text, int width) : base(scale)
        {
            Size = new Size(width, Px(30));
            Box.BorderStyle = BorderStyle.None;
            Box.Text = text ?? "";
            Box.BackColor = T.Field;
            Box.ForeColor = T.Text;
            Box.Font = Ui.Font(13 * S, false);
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Controls.Add(Box);
            Cursor = Cursors.IBeam;
            LayoutBox();
        }

        public override string Text { get { return Box == null ? base.Text : Box.Text; } set { if (Box != null) Box.Text = value; else base.Text = value; } }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutBox(); }

        private void LayoutBox()
        {
            if (Box == null) return;
            int pad = Px(9);
            Box.Location = new Point(pad, (Height - Box.PreferredHeight) / 2);
            Box.Width = Math.Max(Px(10), Width - pad * 2);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            DrawField(Prep(e), new RectangleF(0, 0, Width, Height), Box.Focused);
        }

        /// <summary>Whole number in [min, max]; anything else gives <paramref name="fallback"/>.</summary>
        public int IntValue(int min, int max, int fallback)
        {
            int v;
            if (!int.TryParse(Box.Text.Trim(), out v)) return fallback;
            return Math.Max(min, Math.Min(max, v));
        }
    }

    /// <summary>Drop-down list: a field with a chevron; the list opens as a themed menu.</summary>
    internal sealed class SCombo : SControl
    {
        public sealed class Item
        {
            public readonly string Value, Text;
            public Item(string value, string text) { Value = value; Text = text; }
        }

        public readonly List<Item> Items = new List<Item>();
        public int SelectedIndex = -1;
        /// <summary>Raised when the user picks another item.</summary>
        public event EventHandler SelectedChanged;

        private void Pick(int i)
        {
            if (i == SelectedIndex) return;
            SelectedIndex = i;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }
        public string Value { get { return SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex].Value : null; } }

        public SCombo(float scale, int width) : base(scale)
        {
            Size = new Size(width, Px(30));
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
        }

        public void Add(string value, string text) { Items.Add(new Item(value, text)); }

        public void Select(string value)
        {
            SelectedIndex = Items.Count > 0 ? 0 : -1;
            for (int i = 0; i < Items.Count; i++)
                if (string.Equals(Items[i].Value, value, StringComparison.OrdinalIgnoreCase)) { SelectedIndex = i; break; }
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Open();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space || keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || (e.KeyCode == Keys.Down && e.Alt)) Open();
            else if (e.KeyCode == Keys.Down && SelectedIndex < Items.Count - 1) Pick(SelectedIndex + 1);
            else if (e.KeyCode == Keys.Up && SelectedIndex > 0) Pick(SelectedIndex - 1);
        }

        private void Open()
        {
            ContextMenuStrip m = ThemedMenu.Create();
            for (int i = 0; i < Items.Count; i++)
            {
                int idx = i;
                ToolStripMenuItem it = new ToolStripMenuItem(Items[i].Text);
                it.Checked = i == SelectedIndex;
                it.Click += delegate { Pick(idx); };
                m.Items.Add(it);
            }
            m.MinimumSize = new Size(Width, 0);
            m.Closed += delegate { BeginInvoke(new MethodInvoker(m.Dispose)); };
            m.Show(this, new Point(0, Height + Px(4)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prep(e);
            DrawField(g, new RectangleF(0, 0, Width, Height), Focused);
            if (Hot) Ui.Fill(g, new RectangleF(Px(1), Px(1), Width - Px(2), Height - Px(2)), 6 * S, T.Hover);
            string text = SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex].Text : "";
            using (Font f = Ui.Font(13 * S, false))
            using (StringFormat sf = new StringFormat(Ui.Typo))
            using (SolidBrush b = new SolidBrush(T.Text))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, f, b, new RectangleF(9 * S, 0, Width - 9 * S - 30 * S, Height), sf);
            }
            Icons.Draw(g, "chevron", new RectangleF(Width - 26 * S, (Height - 16 * S) / 2f, 16 * S, 16 * S), T.TextSecondary, T.TextSecondary);
        }
    }

    /// <summary>
    /// Hotkey field: shows the combination as key chips joined by «+»; when focused records the next combination.
    /// Value uses the format that Settings.TryParseHotkey reads.
    /// </summary>
    internal sealed class SHotkey : SControl
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vk);

        private string value;
        public string Value { get { return value; } }

        public SHotkey(float scale, string value, int width) : base(scale)
        {
            this.value = value ?? "";
            Size = new Size(width, Px(30));
            SetStyle(ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return !(key == Keys.Tab && (keyData & Keys.Modifiers) == Keys.None);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            if ((key == Keys.Tab || key == Keys.Escape || key == Keys.Enter) && mods == Keys.None)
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
            if ((key == Keys.Back || key == Keys.Delete) && mods == Keys.None) { value = ""; Invalidate(); return; }
            if (key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return;
            value = Format(key, (mods & Keys.Control) != 0, (mods & Keys.Alt) != 0, (mods & Keys.Shift) != 0,
                GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0);
            Invalidate();
            Parent.SelectNextControl(this, true, true, true, true);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prep(e);
            DrawField(g, new RectangleF(0, 0, Width, Height), Focused);
            float x = 9 * S, cy = Height / 2f;
            if (Focused)
            {
                using (Font f = Ui.Font(13 * S, false))
                    Ui.Text(g, L.T("Press a key combination…", "Нажмите сочетание клавиш…"), f, T.TextSecondary, x, cy);
                return;
            }
            if (value.Length == 0)
            {
                using (Font f = Ui.Font(13 * S, false))
                    Ui.Text(g, L.T("Not set", "Не задано"), f, T.TextSecondary, x, cy);
                return;
            }
            using (Font fk = Ui.Font(11 * S, true))
            using (Font f = Ui.Font(12 * S, false))
            {
                string[] parts = TrayApp.KeyName(value).Split('+');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0)
                    {
                        Ui.Text(g, "+", f, T.TextSecondary, x + 3 * S, cy);
                        x += Ui.TextWidth(g, "+", f) + 6 * S;
                    }
                    x += Ui.Chip(g, parts[i], fk, x, cy, S, T, false, true);
                }
            }
        }
    }

    /// <summary>Left navigation of the settings window: icon 18 + text 13, active item tinted.</summary>
    internal sealed class SNav : SControl
    {
        private readonly List<string> icons = new List<string>();
        private readonly List<string> texts = new List<string>();
        private int selected;
        private int hotItem = -1;
        public event Action<int> SelectedChanged;

        public SNav(float scale) : base(scale)
        {
            SetStyle(ControlStyles.Selectable, true);
            BackColor = T.NavBackground;
        }

        public void Add(string icon, string text) { icons.Add(icon); texts.Add(text); Invalidate(); }

        public int Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(value); }
        }

        private Rectangle ItemRect(int i) { return new Rectangle(Px(8), Px(12) + i * Px(34), Width - Px(17), Px(32)); }

        private int HitItem(Point p)
        {
            for (int i = 0; i < texts.Count; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitItem(e.Location);
            if (h != hotItem) { hotItem = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hotItem = -1; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int h = HitItem(e.Location);
            if (h >= 0) Selected = h;
        }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down && selected < texts.Count - 1) Selected = selected + 1;
            else if (e.KeyCode == Keys.Up && selected > 0) Selected = selected - 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prep(e);
            using (SolidBrush bg = new SolidBrush(T.NavBackground)) g.FillRectangle(bg, ClientRectangle);
            using (SolidBrush br = new SolidBrush(T.PanelBorder)) g.FillRectangle(br, Width - Math.Max(1, (int)Math.Floor(S)), 0, Math.Max(1, (int)Math.Floor(S)), Height);
            for (int i = 0; i < texts.Count; i++)
            {
                Rectangle r = ItemRect(i);
                bool sel = i == selected;
                if (sel) Ui.Fill(g, r, 6 * S, T.SelectedTint);
                else if (i == hotItem) Ui.Fill(g, r, 6 * S, T.Hover);
                Color c = sel ? T.SelectedText : T.Text;
                Icons.Draw(g, icons[i], new RectangleF(r.X + 10 * S, r.Y + (r.Height - 18 * S) / 2f, 18 * S, 18 * S), c, c);
                using (Font f = Ui.Font(13 * S, sel))
                    Ui.Text(g, texts[i], f, c, r.X + 38 * S, r.Y + r.Height / 2f);
                if (sel && Focused && ShowFocusCues) Ui.Stroke(g, r, 6 * S, Theme.Accent, 1);
            }
        }
    }
}
