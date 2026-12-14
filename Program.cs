using System;
using System.Threading;
using System.Windows.Forms;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    internal static class Program
    {
        private const string MutexName = @"Local\StudentPerformancePredictor.WebLauncher";

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string error = null;
            bool mutexAcquired = false;

            // This mutex exists only during startup. It is released immediately
            // after the browser is opened; it does not keep this EXE running.
            using (var mutex = new Mutex(false, MutexName))
            {
                try
                {
                    try
                    {
                        mutexAcquired = mutex.WaitOne(TimeSpan.FromSeconds(60));
                    }
                    catch (AbandonedMutexException)
                    {
                        mutexAcquired = true;
                    }

                    if (!mutexAcquired)
                    {
                        error = "Не удалось дождаться завершения другого запуска приложения.";
                    }
                    else
                    {
                        using (var launcher = new TeacherWebAppLauncher())
                        {
                            try
                            {
                                // Start the local web server (if needed), open the browser,
                                // detach the server process, and let this EXE exit.
                                error = launcher.OpenAndDetachAsync().GetAwaiter().GetResult();
                            }
                            catch (Exception ex)
                            {
                                error = "Не удалось открыть веб-кабинет: " + ex.Message;
                            }
                        }
                    }
                }
                finally
                {
                    if (mutexAcquired)
                        mutex.ReleaseMutex();
                }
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