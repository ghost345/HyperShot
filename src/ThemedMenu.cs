using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>
    /// Context menus in the app theme (spec 5.7): opaque panel, rounded corners, 30 px items with a rounded hover,
    /// check marks and submenu arrows from the design icons, shortcut keys in the secondary colour.
    /// </summary>
    internal static class ThemedMenu
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static ContextMenuStrip Create()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Apply(m);
            return m;
        }

        public static void Apply(ToolStripDropDownMenu m)
        {
            m.Renderer = new Renderer();
            m.Font = new Font("Segoe UI", 9.75f);
            m.ShowImageMargin = true;
            m.Padding = new Padding(4, 4, 4, 4);
            m.Opened -= OnOpened;
            m.Opened += OnOpened;
            m.ItemAdded -= OnItemAdded;
            m.ItemAdded += OnItemAdded;
            foreach (ToolStripItem it in m.Items) StyleItem(it);
        }

        private static void OnItemAdded(object sender, ToolStripItemEventArgs e)
        {
            StyleItem(e.Item);
        }

        private static void StyleItem(ToolStripItem it)
        {
            if (it is ToolStripSeparator) { it.AutoSize = false; it.Height = 9; return; }
            it.Padding = new Padding(0, 4, 0, 4);
            ToolStripMenuItem mi = it as ToolStripMenuItem;
            if (mi != null && mi.DropDown is ToolStripDropDownMenu)
            {
                Apply((ToolStripDropDownMenu)mi.DropDown);
                mi.DropDown.MinimumSize = new Size(Scale(220), 0);
            }
        }

        private static int Scale(int v)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                return (int)Math.Round(v * g.DpiX / 96f);
        }

        private static void OnOpened(object sender, EventArgs e)
        {
            Control c = sender as Control;
            if (c == null) return;
            try
            {
                int round = 3; // DWMWCP_ROUNDSMALL (Windows 11); ignored elsewhere
                DwmSetWindowAttribute(c.Handle, 33, ref round, 4);
            }
            catch (Exception) { }
        }

        /// <summary>A 16 px red dot for the «Stop recording» item.</summary>
        public static Image RecDot()
        {
            int sz = Scale(16);
            Bitmap b = new Bitmap(sz, sz);
            using (Graphics g = Graphics.FromImage(b))
            using (SolidBrush br = new SolidBrush(Theme.TrayRecDot))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float d = sz * 0.5f;
                g.FillEllipse(br, (sz - d) / 2f, (sz - d) / 2f, d, d);
            }
            return b;
        }

        private sealed class Renderer : ToolStripRenderer
        {
            private static Theme T { get { return Theme.Current; } }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(T.PanelOpaque))
                    e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                Rectangle r = new Rectangle(Point.Empty, e.ToolStrip.Size);
                using (Pen p = new Pen(T.PanelBorder))
                    e.Graphics.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                Rectangle r = new Rectangle(Point.Empty, e.Item.Size);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Ui.Fill(e.Graphics, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 6, T.Hover);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                ToolStripMenuItem mi = e.Item as ToolStripMenuItem;
                bool shortcut = mi != null && !string.IsNullOrEmpty(mi.ShortcutKeyDisplayString) && e.Text == mi.ShortcutKeyDisplayString;
                e.TextColor = !e.Item.Enabled || shortcut ? T.TextSecondary : T.Text;
                if (shortcut) e.TextFont = new Font("Segoe UI", 9f);
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                int s = Math.Min(r.Width, r.Height) + 4;
                RectangleF box = new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s);
                Icons.Draw(e.Graphics, "check", box, T.Icon, T.Icon);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                Rectangle r = e.ArrowRectangle;
                int s = Math.Min(16, Math.Max(r.Width, 12));
                Icons.Draw(e.Graphics, "chevron_r", new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s), T.TextSecondary, T.TextSecondary);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (Pen p = new Pen(T.Separator))
                    e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
            }
        }
    }
}
