using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Окно повторной проверки устойчивости математических моделей.
    /// </summary>
    public sealed class AcademicRobustnessForm : Form
    {
        private readonly Color _background = Color.FromArgb(245, 247, 252);
        private readonly Color _card = Color.White;
        private readonly Color _accent = Color.FromArgb(41, 98, 163);
        private readonly Color _text = Color.FromArgb(35, 42, 55);
        private readonly Color _muted = Color.FromArgb(105, 115, 130);

        private Button _runButton;
        private Button _exportButton;
        private Button _independentValidationButton;
        private ProgressBar _progressBar;
        private Label _statusLabel;
        private Label _resultLabel;
        private DataGridView _summaryGrid;
        private DataGridView _sensitivityGrid;
        private DataGridView _detailsGrid;
        private PictureBox _maeChart;
        private PictureBox _rmseChart;
        private PictureBox _r2Chart;
        private AcademicRobustnessResult _result;
        private CancellationTokenSource _runCancellation;

        public AcademicRobustnessForm()
        {
            Text = "Проверка устойчивости математических моделей";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1180, 850);
            MinimumSize = new Size(980, 700);
            BackColor = _background;
            Font = new Font("Segoe UI", 9f);
            BuildInterface();
            FormClosing += AcademicRobustnessForm_FormClosing;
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 105f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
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
                Text = "Проверка устойчивости моделей",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                Location = new Point(22, 12),
                Size = new Size(750, 30)
            };
            header.Controls.Add(title);

            Label subtitle = new Label
            {
                Text = "Повторные испытания на разных Seed, статистика разброса, анализ FastForest и PDF-отчёт",
                ForeColor = Color.FromArgb(225, 235, 248),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24, 49),
                Size = new Size(1000, 22),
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
                Location = new Point(18, 14),
                Size = new Size(220, 38),
                BackColor = _accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _runButton.FlatAppearance.BorderSize = 0;
            _runButton.Click += RunButton_Click;
            commandPanel.Controls.Add(_runButton);

            _exportButton = new Button
            {
                Text = "📄  Сформировать PDF",
                Location = new Point(250, 14),
                Size = new Size(220, 38),
                BackColor = Color.FromArgb(54, 140, 105),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Enabled = false
            };
            _exportButton.FlatAppearance.BorderSize = 0;
            _exportButton.Click += ExportButton_Click;
            commandPanel.Controls.Add(_exportButton);

            _independentValidationButton = new Button
            {
                Text = "🧪  Независимая проверка FastForest 200/50",
                Location = new Point(18, 60),
                Size = new Size(452, 30),
                BackColor = Color.FromArgb(74, 112, 145),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _independentValidationButton.FlatAppearance.BorderSize = 0;
            _independentValidationButton.Click += IndependentValidationButton_Click;
            commandPanel.Controls.Add(_independentValidationButton);

            _progressBar = new ProgressBar
            {
                Location = new Point(490, 20),
                Size = new Size(630, 15),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            commandPanel.Controls.Add(_progressBar);

            _statusLabel = new Label
            {
                Text = "Проверка ещё не запускалась. Для выполнения потребуется 40 вычислительных прогонов.",
                Location = new Point(490, 43),
                Size = new Size(650, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = _muted,
                Font = new Font("Segoe UI", 8.5f),
                AutoEllipsis = true
            };
            commandPanel.Controls.Add(_statusLabel);

            _resultLabel = new Label
            {
                Text = "Параметры: 5 Seed (42, 123, 456, 789, 2026), 2500 наблюдений, разбиение 80/20.",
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

            TabPage summaryPage = new TabPage("Сводная таблица") { BackColor = _background };
            TabPage sensitivityPage = new TabPage("Параметры FastForest") { BackColor = _background };
            TabPage chartsPage = new TabPage("Графики") { BackColor = _background };
            TabPage detailsPage = new TabPage("Результаты по Seed") { BackColor = _background };
            tabs.TabPages.AddRange(new[] { summaryPage, sensitivityPage, chartsPage, detailsPage });

            BuildSummaryPage(summaryPage);
            BuildSensitivityPage(sensitivityPage);
            BuildChartsPage(chartsPage);
            BuildDetailsPage(detailsPage);
        }

        private void BuildSummaryPage(TabPage page)
        {
            Label note = CreateTabNote(
                "Для каждого сценария показаны средние MAE, RMSE и R² по пяти независимым запускам. Формат ячейки: среднее ± стандартное отклонение.");
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(note, 0, 0);

            _summaryGrid = CreateGrid();
            AddTextColumn(_summaryGrid, "Scenario", "Сценарий", 25);
            AddTextColumn(_summaryGrid, "Model", "Модель", 30);
            AddTextColumn(_summaryGrid, "MAE", "MAE: среднее ± SD", 15);
            AddTextColumn(_summaryGrid, "RMSE", "RMSE: среднее ± SD", 15);
            AddTextColumn(_summaryGrid, "R2", "R²: среднее ± SD", 15);
            _summaryGrid.Dock = DockStyle.Fill;
            layout.Controls.Add(_summaryGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildSensitivityPage(TabPage page)
        {
            Label note = CreateTabNote(
                "Анализ выполнен на нелинейном сценарии. Сначала меняется число деревьев при 25 листьях, затем число листьев при 200 деревьях. Остальные параметры фиксированы.");
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(note, 0, 0);

            _sensitivityGrid = CreateGrid();
            AddTextColumn(_sensitivityGrid, "Configuration", "Конфигурация", 27);
            AddTextColumn(_sensitivityGrid, "Trees", "Деревьев", 12);
            AddTextColumn(_sensitivityGrid, "Leaves", "Листьев", 12);
            AddTextColumn(_sensitivityGrid, "MinLeaf", "Мин. примеров в листе", 16);
            AddTextColumn(_sensitivityGrid, "MAE", "MAE: среднее ± SD", 15);
            AddTextColumn(_sensitivityGrid, "RMSE", "RMSE: среднее ± SD", 15);
            AddTextColumn(_sensitivityGrid, "R2", "R²: среднее ± SD", 15);
            _sensitivityGrid.Dock = DockStyle.Fill;
            layout.Controls.Add(_sensitivityGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildChartsPage(TabPage page)
        {
            Label note = CreateTabNote(
                "Столбцы показывают средние значения метрик, а вертикальные усики — одно стандартное отклонение. Для MAE и RMSE меньшие значения лучше; для R² большее значение обычно лучше. R² сравнивайте внутри одного сценария, а не между сценариями.");
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(note, 0, 0);

            TableLayoutPanel chartLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(8, 0, 8, 8),
                BackColor = _background
            };
            chartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333f));
            chartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333f));
            chartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.334f));
            layout.Controls.Add(chartLayout, 0, 1);
            page.Controls.Add(layout);

            _maeChart = CreateChartPictureBox();
            _rmseChart = CreateChartPictureBox();
            _r2Chart = CreateChartPictureBox();
            chartLayout.Controls.Add(_maeChart, 0, 0);
            chartLayout.Controls.Add(_rmseChart, 0, 1);
            chartLayout.Controls.Add(_r2Chart, 0, 2);
        }

        private void BuildDetailsPage(TabPage page)
        {
            Label note = CreateTabNote(
                "Полная таблица базового эксперимента: отдельные результаты каждого Seed для трёх моделей и трёх сценариев. Всего 45 строк.");
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(note, 0, 0);

            _detailsGrid = CreateGrid();
            AddTextColumn(_detailsGrid, "Scenario", "Сценарий", 24);
            AddTextColumn(_detailsGrid, "Seed", "Seed", 8);
            AddTextColumn(_detailsGrid, "Model", "Модель", 30);
            AddTextColumn(_detailsGrid, "Training", "Обучение", 10);
            AddTextColumn(_detailsGrid, "Test", "Тест", 8);
            AddTextColumn(_detailsGrid, "MAE", "MAE", 8);
            AddTextColumn(_detailsGrid, "RMSE", "RMSE", 8);
            AddTextColumn(_detailsGrid, "R2", "R²", 8);
            _detailsGrid.Dock = DockStyle.Fill;
            layout.Controls.Add(_detailsGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private TableLayoutPanel CreateTabLayout()
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = _background
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            return layout;
        }

        private Label CreateTabNote(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Top,
                Height = 50,
                Padding = new Padding(14, 8, 14, 4),
                ForeColor = _muted,
                BackColor = _background,
                AutoEllipsis = true
            };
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

        private static void AddTextColumn(DataGridView grid, string name, string header, float fillWeight)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                FillWeight = fillWeight,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }

        private PictureBox CreateChartPictureBox()
        {
            return new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                SizeMode = PictureBoxSizeMode.Zoom,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(2)
            };
        }

        private async void RunButton_Click(object sender, EventArgs e)
        {
            _runButton.Enabled = false;
            _exportButton.Enabled = false;
            _progressBar.Value = 0;
            _statusLabel.Text = "Подготовка повторных экспериментов...";
            _resultLabel.Text = "Выполняется 40 прогонов: 15 сравнительных и 25 проверок параметров FastForest.";
            _runCancellation = new CancellationTokenSource();

            try
            {
                IProgress<AcademicRobustnessProgress> progress =
                    new Progress<AcademicRobustnessProgress>(UpdateProgress);
                AcademicRobustnessService service = new AcademicRobustnessService();

                _result = await Task.Run(() => service.Run(progress, _runCancellation.Token));
                if (IsDisposed || Disposing)
                    return;
                DisplayResult(_result);
                _exportButton.Enabled = true;
                _statusLabel.Text = "Проверка завершена. Все " + _result.CompletedExperimentCount + " прогонов успешно завершены.";
                _resultLabel.Text = "Результаты рассчитаны " + _result.GeneratedAt.ToString("dd.MM.yyyy HH:mm") +
                    ". Использовано Seed: " + string.Join(", ", _result.Seeds) + ".";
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
                _statusLabel.Text = "Во время проверки возникла ошибка.";
                MessageBox.Show(
                    "Не удалось завершить проверку устойчивости:" + Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка эксперимента",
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
                    _runButton.Enabled = true;
            }
        }

        private void IndependentValidationButton_Click(object sender, EventArgs e)
        {
            using (AcademicIndependentValidationForm form = new AcademicIndependentValidationForm())
            {
                form.ShowDialog(this);
            }
        }

        private void AcademicRobustnessForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_runCancellation != null)
                _runCancellation.Cancel();
        }

        private void UpdateProgress(AcademicRobustnessProgress progress)
        {
            if (IsDisposed || Disposing || progress == null)
                return;

            int percent = progress.TotalRuns <= 0
                ? 0
                : (int)Math.Round(progress.CompletedRuns * 100.0 / progress.TotalRuns);
            _progressBar.Value = Math.Max(0, Math.Min(100, percent));
            _statusLabel.Text = progress.CompletedRuns + " из " + progress.TotalRuns + ": " + progress.Message;
        }

        private void DisplayResult(AcademicRobustnessResult result)
        {
            _summaryGrid.Rows.Clear();
            foreach (AcademicRobustnessSummary summary in result.Summaries)
            {
                AcademicMetricStatistics s = summary.Statistics;
                _summaryGrid.Rows.Add(
                    summary.ScenarioName,
                    summary.ModelName,
                    FormatMeanDeviation(s.MeanMAE, s.StandardDeviationMAE),
                    FormatMeanDeviation(s.MeanRMSE, s.StandardDeviationRMSE),
                    FormatMeanDeviation(s.MeanR2, s.StandardDeviationR2));
            }

            _sensitivityGrid.Rows.Clear();
            foreach (FastForestSensitivitySummary summary in result.FastForestSensitivity)
            {
                AcademicMetricStatistics s = summary.Statistics;
                _sensitivityGrid.Rows.Add(
                    "FastForest",
                    summary.NumberOfTrees,
                    summary.NumberOfLeaves,
                    summary.MinimumExampleCountPerLeaf,
                    FormatMeanDeviation(s.MeanMAE, s.StandardDeviationMAE),
                    FormatMeanDeviation(s.MeanRMSE, s.StandardDeviationRMSE),
                    FormatMeanDeviation(s.MeanR2, s.StandardDeviationR2));
            }

            _detailsGrid.Rows.Clear();
            foreach (AcademicRobustnessRunDetail detail in result.RunDetails)
            {
                _detailsGrid.Rows.Add(
                    detail.ScenarioName,
                    detail.Seed,
                    detail.ModelName,
                    detail.TrainingRecordCount,
                    detail.TestRecordCount,
                    detail.MAE.ToString("F4"),
                    detail.RMSE.ToString("F4"),
                    detail.R2.ToString("F4"));
            }

            ReplaceChart(_maeChart, AcademicRobustnessChartRenderer.RenderMae(result.Summaries, 1180, 245));
            ReplaceChart(_rmseChart, AcademicRobustnessChartRenderer.RenderRmse(result.Summaries, 1180, 245));
            ReplaceChart(_r2Chart, AcademicRobustnessChartRenderer.RenderR2(result.Summaries, 1180, 245));
        }

        private static string FormatMeanDeviation(double mean, double deviation)
        {
            return mean.ToString("F4") + " ± " + deviation.ToString("F4");
        }

        private static void ReplaceChart(PictureBox pictureBox, Image image)
        {
            Image previous = pictureBox.Image;
            pictureBox.Image = image;
            if (previous != null)
                previous.Dispose();
        }

        private void ExportButton_Click(object sender, EventArgs e)
        {
            if (_result == null)
                return;

            using (SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "PDF (*.pdf)|*.pdf",
                FileName = "Отчёт_устойчивость_моделей_" + DateTime.Now.ToString("yyyyMMdd_HHmm"),
                DefaultExt = "pdf",
                AddExtension = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    AcademicRobustnessPdfService.ExportToPdf(_result, dialog.FileName);
                    MessageBox.Show(
                        "PDF-отчёт сформирован и сохранён:" + Environment.NewLine + dialog.FileName,
                        "Готово",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    System.Diagnostics.Process.Start(dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Не удалось сформировать PDF-отчёт:" + Environment.NewLine + Environment.NewLine + ex.Message,
                        "Ошибка экспорта",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            DisposeChart(_maeChart);
            DisposeChart(_rmseChart);
            DisposeChart(_r2Chart);
            base.OnFormClosed(e);
        }

        private static void DisposeChart(PictureBox pictureBox)
        {
            if (pictureBox != null && pictureBox.Image != null)
            {
                pictureBox.Image.Dispose();
                pictureBox.Image = null;
            }
        }
    }
}
