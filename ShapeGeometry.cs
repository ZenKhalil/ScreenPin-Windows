using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace ScreenPin
{
    public enum ShapeKind { Rectangle, Square, Circle, Freeform }

    public static class ShapeGeometry
    {
        public const int MaxVertices = 16384;

        internal static Rectangle CenteredSquare(Rectangle bounds)
        {
            int side = Math.Min(bounds.Width, bounds.Height);
            long x = (long)bounds.X + (bounds.Width - side) / 2;
            long y = (long)bounds.Y + (bounds.Height - side) / 2;
            return new Rectangle((int)Math.Min(Int32.MaxValue, x), (int)Math.Min(Int32.MaxValue, y), side, side);
        }

        public static GraphicsPath Path(ShapeKind shape, RectangleF bounds, PointF[] outline)
        {
            GraphicsPath path = new GraphicsPath(FillMode.Alternate);
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            switch (shape)
            {
                case ShapeKind.Rectangle:
                case ShapeKind.Square:
                    path.AddRectangle(bounds);
                    break;
                case ShapeKind.Circle:
                    path.AddEllipse(bounds);
                    break;
                case ShapeKind.Freeform:
                    if (outline == null || outline.Length < 3) break;
                    PointF[] points = new PointF[outline.Length];
                    for (int i = 0; i < outline.Length; i++)
                        points[i] = new PointF(bounds.Left + bounds.Width * outline[i].X,
                                               bounds.Top + bounds.Height * outline[i].Y);
                    path.AddPolygon(points);
                    break;
            }
            return path;
        }

        public static bool HasUsableOutline(PointF[] outline)
        {
            if (outline == null || outline.Length < 3 || outline.Length > MaxVertices) return false;
            foreach (PointF point in outline)
                if (!(point.X >= 0 && point.X <= 1 && point.Y >= 0 && point.Y <= 1)) return false;

            // Use the same even-odd fill rule as the PNG. The signed area alone would
            // reject bow ties and accept a loop traced twice.
            using (GraphicsPath path = Path(ShapeKind.Freeform, new RectangleF(0, 0, 4096, 4096), outline))
            using (Region filled = new Region(path))
            using (Bitmap surface = new Bitmap(1, 1))
            using (Graphics context = Graphics.FromImage(surface))
                return !filled.IsEmpty(context);
        }

        internal static void Validate(CapturePreset preset)
        {
            if (preset == null) throw new ArgumentNullException("preset");
            Rectangle r = preset.Bounds;
            if (r.Width < 1 || r.Height < 1 || (long)r.X + r.Width > Int32.MaxValue ||
                (long)r.Y + r.Height > Int32.MaxValue)
                throw new InvalidDataException("The region size or position is invalid.");
            if (!Enum.IsDefined(typeof(ShapeKind), preset.Shape))
                throw new InvalidDataException("Unrecognized capture shape.");
            if ((preset.Shape == ShapeKind.Square || preset.Shape == ShapeKind.Circle) && r.Width != r.Height)
                throw new InvalidDataException("A square or circle needs equal width and height.");
            if (preset.Shape == ShapeKind.Freeform && !HasUsableOutline(preset.Outline))
                throw new InvalidDataException("Draw a closed freeform outline that encloses an area.");
            if (preset.Shape != ShapeKind.Freeform && preset.Outline != null && preset.Outline.Length != 0)
                throw new InvalidDataException("Only freeform regions can have a saved outline.");
        }

        // The mask stores coverage in its alpha channel. Populate the RGB channels
        // explicitly so even a PNG reader that ignores alpha cannot recover excluded pixels.
        internal static Bitmap Mask(Bitmap source, CapturePreset preset)
        {
            Rectangle bounds = new Rectangle(Point.Empty, source.Size);
            Bitmap result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            try
            {
                bool circle = preset.Shape == ShapeKind.Circle;
                if (!circle)
                {
                    using (Graphics g = Graphics.FromImage(result))
                    using (GraphicsPath path = Path(preset.Shape, bounds, preset.Outline))
                    {
                        g.Clear(Color.FromArgb(0, 0, 0, 0));
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.FillPath(Brushes.White, path);
                    }
                }
                CopySelectedColors(source, result, bounds, circle);
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        private static void CircleCoverage(byte[] row, int y, int side)
        {
            // Only edge pixels need supersampling. Centered samples and mirrored columns
            // keep small circles symmetric for both odd and even pixel diameters.
            const int samples = 8;
            double radius = side / 2.0, halfDiagonal = Math.Sqrt(0.5);
            double inner = radius - halfDiagonal, outer = radius + halfDiagonal;
            double dy = y + 0.5 - radius;
            for (int x = 0; x < (side + 1) / 2; x++)
            {
                double dx = x + 0.5 - radius;
                double distanceSquared = dx * dx + dy * dy;
                byte alpha = 0;
                if (inner >= 0 && distanceSquared <= inner * inner) alpha = 255;
                else if (distanceSquared < outer * outer)
                {
                    int inside = 0;
                    for (int sy = 0; sy < samples; sy++)
                    {
                        double sampleY = dy + (sy + 0.5) / samples - 0.5;
                        for (int sx = 0; sx < samples; sx++)
                        {
                            double sampleX = dx + (sx + 0.5) / samples - 0.5;
                            if (sampleX * sampleX + sampleY * sampleY <= radius * radius) inside++;
                        }
                    }
                    alpha = (byte)((inside * 255 + samples * samples / 2) / (samples * samples));
                }
                row[x * 4 + 3] = alpha;
                row[(side - 1 - x) * 4 + 3] = alpha;
            }
        }

        private static void CopySelectedColors(Bitmap source, Bitmap result, Rectangle bounds, bool circle)
        {
            byte[] colors = new byte[checked(bounds.Width * 3)];
            byte[] selected = new byte[checked(bounds.Width * 4)];
            BitmapData src = source.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                BitmapData dest = result.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < bounds.Height; y++)
                    {
                        IntPtr targetRow = IntPtr.Add(dest.Scan0, y * dest.Stride);
                        Marshal.Copy(IntPtr.Add(src.Scan0, y * src.Stride), colors, 0, colors.Length);
                        if (circle) CircleCoverage(selected, y, bounds.Width);
                        else Marshal.Copy(targetRow, selected, 0, selected.Length);
                        for (int i = 0, j = 0; j < selected.Length; i += 3, j += 4)
                        {
                            if (selected[j + 3] == 0)
                                selected[j] = selected[j + 1] = selected[j + 2] = 0;
                            else
                            {
                                selected[j]     = colors[i];
                                selected[j + 1] = colors[i + 1];
                                selected[j + 2] = colors[i + 2];
                            }
                        }
                        Marshal.Copy(selected, 0, targetRow, selected.Length);
                    }
                }
                finally { result.UnlockBits(dest); }
            }
            finally { source.UnlockBits(src); }
        }
    }
}
