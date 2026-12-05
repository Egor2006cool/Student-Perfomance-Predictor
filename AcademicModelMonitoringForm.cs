using System;
using System.Drawing;
using System.Windows.Forms;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Описательный мониторинг сдвига входных признаков и ошибок по парной истории.
    /// </summary>
    public sealed class AcademicModelMonitoringForm : Form
    {
        private readonly DatabaseService _databaseService;
        private readonly AcademicModelMonitoringService _monitoringService;

        private readonly Color _background = Color.FromArgb(245, 247, 252);
        private readonly Color _card = Color.White;
        private readonly Color _accent = Color.FromArgb(41, 98, 163);
        private readonly Color _text = Color.FromArgb(35, 42, 55);
        private readonly Color _muted = Color.FromArgb(105, 115, 130);

        private Label _summaryLabel;
        private DataGridView _featureGrid;
        private DataGridView _errorGrid;
        private RichTextBox _methodologyText;

        public AcademicModelMonitoringForm(DatabaseService databaseService)
        {
            if (databaseService == null)
                throw new ArgumentNullException("databaseService");

            _databaseService = databaseService;
            _monitoringService = new AcademicModelMonitoringService();

            Text = "Мониторинг ошибок и входных данных";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1160, 780);
            MinimumSize = new Size(980, 660);
            BackColor = _background;
            Font = new Font("Segoe UI", 9f);

            BuildInterface();
            LoadMonitoring();
        }

        private void BuildInterface()
        {
            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = _background
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66f));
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
                Text = "Мониторинг модели",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                Location = new Point(22, 10),
                Size = new Size(650, 31)
            };
            header.Controls.Add(title);

            Label subtitle = new Label
            {
                Text = "Сравнение ранней и более поздней частей истории парных прогнозов",
                ForeColor = Color.FromArgb(225, 235, 248),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24, 48),
                Size = new Size(1000, 22)
            };
            header.Controls.Add(subtitle);

            _summaryLabel = new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 8, 10, 4),
                ForeColor = _text,
                BackColor = _card,
                Font = new Font("Segoe UI", 9f),
                Text = "Загрузка данных мониторинга..."
            };
            root.Controls.Add(_summaryLabel, 0, 1);

            TabControl tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9f),
                Padding = new Point(14, 5)
            };
            root.Controls.Add(tabs, 0, 2);

            TabPage featuresPage = new TabPage("Сдвиг входных признаков") { BackColor = _background };
            TabPage errorsPage = new TabPage("Ошибки прогнозов") { BackColor = _background };
            TabPage methodologyPage = new TabPage("Методика и ограничения") { BackColor = _background };
            tabs.TabPages.AddRange(new[] { featuresPage, errorsPage, methodologyPage });

            BuildFeaturePage(featuresPage);
            BuildErrorPage(errorsPage);
            BuildMethodologyPage(methodologyPage);
        }

        private void BuildFeaturePage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout(
                "Сравниваются средние значения основных признаков в ранней и поздней частях истории. SMD — стандартизированная разница средних; это описательный индикатор, а не формальный тест.");
            _featureGrid = CreateGrid();
            AddTextColumn(_featureGrid, "Feature", "Признак", 25);
            AddTextColumn(_featureGrid, "BaselineN", "Ранняя n", 9);
            AddTextColumn(_featureGrid, "RecentN", "Поздняя n", 9);
            AddTextColumn(_featureGrid, "BaselineMean", "Среднее раннее", 13);
            AddTextColumn(_featureGrid, "RecentMean", "Среднее позднее", 13);
            AddTextColumn(_featureGrid, "Difference", "Разница средних", 14);
            AddTextColumn(_featureGrid, "Smd", "SMD", 10);
            AddTextColumn(_featureGrid, "Status", "Статус", 15);
            layout.Controls.Add(_featureGrid, 0, 1);
            page.Controls.Add(layout);
        }

        private void BuildErrorPage(TabPage page)
        {
            TableLayoutPanel layout = CreateTabLayout(
                "Метрики рассчитаны только по парным случаям с внесённой фактической оценкой. В каждой временной части все три алгоритма проверяются на одних и тех же записях.");
            _errorGrid = CreateGrid();
            AddTextColumn(_errorGrid, "Model", "Алгоритм", 20);
            AddTextColumn(_errorGrid, "BaselineN", "Ранняя n", 7);
            AddTextColumn(_errorGrid, "RecentN", "Поздняя n", 7);
            AddTextColumn(_errorGrid, "BaselineMAE", "MAE раннее", 9);
            AddTextColumn(_errorGrid, "RecentMAE", "MAE позднее", 9);
            AddTextColumn(_errorGrid, "MAEChange", "Δ MAE", 8);
            AddTextColumn(_errorGrid, "BaselineRMSE", "RMSE раннее", 9);
            AddTextColumn(_errorGrid, "RecentRMSE", "RMSE позднее", 9);
            AddTextColumn(_errorGrid, "RMSEChange", "Δ RMSE", 8);
            AddTextColumn(_errorGrid, "BaselineBias", "Смещение раннее", 9);
            AddTextColumn(_errorGrid, "RecentBias", "Смещение позднее", 9);
            AddTextColumn(_errorGrid, "Status", "Статус", 8);
            layout.Controls.Add(_errorGrid, 0, 1);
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
                Text = "Мониторинг пока не рассчитан."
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
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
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
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = _text,
                Dock = DockStyle.Fill
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = _accent;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            grid.ColumnHeadersHeight = 42;
            grid.RowTemplate.Height = 36;
            grid.DefaultCellStyle.BackColor = _card;
            grid.DefaultCellStyle.ForeColor = _text;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(215, 230, 248);
            grid.DefaultCellStyle.SelectionForeColor = _text;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 249, 252);
            grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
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

        private void LoadMonitoring()
        {
            try
            {
                AcademicModelMonitoringResult result =
                    _monitoringService.Analyze(_databaseService.GetAllPairedForecasts());

                _summaryLabel.Text =
                    "Парных случаев: " + result.TotalCaseCount +
                    "  |  Ранняя часть: " + result.BaselineCaseCount +
                    " (ID " + FormatIdRange(result.BaselineFirstId, result.BaselineLastId) + ")" +
                    "  |  Поздняя часть: " + result.RecentCaseCount +
                    " (ID " + FormatIdRange(result.RecentFirstId, result.RecentLastId) + ")" +
                    "  |  С фактическими оценками: " + result.EvaluatedCaseCount +
                    " (ранняя: " + result.BaselineEvaluatedCount +
                    ", поздняя: " + result.RecentEvaluatedCount + ")";

                _featureGrid.Rows.Clear();
                foreach (AcademicFeatureShiftItem item in result.FeatureShifts)
                {
                    _featureGrid.Rows.Add(
                        item.FeatureName,
                        item.BaselineSampleCount,
                        item.RecentSampleCount,
                        FormatOptional(item.BaselineMean),
                        FormatOptional(item.RecentMean),
                        FormatOptional(item.MeanDifference, true),
                        FormatOptional(item.StandardizedMeanDifference, true),
                        item.IsAvailable ? "Рассчитано" : "Недостаточно данных");
                }

                _errorGrid.Rows.Clear();
                foreach (AcademicPredictionErrorTrend item in result.ErrorTrends)
                {
                    _errorGrid.Rows.Add(
                        item.ModelName,
                        item.BaselineSampleCount,
                        item.RecentSampleCount,
                        FormatOptional(item.BaselineMAE),
                        FormatOptional(item.RecentMAE),
                        FormatOptional(item.MAEChange, true),
                        FormatOptional(item.BaselineRMSE),
                        FormatOptional(item.RecentRMSE),
                        FormatOptional(item.RMSEChange, true),
                        FormatOptional(item.BaselineBias, true),
                        FormatOptional(item.RecentBias, true),
                        item.IsAvailable ? "Рассчитано" : "Недостаточно данных");
                }

                _methodologyText.Text = result.MethodologyNotice +
                    Environment.NewLine + Environment.NewLine +
                    "Интерпретация ошибок: MAE и RMSE — величина ошибки в баллах; положительное Δ означает рост ошибки в поздней части, " +
                    "отрицательное Δ — снижение. Смещение рассчитывается как факт − прогноз: положительное значение означает " +
                    "систематическую недооценку, отрицательное — переоценку." +
                    Environment.NewLine + Environment.NewLine +
                    "Данный экран не изменяет и не переобучает модели. При недостаточном числе записей ячейки остаются пустыми, " +
                    "а результат помечается как недостаточный для вывода.";
            }
            catch (Exception ex)
            {
                _summaryLabel.Text = "Не удалось выполнить мониторинг.";
                _methodologyText.Text = "Ошибка при чтении или анализе истории парных прогнозов:" +
                    Environment.NewLine + Environment.NewLine + ex.Message;
                MessageBox.Show(
                    "Не удалось выполнить мониторинг:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка мониторинга",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string FormatIdRange(int firstId, int lastId)
        {
            return firstId > 0 ? firstId + "–" + lastId : "—";
        }

        private static string FormatOptional(double? value, bool signed = false)
        {
            if (!value.HasValue)
                return "—";

            return signed
                ? value.Value.ToString("+0.0000;-0.0000;0.0000")
                : value.Value.ToString("F4");
        }
    }
}