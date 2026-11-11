using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenPin
{
    public static class DesktopCapture
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr deviceContext);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height,
                                          IntPtr source, int sourceX, int sourceY, uint operation);

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        public static void EnableDpiAwareness()
        {
            // Must run before the first window handle is created. A manifest may already set it.
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }
            catch (EntryPointNotFoundException) { }
            try { if (SetProcessDpiAwareness(2) == 0) return; }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }

        public static Rectangle? PickRegion()
        {
            Rectangle desktop = SystemInformation.VirtualScreen;
            using (Bitmap snapshot = ReadScreen(desktop))
            using (RegionPicker picker = new RegionPicker(desktop, snapshot))
            {
                return picker.ShowDialog() == DialogResult.OK ? picker.Selection : null;
            }
        }

        public static bool IsOnScreen(Rectangle bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0 ||
                (long)bounds.X + bounds.Width > int.MaxValue ||
                (long)bounds.Y + bounds.Height > int.MaxValue) return false;

            // Subtract each real display. This also handles layouts with gaps and cloned monitors.
            List<Rectangle> remaining = new List<Rectangle> { bounds };
            foreach (Screen screen in Screen.AllScreens)
            {
                List<Rectangle> next = new List<Rectangle>();
                foreach (Rectangle area in remaining)
                {
                    Rectangle intersection = Rectangle.Intersect(area, screen.Bounds);
                    if (intersection.Width <= 0 || intersection.Height <= 0)
                    {
                        next.Add(area);
                        continue;
                    }
                    if (area.Top < intersection.Top)
                        next.Add(Rectangle.FromLTRB(area.Left, area.Top, area.Right, intersection.Top));
                    if (area.Bottom > intersection.Bottom)
                        next.Add(Rectangle.FromLTRB(area.Left, intersection.Bottom, area.Right, area.Bottom));
                    if (area.Left < intersection.Left)
                        next.Add(Rectangle.FromLTRB(area.Left, intersection.Top, intersection.Left, intersection.Bottom));
                    if (area.Right > intersection.Right)
                        next.Add(Rectangle.FromLTRB(intersection.Right, intersection.Top, area.Right, intersection.Bottom));
                }
                if (next.Count == 0) return true;
                remaining = next;
            }
            return false;
        }

        public static void SavePng(Rectangle bounds, string path)
        {
            if (!IsOnScreen(bounds))
                throw new ArgumentOutOfRangeException("bounds", "This region extends outside the connected displays.");

            string destination = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(destination), Guid.NewGuid().ToString("N") + ".tmp");
            bool ownsTemporary = false;
            try
            {
                using (Bitmap bitmap = ReadScreen(bounds))
                using (FileStream output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemporary = true;
                    bitmap.Save(output, ImageFormat.Png);
                }
                // A same-directory move publishes a complete PNG and fails if the name is taken.
                File.Move(temporary, destination);
                ownsTemporary = false;
            }
            finally
            {
                if (ownsTemporary) File.Delete(temporary);
            }
        }

        private static Bitmap ReadScreen(Rectangle bounds)
        {
            // Give the compositor a frame to remove the app window before copying the desktop.
            try { DwmFlush(); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            Bitmap result = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics graphics = Graphics.FromImage(result))
                {
                    IntPtr screenDC = GetDC(IntPtr.Zero);
                    if (screenDC == IntPtr.Zero) throw new InvalidOperationException("Windows could not read the desktop.");
                    try
                    {
                        IntPtr imageDC = graphics.GetHdc();
                        try
                        {
                            const uint sourceCopy = 0x00CC0020;
                            const uint includeLayeredWindows = 0x40000000;
                            if (!BitBlt(imageDC, 0, 0, bounds.Width, bounds.Height, screenDC,
                                        bounds.Left, bounds.Top, sourceCopy | includeLayeredWindows))
                                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not copy the selected pixels.");
                        }
                        finally { graphics.ReleaseHdc(imageDC); }
                    }
                    finally { ReleaseDC(IntPtr.Zero, screenDC); }
                }
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        private sealed class RegionPicker : Form
        {
            private readonly Rectangle desktop;
            private readonly Bitmap snapshot;
            private readonly Rectangle hintDisplay;
            private readonly Font hintFont = new Font("Segoe UI", 10, FontStyle.Bold);
            private Point anchor;
            private Rectangle selection;
            private bool dragging;
            private bool crossesGap;

            public Rectangle? Selection { get; private set; }

            public RegionPicker(Rectangle desktop, Bitmap snapshot)
            {
                this.desktop = desktop;
                this.snapshot = snapshot;
                hintDisplay = Screen.FromPoint(Cursor.Position).Bounds;
                hintDisplay.Offset(-desktop.Left, -desktop.Top);
                Text = "Select a screenshot region";
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                KeyPreview = true;
                DoubleBuffered = true;
                Bounds = desktop;
                Cursor = Cursors.Cross;
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                // WinForms can constrain the initial position to one monitor's work area.
                Bounds = desktop;
                Activate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
                if (e.Button != MouseButtons.Left) return;
                dragging = true;
                crossesGap = false;
                anchor = ClampPoint(e.Location);
                Capture = true;
                SetSelection(anchor);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (dragging) SetSelection(ClampPoint(e.Location));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!dragging || e.Button != MouseButtons.Left) return;
                SetSelection(ClampPoint(e.Location));
                dragging = false;
                Capture = false;
                Rectangle screenSelection = selection;
                screenSelection.Offset(desktop.Location);
                if (!IsOnScreen(screenSelection))
                {
                    crossesGap = true;
                    selection = Rectangle.Empty;
                    Invalidate();
                    return;
                }
                Selection = screenSelection;
                DialogResult = DialogResult.OK;
            }

            private Point ClampPoint(Point p)
            {
                return new Point(Math.Max(0, Math.Min(desktop.Width - 1, p.X)),
                                 Math.Max(0, Math.Min(desktop.Height - 1, p.Y)));
            }

            private void SetSelection(Point current)
            {
                // Include each endpoint so edge pixels and single-pixel regions can be selected.
                selection = Rectangle.FromLTRB(Math.Min(anchor.X, current.X), Math.Min(anchor.Y, current.Y),
                                               Math.Max(anchor.X, current.X) + 1, Math.Max(anchor.Y, current.Y) + 1);
                Invalidate();
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
                DialogResult = DialogResult.Cancel;
                return true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics graphics = e.Graphics;
                graphics.DrawImageUnscaled(snapshot, 0, 0);
                using (SolidBrush shade = new SolidBrush(Color.FromArgb(105, 10, 15, 22)))
                    graphics.FillRectangle(shade, ClientRectangle);
                string hint = crossesGap ? "Area includes a gap between displays. Drag again or press Esc." :
                                           "Drag to select an area   |   Esc to cancel";
                if (dragging)
                {
                    graphics.SetClip(selection, System.Drawing.Drawing2D.CombineMode.Intersect);
                    graphics.DrawImageUnscaled(snapshot, 0, 0);
                    graphics.ResetClip();
                    using (Pen line = new Pen(Color.FromArgb(94, 236, 192), 2))
                        graphics.DrawRectangle(line, selection.X, selection.Y, selection.Width - 1, selection.Height - 1);
                    hint = string.Format("{0} × {1} px", selection.Width, selection.Height);
                }
                Size textSize = TextRenderer.MeasureText(hint, hintFont);
                int hintX = hintDisplay.Left + (hintDisplay.Width - textSize.Width - 24) / 2;
                Rectangle box = new Rectangle(hintX, hintDisplay.Top + 24, textSize.Width + 24, textSize.Height + 12);
                using (SolidBrush background = new SolidBrush(Color.FromArgb(235, 27, 34, 42)))
                    graphics.FillRectangle(background, box);
                TextRenderer.DrawText(graphics, hint, hintFont, box, Color.White,
                                      TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) hintFont.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
