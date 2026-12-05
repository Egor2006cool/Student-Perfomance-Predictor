using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Интерфейс пятиблочной кросс-валидации для выбранного сценария.
    /// </summary>
    public sealed class AcademicCrossValidationForm : Form
    {
        private readonly SyntheticAcademicScenario _scenario;
        private readonly Color _background = Color.FromArgb(245, 247, 252);
        private readonly Color _card = Color.White;
        private readonly Color _accent = Color.FromArgb(41, 98, 163);
        private readonly Color _text = Color.FromArgb(35, 42, 55);
        private readonly Color _muted = Color.FromArgb(105, 115, 130);

        private Button _runButton;
        private Button _cancelButton;
        private ProgressBar _progressBar;
        private Label _statusLabel;
        private Label _resultLabel;
        private DataGridView _summaryGrid;
        private DataGridView _detailsGrid;
        private RichTextBox _methodologyText;
        private CancellationTokenSource _runCancellation;

        public AcademicCrossValidationForm(SyntheticAcademicScenario scenario)
        {
            _scenario = scenario;
            Text = "Пятиблочная кросс-валидация";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1120, 760);
            MinimumSize = new Size(960, 650);
            BackColor = _background;
            Font = new Font("Segoe UI", 9f);
            BuildInterface();
            FormClosing += AcademicCrossValidationForm_FormClosing;
        }

        private void BuildInterface()
        {
            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = _background
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            Panel header = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _accent
            };
            root.Controls.Add(header, 0, 0);

            Label title = new Label
            {
                Text = "Пятиблочная кросс-валидация",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                Location = new Point(22, 10),
                Size = new Size(760, 31)
            };
            header.Controls.Add(title);

            Label subtitle = new Label
            {
                Text = "Сценарий: " + SyntheticAcademicDataGenerator.GetScenarioName(_scenario) +
                    ". Каждая запись один раз используется для проверки и четыре раза — для обучения.",
                ForeColor = Color.FromArgb(225, 235, 248),
                Font = new Font("Segoe UI", 8.8f),
                Location = new Point(24, 48),
                Size = new Size(1030, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            header.Controls.Add(subtitle);

            Panel commandPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _card
            };
            root.Controls.Add(commandPanel, 0, 1);

            _runButton = new Button
            {
                Text = "▶  Запустить проверку",
                Location = new Point(18, 12),
                Size = new Size(210, 38),
                BackColor = _accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _runButton.FlatAppearance.BorderSize = 0;
            _runButton.Click += RunButton_Click;
            commandPanel.Controls.Add(_runButton);

            _cancelButton = new Button
            {
                Text = "Остановить",
                Location = new Point(240, 12),
                Size = new Size(125, 38),
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = _text,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f),
                Cursor = Cursors.Hand,
                Enabled = false
            };
            _cancelButton.FlatAppearance.BorderSize = 0;
            _cancelButton.Click += (sender, args) =>
            {
                if (_runCancellation != null)
                    _runCancellation.Cancel();
            };
            commandPanel.Controls.Add(_cancelButton);

            _progressBar = new ProgressBar
            {
                Location = new Point(390, 18),
                Size = new Size(680, 15),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            commandPanel.Controls.Add(_progressBar);

            _statusLabel = new Label
            {
                Text = "Проверка ещё не запускалась. В каждом из пяти циклов будут проверены три метода; SDCA и FastForest обучаются заново.",
                Location = new Point(390, 42),
                Size = new Size(680, 30),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = _muted,
                Font = new Font("Segoe UI", 8.5f),
                AutoEllipsis = true
            };
            commandPanel.Controls.Add(_statusLabel);

            _resultLabel = new Label
            {
                Text = "Параметры: 2500 наблюдений, 5 блоков, 2000 записей для обучения и 500 для проверки в каждом цикле.",
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 6, 8, 0),
                ForeColor = _muted,
                BackColor = _background
            };
            root.Controls.Add(_resultLabel, 0, 2);

            TabControl tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9f),
                Padding = new Point(14, 5)
            };
            root.Controls.Add(tabs, 0, 3);

            TabPage summaryPage = new TabPage("Сводные результаты") { BackColor = _background };
            TabPage detailsPage = new TabPage("Результаты по блокам") { BackColor = _background };
            TabPage methodologyPage = new TabPage("Методика и ограничения") { BackColor = _background };
            tabs.TabPages.AddRange(new[] { summaryPage, detailsPage, methodologyPage });

            BuildSummaryPage(summaryPage);
            BuildDetailsPage(detailsPage);
            BuildMethodologyPage(methodologyPage);
        }

        private void BuildSummaryPage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout(
                "Средние значения метрик и выборочное стандартное отклонение по пяти проверочным блокам. Меньшие MAE и RMSE лучше; для R² обычно лучше более высокие значения.");
            _summaryGrid = CreateGrid();
            AddTextColumn(_summaryGrid, "Model", "Модель", 28);
            AddTextColumn(_summaryGrid, "Folds", "Блоков", 8);
            AddTextColumn(_summaryGrid, "MAE", "MAE: среднее ± SD", 16);
            AddTextColumn(_summaryGrid, "RMSE", "RMSE: среднее ± SD", 16);
            AddTextColumn(_summaryGrid, "R2", "R²: среднее ± SD", 16);
            AddTextColumn(_summaryGrid, "MAERange", "Диапазон MAE", 16);
            layout.Controls.Add(_summaryGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildDetailsPage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout(
                "В каждом блоке все три метода проверяются на одной и той же отложенной части. В таблице будет 15 строк: 5 блоков × 3 метода.");
            _detailsGrid = CreateGrid();
            AddTextColumn(_detailsGrid, "Fold", "Блок", 7);
            AddTextColumn(_detailsGrid, "Model", "Модель", 29);
            AddTextColumn(_detailsGrid, "Training", "Обучение", 10);
            AddTextColumn(_detailsGrid, "Test", "Проверка", 10);
            AddTextColumn(_detailsGrid, "MAE", "MAE", 14);
            AddTextColumn(_detailsGrid, "RMSE", "RMSE", 14);
            AddTextColumn(_detailsGrid, "R2", "R²", 14);
            layout.Controls.Add(_detailsGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildMethodologyPage(TabPage page)
        {
            _methodologyText = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = _card,
                ForeColor = _text,
                Font = new Font("Segoe UI", 10f),
                DetectUrls = false,
                WordWrap = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                Padding = new Padding(14),
                Text =
                    "Кросс-валидация пока не запускалась." + Environment.NewLine + Environment.NewLine +
                    "Набор данных случайно перемешивается с фиксированным FoldSeed и распределяется на пять блоков. " +
                    "В каждом цикле четыре блока используются для обучения, а оставшийся блок — для проверки. " +
                    "После пяти циклов каждая запись ровно один раз оказывается в проверочной части." +
                    Environment.NewLine + Environment.NewLine +
                    "В SDCA нормализация признаков обучается только на четырёх обучающих блоках текущего цикла. " +
                    "FastForest получает преобразование признаков, также подогнанное только на обучающей части. " +
                    "Экспертная формула не обучается и проверяется на тех же блоках." +
                    Environment.NewLine + Environment.NewLine +
                    "Среднее ± стандартное отклонение показывает средний результат и его разброс между блоками. " +
                    "Кросс-валидация оценивает устойчивость внутри заданного синтетического набора, но не заменяет " +
                    "проверку на новых реальных данных."
            };
            page.Padding = new Padding(12);
            page.Controls.Add(_methodologyText);
        }

        private TableLayoutPanel CreateTabLayout(string noteText)
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = _background,
                Padding = new Padding(8)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label note = new Label
            {
                Text = noteText,
                Dock = DockStyle.Fill,
                Padding = new Padding(8, 7, 8, 4),
                ForeColor = _muted,
                BackColor = _background,
                AutoEllipsis = true
            };
            layout.Controls.Add(note, 0, 0);
            return layout;
        }

        private DataGridView CreateGrid()
        {
            DataGridView grid = new DataGridView
            {
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = false,
                RowHeadersVisible = false,
                AutoGenerateColumns = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                EnableHeadersVisualStyles = false,
                BackgroundColor = _card,
                GridColor = Color.FromArgb(225, 230, 238),
                Font = new Font("Segoe UI", 9f),
                ForeColor = _text,
                Dock = DockStyle.Fill
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = _accent;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            grid.ColumnHeadersHeight = 38;
            grid.RowTemplate.Height = 34;
            grid.DefaultCellStyle.BackColor = _card;
            grid.DefaultCellStyle.ForeColor = _text;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(215, 230, 248);
            grid.DefaultCellStyle.SelectionForeColor = _text;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 249, 252);
            grid.DefaultCellStyle.Padding = new Padding(5, 0, 5, 0);
            return grid;
        }

        private static void AddTextColumn(
            DataGridView grid,
            string name,
            string header,
            float fillWeight)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                FillWeight = fillWeight,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }

        private async void RunButton_Click(object sender, EventArgs e)
        {
            _runButton.Enabled = false;
            _cancelButton.Enabled = true;
            _progressBar.Value = 0;
            _statusLabel.Text = "Подготовка пяти циклов обучения и проверки...";
            _resultLabel.Text = "Выполняется кросс-валидация. Каждая модель обучается заново в каждом цикле.";
            _runCancellation = new CancellationTokenSource();

            try
            {
                IProgress<AcademicCrossValidationProgress> progress =
                    new Progress<AcademicCrossValidationProgress>(UpdateProgress);
                AcademicCrossValidationService service =
                    new AcademicCrossValidationService(new AcademicCrossValidationOptions
                    {
                        Scenario = _scenario
                    });

                AcademicCrossValidationResult result = await Task.Run(
                    () => service.Run(progress, _runCancellation.Token),
                    _runCancellation.Token);

                if (IsDisposed || Disposing)
                    return;

                DisplayResult(result);
                _statusLabel.Text = "Проверка завершена. Обработано блоков: " + result.NumberOfFolds + ".";
                _resultLabel.Text =
                    "Сценарий: " + result.ScenarioName +
                    " | Наблюдений: " + result.TotalRecordCount +
                    " | Блоков: " + result.NumberOfFolds +
                    " | DataSeed: " + result.DataSeed +
                    " | FoldSeed: " + result.FoldSeed + ".";
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed && !Disposing)
                    _statusLabel.Text = "Выполнение остановлено.";
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing)
                    return;

                _statusLabel.Text = "Во время кросс-валидации возникла ошибка.";
                MessageBox.Show(
                    "Не удалось выполнить кросс-валидацию:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка кросс-валидации",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                if (_runCancellation != null)
                {
                    _runCancellation.Dispose();
                    _runCancellation = null;
                }

                if (!IsDisposed && !Disposing)
                {
                    _runButton.Enabled = true;
                    _cancelButton.Enabled = false;
                }
            }
        }

        private void UpdateProgress(AcademicCrossValidationProgress progress)
        {
            if (IsDisposed || Disposing || progress == null)
                return;

            int percentage = progress.TotalFolds > 0
                ? (int)Math.Round(progress.CompletedFolds * 100.0 / progress.TotalFolds)
                : 0;

            _progressBar.Value = Math.Max(0, Math.Min(100, percentage));
            _statusLabel.Text = progress.Message;
        }

        private void DisplayResult(AcademicCrossValidationResult result)
        {
            _summaryGrid.Rows.Clear();
            _detailsGrid.Rows.Clear();

            foreach (AcademicCrossValidationModelSummary summary in result.Summaries)
            {
                _summaryGrid.Rows.Add(
                    summary.ModelName,
                    summary.FoldCount,
                    FormatPair(summary.MeanMAE, summary.StandardDeviationMAE),
                    FormatPair(summary.MeanRMSE, summary.StandardDeviationRMSE),
                    FormatPair(summary.MeanR2, summary.StandardDeviationR2),
                    summary.MinimumMAE.ToString("F4") + " – " + summary.MaximumMAE.ToString("F4"));
            }

            foreach (AcademicCrossValidationFoldResult fold in result.Folds)
            {
                foreach (AcademicCrossValidationFoldMetric metric in fold.Metrics)
                {
                    _detailsGrid.Rows.Add(
                        metric.FoldNumber,
                        metric.ModelName,
                        metric.TrainingRecordCount,
                        metric.TestRecordCount,
                        metric.MAE.ToString("F4"),
                        metric.RMSE.ToString("F4"),
                        metric.R2.ToString("F4"));
                }
            }

            _methodologyText.Text = result.MethodologyNotice +
                Environment.NewLine + Environment.NewLine +
                "Интерпретация: для сравнения алгоритмов используйте метрики, рассчитанные на одних и тех же проверочных блоках. " +
                "Разброс между блоками показывает чувствительность к составу проверочной части; он не является доверительным интервалом " +
                "для качества на реальной популяции студентов.";
        }

        private static string FormatPair(double mean, double standardDeviation)
        {
            return mean.ToString("F4") + " ± " + standardDeviation.ToString("F4");
        }

        private void AcademicCrossValidationForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_runCancellation != null && !_runCancellation.IsCancellationRequested)
                _runCancellation.Cancel();
        }
    }
}