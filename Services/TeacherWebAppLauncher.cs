using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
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
        private readonly object _logSync = new object();
        private readonly StringBuilder _processOutput = new StringBuilder();
        private string _launchLogPath;

        private void ResetLaunchLog(string webDirectory, string arguments)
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
                        "Команда: dotnet " + arguments + Environment.NewLine +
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
                        // Keep the in-memory output even when the log file cannot be written.
                    }
                }
            }
        }

        private string GetDiagnosticDetails()
        {
            lock (_logSync)
            {
                string output = _processOutput.ToString().Trim();
                if (output.Length > 2200)
                    output = output.Substring(output.Length - 2200);

                string details = string.IsNullOrWhiteSpace(output)
                    ? "Процесс не вывел диагностический текст."
                    : output;

                if (!string.IsNullOrWhiteSpace(_launchLogPath))
                    details += Environment.NewLine + Environment.NewLine +
                        "Полный журнал: " + _launchLogPath;

                return details;
            }
        }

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
                string webDirectory = Path.GetDirectoryName(projectPath);
                string builtAssembly = Path.Combine(webDirectory, "bin", "Release", "net10.0", "StudentPerformance.Web.dll");
                bool useExistingBuild = IsBuildOutputCurrent(webDirectory, builtAssembly);

                var startInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = useExistingBuild
                        ? "\"" + builtAssembly + "\""
                        : "run --no-launch-profile --configuration Release --project \"" + projectPath + "\"",
                    WorkingDirectory = webDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                ResetLaunchLog(webDirectory, startInfo.Arguments);
                _ownedProcess = new Process { StartInfo = startInfo };
                _ownedProcess.OutputDataReceived += (sender, args) =>
                    CaptureProcessOutput(args.Data, false);
                _ownedProcess.ErrorDataReceived += (sender, args) =>
                    CaptureProcessOutput(args.Data, true);

                if (!_ownedProcess.Start())
                    return "Не удалось запустить веб-кабинет. " + GetDiagnosticDetails();

                _ownedProcess.BeginOutputReadLine();
                _ownedProcess.BeginErrorReadLine();

                // A first build can take longer. The UI displays a visible launch state while
                // this asynchronous wait runs, so the main WinForms window remains responsive.
                for (int attempt = 0; attempt < 90; attempt++)
                {
                    if (await IsReadyAsync())
                    {
                        OpenBrowser();
                        return null;
                    }

                    if (_ownedProcess.HasExited)
                    {
                        _ownedProcess.WaitForExit();
                        int exitCode = _ownedProcess.ExitCode;
                        string details = GetDiagnosticDetails();
                        StopOwnedProcess();
                        return "Веб-кабинет завершился во время запуска (код " + exitCode +
                               "). Причина:" + Environment.NewLine + details;
                    }

                    await Task.Delay(500);
                }

                string timeoutDetails = GetDiagnosticDetails();
                StopOwnedProcess();
                return "Веб-кабинет не ответил за 45 секунд." +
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

        private static bool IsBuildOutputCurrent(string webDirectory, string assemblyPath)
        {
            if (!File.Exists(assemblyPath))
                return false;

            try
            {
                DateTime assemblyWriteTime = File.GetLastWriteTimeUtc(assemblyPath);
                foreach (string file in Directory.EnumerateFiles(webDirectory, "*", SearchOption.AllDirectories))
                {
                    string relativePath = file.Substring(webDirectory.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string firstDirectory = relativePath.Split(
                        new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                        StringSplitOptions.RemoveEmptyEntries)[0];

                    if (string.Equals(firstDirectory, "bin", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(firstDirectory, "obj", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (File.GetLastWriteTimeUtc(file) > assemblyWriteTime)
                        return false;
                }

                return true;
            }
            catch
            {
                // If timestamps cannot be checked safely, rebuild rather than risk stale code.
                return false;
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
                request.Timeout = 750;
                request.ReadWriteTimeout = 750;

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