using System;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenPin
{
    internal sealed class RegionMap : Control
    {
        private Rectangle region;

        internal Rectangle RegionBounds
        {
            set { region = value; Invalidate(); }
        }

        internal RegionMap()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(238, 243, 247);
            AccessibleName = "Preview of the capture region on your displays";
            AccessibleRole = AccessibleRole.Graphic;
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 1, 0, 9);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Rectangle desktop = SystemInformation.VirtualScreen;
            if (desktop.IsEmpty || ClientSize.Width < 48 || ClientSize.Height < 32) return;
            float scale = Math.Min((ClientSize.Width - 34f) / desktop.Width,
                                   (ClientSize.Height - 22f) / desktop.Height);
            float x = (ClientSize.Width - scale * desktop.Width) / 2;
            float y = (ClientSize.Height - scale * desktop.Height) / 2;
            using (SolidBrush display = new SolidBrush(Color.White))
            using (Pen edge = new Pen(Color.FromArgb(169, 185, 197)))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(84, 31, 109, 209)))
            using (Pen outline = new Pen(Color.FromArgb(20, 89, 176), 2))
            {
                foreach (Screen screen in Screen.AllScreens)
                {
                    Rectangle b = screen.Bounds;
                    RectangleF panel = new RectangleF(x + (b.X - desktop.X) * scale,
                        y + (b.Y - desktop.Y) * scale, b.Width * scale, b.Height * scale);
                    e.Graphics.FillRectangle(display, panel);
                    e.Graphics.DrawRectangle(edge, panel.X, panel.Y, panel.Width, panel.Height);
                }
                Rectangle area = Rectangle.Intersect(desktop, region);
                if (area.Width <= 0 || area.Height <= 0) return;
                float left = x + (area.X - desktop.X) * scale;
                float top = y + (area.Y - desktop.Y) * scale;
                float width = Math.Max(2, area.Width * scale);
                float height = Math.Max(2, area.Height * scale);
                e.Graphics.FillRectangle(fill, left, top, width, height);
                e.Graphics.DrawRectangle(outline, left, top, width, height);
            }
        }
    }
}
