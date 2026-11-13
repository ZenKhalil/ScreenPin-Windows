using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using ScreenPin;

internal static class RegressionTests
{
    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void SquareBounds()
    {
        Rectangle crop = ShapeGeometry.CenteredSquare(new Rectangle(0, 0, 1673, 355));
        Expect(crop == new Rectangle(659, 0, 355, 355), "Square must stay centered and proportional.");
    }

    private static void TransparentCircle()
    {
        var preset = new CapturePreset { Shape = ShapeKind.Circle, Bounds = new Rectangle(0, 0, 32, 32) };
        using (var source = new Bitmap(32, 32, PixelFormat.Format24bppRgb))
        using (var stream = new MemoryStream())
        {
            using (Graphics graphics = Graphics.FromImage(source)) graphics.Clear(Color.Teal);
            DesktopCapture.WritePng(source, preset, stream);
            stream.Position = 0;
            using (var result = new Bitmap(stream))
            {
                Expect(result.GetPixel(0, 0).ToArgb() == 0, "Excluded pixels must encode transparent black.");
                Expect(result.GetPixel(16, 16).ToArgb() == Color.Teal.ToArgb(), "Interior pixels must retain their color.");
            }
        }
    }

    public static void Main()
    {
        SquareBounds();
        TransparentCircle();
        Console.WriteLine("Square bounds and circle PNG checks passed.");
    }
}
