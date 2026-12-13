using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Invisible Windows application shell. It keeps the local web server alive
    /// and exposes only a small notification-area menu to the user.
    /// </summary>
    internal sealed class WebAppApplicationContext : ApplicationContext
    {
        private readonly TeacherWebAppLauncher _launcher;
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _restartItem;
        private bool _operationInProgress;

        public WebAppApplicationContext()
        {
            _launcher = new TeacherWebAppLauncher();

            var menu = new ContextMenuStrip();
            _openItem = new ToolStripMenuItem("Открыть веб-кабинет");
            _restartItem = new ToolStripMenuItem("Перезапустить веб-сервер");
            var exitItem = new ToolStripMenuItem("Завершить работу");

            _openItem.Click += async (sender, args) => await StartOrOpenAsync(false);
            _restartItem.Click += async (sender, args) => await StartOrOpenAsync(true);
            exitItem.Click += (sender, args) => ExitThread();

            menu.Items.Add(_openItem);
            menu.Items.Add(_restartItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "Student Performance Predictor",
                ContextMenuStrip = menu,
                Visible = true
            };

            _trayIcon.DoubleClick += async (sender, args) => await StartOrOpenAsync(false);

            // Start only after the Windows Forms message loop is active.
            Application.Idle += OnApplicationIdle;
        }

        private async void OnApplicationIdle(object sender, EventArgs e)
        {
            Application.Idle -= OnApplicationIdle;
            await StartOrOpenAsync(false);
        }

        private async Task StartOrOpenAsync(bool restart)
        {
            if (_operationInProgress)
                return;

            _operationInProgress = true;
            _openItem.Enabled = false;
            _restartItem.Enabled = false;

            try
            {
                if (restart)
                    _launcher.Stop();

                string error = await _launcher.OpenAsync();
                if (!string.IsNullOrWhiteSpace(error))
                {
                    MessageBox.Show(
                        error,
                        "Student Performance Predictor",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                else
                {
                    _trayIcon.BalloonTipTitle = "Student Performance Predictor";
                    _trayIcon.BalloonTipText = "Веб-кабинет открыт в браузере. Сервер работает в фоновом режиме.";
                    _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
                    _trayIcon.ShowBalloonTip(2500);
                }
            }
            finally
            {
                _operationInProgress = false;
                _openItem.Enabled = true;
                _restartItem.Enabled = true;
            }
        }

        protected override void ExitThreadCore()
        {
            Application.Idle -= OnApplicationIdle;

            _launcher.Dispose();

            _trayIcon.Visible = false;
            if (_trayIcon.ContextMenuStrip != null)
                _trayIcon.ContextMenuStrip.Dispose();
            _trayIcon.Dispose();

            base.ExitThreadCore();
        }
    }
}
