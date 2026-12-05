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
    /// Окно независимой проверки выбранной конфигурации FastForest на новых Seed.
    /// </summary>
    public sealed class AcademicIndependentValidationForm : Form
    {
        private readonly Color _background = Color.FromArgb(245, 247, 252);
        private readonly Color _card = Color.White;
        private readonly Color _accent = Color.FromArgb(41, 98, 163);
        private readonly Color _text = Color.FromArgb(35, 42, 55);
        private readonly Color _muted = Color.FromArgb(105, 115, 130);

        private Button _runButton;
        private Button _exportButton;
        private ProgressBar _progressBar;
        private Label _statusLabel;
        private Label _resultLabel;
        private DataGridView _summaryGrid;
        private DataGridView _detailsGrid;
        private PictureBox _maeChart;
        private PictureBox _rmseChart;
        private PictureBox _r2Chart;
        private AcademicIndependentValidationResult _result;
        private CancellationTokenSource _runCancellation;

        public AcademicIndependentValidationForm()
        {
            Text = "Независимая проверка FastForest";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1160, 800);
            MinimumSize = new Size(980, 680);
            BackColor = _background;
            Font = new Font("Segoe UI", 9f);
            BuildInterface();
            FormClosing += IndependentValidationForm_FormClosing;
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 105f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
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
                Text = "Независимая проверка выбранной модели",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                Location = new Point(22, 10),
                Size = new Size(850, 30)
            };
            header.Controls.Add(title);

            Label subtitle = new Label
            {
                Text = "5 новых наборов данных (DataSeed) · единый SplitSeed = 42 · нелинейный сценарий",
                ForeColor = Color.FromArgb(225, 235, 248),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24, 47),
                Size = new Size(1050, 22),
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
                Text = "Проверка ещё не запускалась. Будут созданы 5 наборов данных; каждая из 3 моделей будет оценена на каждом наборе.",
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
                Text = "DataSeed (новые данные): 31415, 27182, 65537, 1000003, 2027. SplitSeed (разбиение): 42. FastForest: 200 деревьев / 50 листьев; 2500 наблюдений; тест 20%.",
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 6, 8, 0),
                ForeColor = _muted,
                BackColor = _background,
                AutoEllipsis = true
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
            TabPage chartsPage = new TabPage("Графики") { BackColor = _background };
            TabPage detailsPage = new TabPage("По наборам данных") { BackColor = _background };
            tabs.TabPages.AddRange(new[] { summaryPage, chartsPage, detailsPage });

            BuildSummaryPage(summaryPage);
            BuildChartsPage(chartsPage);
            BuildDetailsPage(detailsPage);
        }

        private void BuildSummaryPage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(CreateTabNote(
                "Сводка по пяти новым синтетическим наборам (разные DataSeed). SplitSeed = 42 фиксирован во всех запусках. Метрики: среднее ± выборочное стандартное отклонение."), 0, 0);

            _summaryGrid = CreateGrid();
            AddTextColumn(_summaryGrid, "Model", "Модель", 30);
            AddTextColumn(_summaryGrid, "MAE", "MAE: среднее ± SD", 23);
            AddTextColumn(_summaryGrid, "RMSE", "RMSE: среднее ± SD", 23);
            AddTextColumn(_summaryGrid, "R2", "R²: среднее ± SD", 23);
            _summaryGrid.Dock = DockStyle.Fill;
            layout.Controls.Add(_summaryGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildChartsPage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(CreateTabNote(
                "Пять новых наборов задаются разными DataSeed; SplitSeed = 42 остаётся неизменным. Усики показывают ± одно стандартное отклонение."), 0, 0);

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

            _maeChart = CreateChartPictureBox();
            _rmseChart = CreateChartPictureBox();
            _r2Chart = CreateChartPictureBox();
            chartLayout.Controls.Add(_maeChart, 0, 0);
            chartLayout.Controls.Add(_rmseChart, 0, 1);
            chartLayout.Controls.Add(_r2Chart, 0, 2);
            layout.Controls.Add(chartLayout, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildDetailsPage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout();
            layout.Controls.Add(CreateTabNote(
                "DataSeed задаёт новый набор данных; SplitSeed = 42 фиксирует разбиение во всех повторах. Внутри каждого набора все три модели оцениваются на одной тестовой части."), 0, 0);

            _detailsGrid = CreateGrid();
            AddTextColumn(_detailsGrid, "DataSeed", "DataSeed (данные)", 14);
            AddTextColumn(_detailsGrid, "SplitSeed", "SplitSeed (разбиение)", 14);
            AddTextColumn(_detailsGrid, "Model", "Модель", 26);
            AddTextColumn(_detailsGrid, "Train", "Обучение", 11);
            AddTextColumn(_detailsGrid, "Test", "Тест", 9);
            AddTextColumn(_detailsGrid, "MAE", "MAE", 10);
            AddTextColumn(_detailsGrid, "RMSE", "RMSE", 10);
            AddTextColumn(_detailsGrid, "R2", "R²", 10);
            _detailsGrid.Dock = DockStyle.Fill;
            layout.Controls.Add(_detailsGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private static TableLayoutPanel CreateTabLayout()
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.FromArgb(245, 247, 252),
                Padding = new Padding(10)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            return layout;
        }

        private Label CreateTabNote(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                ForeColor = _muted,
                BackColor = Color.White,
                Padding = new Padding(12, 8, 12, 5),
                Font = new Font("Segoe UI", 8.5f),
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private DataGridView CreateGrid()
        {
            DataGridView grid = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = false,
                ReadOnly = true,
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

        private static PictureBox CreateChartPictureBox()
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
            _statusLabel.Text = "Подготовка пяти новых наборов данных...";
            _resultLabel.Text = "Создаются 5 новых наборов данных с разными DataSeed; SplitSeed зафиксирован в 42.";
            _runCancellation = new CancellationTokenSource();

            try
            {
                IProgress<AcademicRobustnessProgress> progress =
                    new Progress<AcademicRobustnessProgress>(UpdateProgress);
                AcademicIndependentValidationService service = new AcademicIndependentValidationService();

                _result = await Task.Run(() => service.Run(progress, _runCancellation.Token));
                if (IsDisposed || Disposing)
                    return;

                DisplayResult(_result);
                _exportButton.Enabled = true;
                _statusLabel.Text = "Независимая проверка завершена. Обработано DataSeed: " + _result.Seeds.Count + ".";
                _resultLabel.Text = "Результаты рассчитаны " + _result.GeneratedAt.ToString("dd.MM.yyyy HH:mm") +
                    ". DataSeed (новые данные): " + string.Join(", ", _result.Seeds) +
                    ". SplitSeed (разбиение) = " + _result.SplitSeed +
                    ". FastForest: " + _result.FastForestNumberOfTrees + " деревьев, " +
                    _result.FastForestNumberOfLeaves + " листьев.";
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
                    "Не удалось завершить независимую проверку:" + Environment.NewLine + Environment.NewLine + ex.Message,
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

        private void UpdateProgress(AcademicRobustnessProgress progress)
        {
            if (IsDisposed || Disposing || progress == null)
                return;

            int percent = progress.TotalRuns <= 0
                ? 0
                : (int)Math.Round(progress.CompletedRuns * 100.0 / progress.TotalRuns);
            _progressBar.Value = Math.Max(0, Math.Min(100, percent));
            _statusLabel.Text = progress.CompletedRuns + " из " + progress.TotalRuns + ": " +
                (progress.Message ?? string.Empty).Replace("Seed=", "DataSeed=");
        }

        private void DisplayResult(AcademicIndependentValidationResult result)
        {
            _summaryGrid.Rows.Clear();
            foreach (AcademicRobustnessSummary summary in result.Summaries)
            {
                AcademicMetricStatistics s = summary.Statistics;
                _summaryGrid.Rows.Add(
                    summary.ModelName,
                    FormatMeanDeviation(s.MeanMAE, s.StandardDeviationMAE),
                    FormatMeanDeviation(s.MeanRMSE, s.StandardDeviationRMSE),
                    FormatMeanDeviation(s.MeanR2, s.StandardDeviationR2));
            }

            _detailsGrid.Rows.Clear();
            foreach (AcademicRobustnessRunDetail detail in result.RunDetails)
            {
                _detailsGrid.Rows.Add(
                    detail.Seed, // В этой проверке Seed в деталях — это DataSeed.
                    result.SplitSeed,
                    detail.ModelName,
                    detail.TrainingRecordCount,
                    detail.TestRecordCount,
                    detail.MAE.ToString("F4"),
                    detail.RMSE.ToString("F4"),
                    detail.R2.ToString("F4"));
            }

            ReplaceChart(_maeChart,
                AcademicIndependentValidationChartRenderer.RenderMae(result.Summaries, 1100, 220));
            ReplaceChart(_rmseChart,
                AcademicIndependentValidationChartRenderer.RenderRmse(result.Summaries, 1100, 220));
            ReplaceChart(_r2Chart,
                AcademicIndependentValidationChartRenderer.RenderR2(result.Summaries, 1100, 220));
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
                FileName = "Отчёт_независимая_проверка_" + DateTime.Now.ToString("yyyyMMdd_HHmm"),
                DefaultExt = "pdf",
                AddExtension = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    AcademicRobustnessPdfService.ExportIndependentValidationToPdf(_result, dialog.FileName);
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

        private void IndependentValidationForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_runCancellation != null)
                _runCancellation.Cancel();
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
