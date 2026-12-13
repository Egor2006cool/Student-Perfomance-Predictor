using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace StudentPerformancePredictor
{
    internal static class Program
    {
        private const string MutexName = @"Local\StudentPerformancePredictor.WebLauncher";
        private const string WebUrl = "http://127.0.0.1:5080";

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // The launcher is already running in the notification area.
                    // A second click should simply bring the teacher back to the website.
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = WebUrl,
                            UseShellExecute = true
                        });
                    }
                    catch
                    {
                        // The first instance is responsible for showing startup errors.
                    }

                    return;
                }

                Application.Run(new WebAppApplicationContext());
            }
        }
    }
}
