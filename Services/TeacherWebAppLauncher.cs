using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Starts the packaged, self-contained .NET 10 teacher web application.
    /// A dotnet-run fallback is retained for developers launching from the source tree.
    /// </summary>
    internal sealed class TeacherWebAppLauncher : IDisposable
    {
        private const string WebUrl = "http://127.0.0.1:5080";
        private Process _ownedProcess;
        private readonly object _logSync = new object();
        private readonly StringBuilder _processOutput = new StringBuilder();
        private string _launchLogPath;

        private void ResetLaunchLog(string webDirectory, string command)
        {
            lock (_logSync)
            {
                _processOutput.Clear();
                try
                {
                    string logDirectory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "StudentPerformancePredictor");
                    Directory.CreateDirectory(logDirectory);
                    _launchLogPath = Path.Combine(logDirectory, "WebApp-launch.log");
                    File.WriteAllText(
                        _launchLogPath,
                        "=== Запуск преподавательского веб-кабинета ===" + Environment.NewLine +
                        "Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine +
                        "Рабочая папка: " + webDirectory + Environment.NewLine +
                        "Команда: " + command + Environment.NewLine +
                        "Адрес: " + WebUrl + Environment.NewLine +
                        "---------------------------------------------" + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch
                {
                    _launchLogPath = null;
                }
            }
        }

        private void CaptureProcessOutput(string data, bool isError)
        {
            if (data == null)
                return;

            string line = (isError ? "[stderr] " : "[stdout] ") + data + Environment.NewLine;
            lock (_logSync)
            {
                _processOutput.Append(line);
                if (!string.IsNullOrEmpty(_launchLogPath))
                {
                    try
                    {
                        File.AppendAllText(_launchLogPath, line, Encoding.UTF8);
                    }
                    catch
                    {
                        // Diagnostics remain available in memory if the log cannot be written.
                    }
                }
            }
        }

        private string GetDiagnosticDetails()
        {
            lock (_logSync)
            {
                string output = _processOutput.ToString().Trim();
                if (output.Length > 3000)
                    output = output.Substring(output.Length - 3000);

                string details = string.IsNullOrWhiteSpace(output)
                    ? "Вывод веб-сервера не перехватывался: сервер запускается отдельно от краткоживущего загрузчика."
                    : output;

                if (!string.IsNullOrWhiteSpace(_launchLogPath))
                    details += Environment.NewLine + Environment.NewLine +
                        "Полный журнал: " + _launchLogPath;

                return details;
            }
        }

        public async Task<string> OpenAsync()
        {
            try
            {
                if (await IsReadyAsync())
                {
                    OpenBrowser();
                    return null;
                }

                StopOwnedProcess();

                string publishedExecutable = FindPublishedWebExecutable();
                bool usePublishedBuild = !string.IsNullOrEmpty(publishedExecutable);
                string projectPath = usePublishedBuild ? null : FindWebProject();

                if (!usePublishedBuild && string.IsNullOrEmpty(projectPath))
                {
                    return "Не найдена автономная папка WebApp\\StudentPerformance.Web.exe. " +
                           "Запускайте программу из полной папки поставки, не отделяя главный EXE от папки WebApp.";
                }

                string webDirectory = usePublishedBuild
                    ? Path.GetDirectoryName(publishedExecutable)
                    : Path.GetDirectoryName(projectPath);

                string command = usePublishedBuild
                    ? "\"" + publishedExecutable + "\""
                    : "dotnet run --no-launch-profile --configuration Release --project \"" + projectPath + "\"";

                var startInfo = new ProcessStartInfo
                {
                    FileName = usePublishedBuild ? publishedExecutable : "dotnet",
                    Arguments = usePublishedBuild ? string.Empty :
                        "run --no-launch-profile --configuration Release --project \"" + projectPath + "\"",
                    WorkingDirectory = webDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    // Do not redirect child output to pipes owned by this short-lived
                    // launcher. The web server must remain independent after this EXE exits.
                    RedirectStandardOutput = false,
                    RedirectStandardError = false
                };

                ResetLaunchLog(webDirectory, command);
                _ownedProcess = new Process { StartInfo = startInfo };

                if (!_ownedProcess.Start())
                    return "Windows не смог запустить веб-сервер. " + GetDiagnosticDetails();

                CaptureProcessOutput("Запущен процесс веб-сервера. PID: " + _ownedProcess.Id, false);

                // Wait up to 45 seconds for Kestrel to become responsive.
                for (int attempt = 0; attempt < 90; attempt++)
                {
                    if (await IsReadyAsync())
                    {
                        CaptureProcessOutput("Проверка /health завершилась успешно. Веб-сервер готов.", false);
                        OpenBrowser();
                        return null;
                    }

                    if (_ownedProcess.HasExited)
                    {
                        _ownedProcess.WaitForExit();
                        int exitCode = _ownedProcess.ExitCode;
                        string details = GetDiagnosticDetails();
                        StopOwnedProcess();
                        return "Веб-сервер завершился во время запуска (код " + exitCode +
                               "). Причина:" + Environment.NewLine + details;
                    }

                    await Task.Delay(500);
                }

                string timeoutDetails = GetDiagnosticDetails();
                StopOwnedProcess();
                return "Веб-сервер не ответил за 45 секунд." +
                       Environment.NewLine + timeoutDetails;
            }
            catch (Exception ex)
            {
                CaptureProcessOutput(ex.ToString(), true);
                string details = GetDiagnosticDetails();
                StopOwnedProcess();
                return "Не удалось запустить веб-кабинет: " + ex.Message +
                       Environment.NewLine + details;
            }
        }

        /// <summary>
        /// Opens the local web application and releases ownership of the server
        /// process so this desktop launcher can exit without stopping the website.
        /// </summary>
        public async Task<string> OpenAndDetachAsync()
        {
            string error = await OpenAsync();
            if (string.IsNullOrWhiteSpace(error))
                DetachOwnedProcess();

            return error;
        }

        private void DetachOwnedProcess()
        {
            if (_ownedProcess == null)
                return;

            // Disposing Process closes only this launcher's OS handles. It does not
            // terminate the independent web-server process.
            _ownedProcess.Dispose();
            _ownedProcess = null;
        }

        private static string FindPublishedWebExecutable()
        {
            string candidate = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "WebApp",
                "StudentPerformance.Web.exe");
            return File.Exists(candidate) ? candidate : null;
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
                request.Timeout = 750;
                request.ReadWriteTimeout = 750;

                using (var response = (HttpWebResponse)await request.GetResponseAsync())
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                        return false;

                    using (var responseStream = response.GetResponseStream())
                    {
                        if (responseStream == null)
                            return false;

                        using (var reader = new StreamReader(responseStream, Encoding.UTF8))
                        {
                            string body = await reader.ReadToEndAsync();
                            return body.IndexOf("\"status\":\"ok\"", StringComparison.Ordinal) >= 0
                                && body.IndexOf("\"application\":\"Student Performance Predictor\"", StringComparison.Ordinal) >= 0;
                        }
                    }
                }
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

        public void Stop()
        {
            StopOwnedProcess();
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
                            stop.WaitForExit(5000);
                    }

                    if (!_ownedProcess.HasExited)
                        _ownedProcess.WaitForExit(3000);
                }
            }
            catch
            {
                // Cleanup must not prevent the launcher from exiting.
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
