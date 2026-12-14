using System;
using System.Windows.Forms;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (var launcher = new TeacherWebAppLauncher())
            {
                string error;

                try
                {
                    // Start the local web server (if needed), open the browser,
                    // release the child process handle, and let this launcher exit.
                    error = launcher.OpenAndDetachAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    error = "Не удалось открыть веб-кабинет: " + ex.Message;
                }

                if (!string.IsNullOrWhiteSpace(error))
                {
                    MessageBox.Show(
                        error,
                        "Student Performance Predictor",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }
    }
}