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
            CapturePreset region = PickRegion(new CapturePreset { Shape = ShapeKind.Rectangle });
            return region == null ? (Rectangle?)null : region.Bounds;
        }

        public static CapturePreset PickRegion(CapturePreset initial)
        {
            if (initial == null) throw new ArgumentNullException("initial");
            Rectangle desktop = SystemInformation.VirtualScreen;
            using (Bitmap snapshot = ReadScreen(desktop))
            using (ShapeEditor picker = new ShapeEditor(desktop, snapshot, initial))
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
            SavePng(new CapturePreset { Bounds = bounds, Shape = ShapeKind.Rectangle }, path);
        }

        public static void SavePng(CapturePreset preset, string path)
        {
            ShapeGeometry.Validate(preset);
            Rectangle bounds = preset.Bounds;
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
                    WritePng(bitmap, preset, output);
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

        internal static void WritePng(Bitmap source, CapturePreset preset, Stream output)
        {
            if (preset.Shape == ShapeKind.Circle || preset.Shape == ShapeKind.Freeform)
            {
                using (Bitmap mask = ShapeGeometry.Mask(source, preset))
                    mask.Save(output, ImageFormat.Png);
            }
            else source.Save(output, ImageFormat.Png);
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
    }
}
