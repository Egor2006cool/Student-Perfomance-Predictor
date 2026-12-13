using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Starts the separate .NET 10 teacher web cabinet from the .NET Framework WinForms shell.
    /// The two applications communicate through the browser and the shared local SQLite file;
    /// no incompatible .NET project reference is introduced.
    /// </summary>
    internal sealed class TeacherWebAppLauncher : IDisposable
    {
        private const string WebUrl = "http://127.0.0.1:5080";
        private Process _ownedProcess;

        public async Task<string> OpenAsync()
        {
            if (await IsReadyAsync())
            {
                OpenBrowser();
                return null;
            }

            string projectPath = FindWebProject();
            if (string.IsNullOrEmpty(projectPath))
            {
                return "Не удалось найти WebApp\\StudentPerformance.Web.csproj. " +
                       "Убедитесь, что папка WebApp находится рядом с основной программой в папке проекта.";
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = "run --no-launch-profile --no-restore --configuration Release --project \"" + projectPath + "\"",
                    WorkingDirectory = Path.GetDirectoryName(projectPath),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                _ownedProcess = Process.Start(startInfo);
                if (_ownedProcess == null)
                    return "Не удалось запустить веб-кабинет.";

                for (int attempt = 0; attempt < 40; attempt++)
                {
                    if (await IsReadyAsync())
                    {
                        OpenBrowser();
                        return null;
                    }

                    if (_ownedProcess.HasExited)
                    {
                        int exitCode = _ownedProcess.ExitCode;
                        StopOwnedProcess();
                        return "Веб-кабинет завершился во время запуска (код " + exitCode +
                               "). Проверьте, установлен ли .NET 10 SDK и свободен ли порт 5080.";
                    }

                    await Task.Delay(500);
                }

                StopOwnedProcess();
                return "Веб-кабинет не ответил за 20 секунд. Проверьте .NET 10 SDK и порт 5080.";
            }
            catch (Exception ex)
            {
                StopOwnedProcess();
                return "Не удалось запустить веб-кабинет: " + ex.Message;
            }
        }

        private static string FindWebProject()
        {
            DirectoryInfo directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                string candidate = Path.Combine(directory.FullName, "WebApp", "StudentPerformance.Web.csproj");
                if (File.Exists(candidate))
                    return candidate;

                directory = directory.Parent;
            }

            return null;
        }

        private static async Task<bool> IsReadyAsync()
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(WebUrl + "/health");
                request.Method = "GET";
                request.Timeout = 1000;
                request.ReadWriteTimeout = 1000;

                using (var response = (HttpWebResponse)await request.GetResponseAsync())
                    return response.StatusCode == HttpStatusCode.OK;
            }
            catch
            {
                return false;
            }
        }

        private static void OpenBrowser()
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = WebUrl,
                UseShellExecute = true
            });
        }

        private void StopOwnedProcess()
        {
            if (_ownedProcess == null)
                return;

            try
            {
                if (!_ownedProcess.HasExited)
                {
                    var stopInfo = new ProcessStartInfo
                    {
                        FileName = "taskkill.exe",
                        Arguments = "/PID " + _ownedProcess.Id + " /T /F",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using (Process stop = Process.Start(stopInfo))
                    {
                        if (stop != null)
                            stop.WaitForExit(3000);
                    }
                }
            }
            catch
            {
                // Cleanup must not prevent the main ML application from closing.
            }
            finally
            {
                _ownedProcess.Dispose();
                _ownedProcess = null;
            }
        }

        public void Dispose()
        {
            StopOwnedProcess();
        }
    }
}
