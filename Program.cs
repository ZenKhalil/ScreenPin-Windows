using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("ScreenPin")]
[assembly: AssemblyDescription("Capture saved shapes and screen regions as PNGs")]
[assembly: AssemblyProduct("ScreenPin")]
[assembly: AssemblyVersion("2.1.0.0")]

namespace ScreenPin
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            DesktopCapture.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (MainForm window = new MainForm(AppSettings.Load()))
                    Application.Run(window);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "ScreenPin could not start",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
