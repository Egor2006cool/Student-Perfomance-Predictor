using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Отдельное окно для попарного сравнения трёх алгоритмов
    /// на одинаковых исходных данных и фактических результатах.
    /// </summary>
    public class PairedForecastForm : Form
    {
        private readonly DatabaseService _dbService;
        private readonly MLService _mlService;
        private readonly PairedForecastEvaluationService _evaluationService;
        private readonly StudentInput _currentInput;
        private readonly bool _isDarkTheme;

        private DataGridView _dgvRecords;
        private DataGridView _dgvMetrics;
        private NumericUpDown _nudActualGrade;
        private Button _btnSaveCurrent;
        private Button _btnSaveActual;
        private Button _btnClearActual;
        private Button _btnDelete;
        private Label _lblCurrentInput;
        private Label _lblSummary;
        private ToolTip _toolTip;

        private Color BgMain => _isDarkTheme
            ? Color.FromArgb(7, 12, 31)
            : Color.FromArgb(244, 247, 252);

        private Color BgCard => _isDarkTheme
            ? Color.FromArgb(13, 25, 55)
            : Color.White;

        private Color TextPrimary => _isDarkTheme
            ? Color.FromArgb(239, 244, 255)
            : Color.FromArgb(25, 38, 58);

        private Color TextSecondary => _isDarkTheme
            ? Color.FromArgb(139, 154, 184)
            : Color.FromArgb(91, 105, 126);

        private Color BorderColor => _isDarkTheme
            ? Color.FromArgb(24, 42, 79)
            : Color.FromArgb(220, 227, 237);

        private Color HeaderColor => _isDarkTheme
            ? Color.FromArgb(28, 43, 66)
            : Color.FromArgb(40, 77, 132);

        public PairedForecastForm(
            DatabaseService databaseService,
            MLService mlService,
            StudentInput currentInput,
            bool isDarkTheme)
        {
            if (databaseService == null)
                throw new ArgumentNullException("databaseService");
            if (mlService == null)
                throw new ArgumentNullException("mlService");

            _dbService = databaseService;
            _mlService = mlService;
            _evaluationService = new PairedForecastEvaluationService();
            _currentInput = currentInput == null ? null : CopyInput(currentInput);
            _isDarkTheme = isDarkTheme;

            BuildForm();
            RefreshData();
        }

        private void BuildForm()
        {
            Text = "Попарное сравнение алгоритмов";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1160, 840);
            MinimumSize = new Size(1040, 720);
            BackColor = BgMain;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(18),
                BackColor = BgMain
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 142));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
            Controls.Add(root);

            _toolTip = new ToolTip
            {
                AutoPopDelay = 16000,
                InitialDelay = 450,
                ReshowDelay = 150,
                ShowAlways = true
            };

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildRecordsCard(), 0, 1);
            root.Controls.Add(BuildMetricsCard(), 0, 2);
            root.Controls.Add(BuildFooter(), 0, 3);
        }

        private Control BuildHeader()
        {
            var panel = CreateCard();
            panel.Dock = DockStyle.Fill;
            panel.Padding = new Padding(16, 10, 16, 10);

            var title = new Label
            {
                Text = "Попарное сравнение трёх алгоритмов",
                Dock = DockStyle.Top,
                Height = 28,
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            };

            _btnSaveCurrent = CreateButton(
                "Рассчитать и сохранить три прогноза",
                Color.FromArgb(39, 93, 255));
            _btnSaveCurrent.Dock = DockStyle.Bottom;
            _btnSaveCurrent.Height = 34;
            _btnSaveCurrent.Enabled = _currentInput != null;
            _btnSaveCurrent.Click += BtnSaveCurrent_Click;
            _toolTip.SetToolTip(_btnSaveCurrent,
                "Создаёт новый сравнительный случай. Для одного набора исходных данных рассчитываются прогнозы экспертной формулы, SDCA и FastForest. Фактическая оценка на этом шаге не задаётся.");

            _lblCurrentInput = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 8.5f),
                Text = _currentInput == null
                    ? "Назначение: сравнить три алгоритма на одинаковых входных данных. Сначала выполните обычный прогноз на главном экране."
                    : "Назначение: один и тот же набор показателей передаётся всем трём алгоритмам.\r\n" +
                      "Последний рассчитанный набор: " + BuildInputDescription(_currentInput)
            };
            panel.Controls.Add(_btnSaveCurrent);
            panel.Controls.Add(_lblCurrentInput);
            panel.Controls.Add(title);

            return panel;
        }

        private Control BuildRecordsCard()
        {
            var panel = CreateCard();
            panel.Dock = DockStyle.Fill;
            panel.Padding = new Padding(12);

            var title = new Label
            {
                Text = "Сохранённые сравнительные случаи",
                Dock = DockStyle.Top,
                Height = 26,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            };

            var description = new Label
            {
                Text = "Одна строка — один студент за один период. Все три прогноза рассчитаны по одному набору исходных показателей; фактическую оценку вносят позже.",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _dgvRecords = CreateGrid();
            _dgvRecords.Dock = DockStyle.Fill;
            _dgvRecords.Columns.Add(CreateTextColumn("Id", "ID", 42));
            _dgvRecords.Columns.Add(CreateTextColumn("Student", "Студент", 130));
            _dgvRecords.Columns.Add(CreateTextColumn("CreatedAt", "Дата создания", 125));
            _dgvRecords.Columns.Add(CreateTextColumn("Expert", "Экспертная формула", 120));
            _dgvRecords.Columns.Add(CreateTextColumn("Sdca", "SDCA", 85));
            _dgvRecords.Columns.Add(CreateTextColumn("Forest", "FastForest", 90));
            _dgvRecords.Columns.Add(CreateTextColumn("Actual", "Факт (0–10)", 105));
            _dgvRecords.Columns["Id"].ToolTipText = "Внутренний номер сравнительной записи.";
            _dgvRecords.Columns["Student"].ToolTipText = "Имя студента, указанное при создании прогноза.";
            _dgvRecords.Columns["CreatedAt"].ToolTipText = "Дата и время, когда были рассчитаны три прогноза.";
            _dgvRecords.Columns["Expert"].ToolTipText = "Прогноз по экспертной взвешенной формуле.";
            _dgvRecords.Columns["Sdca"].ToolTipText = "Прогноз модели линейной регрессии SDCA.";
            _dgvRecords.Columns["Forest"].ToolTipText = "Прогноз модели случайного леса FastForest.";
            _dgvRecords.Columns["Actual"].ToolTipText = "Фактическая итоговая оценка. Пока она не внесена, случай не участвует в расчёте внешних метрик.";
            _dgvRecords.SelectionChanged += DgvRecords_SelectionChanged;

            panel.Controls.Add(_dgvRecords);
            panel.Controls.Add(description);
            panel.Controls.Add(title);

            return panel;
        }

        private Control BuildMetricsCard()
        {
            var panel = CreateCard();
            panel.Dock = DockStyle.Fill;
            panel.Padding = new Padding(12);

            var title = new Label
            {
                Text = "Качество прогнозов на общей фактической выборке",
                Dock = DockStyle.Top,
                Height = 26,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            };

            var description = new Label
            {
                Text = "В расчёт попадают только случаи с внесённой фактической оценкой. Для всех алгоритмов используются одни и те же случаи, поэтому N в трёх строках совпадает.",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _dgvMetrics = CreateGrid();
            _dgvMetrics.Dock = DockStyle.Fill;
            _dgvMetrics.Columns.Add(CreateTextColumn("Algorithm", "Алгоритм", 190));
            _dgvMetrics.Columns.Add(CreateTextColumn("N", "N", 48));
            _dgvMetrics.Columns.Add(CreateTextColumn("MAE", "MAE ↓", 90));
            _dgvMetrics.Columns.Add(CreateTextColumn("RMSE", "RMSE ↓", 90));
            _dgvMetrics.Columns.Add(CreateTextColumn("R2", "R²", 90));
            _dgvMetrics.Columns["N"].ToolTipText = "Количество сравнительных случаев с фактической оценкой. Оно одинаковое для всех трёх алгоритмов.";
            _dgvMetrics.Columns["MAE"].ToolTipText = "MAE — средняя абсолютная ошибка в баллах: среднее значение модуля разницы между прогнозом и фактом. Чем меньше, тем лучше.";
            _dgvMetrics.Columns["RMSE"].ToolTipText = "RMSE — корень из средней квадратичной ошибки. Сильнее учитывает крупные ошибки. Чем меньше, тем лучше.";
            _dgvMetrics.Columns["R2"].ToolTipText = "R² — коэффициент детерминации: 1 означает идеальное совпадение, 0 — качество на уровне прогноза средним фактическим значением, отрицательное значение — хуже такого ориентира. Не определяется при одном наблюдении или одинаковых фактических оценках.";

            panel.Controls.Add(_dgvMetrics);
            panel.Controls.Add(description);
            panel.Controls.Add(title);

            return panel;
        }

        private Control BuildFooter()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 2,
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _lblSummary = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = TextSecondary,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.2f),
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Выберите сравнительную запись. Внесите фактическую итоговую оценку за тот же период, чтобы добавить случай в расчёт метрик."
            };
            layout.Controls.Add(_lblSummary, 0, 0);
            layout.SetColumnSpan(_lblSummary, 2);

            var inputPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 3, 0, 0),
                Margin = new Padding(0)
            };

            var actualLabel = new Label
            {
                Text = "Фактическая оценка:",
                Size = new Size(137, 30),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(2, 0, 3, 0)
            };
            inputPanel.Controls.Add(actualLabel);

            _nudActualGrade = new NumericUpDown
            {
                Size = new Size(82, 28),
                Minimum = 0,
                Maximum = 10,
                DecimalPlaces = 2,
                Increment = 0.1M,
                TextAlign = HorizontalAlignment.Center,
                BackColor = BgCard,
                ForeColor = TextPrimary,
                Margin = new Padding(0, 1, 0, 0)
            };
            inputPanel.Controls.Add(_nudActualGrade);
            _toolTip.SetToolTip(_nudActualGrade,
                "Введите реальную итоговую оценку студента за тот же учебный период, по которому были рассчитаны прогнозы. Допустимый диапазон: 0–10. Не вводите сюда прогнозное значение.");
            layout.Controls.Add(inputPanel, 0, 1);

            var actionsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 3, 0, 0),
                Margin = new Padding(0)
            };

            _btnSaveActual = CreateButton("Сохранить факт", Color.FromArgb(42, 150, 115));
            _btnSaveActual.Size = new Size(128, 32);
            _btnSaveActual.Enabled = false;
            _btnSaveActual.Margin = new Padding(3, 0, 4, 0);
            _btnSaveActual.Click += BtnSaveActual_Click;
            _toolTip.SetToolTip(_btnSaveActual,
                "Сохраняет введённую фактическую оценку для выбранного случая и пересчитывает MAE, RMSE и R² всех трёх алгоритмов.");
            actionsPanel.Controls.Add(_btnSaveActual);

            _btnClearActual = CreateButton("Очистить факт", Color.FromArgb(110, 117, 130));
            _btnClearActual.Size = new Size(112, 32);
            _btnClearActual.Enabled = false;
            _btnClearActual.Margin = new Padding(3, 0, 4, 0);
            _btnClearActual.Click += BtnClearActual_Click;
            _toolTip.SetToolTip(_btnClearActual,
                "Удаляет только фактическую оценку выбранного случая. Три сохранённых прогноза остаются в таблице, но этот случай перестаёт участвовать в расчёте метрик.");
            actionsPanel.Controls.Add(_btnClearActual);

            var btnRefresh = CreateButton("Обновить", Color.FromArgb(39, 93, 255));
            btnRefresh.Size = new Size(92, 32);
            btnRefresh.Margin = new Padding(3, 0, 4, 0);
            btnRefresh.Click += (sender, args) => RefreshData(GetSelectedId());
            _toolTip.SetToolTip(btnRefresh, "Повторно загружает сравнительные записи из базы данных и пересчитывает метрики.");
            actionsPanel.Controls.Add(btnRefresh);

            _btnDelete = CreateButton("Удалить случай", Color.FromArgb(190, 65, 65));
            _btnDelete.Size = new Size(126, 32);
            _btnDelete.Enabled = false;
            _btnDelete.Margin = new Padding(3, 0, 4, 0);
            _btnDelete.Click += BtnDelete_Click;
            _toolTip.SetToolTip(_btnDelete,
                "Полностью удаляет выбранный сравнительный случай: исходные данные, три прогноза и фактическую оценку. Обычная история прогнозов не затрагивается.");
            actionsPanel.Controls.Add(_btnDelete);

            layout.Controls.Add(actionsPanel, 1, 1);
            return layout;
        }

        private Panel CreateCard()
        {
            return new Panel
            {
                BackColor = BgCard,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 10)
            };
        }

        private Button CreateButton(string text, Color backColor)
        {
            var button = new Button
            {
                Text = text,
                BackColor = backColor,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        private DataGridView CreateGrid()
        {
            var grid = new DataGridView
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
                BackgroundColor = BgCard,
                GridColor = BorderColor,
                Font = new Font("Segoe UI", 9f),
                ForeColor = TextPrimary
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = HeaderColor;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            grid.ColumnHeadersHeight = 34;
            grid.RowTemplate.Height = 34;
            grid.DefaultCellStyle.BackColor = BgCard;
            grid.DefaultCellStyle.ForeColor = TextPrimary;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(41, 98, 163);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.AlternatingRowsDefaultCellStyle.BackColor = _isDarkTheme
                ? Color.FromArgb(33, 33, 52)
                : Color.FromArgb(248, 250, 255);
            return grid;
        }

        private static DataGridViewTextBoxColumn CreateTextColumn(
            string name,
            string header,
            float fillWeight)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                FillWeight = fillWeight,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
        }

        private void BtnSaveCurrent_Click(object sender, EventArgs e)
        {
            if (_currentInput == null)
                return;

            try
            {
                PairedPredictionSet predictions = _mlService.PredictAllAlgorithms(_currentInput);
                int id = _dbService.SavePairedForecast(_currentInput, predictions);

                RefreshData(id);
                MessageBox.Show(
                    "Сравнительный случай сохранён. Для него рассчитаны прогнозы всех трёх алгоритмов.",
                    "Сравнение сохранено",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось сохранить сравнительные прогнозы:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка сравнения",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void BtnSaveActual_Click(object sender, EventArgs e)
        {
            int id = GetSelectedId();
            if (id <= 0)
            {
                MessageBox.Show("Сначала выберите сравнительную запись.",
                    "Нет выбранной записи", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                _dbService.RecordPairedActualFinalGrade(id, (float)_nudActualGrade.Value);
                RefreshData(id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось сохранить фактическую оценку:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка сохранения",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void BtnClearActual_Click(object sender, EventArgs e)
        {
            int id = GetSelectedId();
            if (id <= 0)
                return;

            DialogResult answer = MessageBox.Show(
                "Очистить фактическую оценку выбранной сравнительной записи? Три прогноза останутся сохранёнными.",
                "Подтверждение",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer != DialogResult.Yes)
                return;

            try
            {
                _dbService.ClearPairedActualFinalGrade(id);
                RefreshData(id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось очистить фактическую оценку:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void BtnDelete_Click(object sender, EventArgs e)
        {
            int id = GetSelectedId();
            if (id <= 0)
            {
                MessageBox.Show(
                    "Сначала выберите сравнительную запись.",
                    "Нет выбранной записи",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            PairedForecastRecord record = _dbService.GetPairedForecastById(id);
            if (record == null)
            {
                MessageBox.Show(
                    "Выбранная запись уже отсутствует. Обновите список.",
                    "Запись не найдена",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                RefreshData();
                return;
            }

            string studentName = record.Input == null || string.IsNullOrWhiteSpace(record.Input.StudentName)
                ? "Студент"
                : record.Input.StudentName;

            DialogResult answer = MessageBox.Show(
                "Полностью удалить сравнительный случай №" + id + " (" + studentName + ")?" +
                Environment.NewLine + Environment.NewLine +
                "Будут удалены исходные данные, все три прогноза и фактическая оценка. Это действие нельзя отменить.",
                "Подтверждение удаления",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes)
                return;

            try
            {
                _dbService.DeletePairedForecast(id);
                RefreshData();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось удалить сравнительную запись:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка удаления",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void RefreshData(int selectedId = -1)
        {
            try
            {
                List<PairedForecastRecord> records = _dbService.GetAllPairedForecasts();
                _dgvRecords.Rows.Clear();

                foreach (PairedForecastRecord record in records)
                {
                    int rowIndex = _dgvRecords.Rows.Add(
                        record.Id,
                        record.Input == null ? "Студент" : record.Input.StudentName,
                        record.CreatedAt,
                        record.ExpertFormulaPrediction.ToString("F2", CultureInfo.CurrentCulture),
                        record.SDCAPrediction.ToString("F2", CultureInfo.CurrentCulture),
                        record.FastForestPrediction.ToString("F2", CultureInfo.CurrentCulture),
                        record.HasActualFinalGrade
                            ? record.ActualFinalGrade.ToString("F2", CultureInfo.CurrentCulture)
                            : "Не внесена");

                    _dgvRecords.Rows[rowIndex].Tag = record.Id;
                    if (record.Id == selectedId)
                        _dgvRecords.Rows[rowIndex].Selected = true;
                }

                List<PairedForecastEvaluation> evaluations =
                    _evaluationService.Evaluate(_dbService.GetEvaluatedPairedForecasts());

                _dgvMetrics.Rows.Clear();
                foreach (PairedForecastEvaluation evaluation in evaluations)
                {
                    _dgvMetrics.Rows.Add(
                        evaluation.AlgorithmName,
                        evaluation.SampleCount.ToString(CultureInfo.CurrentCulture),
                        FormatMetric(evaluation.MAE),
                        FormatMetric(evaluation.RMSE),
                        FormatMetric(evaluation.R2));
                }

                int evaluatedCount = records.FindAll(record => record.HasActualFinalGrade).Count;
                if (records.Count == 0)
                {
                    _lblSummary.Text = "Сравнительных случаев пока нет. Сначала выполните прогноз на главном экране, затем нажмите «Рассчитать и сохранить три прогноза».";
                }
                else
                {
                    _lblSummary.Text = "Всего случаев: " + records.Count +
                        "; с фактической оценкой: " + evaluatedCount +
                        ". В метрики входят только случаи с фактом; N одинаковое для всех алгоритмов.";
                }

                if (_dgvRecords.SelectedRows.Count == 0 && _dgvRecords.Rows.Count > 0)
                    _dgvRecords.Rows[0].Selected = true;

                UpdateSelectionControls();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось обновить сравнительные данные:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка загрузки",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void DgvRecords_SelectionChanged(object sender, EventArgs e)
        {
            UpdateSelectionControls();
        }

        private void UpdateSelectionControls()
        {
            if (_dgvRecords == null || _nudActualGrade == null)
                return;

            int id = GetSelectedId();
            PairedForecastRecord record = id > 0
                ? _dbService.GetPairedForecastById(id)
                : null;

            bool hasSelection = record != null;
            _btnSaveActual.Enabled = hasSelection;
            _btnClearActual.Enabled = hasSelection && record.HasActualFinalGrade;
            _btnDelete.Enabled = hasSelection;
            _nudActualGrade.Enabled = hasSelection;

            if (record != null && record.HasActualFinalGrade)
                _nudActualGrade.Value = (decimal)record.ActualFinalGrade;
            else
                _nudActualGrade.Value = 0M;

            if (record != null)
            {
                _toolTip.SetToolTip(_nudActualGrade,
                    "Выбран случай №" + record.Id + " — " +
                    (record.Input == null ? "Студент" : record.Input.StudentName) +
                    ". Введите фактическую итоговую оценку за тот же период (0–10).");
            }
        }

        private int GetSelectedId()
        {
            if (_dgvRecords == null || _dgvRecords.SelectedRows.Count == 0)
                return -1;

            object tag = _dgvRecords.SelectedRows[0].Tag;
            return tag is int ? (int)tag : -1;
        }

        private static string FormatMetric(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("F4", CultureInfo.CurrentCulture)
                : "—";
        }

        private static string BuildInputDescription(StudentInput input)
        {
            return "Данные последнего рассчитанного прогноза: " +
                (string.IsNullOrWhiteSpace(input.StudentName) ? "Студент" : input.StudentName) +
                "; занятия: " + input.TotalClasses +
                "; пропуски: " + input.Absences.ToString("F1", CultureInfo.CurrentCulture) +
                "; посещаемость: " + input.AttendanceRate.ToString("F1", CultureInfo.CurrentCulture) + "%" +
                "; текущая оценка: " + input.CurrentAverageGrade.ToString("F2", CultureInfo.CurrentCulture) +
                "; задания: " + input.AssignmentCompletion.ToString("F1", CultureInfo.CurrentCulture) + "%" +
                "; в срок: " + input.OnTimeCompletion.ToString("F1", CultureInfo.CurrentCulture) + "%";
        }

        private static StudentInput CopyInput(StudentInput source)
        {
            FieldSettings sourceSettings = source.Settings ?? new FieldSettings();

            return new StudentInput
            {
                StudentName = source.StudentName,
                TotalClasses = source.TotalClasses,
                Absences = source.Absences,
                CurrentAverageGrade = source.CurrentAverageGrade,
                AssignmentCompletion = source.AssignmentCompletion,
                OnTimeCompletion = source.OnTimeCompletion,
                HasPreviousFinalGrade = source.HasPreviousFinalGrade,
                PreviousGrade = source.PreviousGrade,
                Conferences = source.Conferences,
                SocialActivity = source.SocialActivity,
                SleepHours = source.SleepHours,
                FamilySupport = source.FamilySupport,
                Motivation = source.Motivation,
                SelectedAlgorithm = source.SelectedAlgorithm,
                Settings = new FieldSettings
                {
                    UsePreviousGrade = sourceSettings.UsePreviousGrade,
                    UseAssignmentCompletion = sourceSettings.UseAssignmentCompletion,
                    UseOnTimeCompletion = sourceSettings.UseOnTimeCompletion,
                    UseConferences = sourceSettings.UseConferences,
                    UseSocialActivity = sourceSettings.UseSocialActivity,
                    UseSleepHours = sourceSettings.UseSleepHours,
                    UseFamilySupport = sourceSettings.UseFamilySupport,
                    UseMotivation = sourceSettings.UseMotivation
                }
            };
        }
    }
}
