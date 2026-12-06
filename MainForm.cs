using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    public class MainForm : Form
    {
        // Сервисы 
        private MLService _mlService;
        private RecommendationService _recService;
        private ExportService _exportService;
        private DatabaseService _dbService;
        private AcademicModelExperimentService _academicExperimentService;
        private AcademicModelExperimentResult _lastAcademicExperimentResult;
        private ActualForecastEvaluationService _actualForecastEvaluationService;

        // Состояние
        private StudentInput _currentStudent;
        private PredictionResult _currentResult;
        private List<Recommendation> _currentRecs;
        private bool _isDarkTheme = true;
        private int _editingId = -1;
        // ID записи, которой соответствует текущий результат на странице прогноза.
        private int _currentRecordId = -1;
        private int _activePageIndex = -1;
        private System.Windows.Forms.Timer _chartAnimationTimer;
        private float _chartAnimationProgress;

        // Цветовая система: глубокий графитовый фон, контрастные карточки,
        // холодный синий для навигации и бирюзовый для положительных значений.
        private Color BgMain => _isDarkTheme ? Color.FromArgb(7, 12, 31) : Color.FromArgb(244, 247, 252);
        private Color BgCard => _isDarkTheme ? Color.FromArgb(13, 25, 55) : Color.White;
        private Color BgSidebar => _isDarkTheme ? Color.FromArgb(5, 10, 27) : Color.FromArgb(29, 53, 91);
        private Color AccentBlue => Color.FromArgb(39, 93, 255);
        private Color AccentPurple => Color.FromArgb(202, 48, 245);
        private Color AccentCyan => Color.FromArgb(18, 194, 238);
        private Color AccentGreen => Color.FromArgb(42, 197, 145);
        private Color TextPrimary => _isDarkTheme ? Color.FromArgb(239, 244, 255) : Color.FromArgb(25, 38, 58);
        private Color TextSecond => _isDarkTheme ? Color.FromArgb(139, 154, 184) : Color.FromArgb(91, 105, 126);
        private Color BorderColor => _isDarkTheme ? Color.FromArgb(24, 42, 79) : Color.FromArgb(220, 227, 237);

        // Навигация
        private Panel pnlSidebar, pnlContent;
        private Panel pgGuide, pgModelChecks, pgWeb;
        private Button[] navButtons;

        // Страницы 
        private Panel pgInput, pgResult, pgCharts, pgDatabase, pgModels, pgActualEvaluation;

        // Контролы: Ввод 
        private TextBox txtStudentName;
        private NumericUpDown nudTotalClasses, nudAbsences, nudCurrentAverageGrade;
        private NumericUpDown nudPreviousGrade, nudAssignmentCompletion;
        private NumericUpDown nudOnTimeCompletion, nudConferences;
        private Label lblAttendanceRate;
        private ComboBox cmbPredictionAlgorithm;
        private Label lblAlgorithmDescription;
        private NumericUpDown nudSocialActivity, nudSleepHours;
        private NumericUpDown nudFamilySupport, nudMotivation;
        private CheckBox chkUsePreviousGrade, chkUseConferences;
        private CheckBox chkUseSocialActivity, chkUseSleepHours;
        private CheckBox chkUseFamilySupport, chkUseMotivation;
        private Button btnPredict;
        private Label lblEditMode;

        // Состояние переработанной формы ввода.
        private Button[] _algorithmChoiceButtons;
        private Panel _inputScrollContent;
        private Panel _inputOptionalCard;
        private Panel _inputOptionalContent;
        private Button _inputOptionalToggle;
        private bool _inputOptionalExpanded;

        // Контролы: Результат 
        private Panel pnlGPACard;
        private Label lblGPAValue, lblGPAConclusion, lblGPAName;
        private Label lblSelectedAlgorithm;
        private Label lblR2Val, lblMAEVal, lblRMSEVal;
        private RichTextBox rtbRecommendations;
        private Button btnExportExcel, btnExportPdf;
        private Button btnScenario;

        // Контролы: аналитическая панель
        private Panel pnlStudentChart, pnlImportanceChart;
        private Panel pnlAttendanceGauge, pnlAcademicBars;
        private Panel pnlActivitySummary, pnlModelSummary, pnlRecommendationSummary;
        private Label[] dashboardMetricTitles;
        private Label[] dashboardMetricValues;
        private Label[] dashboardMetricHints;
        private Panel[] dashboardMetricCards;
        private Panel dashboardGaugeCard, dashboardBarsCard;
        private Panel dashboardActivityCard, dashboardModelCard, dashboardRecommendationCard;
        private Label dashboardPeriodLabel;
        private Button btnCancelEdit;

        // Контролы: База данных
        private DataGridView dgvStudents;
        private TextBox txtSearch;
        private Label lblDbTotal, lblDbAvg, lblDbMax, lblDbMin;

        // Контролы: математический эксперимент
        private Button btnRunAcademicExperiment;
        private Button btnRunRobustness;
        private Button btnRetrainModels;
        private Button btnExportExperimentExcel;
        private ComboBox cmbExperimentScenario;
        private Label lblScenarioDescription;
        private Label lblExperimentSummary;
        private DataGridView dgvModelEvaluations;
        private DataGridView dgvFeatureImportance;
        private DataGridView dgvLinearWeights;
        private PictureBox picAcademicActualVsPredicted, picAcademicResiduals;
        private Label lblLinearWeightsNote;
        private RichTextBox rtbExperimentNotice;

        // Контролы: оценка точности по фактическим итоговым оценкам
        private DataGridView dgvActualEvaluations;
        private Label lblActualEvalCount, lblActualEvalMethods, lblActualEvalNotice;

        // Статус и локальный веб-интерфейс
        private Label lblStatus;
        private Button btnTheme;
        private LocalWebPredictionServer _webPredictionServer;
        private Label lblWebStatus, lblWebAddress;
        private Button btnWebStart, btnWebOpen, btnWebStop;

        public MainForm()
        {
            _recService = new RecommendationService();
            _exportService = new ExportService();
            _dbService = new DatabaseService();
            _actualForecastEvaluationService = new ActualForecastEvaluationService();

            _chartAnimationTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _chartAnimationTimer.Tick += ChartAnimationTimer_Tick;

            BuildUI();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetStatus("⏳ Подготовка рабочих моделей...");
            Application.DoEvents();
            _mlService = new MLService();
            LoadLatestDashboardRecord();
            StartChartAnimation();
            SetStatus(_mlService.InitializationStatus);
        }

        private void LoadLatestDashboardRecord()
        {
            try
            {
                List<StudentRecord> records = _dbService.GetAllStudents();
                if (records == null || records.Count == 0 || records[0].TotalClasses <= 0)
                {
                    RefreshDashboard();
                    return;
                }

                StudentRecord record = records[0];
                _currentRecordId = record.Id;
                _currentStudent = new StudentInput
                {
                    StudentName = record.StudentName,
                    TotalClasses = record.TotalClasses,
                    Absences = record.Absences,
                    CurrentAverageGrade = record.CurrentAverageGrade,
                    HasPreviousFinalGrade = record.HasPreviousFinalGrade,
                    PreviousGrade = record.PreviousGrade,
                    AssignmentCompletion = record.AssignmentCompletion,
                    OnTimeCompletion = record.OnTimeCompletion,
                    Conferences = record.Conferences,
                    SocialActivity = record.SocialActivity,
                    SleepHours = record.SleepHours,
                    FamilySupport = record.FamilySupport,
                    Motivation = record.Motivation,
                    SelectedAlgorithm = record.Algorithm,
                    Settings = new FieldSettings
                    {
                        UsePreviousGrade = record.UsePreviousGrade,
                        UseAssignmentCompletion = record.UseAssignmentCompletion,
                        UseOnTimeCompletion = record.UseOnTimeCompletion,
                        UseConferences = record.UseConferences,
                        UseSocialActivity = record.UseSocialActivity,
                        UseSleepHours = record.UseSleepHours,
                        UseFamilySupport = record.UseFamilySupport,
                        UseMotivation = record.UseMotivation
                    }
                };
                _currentResult = new PredictionResult
                {
                    PredictedGPA = record.PredictedGPA,
                    ModelR2 = record.ModelR2,
                    ModelMAE = record.ModelMAE,
                    ModelRMSE = record.ModelRMSE,
                    Algorithm = record.Algorithm
                };
                _currentRecs = _recService.Analyze(_currentStudent, _currentResult.PredictedGPA);
                RefreshDashboard();
            }
            catch
            {
                // Дашборд остаётся доступным даже при ошибке чтения последней записи.
                RefreshDashboard();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_chartAnimationTimer != null)
            {
                _chartAnimationTimer.Stop();
                _chartAnimationTimer.Dispose();
                _chartAnimationTimer = null;
            }

            if (_webPredictionServer != null)
            {
                _webPredictionServer.Dispose();
                _webPredictionServer = null;
            }

            base.OnFormClosed(e);
        }

        // Построение UI

        private void BuildUI()
        {
            Text = "Student Performance Predictor — анализ успеваемости";
            Size = new Size(1200, 860);
            MinimumSize = new Size(1000, 700);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = BgMain;
            Font = new Font("Segoe UI", 10f);

            BuildSidebar();
            BuildContentArea();
            ApplyTheme();

            // Максимизация использует рабочую область Windows и не заходит под панель задач.
            WindowState = FormWindowState.Maximized;
        }

        // Боковая панель 

        private void BuildSidebar()
        {
            pnlSidebar = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(220, ClientSize.Height),
                BackColor = BgSidebar,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };
            pnlSidebar.Paint += (sender, args) =>
            {
                using (var edgePen = new Pen(BorderColor, 1f))
                    args.Graphics.DrawLine(edgePen, pnlSidebar.Width - 1, 0,
                        pnlSidebar.Width - 1, pnlSidebar.Height);
            };
            Controls.Add(pnlSidebar);

            var pnlLogo = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(220, 100),
                BackColor = Color.Transparent
            };
            pnlLogo.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new LinearGradientBrush(
                    new Rectangle(20, 20, 44, 44), AccentPurple, AccentCyan, 45f))
                    g.FillEllipse(br, 20, 20, 44, 44);
                g.DrawString("SP", new Font("Segoe UI", 16f, FontStyle.Bold),
                    Brushes.White, new RectangleF(20, 20, 44, 44),
                    new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    });
                g.DrawString("Student Predictor",
                    new Font("Segoe UI", 9f, FontStyle.Bold),
                    new SolidBrush(Color.White),
                    new RectangleF(72, 25, 138, 20));
                g.DrawString("ML.NET  ·  v2.1",
                    new Font("Segoe UI", 8.5f),
                    new SolidBrush(Color.FromArgb(160, 180, 220)),
                    new RectangleF(72, 46, 138, 16));
            };
            pnlSidebar.Controls.Add(pnlLogo);

            var sep = new Panel
            {
                Location = new Point(15, 100),
                Size = new Size(190, 1),
                BackColor = Color.FromArgb(60, 60, 90)
            };
            pnlSidebar.Controls.Add(sep);

            string[] pages =
            {
                "Руководство",
                "Ввод данных",
                "Результат",
                "Аналитика",
                "История прогнозов",
                "Эксперименты",
                "Проверки и мониторинг",
                "Фактическая оценка",
                "Веб-интерфейс"
            };
            string[] icons = { "🏠", "📋", "📊", "📈", "🗄️", "🧪", "🧭", "🎯", "🌐" };
            int[] navY = { 120, 166, 212, 258, 304, 382, 428, 474, 520 };

            pnlSidebar.Controls.Add(new Label
            {
                Text = "РАБОТА С ПРОГНОЗОМ",
                Location = new Point(18, 98),
                Size = new Size(185, 16),
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(110, 130, 165),
                BackColor = Color.Transparent
            });
            pnlSidebar.Controls.Add(new Label
            {
                Text = "ИССЛЕДОВАНИЕ И СЕРВИСЫ",
                Location = new Point(18, 358),
                Size = new Size(190, 16),
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(110, 130, 165),
                BackColor = Color.Transparent
            });

            navButtons = new Button[pages.Length];
            for (int i = 0; i < pages.Length; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Text = icons[i] + "  " + pages[i],
                    Location = new Point(0, navY[i]),
                    Size = new Size(220, 42),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9.5f),
                    ForeColor = Color.FromArgb(153, 169, 194),
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Cursor = Cursors.Hand,
                    Padding = new Padding(18, 0, 0, 0),
                    UseVisualStyleBackColor = false
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, AccentPurple);
                btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(55, AccentPurple);
                btn.Paint += (sender, args) =>
                {
                    if (_activePageIndex == idx)
                    {
                        using (var marker = new SolidBrush(AccentPurple))
                            args.Graphics.FillRectangle(marker, 0, 7, 3, btn.Height - 14);
                    }
                };
                btn.Click += (s, e) => NavigateTo(idx);
                navButtons[i] = btn;
                pnlSidebar.Controls.Add(btn);
            }

            btnTheme = new Button
            {
                Text = "☀️  Светлая тема",
                Location = new Point(0, ClientSize.Height - 110),
                Size = new Size(220, 45),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(153, 169, 194),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Padding = new Padding(18, 0, 0, 0),
                UseVisualStyleBackColor = false
            };
            btnTheme.FlatAppearance.BorderSize = 0;
            btnTheme.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, AccentPurple);
            btnTheme.Click += BtnTheme_Click;
            pnlSidebar.Controls.Add(btnTheme);

            lblStatus = new Label
            {
                Text = "Инициализация...",
                Location = new Point(10, ClientSize.Height - 55),
                Size = new Size(200, 40),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecond,
                TextAlign = ContentAlignment.MiddleLeft,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                BackColor = Color.Transparent
            };
            pnlSidebar.Controls.Add(lblStatus);
        }

        // Область контента

        private void BuildContentArea()
        {
            pnlContent = new Panel
            {
                Location = new Point(220, 0),
                Size = new Size(ClientSize.Width - 220, ClientSize.Height),
                BackColor = BgMain,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                            AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(pnlContent);

            pgGuide = BuildPageGuide();
            pgInput = BuildPageInput();
            pgResult = BuildPageResult();
            pgCharts = BuildPageCharts();
            pgDatabase = BuildPageDatabase();
            pgModels = BuildPageModels();
            pgModelChecks = BuildPageModelChecks();
            pgActualEvaluation = BuildPageActualEvaluation();
            pgWeb = BuildPageWeb();

            pnlContent.Controls.Add(pgGuide);
            pnlContent.Controls.Add(pgInput);
            pnlContent.Controls.Add(pgResult);
            pnlContent.Controls.Add(pgCharts);
            pnlContent.Controls.Add(pgDatabase);
            pnlContent.Controls.Add(pgModels);
            pnlContent.Controls.Add(pgModelChecks);
            pnlContent.Controls.Add(pgActualEvaluation);
            pnlContent.Controls.Add(pgWeb);

            NavigateTo(0);
        }


        private Panel BuildPageGuide()
        {
            var pg = MakePage();
            pg.AutoScroll = true;
            pg.Controls.Add(MakePageHeader("Руководство пользователя",
                "Карта программы: обычный прогноз, исследовательские проверки и браузерный режим."));

            var workflow = MakeCard(new Point(20, 90), new Size(940, 188));
            workflow.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            workflow.Controls.Add(MakeSectionLabel("1. Как получить обычный прогноз", 18, 12));
            workflow.Controls.Add(new Label
            {
                Text = "Шаг 1. Откройте «Ввод данных» и заполните занятия, пропуски, текущую оценку и выполнение заданий.\n" +
                       "Шаг 2. Выберите алгоритм: экспертная формула, SDCA или FastForest.\n" +
                       "Шаг 3. Нажмите «Рассчитать прогноз и сохранить». Программа рассчитает результат и сохранит запись в истории.\n" +
                       "Шаг 4. На странице «Результат» изучите прогноз и рекомендации, сохраните индивидуальный PDF или Excel. Кнопка «Что если» позволяет изменить показатели и проверить альтернативный сценарий без создания новой записи.",
                Location = new Point(18, 42),
                Size = new Size(900, 104),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            var goInput = MakeAccentButton("Перейти к вводу данных", 18, 148, 220, 30, AccentBlue);
            goInput.Click += (sender, args) => NavigateTo(1);
            workflow.Controls.Add(goInput);
            pg.Controls.Add(workflow);

            var fields = MakeCard(new Point(20, 292), new Size(940, 190));
            fields.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            fields.Controls.Add(MakeSectionLabel("2. Какие данные что означают", 18, 12));
            fields.Controls.Add(new Label
            {
                Text = "На прогноз непосредственно влияют: посещаемость, текущая средняя оценка, выполнение заданий, своевременность сдачи и предыдущая итоговая оценка (если она известна).\n\n" +
                       "На персональные рекомендации влияют дополнительные сведения: конференции, общественная деятельность, сон, поддержка семьи и мотивация. Они не являются входами основных моделей прогноза.\n\n" +
                       "R², MAE и RMSE на странице результата характеризуют выбранную модель на синтетической тестовой выборке, а не гарантируют точность для конкретного студента.",
                Location = new Point(18, 42),
                Size = new Size(900, 126),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            pg.Controls.Add(fields);

            var research = MakeCard(new Point(20, 496), new Size(940, 218));
            research.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            research.Controls.Add(MakeSectionLabel("3. Для чего нужны остальные разделы", 18, 12));
            research.Controls.Add(new Label
            {
                Text = "«Аналитика» — сводка последнего прогноза. «История прогнозов» — поиск, редактирование, удаление и импорт записей из Excel; здесь же вносится фактическая оценка. «Фактическая оценка» показывает качество на записях, для которых уже известен результат.\n\n" +
                       "«Эксперименты» сравнивают три модели на синтетических сценариях. Переобучение в этом разделе обновляет рабочие модели на синтетических данных, а не на истории студентов. «Проверки и мониторинг» запускают анализ устойчивости, кросс-валидацию и мониторинг фактических ошибок.",
                Location = new Point(18, 42),
                Size = new Size(900, 132),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            var goChecks = MakeAccentButton("Открыть проверки моделей", 18, 178, 230, 30, Color.FromArgb(54, 140, 105));
            goChecks.Click += (sender, args) => NavigateTo(6);
            research.Controls.Add(goChecks);
            pg.Controls.Add(research);

            var web = MakeCard(new Point(20, 730), new Size(940, 128));
            web.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            web.Controls.Add(MakeSectionLabel("4. Прогнозирование через браузер", 18, 12));
            web.Controls.Add(new Label
            {
                Text = "Веб-интерфейс использует те же рабочие модели в браузере на этом компьютере. Он доступен только локально и не сохраняет введённые через браузер данные в историю.",
                Location = new Point(18, 42),
                Size = new Size(650, 54),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            var goWeb = MakeAccentButton("Открыть веб-интерфейс", 690, 54, 220, 34, AccentPurple);
            goWeb.Click += (sender, args) => NavigateTo(8);
            web.Controls.Add(goWeb);
            pg.Controls.Add(web);
            return pg;
        }

        private Panel BuildPageModelChecks()
        {
            var pg = MakePage();
            pg.AutoScroll = true;
            pg.Controls.Add(MakePageHeader("Проверки и мониторинг",
                "Дополнительные инструменты качества. Каждый запускает отдельную проверку и не заменяет обычный прогноз студента."));

            var robustness = MakeCard(new Point(20, 90), new Size(940, 150));
            robustness.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            robustness.Controls.Add(MakeSectionLabel("Устойчивость результатов", 18, 12));
            robustness.Controls.Add(new Label
            {
                Text = "Повторяет эксперименты с разными разбиениями и сравнивает разброс метрик. Помогает понять, зависит ли вывод от случайного разбиения данных.",
                Location = new Point(18, 42),
                Size = new Size(650, 70),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            btnRunRobustness = MakeAccentButton("Запустить проверку устойчивости", 690, 72, 230, 38, Color.FromArgb(54, 140, 105));
            btnRunRobustness.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnRunRobustness.Click += BtnRunRobustness_Click;
            robustness.Controls.Add(btnRunRobustness);
            pg.Controls.Add(robustness);

            var crossValidation = MakeCard(new Point(20, 258), new Size(940, 150));
            crossValidation.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            crossValidation.Controls.Add(MakeSectionLabel("5-кратная кросс-валидация", 18, 12));
            crossValidation.Controls.Add(new Label
            {
                Text = "Делит синтетический набор на пять частей и поочерёдно использует каждую часть для проверки. Показывает, насколько устойчивы метрики к выбору одного тестового фрагмента.",
                Location = new Point(18, 42),
                Size = new Size(650, 70),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            var runCrossValidation = MakeAccentButton("Запустить кросс-валидацию", 690, 72, 230, 38, AccentGreen);
            runCrossValidation.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            runCrossValidation.Click += BtnRunCrossValidation_Click;
            crossValidation.Controls.Add(runCrossValidation);
            pg.Controls.Add(crossValidation);

            var monitoring = MakeCard(new Point(20, 426), new Size(940, 166));
            monitoring.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            monitoring.Controls.Add(MakeSectionLabel("Мониторинг фактических ошибок", 18, 12));
            monitoring.Controls.Add(new Label
            {
                Text = "Сопоставляет сохранённые прогнозы с внесёнными фактическими оценками, анализирует изменение ошибок и сдвиги входных данных. Пока фактических оценок мало, выводы мониторинга ограничены.",
                Location = new Point(18, 42),
                Size = new Size(650, 86),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.3f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            var openMonitoring = MakeAccentButton("Открыть мониторинг", 690, 82, 230, 38, Color.FromArgb(74, 112, 145));
            openMonitoring.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            openMonitoring.Click += BtnOpenMonitoring_Click;
            monitoring.Controls.Add(openMonitoring);
            pg.Controls.Add(monitoring);

            var note = MakeCard(new Point(20, 610), new Size(940, 112));
            note.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            note.Controls.Add(MakeSectionLabel("Что важно помнить", 18, 12));
            note.Controls.Add(new Label
            {
                Text = "Эти проверки не переобучают рабочие модели автоматически и не меняют прогнозы в базе. Для явного обновления рабочих моделей используйте отдельную кнопку на странице «Эксперименты». Исследовательские метрики основаны на синтетических данных, если отдельно не указано обратное.",
                Location = new Point(18, 42),
                Size = new Size(900, 54),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.1f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            });
            pg.Controls.Add(note);
            return pg;
        }

        private Panel BuildPageWeb()
        {
            var pg = MakePage();
            pg.AutoScroll = true;
            pg.Controls.Add(MakePageHeader("Веб-интерфейс прогнозирования",
                "Браузерная форма из требования преподавателя. Использует те же рабочие модели, что и настольное приложение."));

            var card = MakeCard(new Point(20, 92), new Size(940, 245));
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            card.Controls.Add(MakeSectionLabel("Локальный веб-сервис", 18, 12));
            card.Controls.Add(new Label
            {
                Text = "После запуска откроется страница в браузере. Введите учебные показатели, выберите алгоритм и получите прогноз с метриками и персональными рекомендациями.\n\n" +
                       "Сервер принимает соединения только с 127.0.0.1; введённые через браузер данные не записываются в SQLite и не добавляются в историю прогнозов. Закрытие программы останавливает веб-сервис.",
                Location = new Point(18, 42),
                Size = new Size(900, 88),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.4f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });

            btnWebStart = MakeAccentButton("Запустить веб-сервис", 18, 146, 205, 38, AccentBlue);
            btnWebStart.Click += BtnWebStart_Click;
            card.Controls.Add(btnWebStart);

            btnWebOpen = MakeAccentButton("Открыть в браузере", 238, 146, 205, 38, AccentPurple);
            btnWebOpen.Enabled = false;
            btnWebOpen.Click += BtnWebOpen_Click;
            card.Controls.Add(btnWebOpen);

            btnWebStop = MakeAccentButton("Остановить", 458, 146, 150, 38, Color.FromArgb(150, 65, 75));
            btnWebStop.Enabled = false;
            btnWebStop.Click += BtnWebStop_Click;
            card.Controls.Add(btnWebStop);

            lblWebStatus = new Label
            {
                Text = "Статус: веб-сервис остановлен.",
                Location = new Point(18, 198),
                Size = new Size(880, 20),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            card.Controls.Add(lblWebStatus);

            lblWebAddress = new Label
            {
                Text = "Адрес появится после запуска.",
                Location = new Point(18, 219),
                Size = new Size(880, 18),
                AutoSize = false,
                Font = new Font("Segoe UI", 8.7f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            card.Controls.Add(lblWebAddress);
            pg.Controls.Add(card);

            var info = MakeCard(new Point(20, 355), new Size(940, 150));
            info.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            info.Controls.Add(MakeSectionLabel("Как это связано с настольной программой", 18, 12));
            info.Controls.Add(new Label
            {
                Text = "Веб-форма не обучает отдельную модель и не использует другой набор коэффициентов. Она передаёт введённые значения в тот же MLService и может вызвать экспертную формулу, SDCA или FastForest. При переобучении рабочих моделей веб-прогнозирование использует их актуальный экземпляр.\n\n" +
                       "Веб-прогноз не сохраняется автоматически. Если его нужно включить в историю, внесите те же данные на странице «Ввод данных» и выполните обычное сохранение.",
                Location = new Point(18, 42),
                Size = new Size(900, 86),
                AutoSize = false,
                Font = new Font("Segoe UI", 9.2f),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            pg.Controls.Add(info);
            return pg;
        }

        private void BtnWebStart_Click(object sender, EventArgs e)
        {
            if (_mlService == null)
            {
                MessageBox.Show("Рабочие модели ещё не готовы. Дождитесь окончания инициализации программы.",
                    "Модели не готовы", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                if (_webPredictionServer == null)
                    _webPredictionServer = new LocalWebPredictionServer(() => _mlService, _recService);

                _webPredictionServer.Start();
                lblWebStatus.Text = "Статус: веб-сервис запущен и принимает только локальные подключения.";
                lblWebStatus.ForeColor = AccentGreen;
                lblWebAddress.Text = "Адрес: " + _webPredictionServer.Address;
                btnWebStart.Enabled = false;
                btnWebOpen.Enabled = true;
                btnWebStop.Enabled = true;
                SetStatus("Веб-интерфейс запущен на локальном компьютере.");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось запустить локальный веб-интерфейс:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка запуска веб-сервиса", MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetStatus("Не удалось запустить веб-интерфейс.");
            }
        }

        private void BtnWebOpen_Click(object sender, EventArgs e)
        {
            if (_webPredictionServer == null || !_webPredictionServer.IsRunning) return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = _webPredictionServer.Address,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось открыть браузер:" + Environment.NewLine + ex.Message,
                    "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BtnWebStop_Click(object sender, EventArgs e)
        {
            if (_webPredictionServer != null) _webPredictionServer.Stop();
            lblWebStatus.Text = "Статус: веб-сервис остановлен.";
            lblWebStatus.ForeColor = TextSecond;
            lblWebAddress.Text = "Адрес появится после запуска.";
            btnWebStart.Enabled = true;
            btnWebOpen.Enabled = false;
            btnWebStop.Enabled = false;
            SetStatus("Локальный веб-интерфейс остановлен.");
        }

        // Страница 1 — Ввод данных

        // Страница 1 — Ввод данных

        private Panel BuildPageInput()
        {
            var pg = MakePage();
            pg.AutoScroll = false;

            var scrollContent = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = BgMain
            };
            _inputScrollContent = scrollContent;

            var actionFooter = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 82,
                BackColor = BgMain,
                Padding = new Padding(0)
            };
            actionFooter.Paint += (sender, args) =>
            {
                using (var pen = new Pen(BorderColor, 1f))
                    args.Graphics.DrawLine(pen, 0, 0, actionFooter.Width, 0);
            };

            pg.Controls.Add(scrollContent);
            pg.Controls.Add(actionFooter);
            actionFooter.BringToFront();

            scrollContent.Controls.Add(MakePageHeader(
                "1. Ввод данных для прогноза",
                "Заполните учебные показатели, выберите модель и при необходимости добавьте сведения для рекомендаций."));

            lblEditMode = new Label
            {
                Text = "",
                Location = new Point(20, 88),
                Size = new Size(800, 20),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Italic),
                ForeColor = Color.FromArgb(250, 180, 50),
                BackColor = Color.Transparent,
                Visible = false
            };
            scrollContent.Controls.Add(lblEditMode);

            // Идентификатор записи нужен для истории, но не участвует в прогнозе.
            var cardName = MakeCard(new Point(20, 114), new Size(940, 72));
            cardName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cardName.Controls.Add(MakeFieldLabel("Имя или обезличенный ID", 20, 14));
            txtStudentName = new TextBox
            {
                Location = new Point(260, 14),
                Size = new Size(390, 28),
                Font = new Font("Segoe UI", 10.5f),
                Text = "Студент",
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = BgCard,
                ForeColor = TextPrimary
            };
            cardName.Controls.Add(txtStudentName);
            cardName.Controls.Add(new Label
            {
                Text = "Необязательно. Имя не участвует в математическом расчёте прогноза.",
                Location = new Point(20, 45),
                Size = new Size(850, 17),
                Font = new Font("Segoe UI", 8f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            });
            scrollContent.Controls.Add(cardName);

            // Основные учебные показатели.
            var cardAcad = MakeCard(new Point(20, 198), new Size(940, 260));
            cardAcad.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cardAcad.Controls.Add(MakeSectionLabel(
                "Шаг 1. Учебные показатели — используются выбранной моделью", 20, 10));

            nudTotalClasses = MakeNUD(1, 1000, 60, 0);
            nudAbsences = MakeNUD(0, 60, 0, 0);
            nudCurrentAverageGrade = MakeNUD(0, 10, 6, 1);
            nudPreviousGrade = MakeNUD(0, 10, 5, 1);
            nudAssignmentCompletion = MakeNUD(0, 100, 80, 0);
            nudOnTimeCompletion = MakeNUD(0, 100, 80, 0);

            chkUsePreviousGrade = MakeUseCheck(false);
            nudPreviousGrade.Enabled = false;
            chkUsePreviousGrade.CheckedChanged += (sender, args) =>
            {
                nudPreviousGrade.Enabled = chkUsePreviousGrade.Checked;
            };

            AddCompactFieldRow(cardAcad, "Общее количество занятий",
                "За рассматриваемый учебный период", nudTotalClasses,
                null, 20, 300, 58, 260);
            AddCompactFieldRow(cardAcad, "Текущая средняя оценка",
                "Средний балл по уже полученным оценкам, шкала 0–10",
                nudCurrentAverageGrade, null, 20, 300, 122, 260);
            AddCompactFieldRow(cardAcad, "Выполнение заданий",
                "Доля выполненных заданий, 0–100%",
                nudAssignmentCompletion, null, 20, 300, 186, 260);

            AddCompactFieldRow(cardAcad, "Количество пропусков",
                "Не может превышать общее количество занятий",
                nudAbsences, null, 480, 770, 58, 260);
            AddCompactFieldRow(cardAcad, "Предыдущая итоговая оценка",
                "Отметьте флажок, если предыдущая оценка известна",
                nudPreviousGrade, chkUsePreviousGrade, 480, 770, 122, 260);
            AddCompactFieldRow(cardAcad, "Своевременность сдачи",
                "Доля заданий, сданных в срок, 0–100%",
                nudOnTimeCompletion, null, 480, 770, 186, 260);

            lblAttendanceRate = new Label
            {
                Text = "Посещаемость — автоматически: 100,0%",
                Location = new Point(555, 10),
                Size = new Size(360, 24),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = AccentGreen,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = Color.Transparent
            };
            cardAcad.Controls.Add(lblAttendanceRate);

            nudTotalClasses.ValueChanged += (sender, args) =>
            {
                nudAbsences.Maximum = nudTotalClasses.Value;
                UpdateAttendancePreview();
            };
            nudAbsences.ValueChanged += (sender, args) => UpdateAttendancePreview();
            scrollContent.Controls.Add(cardAcad);

            // Три доступных варианта выбора модели.
            // Скрытый ComboBox оставлен для совместимости со старой логикой расчёта
            // и загрузкой выбранного алгоритма из истории.
            var cardAlgorithm = MakeCard(new Point(20, 470), new Size(940, 190));
            cardAlgorithm.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cardAlgorithm.Controls.Add(MakeSectionLabel(
                "Шаг 2. Выберите способ расчёта прогноза", 20, 10));

            cmbPredictionAlgorithm = new ComboBox
            {
                Location = new Point(-1000, -1000),
                Size = new Size(1, 1),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Visible = false
            };
            cmbPredictionAlgorithm.Items.Add("Экспертная формула");
            cmbPredictionAlgorithm.Items.Add("SDCA — линейная регрессия");
            cmbPredictionAlgorithm.Items.Add("FastForest — ансамбль деревьев");
            cmbPredictionAlgorithm.SelectedIndex = (int)PredictionAlgorithm.SDCA;
            cmbPredictionAlgorithm.SelectedIndexChanged += (sender, args) => UpdateAlgorithmDescription();
            cardAlgorithm.Controls.Add(cmbPredictionAlgorithm);

            _algorithmChoiceButtons = new Button[3];
            _algorithmChoiceButtons[0] = CreateAlgorithmChoiceButton(
                "ЭКСПЕРТНАЯ ФОРМУЛА\nЗаранее заданные веса", 0, 20);
            _algorithmChoiceButtons[1] = CreateAlgorithmChoiceButton(
                "SDCA\nОбучаемая линейная регрессия", 1, 326);
            _algorithmChoiceButtons[2] = CreateAlgorithmChoiceButton(
                "FASTFOREST\nАнсамбль деревьев решений", 2, 632);

            foreach (Button choice in _algorithmChoiceButtons)
                cardAlgorithm.Controls.Add(choice);

            lblAlgorithmDescription = new Label
            {
                Location = new Point(20, 132),
                Size = new Size(900, 42),
                AutoSize = false,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            cardAlgorithm.Controls.Add(lblAlgorithmDescription);
            UpdateAlgorithmDescription();
            scrollContent.Controls.Add(cardAlgorithm);

            // Дополнительные сведения по умолчанию не раскрыты и не учитываются.
            _inputOptionalCard = MakeCard(new Point(20, 672), new Size(940, 78));
            _inputOptionalCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            _inputOptionalToggle = new Button
            {
                Text = "＋  Дополнительные сведения (необязательно)",
                Location = new Point(16, 8),
                Size = new Size(900, 34),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                BackColor = BgCard,
                ForeColor = TextPrimary,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            _inputOptionalToggle.FlatAppearance.BorderSize = 0;
            _inputOptionalToggle.Click += (sender, args) =>
                SetInputOptionalExpanded(!_inputOptionalExpanded);
            _inputOptionalCard.Controls.Add(_inputOptionalToggle);

            _inputOptionalCard.Controls.Add(new Label
            {
                Text = "Указывайте только известные сведения. Они не входят непосредственно в расчёт оценки.",
                Location = new Point(20, 46),
                Size = new Size(880, 18),
                Font = new Font("Segoe UI", 8f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            });

            _inputOptionalContent = new Panel
            {
                Location = new Point(12, 72),
                Size = new Size(916, 164),
                BackColor = BgCard,
                Tag = "card",
                Visible = false
            };

            nudConferences = MakeNUD(0, 5, 0, 0);
            nudSocialActivity = MakeNUD(0, 20, 0, 0);
            nudSleepHours = MakeNUD(0, 12, 7, 1);
            nudFamilySupport = MakeNUD(0, 10, 5, 0);
            nudMotivation = MakeNUD(0, 10, 5, 0);

            chkUseConferences = MakeOptionalCheckBox("Учитывать");
            chkUseSocialActivity = MakeOptionalCheckBox("Учитывать");
            chkUseSleepHours = MakeOptionalCheckBox("Учитывать");
            chkUseFamilySupport = MakeOptionalCheckBox("Сохранить");
            chkUseMotivation = MakeOptionalCheckBox("Учитывать");

            BindOptionalInput(chkUseConferences, nudConferences);
            BindOptionalInput(chkUseSocialActivity, nudSocialActivity);
            BindOptionalInput(chkUseSleepHours, nudSleepHours);
            BindOptionalInput(chkUseFamilySupport, nudFamilySupport);
            BindOptionalInput(chkUseMotivation, nudMotivation);

            AddOptionalInput(_inputOptionalContent, "Научные конференции",
                "Количество участий, 0–5", nudConferences, chkUseConferences, 12, 8);
            AddOptionalInput(_inputOptionalContent, "Общественная деятельность",
                "Количество мероприятий, 0–20", nudSocialActivity, chkUseSocialActivity, 318, 8);
            AddOptionalInput(_inputOptionalContent, "Сон в сутки",
                "Продолжительность, 0–12 часов", nudSleepHours, chkUseSleepHours, 624, 8);
            AddOptionalInput(_inputOptionalContent, "Поддержка семьи",
                "Контекстные сведения, 0–10; не оцениваются", nudFamilySupport, chkUseFamilySupport, 12, 86);
            AddOptionalInput(_inputOptionalContent, "Учебная мотивация",
                "Самооценка, 0–10", nudMotivation, chkUseMotivation, 318, 86);

            _inputOptionalCard.Controls.Add(_inputOptionalContent);
            scrollContent.Controls.Add(_inputOptionalCard);
            SetInputOptionalExpanded(false);

            // Нижняя панель остаётся доступной при прокрутке.
            btnPredict = new Button
            {
                Text = "  Рассчитать и сохранить прогноз",
                Location = new Point(20, 13),
                Size = new Size(345, 54),
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            btnPredict.FlatAppearance.BorderSize = 0;
            btnPredict.FlatAppearance.MouseOverBackColor = Color.FromArgb(65, AccentBlue);
            btnPredict.FlatAppearance.MouseDownBackColor = Color.FromArgb(95, AccentBlue);
            btnPredict.Paint += BtnPredict_Paint;
            btnPredict.Click += BtnPredict_Click;
            actionFooter.Controls.Add(btnPredict);

            actionFooter.Controls.Add(new Label
            {
                Text = "Результат откроется автоматически и сохранится в истории прогнозов.",
                Location = new Point(380, 20),
                Size = new Size(285, 38),
                Font = new Font("Segoe UI", 8f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            });

            btnCancelEdit = new Button
            {
                Text = "Отменить редактирование",
                Location = new Point(690, 18),
                Size = new Size(235, 44),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = BgCard,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Visible = false,
                Tag = "cancelBtn",
                UseVisualStyleBackColor = false
            };
            btnCancelEdit.FlatAppearance.BorderColor = BorderColor;
            btnCancelEdit.FlatAppearance.BorderSize = 1;
            btnCancelEdit.Click += (sender, args) => CancelEdit();
            actionFooter.Controls.Add(btnCancelEdit);

            scrollContent.AutoScrollMinSize = new Size(0, 780);
            UpdateAttendancePreview();
            return pg;
        }

        private Button CreateAlgorithmChoiceButton(string text, int algorithmIndex, int x)
        {
            var button = new Button
            {
                Text = text,
                Tag = algorithmIndex,
                Location = new Point(x, 44),
                Size = new Size(285, 78),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 6, 8, 6),
                FlatStyle = FlatStyle.Flat,
                BackColor = BgCard,
                ForeColor = TextPrimary,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                AccessibleName = "Выбрать алгоритм " + text
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = BorderColor;
            button.FlatAppearance.MouseOverBackColor = _isDarkTheme
                ? Color.FromArgb(27, 43, 74)
                : Color.FromArgb(235, 242, 252);
            button.FlatAppearance.MouseDownBackColor = _isDarkTheme
                ? Color.FromArgb(38, 58, 96)
                : Color.FromArgb(220, 232, 249);

            button.Click += (sender, args) =>
            {
                if (cmbPredictionAlgorithm == null) return;
                cmbPredictionAlgorithm.SelectedIndex = algorithmIndex;
                UpdateAlgorithmDescription();
            };
            return button;
        }

        private CheckBox MakeOptionalCheckBox(string text)
        {
            return new CheckBox
            {
                Text = text,
                Checked = false,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = TextSecond,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
        }

        private void BindOptionalInput(CheckBox toggle, NumericUpDown input)
        {
            input.Enabled = toggle.Checked;
            toggle.CheckedChanged += (sender, args) =>
            {
                input.Enabled = toggle.Checked;
            };
        }

        private void AddOptionalInput(Panel host, string title, string hint,
            NumericUpDown input, CheckBox toggle, int x, int y)
        {
            host.Controls.Add(new Label
            {
                Text = title,
                Location = new Point(x, y),
                Size = new Size(280, 20),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });
            host.Controls.Add(new Label
            {
                Text = hint,
                Location = new Point(x, y + 22),
                Size = new Size(280, 17),
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            });

            input.Location = new Point(x, y + 43);
            input.Width = 88;
            toggle.Location = new Point(x + 105, y + 47);
            host.Controls.Add(input);
            host.Controls.Add(toggle);
        }

        private void SetInputOptionalExpanded(bool expanded)
        {
            if (_inputOptionalCard == null || _inputOptionalContent == null ||
                _inputOptionalToggle == null)
                return;

            _inputOptionalExpanded = expanded;
            _inputOptionalContent.Visible = expanded;
            _inputOptionalCard.Height = expanded ? 246 : 78;
            _inputOptionalToggle.Text = expanded
                ? "−  Скрыть дополнительные сведения"
                : "＋  Дополнительные сведения (необязательно)";
            _inputOptionalToggle.BackColor = BgCard;
            _inputOptionalToggle.ForeColor = TextPrimary;

            if (_inputScrollContent != null)
                _inputScrollContent.AutoScrollMinSize =
                    new Size(0, expanded ? 950 : 780);
        }

        private void UpdateAlgorithmDescription()
        {
            if (lblAlgorithmDescription == null || cmbPredictionAlgorithm == null)
                return;

            switch (cmbPredictionAlgorithm.SelectedIndex)
            {
                case (int)PredictionAlgorithm.ExpertFormula:
                    lblAlgorithmDescription.Text =
                        "Экспертная формула использует заранее заданные веса. Её расчёт проще объяснить, " +
                        "но коэффициенты не обучаются на данных.";
                    break;

                case (int)PredictionAlgorithm.SDCA:
                    lblAlgorithmDescription.Text =
                        "SDCA — линейная регрессия ML.NET. Подбирает коэффициенты по обучающим данным " +
                        "и подходит прежде всего для линейных зависимостей.";
                    break;

                case (int)PredictionAlgorithm.FastForest:
                    lblAlgorithmDescription.Text =
                        "FastForest — ансамбль деревьев решений. Может учитывать нелинейные зависимости " +
                        "и взаимодействия признаков, но сложнее для непосредственной интерпретации.";
                    break;

                default:
                    lblAlgorithmDescription.Text = "Выберите один из трёх способов расчёта.";
                    break;
            }

            if (_algorithmChoiceButtons != null)
            {
                for (int i = 0; i < _algorithmChoiceButtons.Length; i++)
                {
                    Button choice = _algorithmChoiceButtons[i];
                    if (choice == null) continue;

                    bool selected = i == cmbPredictionAlgorithm.SelectedIndex;
                    choice.BackColor = selected ? AccentBlue : BgCard;
                    choice.ForeColor = selected ? Color.White : TextPrimary;
                    choice.FlatAppearance.BorderColor = selected ? AccentBlue : BorderColor;
                    choice.FlatAppearance.BorderSize = selected ? 2 : 1;
                    choice.FlatAppearance.MouseOverBackColor = selected
                        ? AccentBlue
                        : (_isDarkTheme ? Color.FromArgb(27, 43, 74) : Color.FromArgb(235, 242, 252));
                    choice.FlatAppearance.MouseDownBackColor = selected
                        ? AccentBlue
                        : (_isDarkTheme ? Color.FromArgb(38, 58, 96) : Color.FromArgb(220, 232, 249));
                    choice.Invalidate();
                }
            }

            lblAlgorithmDescription.Invalidate();
        }

        private void UpdateAttendancePreview()
        {
            if (nudTotalClasses == null || nudAbsences == null || lblAttendanceRate == null)
                return;

            decimal total = nudTotalClasses.Value;
            decimal absences = nudAbsences.Value;
            decimal attendance = total > 0m ? (total - absences) / total * 100m : 0m;
            lblAttendanceRate.Text = "Посещаемость (автоматически): " + attendance.ToString("F1") + "%";
            lblAttendanceRate.ForeColor = attendance >= 85m ? AccentGreen :
                attendance >= 70m ? Color.FromArgb(250, 200, 60) :
                Color.FromArgb(240, 100, 100);
        }

        private static string GetAlgorithmDisplayName(PredictionAlgorithm algorithm)
        {
            switch (algorithm)
            {
                case PredictionAlgorithm.ExpertFormula:
                    return "Экспертная формула";
                case PredictionAlgorithm.SDCA:
                    return "SDCA — линейная регрессия";
                case PredictionAlgorithm.FastForest:
                    return "FastForest — ансамбль деревьев";
                default:
                    return "Неизвестный алгоритм";
            }
        }

        // Страница 2 — Прогноз и рекомендации

        private Panel BuildPageResult()
        {
            var pg = MakePage();
            pg.Controls.Add(MakePageHeader("2. Результат прогноза",
                "Прогноз не гарантирует итоговую отметку. Ниже — результат выбранного алгоритма, его тестовые метрики и рекомендации."));

            pnlGPACard = MakeCard(new Point(20, 90), new Size(940, 130));
            pnlGPACard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pnlGPACard.Paint += PnlGPACard_Paint;

            lblGPAValue = new Label
            {
                Text = "—",
                Font = new Font("Segoe UI", 52f, FontStyle.Bold),
                ForeColor = AccentBlue,
                AutoSize = false,
                Size = new Size(200, 110),
                Location = new Point(20, 10),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent
            };
            lblGPAName = new Label
            {
                Text = "Ожидание данных...",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = TextPrimary,
                AutoSize = false,
                Size = new Size(700, 30),
                Location = new Point(235, 25),
                BackColor = Color.Transparent
            };
            lblGPAConclusion = new Label
            {
                Text = "Введите данные и нажмите «Рассчитать прогноз»",
                Font = new Font("Segoe UI", 10.5f),
                ForeColor = TextSecond,
                AutoSize = false,
                Size = new Size(700, 60),
                Location = new Point(235, 60),
                BackColor = Color.Transparent
            };
            pnlGPACard.Controls.AddRange(
                new Control[] { lblGPAValue, lblGPAName, lblGPAConclusion });
            pg.Controls.Add(pnlGPACard);

            // Метрики
            string[] mTitles = { "R²", "MAE", "RMSE" };
            string[] mHints = { "Ближе к 1 — лучше",
                                  "Средняя ошибка в баллах; ↓ лучше",
                                  "Сильнее штрафует крупные ошибки" };
            var mLabels = new Label[3];
            int mW = (940 - 20) / 3;

            for (int i = 0; i < 3; i++)
            {
                var card = MakeCard(new Point(20 + i * (mW + 10), 238),
                    new Size(mW, 90));
                var lTitle = new Label
                {
                    Text = mTitles[i],
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    ForeColor = AccentBlue,
                    Location = new Point(16, 12),
                    AutoSize = true,
                    BackColor = Color.Transparent
                };
                var lVal = new Label
                {
                    Text = "—",
                    Font = new Font("Segoe UI", 20f, FontStyle.Bold),
                    ForeColor = TextPrimary,
                    Location = new Point(16, 30),
                    AutoSize = true,
                    BackColor = Color.Transparent
                };
                var lHint = new Label
                {
                    Text = mHints[i],
                    Font = new Font("Segoe UI", 9f),
                    ForeColor = TextSecond,
                    Location = new Point(16, 65),
                    Size = new Size(mW - 30, 20),
                    AutoSize = false,
                    AutoEllipsis = true,
                    BackColor = Color.Transparent
                };
                mLabels[i] = lVal;
                card.Controls.AddRange(new Control[] { lTitle, lVal, lHint });
                pg.Controls.Add(card);
            }
            lblR2Val = mLabels[0];
            lblMAEVal = mLabels[1];
            lblRMSEVal = mLabels[2];

            var lblMetricSource = new Label
            {
                Text = "Метрики рассчитаны на тестовой части синтетических данных. Это характеристики модели в эксперименте, а не мера уверенности в прогнозе конкретного студента.",
                Location = new Point(24, 332),
                Size = new Size(910, 30),
                AutoSize = false,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = TextSecond,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            pg.Controls.Add(lblMetricSource);

            btnExportExcel = MakeAccentButton("📥  Excel", 20, 370, 150, 42,
                Color.FromArgb(33, 140, 75));
            btnExportExcel.Enabled = false;
            btnExportExcel.Click += BtnExportExcel_Click;

            btnExportPdf = MakeAccentButton("📄  PDF", 180, 370, 150, 42,
                Color.FromArgb(185, 40, 40));
            btnExportPdf.Enabled = false;
            btnExportPdf.Click += BtnExportPdf_Click;

            pg.Controls.AddRange(new Control[] { btnExportExcel, btnExportPdf });

            btnScenario = MakeAccentButton("🔮  Что если", 340, 370, 150, 42,
                Color.FromArgb(111, 70, 200));
            btnScenario.Enabled = false;
            btnScenario.Click += BtnScenario_Click;
            pg.Controls.Add(btnScenario);

            lblSelectedAlgorithm = new Label
            {
                Text = "Метод прогнозирования: —",
                Location = new Point(510, 374),
                Size = new Size(430, 34),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = AccentBlue,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            pg.Controls.Add(lblSelectedAlgorithm);

            var cardRec = MakeCard(new Point(20, 428),
                new Size(940, pg.Height - 448));
            cardRec.Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                             AnchorStyles.Left | AnchorStyles.Right;
            cardRec.Controls.Add(MakeSectionLabel("💬  Рекомендации", 16, 14));

            rtbRecommendations = new RichTextBox
            {
                Location = new Point(10, 45),
                Size = new Size(cardRec.Width - 20, cardRec.Height - 55),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                              AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Segoe UI", 10.5f),
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                Text = "После расчёта здесь появятся персональные рекомендации.",
                ForeColor = TextSecond,
                BackColor = BgCard,
                ScrollBars = RichTextBoxScrollBars.Vertical
            };
            cardRec.Controls.Add(rtbRecommendations);
            pg.Controls.Add(cardRec);

            return pg;
        }

        // Страница 3 — Аналитическая панель в стиле референса
        private Panel BuildPageCharts()
        {
            var pg = MakePage();
            pg.AutoScroll = true;
            pg.Controls.Add(MakePageHeader("3. Аналитика",
                "Сводка по последнему выбранному студенту: прогноз, посещаемость и учебные показатели."));

            dashboardPeriodLabel = new Label
            {
                Text = DateTime.Now.ToString("dd.MM.yyyy"),
                Size = new Size(124, 32),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = AccentPurple,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            pg.Controls.Add(dashboardPeriodLabel);

            string[] metricTitles =
            {
                "ПРОГНОЗ ОЦЕНКИ", "ПОСЕЩАЕМОСТЬ", "ТЕКУЩАЯ ОЦЕНКА", "ВЫПОЛНЕНИЕ ЗАДАНИЙ"
            };
            string[] metricInitial = { "—", "—", "—", "—" };
            string[] metricInitialHints =
            {
                "Ожидает расчёта", "Нет данных", "Нет данных", "Нет данных"
            };
            Color[] metricAccents = { AccentPurple, AccentBlue, AccentCyan, AccentGreen };

            dashboardMetricCards = new Panel[4];
            dashboardMetricTitles = new Label[4];
            dashboardMetricValues = new Label[4];
            dashboardMetricHints = new Label[4];

            for (int i = 0; i < 4; i++)
            {
                int accentIndex = i;
                var card = MakeCard(Point.Empty, new Size(200, 90));
                card.Paint += (sender, args) =>
                {
                    args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var brush = new SolidBrush(metricAccents[accentIndex]))
                        args.Graphics.FillEllipse(brush, card.Width - 25, 16, 7, 7);
                };

                var title = new Label
                {
                    Text = metricTitles[i],
                    Location = new Point(16, 12),
                    AutoSize = false,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    ForeColor = TextSecond,
                    BackColor = Color.Transparent
                };
                var value = new Label
                {
                    Text = metricInitial[i],
                    Location = new Point(16, 31),
                    AutoSize = false,
                    Font = new Font("Segoe UI", 21f, FontStyle.Bold),
                    ForeColor = TextPrimary,
                    BackColor = Color.Transparent
                };
                var hint = new Label
                {
                    Text = metricInitialHints[i],
                    Location = new Point(17, 64),
                    AutoSize = false,
                    Font = new Font("Segoe UI", 8.3f),
                    ForeColor = TextSecond,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };

                dashboardMetricCards[i] = card;
                dashboardMetricTitles[i] = title;
                dashboardMetricValues[i] = value;
                dashboardMetricHints[i] = hint;
                card.Controls.AddRange(new Control[] { title, value, hint });
                pg.Controls.Add(card);
            }

            dashboardGaugeCard = MakeCard(Point.Empty, new Size(320, 320));
            dashboardGaugeCard.Controls.Add(MakeSectionLabel("Посещаемость и активность", 18, 14));
            pnlAttendanceGauge = new BufferedPanel
            {
                Location = new Point(10, 44),
                BackColor = Color.Transparent,
                Tag = "dashboardChart"
            };
            pnlAttendanceGauge.Paint += PnlAttendanceGauge_Paint;
            dashboardGaugeCard.Controls.Add(pnlAttendanceGauge);
            pg.Controls.Add(dashboardGaugeCard);

            dashboardBarsCard = MakeCard(Point.Empty, new Size(600, 320));
            dashboardBarsCard.Controls.Add(MakeSectionLabel("Академические показатели", 18, 14));
            var barNote = new Label
            {
                Text = "Цветной столбец — значение студента; синий — условный ориентир, не среднее по группе",
                Location = new Point(18, 37),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            dashboardBarsCard.Controls.Add(barNote);
            pnlAcademicBars = new BufferedPanel
            {
                Location = new Point(10, 62),
                BackColor = Color.Transparent,
                Tag = "dashboardChart"
            };
            pnlAcademicBars.Paint += PnlAcademicBars_Paint;
            dashboardBarsCard.Controls.Add(pnlAcademicBars);
            pg.Controls.Add(dashboardBarsCard);

            // Старые ссылки сохраняются для совместимых вызовов обновления графиков.
            pnlStudentChart = pnlAcademicBars;
            pnlImportanceChart = pnlAttendanceGauge;

            dashboardActivityCard = MakeCard(Point.Empty, new Size(280, 215));
            dashboardActivityCard.Controls.Add(MakeSectionLabel("Дополнительная активность", 18, 14));
            pnlActivitySummary = new BufferedPanel
            {
                Location = new Point(12, 46),
                BackColor = Color.Transparent,
                Tag = "dashboardChart"
            };
            pnlActivitySummary.Paint += PnlActivitySummary_Paint;
            dashboardActivityCard.Controls.Add(pnlActivitySummary);
            pg.Controls.Add(dashboardActivityCard);

            dashboardModelCard = MakeCard(Point.Empty, new Size(280, 215));
            dashboardModelCard.Controls.Add(MakeSectionLabel("Модель прогнозирования", 18, 14));
            pnlModelSummary = new BufferedPanel
            {
                Location = new Point(12, 46),
                BackColor = Color.Transparent,
                Tag = "dashboardChart"
            };
            pnlModelSummary.Paint += PnlModelSummary_Paint;
            dashboardModelCard.Controls.Add(pnlModelSummary);
            pg.Controls.Add(dashboardModelCard);

            dashboardRecommendationCard = MakeCard(Point.Empty, new Size(280, 215));
            dashboardRecommendationCard.Controls.Add(MakeSectionLabel("Рекомендации", 18, 14));
            pnlRecommendationSummary = new BufferedPanel
            {
                Location = new Point(12, 46),
                BackColor = Color.Transparent,
                Tag = "dashboardChart"
            };
            pnlRecommendationSummary.Paint += PnlRecommendationSummary_Paint;
            dashboardRecommendationCard.Controls.Add(pnlRecommendationSummary);
            pg.Controls.Add(dashboardRecommendationCard);

            pg.Resize += (sender, args) => LayoutDashboard(pg);
            LayoutDashboard(pg);
            RefreshDashboard();
            return pg;
        }

        private void LayoutDashboard(Panel page)
        {
            if (page == null || dashboardMetricCards == null ||
                dashboardMetricCards.Length != 4 || dashboardGaugeCard == null)
                return;

            int margin = 24;
            int gap = 14;
            int contentWidth = Math.Max(600, page.ClientSize.Width - margin * 2);
            int metricWidth = Math.Max(145, (contentWidth - gap * 3) / 4);

            if (dashboardPeriodLabel != null)
                dashboardPeriodLabel.Location = new Point(
                    Math.Max(margin, page.ClientSize.Width - dashboardPeriodLabel.Width - margin), 22);

            for (int i = 0; i < dashboardMetricCards.Length; i++)
            {
                Panel card = dashboardMetricCards[i];
                int x = margin + i * (metricWidth + gap);
                card.Bounds = new Rectangle(x, 90, metricWidth, 90);

                dashboardMetricTitles[i].Bounds = new Rectangle(16, 12, metricWidth - 38, 18);
                dashboardMetricValues[i].Bounds = new Rectangle(16, 32, metricWidth - 30, 32);
                dashboardMetricHints[i].Bounds = new Rectangle(17, 65, metricWidth - 32, 17);
            }

            int middleY = 194;
            int middleHeight = 320;
            int gaugeWidth = Math.Min(410, Math.Max(280, (int)((contentWidth - gap) * 0.35f)));
            int barsWidth = Math.Max(300, contentWidth - gaugeWidth - gap);

            dashboardGaugeCard.Bounds = new Rectangle(margin, middleY, gaugeWidth, middleHeight);
            dashboardBarsCard.Bounds = new Rectangle(margin + gaugeWidth + gap, middleY,
                barsWidth, middleHeight);

            pnlAttendanceGauge.Bounds = new Rectangle(10, 44,
                dashboardGaugeCard.Width - 20, dashboardGaugeCard.Height - 54);
            pnlAcademicBars.Bounds = new Rectangle(10, 62,
                dashboardBarsCard.Width - 20, dashboardBarsCard.Height - 72);

            int bottomY = middleY + middleHeight + 18;
            int bottomHeight = 218;
            int bottomWidth = (contentWidth - gap * 2) / 3;
            dashboardActivityCard.Bounds = new Rectangle(margin, bottomY, bottomWidth, bottomHeight);
            dashboardModelCard.Bounds = new Rectangle(margin + bottomWidth + gap, bottomY,
                bottomWidth, bottomHeight);
            dashboardRecommendationCard.Bounds = new Rectangle(margin + (bottomWidth + gap) * 2,
                bottomY, contentWidth - (bottomWidth + gap) * 2, bottomHeight);

            pnlActivitySummary.Bounds = new Rectangle(12, 46,
                dashboardActivityCard.Width - 24, dashboardActivityCard.Height - 56);
            pnlModelSummary.Bounds = new Rectangle(12, 46,
                dashboardModelCard.Width - 24, dashboardModelCard.Height - 56);
            pnlRecommendationSummary.Bounds = new Rectangle(12, 46,
                dashboardRecommendationCard.Width - 24, dashboardRecommendationCard.Height - 56);

            page.AutoScrollMinSize = new Size(0, bottomY + bottomHeight + 24);
            InvalidateDashboardCharts();
        }

        private Panel BuildPageDatabase()
        {
            var pg = MakePage();
            pg.Controls.Add(MakePageHeader("4. История прогнозов",
                "Список сохранённых расчётов. Двойной щелчок по строке открывает запись для просмотра или редактирования."));

            // Статистика
            string[] sTitles = { "Всего", "Средний балл", "Макс. балл", "Мин. балл" };
            int sW = (940 - 30) / 4;
            var statLabels = new Label[4];
            for (int i = 0; i < 4; i++)
            {
                var card = MakeCard(new Point(20 + i * (sW + 10), 90),
                    new Size(sW, 90));
                var lt = new Label
                {
                    Text = sTitles[i],
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    ForeColor = AccentBlue,
                    Location = new Point(16, 12),
                    AutoSize = true,
                    BackColor = Color.Transparent
                };
                var lv = new Label
                {
                    Text = "—",
                    Font = new Font("Segoe UI", 22f, FontStyle.Bold),
                    ForeColor = TextPrimary,
                    Location = new Point(16, 32),
                    AutoSize = true,
                    BackColor = Color.Transparent
                };
                statLabels[i] = lv;
                card.Controls.AddRange(new Control[] { lt, lv });
                pg.Controls.Add(card);
            }
            lblDbTotal = statLabels[0];
            lblDbAvg = statLabels[1];
            lblDbMax = statLabels[2];
            lblDbMin = statLabels[3];

            // Панель управления
            var cardCtrl = MakeCard(new Point(20, 198), new Size(940, 60));
            cardCtrl.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            txtSearch = new TextBox
            {
                Location = new Point(16, 16),
                Size = new Size(220, 28),
                Font = new Font("Segoe UI", 10f),
                BorderStyle = BorderStyle.None,
                BackColor = BgCard,
                ForeColor = TextPrimary,
                Text = "🔍 Поиск по имени..."
            };
            txtSearch.GotFocus += (s, e) => {
                if (txtSearch.Text.StartsWith("🔍")) txtSearch.Text = "";
            };
            txtSearch.LostFocus += (s, e) => {
                if (txtSearch.Text == "") txtSearch.Text = "🔍 Поиск по имени...";
            };
            txtSearch.TextChanged += (s, e) => RefreshDatabase();

            var btnEdit = MakeAccentButton("✏️  Изменить", 246, 12, 112, 36,
                Color.FromArgb(80, 100, 180));
            btnEdit.Click += BtnEditStudent_Click;

            var btnActualGrade = MakeAccentButton("Внести итоговую оценку", 366, 12, 164, 36,
                Color.FromArgb(42, 145, 145));
            btnActualGrade.Click += BtnActualGrade_Click;

            var btnDel = MakeAccentButton("Удалить запись", 538, 12, 118, 36,
                Color.FromArgb(185, 40, 40));
            btnDel.Click += BtnDeleteStudent_Click;

            var btnLoad = MakeAccentButton("Импорт из Excel", 664, 12, 130, 36,
                Color.FromArgb(41, 98, 163));
            btnLoad.Click += BtnImportExcel_Click;

            var btnTemplate = MakeAccentButton("Шаблон Excel", 802, 12, 112, 36,
                Color.FromArgb(60, 100, 60));
            btnTemplate.Click += BtnDownloadTemplate_Click;

            cardCtrl.Controls.AddRange(
                new Control[] { txtSearch, btnEdit, btnActualGrade, btnDel, btnLoad, btnTemplate });
            pg.Controls.Add(cardCtrl);

            // Таблица
            var cardGrid = MakeCard(new Point(20, 272),
                new Size(940, pg.Height - 292));
            cardGrid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                              AnchorStyles.Left | AnchorStyles.Right;

            dgvStudents = new DataGridView
            {
                Location = new Point(8, 8),
                Size = new Size(cardGrid.Width - 16, cardGrid.Height - 16),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                                    AnchorStyles.Left | AnchorStyles.Right,
                BackgroundColor = BgCard,
                BorderStyle = BorderStyle.None,
                EnableHeadersVisualStyles = false,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                Font = new Font("Segoe UI", 9.5f),
                GridColor = BorderColor
            };
            dgvStudents.ColumnHeadersDefaultCellStyle.BackColor =
                _isDarkTheme ? Color.FromArgb(28, 43, 66) : Color.FromArgb(40, 77, 132);
            dgvStudents.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvStudents.ColumnHeadersDefaultCellStyle.Font =
                new Font("Segoe UI", 9.5f, FontStyle.Bold);
            dgvStudents.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 0, 0);
            dgvStudents.ColumnHeadersDefaultCellStyle.SelectionBackColor = dgvStudents.ColumnHeadersDefaultCellStyle.BackColor;
            dgvStudents.ColumnHeadersHeight = 42;
            dgvStudents.RowTemplate.Height = 36;
            dgvStudents.DefaultCellStyle.BackColor = BgCard;
            dgvStudents.DefaultCellStyle.ForeColor = TextPrimary;
            dgvStudents.DefaultCellStyle.SelectionBackColor = Color.FromArgb(41, 98, 163);
            dgvStudents.DefaultCellStyle.SelectionForeColor = Color.White;
            dgvStudents.DefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
            dgvStudents.AlternatingRowsDefaultCellStyle.BackColor =
                _isDarkTheme ? Color.FromArgb(33, 33, 52) : Color.FromArgb(248, 250, 255);
            dgvStudents.AlternatingRowsDefaultCellStyle.SelectionBackColor =
                Color.FromArgb(41, 98, 163);
            dgvStudents.AlternatingRowsDefaultCellStyle.SelectionForeColor = Color.White;

            var cols = new (string Name, string Header, int Width)[]
            {
                ("Id",                   "#",           45),
                ("StudentName",          "Имя",        150),
                ("CreatedAt",            "Дата",       130),
                ("PredictedGPA",         "Прогноз",             78),
                ("ActualFinalGrade",     "Итоговая оценка",      100),
                ("ForecastError",        "Отклонение факт−прогноз", 125),
                ("Algorithm",            "Алгоритм",             145),
                ("Absences",             "Пропуски",             70),
                ("PreviousGrade",        "Предыдущая оценка",    100),
                ("AssignmentCompletion", "Задания, %",           90),
                ("OnTimeCompletion",     "В срок, %",            85),
                ("Conferences",          "Конференции",          90),
                ("SocialActivity",       "Общественная активность", 120),
                ("SleepHours",           "Сон, ч",               65),
                ("FamilySupport",        "Поддержка семьи",      105),
                ("Motivation",           "Мотивация",            85),
                ("Conclusion",           "Вывод",      200),
            };
            foreach (var (name, header, width) in cols)
                dgvStudents.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = name,
                    HeaderText = header,
                    Width = width,
                    SortMode = DataGridViewColumnSortMode.Automatic
                });

            dgvStudents.CellFormatting += DgvStudents_CellFormatting;
            dgvStudents.SortCompare += DgvStudents_SortCompare;
            dgvStudents.CellDoubleClick += DgvStudents_CellDoubleClick;
            cardGrid.Controls.Add(dgvStudents);
            pg.Controls.Add(cardGrid);

            return pg;
        }

        // Страница 6 — Реальная оценка качества прогнозов

        private Panel BuildPageActualEvaluation()
        {
            var pg = MakePage();
            pg.AutoScroll = true;
            pg.Controls.Add(MakePageHeader(
                "6. Проверка прогноза по факту",
                "Внесите итоговую оценку после завершения периода. Для честного сравнения алгоритмов используйте общую выборку."));

            // Сводная карточка: показываем объём реальных наблюдений,
            // но не объявляем лучший алгоритм, поскольку алгоритмы могли
            // оцениваться на разных наборах студентов.
            var summaryCard = MakeCard(new Point(20, 92), new Size(940, 148));
            summaryCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            summaryCard.Controls.Add(MakeSectionLabel("Наблюдения с известной итоговой оценкой", 18, 12));

            lblActualEvalCount = new Label
            {
                Text = "0",
                Location = new Point(20, 42),
                Size = new Size(190, 42),
                Font = new Font("Segoe UI", 25f, FontStyle.Bold),
                ForeColor = AccentCyan,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            summaryCard.Controls.Add(lblActualEvalCount);

            lblActualEvalMethods = new Label
            {
                Text = "Пока нет оценённых прогнозов",
                Location = new Point(220, 48),
                Size = new Size(350, 30),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            summaryCard.Controls.Add(lblActualEvalMethods);

            var btnOpenPairedForecast = MakeAccentButton(
                "Сравнить 3 алгоритма", 585, 42, 190, 38, AccentPurple);
            btnOpenPairedForecast.Click += BtnOpenPairedForecast_Click;
            summaryCard.Controls.Add(btnOpenPairedForecast);

            var btnRefreshActual = MakeAccentButton(
                "↻  Обновить", 790, 42, 130, 38, AccentBlue);
            btnRefreshActual.Click += (sender, args) => RefreshActualEvaluation();
            summaryCard.Controls.Add(btnRefreshActual);

            pg.Controls.Add(summaryCard);

            // Таблица метрик по каждому алгоритму.
            var metricsCard = MakeCard(new Point(20, 258), new Size(940, 300));
            metricsCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            metricsCard.Controls.Add(MakeSectionLabel("Метрики на фактических данных", 18, 14));

            dgvActualEvaluations = new DataGridView
            {
                Location = new Point(16, 48),
                Size = new Size(908, 232),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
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
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = TextPrimary
            };
            dgvActualEvaluations.ColumnHeadersDefaultCellStyle.BackColor =
                _isDarkTheme ? Color.FromArgb(28, 43, 66) : Color.FromArgb(40, 77, 132);
            dgvActualEvaluations.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvActualEvaluations.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            dgvActualEvaluations.ColumnHeadersHeight = 38;
            dgvActualEvaluations.RowTemplate.Height = 42;
            dgvActualEvaluations.DefaultCellStyle.BackColor = BgCard;
            dgvActualEvaluations.DefaultCellStyle.ForeColor = TextPrimary;
            dgvActualEvaluations.DefaultCellStyle.SelectionBackColor = Color.FromArgb(41, 98, 163);
            dgvActualEvaluations.DefaultCellStyle.SelectionForeColor = Color.White;
            dgvActualEvaluations.AlternatingRowsDefaultCellStyle.BackColor =
                _isDarkTheme ? Color.FromArgb(33, 33, 52) : Color.FromArgb(248, 250, 255);

            dgvActualEvaluations.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Algorithm",
                HeaderText = "Алгоритм",
                FillWeight = 190,
                MinimumWidth = 175
            });
            dgvActualEvaluations.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "SampleCount",
                HeaderText = "Наблюдений",
                FillWeight = 75,
                MinimumWidth = 65
            });
            dgvActualEvaluations.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "MAE",
                HeaderText = "MAE ↓ (баллы)",
                FillWeight = 105,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            dgvActualEvaluations.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "RMSE",
                HeaderText = "RMSE ↓ (баллы)",
                FillWeight = 110,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            dgvActualEvaluations.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "R2",
                HeaderText = "R²",
                FillWeight = 85,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            dgvActualEvaluations.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "MeanActual",
                HeaderText = "Средняя факт. оценка",
                FillWeight = 120,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
            });

            dgvActualEvaluations.CellFormatting += DgvActualEvaluations_CellFormatting;
            metricsCard.Controls.Add(dgvActualEvaluations);
            pg.Controls.Add(metricsCard);

            var noticeCard = MakeCard(new Point(20, 574), new Size(940, 220));
            noticeCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            noticeCard.Controls.Add(MakeSectionLabel("Как интерпретировать результаты", 18, 14));

            lblActualEvalNotice = new Label
            {
                Location = new Point(18, 48),
                Size = new Size(900, 154),
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.TopLeft,
                Text =
                    "MAE — средняя абсолютная ошибка в баллах. RMSE тоже измеряется в баллах, но сильнее увеличивается " +
                    "при крупных промахах. Для обеих метрик меньшее значение лучше. R² показывает, насколько прогнозы " +
                    "согласуются с разбросом фактических оценок: ближе к 1 — лучше; значение может быть отрицательным." +
                    Environment.NewLine + Environment.NewLine +
                    "Здесь учитываются только прогнозы из обычной истории, для которых внесена итоговая оценка. У разных " +
                    "алгоритмов могут быть разные наборы записей, поэтому их показатели не всегда напрямую сопоставимы. " +
                    "Для честного сравнения на одних и тех же студентах нажмите «Сравнить 3 алгоритма»."
            };
            noticeCard.Controls.Add(lblActualEvalNotice);
            pg.Controls.Add(noticeCard);

            return pg;
        }

        private void RefreshActualEvaluation()
        {
            if (dgvActualEvaluations == null || _dbService == null ||
                _actualForecastEvaluationService == null)
                return;

            try
            {
                List<StudentRecord> records = _dbService.GetEvaluatedStudents();
                List<ActualForecastEvaluation> evaluations =
                    _actualForecastEvaluationService.Evaluate(records);

                dgvActualEvaluations.Rows.Clear();
                int methodsWithData = 0;
                foreach (ActualForecastEvaluation evaluation in evaluations)
                {
                    if (evaluation.SampleCount > 0) methodsWithData++;

                    dgvActualEvaluations.Rows.Add(
                        evaluation.AlgorithmName,
                        evaluation.SampleCount.ToString(),
                        evaluation.MAE.HasValue ? evaluation.MAE.Value.ToString("F4") : "—",
                        evaluation.RMSE.HasValue ? evaluation.RMSE.Value.ToString("F4") : "—",
                        evaluation.R2.HasValue ? evaluation.R2.Value.ToString("F4") : "—",
                        evaluation.MeanActualGrade.HasValue
                            ? evaluation.MeanActualGrade.Value.ToString("F2")
                            : "—");
                }

                int totalObservations = 0;
                foreach (ActualForecastEvaluation evaluation in evaluations)
                    totalObservations += evaluation.SampleCount;

                lblActualEvalCount.Text = totalObservations.ToString();
                lblActualEvalMethods.Text = methodsWithData == 0
                    ? "Пока нет прогнозов с фактическими оценками"
                    : "Данные имеются по алгоритмам: " + methodsWithData + " из " + evaluations.Count;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось рассчитать метрики по фактическим данным:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка оценки",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void DgvActualEvaluations_CellFormatting(
            object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.Value == null) return;

            string columnName = dgvActualEvaluations.Columns[e.ColumnIndex].Name;
            if (columnName == "MAE" || columnName == "RMSE")
            {
                if (e.Value.ToString() != "—")
                {
                    e.CellStyle.ForeColor = AccentCyan;
                    e.CellStyle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                }
            }
            else if (columnName == "R2" && e.Value.ToString() != "—")
            {
                if (double.TryParse(e.Value.ToString(), out double r2))
                {
                    e.CellStyle.ForeColor = r2 >= 0.5 ? AccentGreen :
                        r2 >= 0.0 ? Color.FromArgb(240, 180, 40) :
                                    Color.FromArgb(240, 100, 100);
                    e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                }
            }
        }

        // Страница 5 — Математические модели

        private Panel BuildPageModels()
        {
            var pg = MakePage();
            pg.AutoScroll = true;
            pg.Controls.Add(MakePageHeader(
                "5. Эксперименты с моделями",
                "Сравнение алгоритмов в контролируемых сценариях на искусственных данных, а не на реальных студентах."));

            var cardRun = MakeCard(new Point(20, 90), new Size(940, 148));
            cardRun.Controls.Add(MakeSectionLabel("Рабочие модели", 18, 12));

            btnRetrainModels = MakeAccentButton(
                "Переобучить рабочие модели", 18, 42, 250, 34, AccentPurple);
            btnRetrainModels.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnRetrainModels.Click += BtnRetrainModels_Click;
            cardRun.Controls.Add(btnRetrainModels);

            cardRun.Controls.Add(new Label
            {
                Text = "Обновляет модели на стандартной синтетической выборке и сохраняет локальный кэш. База студентов не используется.",
                Location = new Point(18, 84),
                Size = new Size(250, 50),
                AutoSize = false,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            });

            cardRun.Controls.Add(MakeSectionLabel("Исследовательский эксперимент", 290, 12));
            cmbExperimentScenario = new ComboBox
            {
                Location = new Point(290, 42),
                Size = new Size(390, 34),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = BgCard,
                ForeColor = TextPrimary,
                IntegralHeight = false
            };
            cmbExperimentScenario.Items.Add("Контрольный — экспертная формула");
            cmbExperimentScenario.Items.Add("Независимая линейная зависимость");
            cmbExperimentScenario.Items.Add("Нелинейная зависимость");
            cmbExperimentScenario.SelectedIndex = 0;
            cmbExperimentScenario.SelectedIndexChanged += CmbExperimentScenario_SelectedIndexChanged;
            cardRun.Controls.Add(cmbExperimentScenario);

            btnRunAcademicExperiment = MakeAccentButton(
                "▶  Запустить эксперимент", 700, 42, 220, 38, AccentBlue);
            btnRunAcademicExperiment.Click += BtnRunAcademicExperiment_Click;
            cardRun.Controls.Add(btnRunAcademicExperiment);

            lblScenarioDescription = new Label
            {
                Text = SyntheticAcademicDataGenerator.GetScenarioDescription(SyntheticAcademicScenario.WeightedControl),
                Location = new Point(290, 84),
                Size = new Size(625, 50),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            cardRun.Controls.Add(lblScenarioDescription);
            CmbExperimentScenario_SelectedIndexChanged(null, EventArgs.Empty);
            pg.Controls.Add(cardRun);

            var cardTable = MakeCard(new Point(20, 254), new Size(940, 304));
            cardTable.Controls.Add(MakeSectionLabel("Результаты сравнения: обучение и тест", 18, 14));

            btnExportExperimentExcel = MakeAccentButton(
                "Экспорт полного отчёта в Excel", 690, 8, 230, 32, Color.FromArgb(33, 140, 75));
            btnExportExperimentExcel.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            btnExportExperimentExcel.Enabled = false;
            btnExportExperimentExcel.Click += BtnExportExperimentExcel_Click;
            cardTable.Controls.Add(btnExportExperimentExcel);
            lblExperimentSummary = new Label
            {
                Text = "Выберите сценарий и запустите расчёт. Все три метода проверяются на общей тестовой части одной синтетической выборки.",
                Location = new Point(16, 42),
                Size = new Size(908, 34),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            cardTable.Controls.Add(lblExperimentSummary);

            dgvModelEvaluations = CreateAcademicExperimentGrid(
                new Point(16, 82), new Size(908, 204));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("ModelName", "Модель", 165, 150));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("ModelType", "Метод", 145, 130));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("TrainMAE", "Train MAE", 78, 70, "F4"));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("TestMAE", "Test MAE", 78, 70, "F4"));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("TrainRMSE", "Train RMSE", 84, 76, "F4"));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("TestRMSE", "Test RMSE", 84, 76, "F4"));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("TrainR2", "Train R²", 78, 70, "F4"));
            dgvModelEvaluations.Columns.Add(CreateAcademicExperimentColumn("TestR2", "Test R²", 78, 70, "F4"));
            cardTable.Controls.Add(dgvModelEvaluations);
            pg.Controls.Add(cardTable);

            var cardCharts = MakeCard(new Point(20, 574), new Size(940, 390));
            cardCharts.Controls.Add(MakeSectionLabel("Диагностика прогнозов на тестовой выборке", 18, 14));
            var chartNote = new Label
            {
                Text = "Точки соответствуют объектам тестовой выборки. На первом графике диагональ — идеальный прогноз. Остаток = факт − прогноз: положительный означает недооценку, отрицательный — переоценку.",
                Location = new Point(16, 42),
                Size = new Size(908, 38),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            cardCharts.Controls.Add(chartNote);

            picAcademicActualVsPredicted = new PictureBox
            {
                Location = new Point(16, 84),
                Size = new Size(440, 286),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = BgCard,
                BorderStyle = BorderStyle.FixedSingle
            };
            picAcademicResiduals = new PictureBox
            {
                Location = new Point(468, 84),
                Size = new Size(456, 286),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = BgCard,
                BorderStyle = BorderStyle.FixedSingle
            };
            cardCharts.Controls.Add(picAcademicActualVsPredicted);
            cardCharts.Controls.Add(picAcademicResiduals);
            pg.Controls.Add(cardCharts);

            var cardPfi = MakeCard(new Point(20, 980), new Size(940, 354));
            cardPfi.Controls.Add(MakeSectionLabel("Permutation Feature Importance (PFI)", 18, 14));
            var pfiNote = new Label
            {
                Text = "PFI: перестановка признака и изменение метрик. Gain FastForest: накопленный выигрыш разбиений деревьев регрессии (не классификационный Gini). SHAP: значения Шепли, усреднённые по конечному фону и тестовым наблюдениям; предыдущая оценка и её наличие объясняются совместно. Все методы показывают связь модели с признаками, а не причинность.",
                Location = new Point(16, 42),
                Size = new Size(908, 70),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            cardPfi.Controls.Add(pfiNote);

            dgvFeatureImportance = CreateAcademicExperimentGrid(
                new Point(16, 120), new Size(908, 220));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("Feature", "Признак", 175, 150));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("SdcaDeltaR2", "SDCA ΔR²", 92, 82, "+0.0000;-0.0000;0.0000"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("SdcaDeltaMae", "SDCA ΔMAE", 92, 82, "+0.0000;-0.0000;0.0000"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("SdcaShare", "SDCA доля %", 88, 78, "F1"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("ForestDeltaR2", "FF ΔR²", 92, 82, "+0.0000;-0.0000;0.0000"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("ForestDeltaMae", "FF ΔMAE", 92, 82, "+0.0000;-0.0000;0.0000"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("ForestShare", "FF доля %", 88, 78, "F1"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("ForestSplitGain", "FF gain", 82, 72, "F4"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("ForestGainShare", "FF gain %", 82, 72, "F1"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("SdcaShapAbs", "SDCA SHAP |φ|", 94, 82, "F4"));
            dgvFeatureImportance.Columns.Add(CreateAcademicExperimentColumn("ForestShapAbs", "FF SHAP |φ|", 94, 82, "F4"));
            cardPfi.Controls.Add(dgvFeatureImportance);
            pg.Controls.Add(cardPfi);

            var cardWeights = MakeCard(new Point(20, 1350), new Size(940, 290));
            cardWeights.Controls.Add(MakeSectionLabel("Коэффициенты линейной модели SDCA", 18, 14));
            lblLinearWeightsNote = new Label
            {
                Text = "Коэффициенты будут показаны после запуска эксперимента. Они относятся к нормализованным Mean-Variance признакам.",
                Location = new Point(16, 42),
                Size = new Size(908, 48),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
            cardWeights.Controls.Add(lblLinearWeightsNote);

            dgvLinearWeights = CreateAcademicExperimentGrid(
                new Point(16, 98), new Size(908, 178));
            dgvLinearWeights.Columns.Add(CreateAcademicExperimentColumn("Feature", "Признак", 210, 180));
            dgvLinearWeights.Columns.Add(CreateAcademicExperimentColumn("Weight", "Вес на 1 SD", 100, 90, "+0.0000;-0.0000;0.0000"));
            cardWeights.Controls.Add(dgvLinearWeights);
            pg.Controls.Add(cardWeights);

            var cardNotice = MakeCard(new Point(20, 1656), new Size(940, 205));
            cardNotice.Controls.Add(MakeSectionLabel("Методические замечания", 18, 14));
            rtbExperimentNotice = new RichTextBox
            {
                Location = new Point(16, 46),
                Size = new Size(908, 142),
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = BgCard,
                ForeColor = TextSecond,
                Font = new Font("Segoe UI", 9f),
                DetectUrls = false,
                WordWrap = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                Text = "Эксперименты используют синтетические данные, созданные программой по заданным правилам. Они позволяют сравнить алгоритмы и проверить устойчивость в рамках этих сценариев, но не доказывают точность на реальных студентах. MAE и RMSE измеряются в баллах; меньше — лучше. R² ближе к 1 — лучше, отрицательное значение возможно."
            };
            cardNotice.Controls.Add(rtbExperimentNotice);
            pg.Controls.Add(cardNotice);

            return pg;
        }

        private DataGridView CreateAcademicExperimentGrid(Point location, Size size)
        {
            DataGridView grid = new DataGridView
            {
                Location = location,
                Size = size,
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
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextPrimary
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = BgSidebar;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.ColumnHeadersHeight = 38;
            grid.RowTemplate.Height = 30;
            grid.DefaultCellStyle.BackColor = BgCard;
            grid.DefaultCellStyle.ForeColor = TextPrimary;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(41, 98, 163);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.AlternatingRowsDefaultCellStyle.BackColor =
                _isDarkTheme ? Color.FromArgb(33, 33, 52) : Color.FromArgb(248, 250, 255);
            return grid;
        }

        private static DataGridViewTextBoxColumn CreateAcademicExperimentColumn(
            string name, string header, float fillWeight, int minimumWidth, string format = null)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                FillWeight = fillWeight,
                MinimumWidth = minimumWidth,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };

            if (!string.IsNullOrEmpty(format))
            {
                column.DefaultCellStyle = new DataGridViewCellStyle
                {
                    Format = format,
                    Alignment = DataGridViewContentAlignment.MiddleRight
                };
            }

            return column;
        }

        private async void BtnRetrainModels_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show(
                this,
                "Переобучить рабочие модели SDCA и FastForest?\r\n\r\n" +
                "Будут использованы стандартные синтетические данные. " +
                "История студентов и внесённые фактические оценки не изменятся.",
                "Подтверждение переобучения",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            btnRetrainModels.Enabled = false;
            try
            {
                SetStatus("⏳ Переобучение рабочих моделей...");
                MLService retrainedService = await Task.Run(
                    () => new MLService(true));

                // Действующий сервис заменяется только после успешного обучения.
                _mlService = retrainedService;
                SetStatus(retrainedService.InitializationStatus);

                MessageBox.Show(
                    retrainedService.InitializationDetails +
                    Environment.NewLine + Environment.NewLine +
                    "Каталог моделей: " + retrainedService.ModelCacheDirectoryPath,
                    "Рабочие модели обновлены",
                    MessageBoxButtons.OK,
                    retrainedService.ModelCacheSaved
                        ? MessageBoxIcon.Information
                        : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                SetStatus("❌ Не удалось переобучить модели");
                MessageBox.Show(
                    "Рабочий экземпляр модели не заменён.\r\n\r\n" + ex.Message,
                    "Ошибка переобучения",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                btnRetrainModels.Enabled = true;
            }
        }

        private void BtnExportExperimentExcel_Click(object sender, EventArgs e)
        {
            if (_lastAcademicExperimentResult == null)
                return;

            using (var dialog = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                DefaultExt = "xlsx",
                AddExtension = true,
                Title = "Сохранить полный отчёт эксперимента",
                FileName = "Полный_отчёт_эксперимента_" + DateTime.Now.ToString("yyyyMMdd_HHmm")
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                    return;

                try
                {
                    _exportService.ExportAcademicExperimentToExcel(
                        _lastAcademicExperimentResult, dialog.FileName);

                    MessageBox.Show(
                        "Полный Excel-отчёт по эксперименту сохранён. В него включены метрики, " +
                        "тестовые прогнозы, PFI, gain FastForest, SHAP и коэффициенты SDCA.",
                        "Отчёт эксперимента сохранён",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Не удалось сформировать полный Excel-отчёт:" +
                        Environment.NewLine + Environment.NewLine + ex.Message,
                        "Ошибка экспорта",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private void BtnRunRobustness_Click(object sender, EventArgs e)
        {
            using (var form = new AcademicRobustnessForm())
                form.ShowDialog(this);
        }

        private void BtnRunCrossValidation_Click(object sender, EventArgs e)
        {
            using (var form = new AcademicCrossValidationForm(GetSelectedExperimentScenario()))
                form.ShowDialog(this);
        }

        private void BtnOpenMonitoring_Click(object sender, EventArgs e)
        {
            using (var form = new AcademicModelMonitoringForm(_dbService))
                form.ShowDialog(this);
        }

        private void BtnScenario_Click(object sender, EventArgs e)
        {
            if (_currentStudent == null || _mlService == null) return;
            using (var form = new ScenarioForm(_mlService, _currentStudent, _isDarkTheme))
                form.ShowDialog(this);
        }

        private SyntheticAcademicScenario GetSelectedExperimentScenario()
        {
            if (cmbExperimentScenario == null)
                return SyntheticAcademicScenario.WeightedControl;

            switch (cmbExperimentScenario.SelectedIndex)
            {
                case 1:
                    return SyntheticAcademicScenario.IndependentLinear;
                case 2:
                    return SyntheticAcademicScenario.Nonlinear;
                default:
                    return SyntheticAcademicScenario.WeightedControl;
            }
        }

        private void CmbExperimentScenario_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lblScenarioDescription == null)
                return;

            SyntheticAcademicScenario scenario = GetSelectedExperimentScenario();
            lblScenarioDescription.Text = SyntheticAcademicDataGenerator.GetScenarioDescription(scenario) +
                Environment.NewLine +
                "Целевая зависимость: " + SyntheticAcademicDataGenerator.GetTargetFormulaDescription(scenario);
        }

        private void BtnRunAcademicExperiment_Click(object sender, EventArgs e)
        {
            if (btnRunAcademicExperiment == null)
                return;

            btnRunAcademicExperiment.Enabled = false;
            UseWaitCursor = true;
            SetStatus("⏳ Выполняется математический эксперимент...");
            lblExperimentSummary.Text = "Генерация данных, обучение моделей и расчёт метрик. Пожалуйста, дождитесь завершения.";
            Application.DoEvents();

            try
            {
                if (_academicExperimentService == null)
                    _academicExperimentService = new AcademicModelExperimentService();

                _lastAcademicExperimentResult = _academicExperimentService.Run(GetSelectedExperimentScenario());

                dgvModelEvaluations.Rows.Clear();
                foreach (AcademicModelEvaluation evaluation in _lastAcademicExperimentResult.Evaluations)
                {
                    dgvModelEvaluations.Rows.Add(
                        evaluation.ModelName,
                        evaluation.ModelType,
                        evaluation.TrainMAE,
                        evaluation.MAE,
                        evaluation.TrainRMSE,
                        evaluation.RMSE,
                        evaluation.TrainR2,
                        evaluation.R2);
                }

                lblExperimentSummary.Text =
                    "Сценарий: " + _lastAcademicExperimentResult.ScenarioName +
                    " | Наблюдений: " + _lastAcademicExperimentResult.TotalRecordCount +
                    " | Обучение: " + _lastAcademicExperimentResult.TrainingRecordCount +
                    " | Тест: " + _lastAcademicExperimentResult.TestRecordCount +
                    " | DataSeed: " + _lastAcademicExperimentResult.DataSeed +
                    " | SplitSeed: " + _lastAcademicExperimentResult.Seed +
                    " | Все методы оценены на общей тестовой выборке.";

                PopulateFeatureImportanceGrid(_lastAcademicExperimentResult);
                PopulateLinearWeightsGrid(_lastAcademicExperimentResult);
                if (btnExportExperimentExcel != null)
                    btnExportExperimentExcel.Enabled = true;
                RenderAcademicExperimentCharts(_lastAcademicExperimentResult);

                var notes = new List<string>();
                notes.Add("СЦЕНАРИЙ: " + _lastAcademicExperimentResult.ScenarioName);
                notes.Add(_lastAcademicExperimentResult.ScenarioDescription);
                notes.Add("ЦЕЛЕВАЯ ЗАВИСИМОСТЬ: " + _lastAcademicExperimentResult.TargetFormulaDescription);
                notes.Add("ИСТОЧНИК ДАННЫХ: " + _lastAcademicExperimentResult.DataSourceDescription);
                foreach (AcademicModelEvaluation evaluation in _lastAcademicExperimentResult.Evaluations)
                {
                    notes.Add(evaluation.ModelName + ": " + evaluation.Notes);
                }
                notes.Add("СРАВНЕНИЕ TRAIN/TEST: метрики обучения рассчитаны на обучающей части, тестовые метрики — на общей отложенной части. Заметно лучшие результаты на Train могут указывать на переобучение; итоговое сравнение моделей делайте по Test.");
                notes.Add("PFI: перестановка признака показывает чувствительность обученной модели к этому признаку на тестовой выборке, но не доказывает причинное влияние.");
                notes.Add("GAIN FASTFOREST: встроенная важность — накопленный gain разбиений регрессионных деревьев. Это не классический Gini для классификации.");
                notes.Add("SHAP: рассчитываются точные значения Шепли для пяти логических групп признаков, на 60 (или меньшем числе) равномерно выбранных тестовых наблюдений и фоне до 20 обучающих наблюдений. Предыдущая оценка и признак её наличия объединены.");
                notes.Add("КОЭФФИЦИЕНТЫ SDCA: значения относятся к нормализованным Mean-Variance признакам и описывают условную линейную связь при прочих равных.");
                notes.Add("ВАЖНОЕ ОГРАНИЧЕНИЕ: " + _lastAcademicExperimentResult.MethodologyNotice);
                rtbExperimentNotice.Text = string.Join(Environment.NewLine + Environment.NewLine, notes);

                SetStatus("✅ Эксперимент завершён. Получены метрики трёх моделей.");
            }
            catch (Exception ex)
            {
                SetStatus("❌ Не удалось выполнить эксперимент.");
                MessageBox.Show(
                    "Во время математического эксперимента произошла ошибка:" +
                    Environment.NewLine + Environment.NewLine + ex.Message,
                    "Ошибка эксперимента",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                UseWaitCursor = false;
                btnRunAcademicExperiment.Enabled = true;
            }
        }

        private void PopulateFeatureImportanceGrid(AcademicModelExperimentResult result)
        {
            if (dgvFeatureImportance == null)
                return;

            dgvFeatureImportance.Rows.Clear();
            Dictionary<string, FeatureImportanceItem> sdcaItems =
                new Dictionary<string, FeatureImportanceItem>(StringComparer.Ordinal);
            Dictionary<string, FeatureImportanceItem> forestItems =
                new Dictionary<string, FeatureImportanceItem>(StringComparer.Ordinal);

            if (result != null && result.LinearFeatureImportance != null)
            {
                foreach (FeatureImportanceItem item in result.LinearFeatureImportance)
                {
                    if (item != null && !string.IsNullOrEmpty(item.FeatureKey))
                        sdcaItems[item.FeatureKey] = item;
                }
            }

            if (result != null && result.FastForestFeatureImportance != null)
            {
                foreach (FeatureImportanceItem item in result.FastForestFeatureImportance)
                {
                    if (item != null && !string.IsNullOrEmpty(item.FeatureKey))
                        forestItems[item.FeatureKey] = item;
                }
            }

            Dictionary<string, FastForestSplitGainItem> gainItems =
                new Dictionary<string, FastForestSplitGainItem>(StringComparer.Ordinal);
            Dictionary<string, ShapFeatureImportanceItem> sdcaShap =
                new Dictionary<string, ShapFeatureImportanceItem>(StringComparer.Ordinal);
            Dictionary<string, ShapFeatureImportanceItem> forestShap =
                new Dictionary<string, ShapFeatureImportanceItem>(StringComparer.Ordinal);

            if (result != null && result.FastForestSplitGainImportance != null)
            {
                foreach (FastForestSplitGainItem item in result.FastForestSplitGainImportance)
                    if (item != null && !string.IsNullOrEmpty(item.FeatureKey))
                        gainItems[item.FeatureKey] = item;
            }

            if (result != null && result.ShapFeatureImportance != null)
            {
                foreach (ShapFeatureImportanceItem item in result.ShapFeatureImportance)
                {
                    if (item == null) continue;
                    if (item.ModelName == "SDCA")
                        sdcaShap[item.FeatureKey] = item;
                    else if (item.ModelName == "FastForest")
                        forestShap[item.FeatureKey] = item;
                }
            }

            string[] featureKeys = AcademicModelConfiguration.GetFeatureColumnNames();
            string[] displayNames = AcademicModelConfiguration.GetFeatureDisplayNames();
            for (int i = 0; i < featureKeys.Length && i < displayNames.Length; i++)
            {
                FeatureImportanceItem sdca;
                FeatureImportanceItem forest;
                FastForestSplitGainItem gain;
                sdcaItems.TryGetValue(featureKeys[i], out sdca);
                forestItems.TryGetValue(featureKeys[i], out forest);
                gainItems.TryGetValue(featureKeys[i], out gain);

                string shapKey = i < 4 ? "shap_group_" + i : null;
                ShapFeatureImportanceItem sdcaShapItem;
                ShapFeatureImportanceItem forestShapItem;
                if (shapKey == null)
                {
                    sdcaShapItem = null;
                    forestShapItem = null;
                }
                else
                {
                    sdcaShap.TryGetValue(shapKey, out sdcaShapItem);
                    forestShap.TryGetValue(shapKey, out forestShapItem);
                }

                dgvFeatureImportance.Rows.Add(
                    displayNames[i],
                    sdca == null ? (object)DBNull.Value : sdca.DeltaR2,
                    sdca == null ? (object)DBNull.Value : sdca.DeltaMAE,
                    sdca == null ? (object)DBNull.Value : sdca.NormalizedSharePercent,
                    forest == null ? (object)DBNull.Value : forest.DeltaR2,
                    forest == null ? (object)DBNull.Value : forest.DeltaMAE,
                    forest == null ? (object)DBNull.Value : forest.NormalizedSharePercent,
                    gain == null ? (object)DBNull.Value : gain.SplitGain,
                    gain == null ? (object)DBNull.Value : gain.SharePercent,
                    sdcaShapItem == null ? (object)DBNull.Value : sdcaShapItem.MeanAbsoluteShapValue,
                    forestShapItem == null ? (object)DBNull.Value : forestShapItem.MeanAbsoluteShapValue);
            }

            ShapFeatureImportanceItem previousSdca;
            ShapFeatureImportanceItem previousForest;
            sdcaShap.TryGetValue("shap_group_4", out previousSdca);
            forestShap.TryGetValue("shap_group_4", out previousForest);
            if (previousSdca != null || previousForest != null)
            {
                dgvFeatureImportance.Rows.Add(
                    "SHAP: предыдущая оценка + наличие",
                    DBNull.Value, DBNull.Value, DBNull.Value,
                    DBNull.Value, DBNull.Value, DBNull.Value,
                    DBNull.Value, DBNull.Value,
                    previousSdca == null ? (object)DBNull.Value : previousSdca.MeanAbsoluteShapValue,
                    previousForest == null ? (object)DBNull.Value : previousForest.MeanAbsoluteShapValue);
            }
        }

        private void PopulateLinearWeightsGrid(AcademicModelExperimentResult result)
        {
            if (dgvLinearWeights == null)
                return;

            dgvLinearWeights.Rows.Clear();
            if (result != null && result.LinearModelWeights != null)
            {
                foreach (LinearModelWeightItem item in result.LinearModelWeights)
                {
                    if (item != null)
                        dgvLinearWeights.Rows.Add(item.DisplayName, item.Weight);
                }
            }

            if (lblLinearWeightsNote != null && result != null)
            {
                lblLinearWeightsNote.Text =
                    "Вес показывает изменение прогноза в баллах при увеличении нормализованного признака на 1 стандартное отклонение при прочих равных. Знак + повышает прогноз, знак − снижает. Это не причинный эффект. Смещение (bias) = " +
                    result.LinearModelBias.ToString("F4") + ".";
            }
        }

        private void RenderAcademicExperimentCharts(AcademicModelExperimentResult result)
        {
            if (picAcademicActualVsPredicted == null || picAcademicResiduals == null)
                return;

            if (result == null || result.PredictionComparisons == null ||
                result.PredictionComparisons.Count == 0)
            {
                ReplaceAcademicExperimentImage(picAcademicActualVsPredicted, null);
                ReplaceAcademicExperimentImage(picAcademicResiduals, null);
                return;
            }

            ReplaceAcademicExperimentImage(
                picAcademicActualVsPredicted,
                AcademicModelExperimentChartRenderer.RenderActualVsPredicted(
                    result.PredictionComparisons, 900, 520, _isDarkTheme));
            ReplaceAcademicExperimentImage(
                picAcademicResiduals,
                AcademicModelExperimentChartRenderer.RenderResiduals(
                    result.PredictionComparisons, 900, 520, _isDarkTheme));
        }

        private static void ReplaceAcademicExperimentImage(PictureBox pictureBox, Image image)
        {
            if (pictureBox == null)
            {
                if (image != null)
                    image.Dispose();
                return;
            }

            Image previous = pictureBox.Image;
            pictureBox.Image = image;
            if (previous != null && !ReferenceEquals(previous, image))
                previous.Dispose();
        }

        // Навигация и тема

        private void NavigateTo(int index)
        {
            Panel[] pages =
            {
                pgGuide, pgInput, pgResult, pgCharts, pgDatabase,
                pgModels, pgModelChecks, pgActualEvaluation, pgWeb
            };
            if (index < 0 || index >= pages.Length) return;

            for (int i = 0; i < pages.Length; i++)
                pages[i].Visible = (i == index);

            for (int i = 0; i < navButtons.Length; i++)
            {
                navButtons[i].BackColor = i == index
                    ? Color.FromArgb(34, AccentPurple) : Color.Transparent;
                navButtons[i].ForeColor = i == index
                    ? TextPrimary : Color.FromArgb(153, 169, 194);
                navButtons[i].Font = new Font("Segoe UI", 9.5f,
                    i == index ? FontStyle.Bold : FontStyle.Regular);
                navButtons[i].Invalidate();
            }

            if (index == 3 && _activePageIndex != 3)
                StartChartAnimation();
            else if (index != 3 && _chartAnimationTimer != null)
                _chartAnimationTimer.Stop();

            _activePageIndex = index;
            if (index == 4) RefreshDatabase();
            if (index == 7) RefreshActualEvaluation();
        }

        private void StartChartAnimation()
        {
            if (_chartAnimationTimer == null) return;
            _chartAnimationTimer.Stop();
            _chartAnimationProgress = 0f;
            InvalidateDashboardCharts();
            _chartAnimationTimer.Start();
        }

        private void ChartAnimationTimer_Tick(object sender, EventArgs e)
        {
            _chartAnimationProgress = Math.Min(1f, _chartAnimationProgress + 0.035f);
            InvalidateDashboardCharts();

            if (_chartAnimationProgress >= 1f)
                _chartAnimationTimer.Stop();
        }

        private float GetChartAnimationEase()
        {
            float p = Math.Max(0f, Math.Min(1f, _chartAnimationProgress));
            return 1f - (float)Math.Pow(1f - p, 3.0);
        }

        private void InvalidateDashboardCharts()
        {
            pnlAttendanceGauge?.Invalidate();
            pnlAcademicBars?.Invalidate();
            pnlActivitySummary?.Invalidate();
            pnlModelSummary?.Invalidate();
            pnlRecommendationSummary?.Invalidate();
        }

        private void BtnTheme_Click(object sender, EventArgs e)
        {
            _isDarkTheme = !_isDarkTheme;
            btnTheme.Text = _isDarkTheme ? "☀️  Светлая тема" : "🌙  Тёмная тема";
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            BackColor = BgMain;
            pnlSidebar.BackColor = BgSidebar;
            pnlContent.BackColor = BgMain;

            foreach (var pg in new[] { pgGuide, pgInput, pgResult, pgCharts, pgDatabase, pgModels, pgModelChecks, pgActualEvaluation, pgWeb })
            {
                if (pg == null) continue;
                pg.BackColor = BgMain;
                ApplyThemeToControls(pg);
            }

            UpdateAlgorithmDescription();
            SetInputOptionalExpanded(_inputOptionalExpanded);

            if (lblStatus != null) lblStatus.ForeColor = TextSecond;
            InvalidateDashboardCharts();
            if (_lastAcademicExperimentResult != null)
                RenderAcademicExperimentCharts(_lastAcademicExperimentResult);
            pnlGPACard?.Invalidate();
            Invalidate(true);
        }

        private void ApplyThemeToControls(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Panel p)
                {
                    string panelTag = p.Tag?.ToString();
                    if (panelTag == "card") p.BackColor = BgCard;
                    else if (panelTag == "dashboardChart") p.BackColor = Color.Transparent;
                    else p.BackColor = BgMain;
                }
                if (c is Label lbl)
                {
                    lbl.BackColor = Color.Transparent;
                    // Акцентные цвета не трогаем
                    if (lbl.ForeColor == AccentBlue ||
                        lbl.ForeColor == AccentGreen ||
                        lbl.ForeColor == AccentCyan ||
                        lbl.ForeColor == Color.FromArgb(250, 180, 50))
                    { }
                    else if (lbl.Font.Bold && lbl.Font.Size >= 10f)
                        lbl.ForeColor = TextPrimary;
                    else
                        lbl.ForeColor = TextSecond;
                }
                if (c is TextBox tb)
                {
                    tb.BackColor = BgCard;
                    tb.ForeColor = TextPrimary;
                }
                if (c is RichTextBox rtb)
                {
                    rtb.BackColor = BgCard;
                    rtb.ForeColor = TextPrimary;
                }
                if (c is CheckBox chk)
                {
                    chk.ForeColor = TextPrimary;
                    chk.BackColor = Color.Transparent;
                }
                if (c is ComboBox combo)
                {
                    combo.BackColor = _isDarkTheme
                        ? Color.FromArgb(38, 38, 60) : Color.White;
                    combo.ForeColor = TextPrimary;
                }
                if (c is NumericUpDown nud)
                {
                    nud.BackColor = _isDarkTheme
                        ? Color.FromArgb(38, 38, 60) : Color.White;
                    nud.ForeColor = TextPrimary;
                }
                if (c is DataGridView dgv)
                {
                    dgv.BackgroundColor = BgCard;
                    dgv.EnableHeadersVisualStyles = false;
                    dgv.ColumnHeadersDefaultCellStyle.BackColor =
                        _isDarkTheme ? Color.FromArgb(28, 43, 66) : Color.FromArgb(40, 77, 132);
                    dgv.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
                    dgv.DefaultCellStyle.BackColor = BgCard;
                    dgv.DefaultCellStyle.ForeColor = TextPrimary;
                    dgv.DefaultCellStyle.SelectionBackColor = Color.FromArgb(41, 98, 163);
                    dgv.DefaultCellStyle.SelectionForeColor = Color.White;
                    dgv.GridColor = BorderColor;
                    dgv.AlternatingRowsDefaultCellStyle.BackColor =
                        _isDarkTheme
                            ? Color.FromArgb(33, 33, 52)
                            : Color.FromArgb(248, 250, 255);
                    dgv.AlternatingRowsDefaultCellStyle.SelectionBackColor =
                        Color.FromArgb(41, 98, 163);
                    dgv.AlternatingRowsDefaultCellStyle.SelectionForeColor = Color.White;
                }
                ApplyThemeToControls(c);
            }
        }

        // Обработчики событий

        private void BtnPredict_Click(object sender, EventArgs e)
        {
            try
            {
                if (nudTotalClasses.Value <= 0)
                {
                    MessageBox.Show("Общее количество занятий должно быть больше нуля.",
                        "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (nudAbsences.Value > nudTotalClasses.Value)
                {
                    MessageBox.Show("Количество пропусков не может превышать общее количество занятий.",
                        "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                PredictionAlgorithm selectedAlgorithm = cmbPredictionAlgorithm.SelectedIndex >= 0
                    ? (PredictionAlgorithm)cmbPredictionAlgorithm.SelectedIndex
                    : PredictionAlgorithm.SDCA;

                _currentStudent = new StudentInput
                {
                    StudentName = txtStudentName.Text.Trim().Length > 0
                        ? txtStudentName.Text.Trim() : "Студент",
                    TotalClasses = (int)nudTotalClasses.Value,
                    Absences = (float)nudAbsences.Value,
                    CurrentAverageGrade = (float)nudCurrentAverageGrade.Value,
                    HasPreviousFinalGrade = chkUsePreviousGrade.Checked,
                    PreviousGrade = chkUsePreviousGrade.Checked
                        ? (float)nudPreviousGrade.Value : 0f,
                    AssignmentCompletion = (float)nudAssignmentCompletion.Value,
                    OnTimeCompletion = (float)nudOnTimeCompletion.Value,
                    Conferences = (float)nudConferences.Value,
                    SocialActivity = (float)nudSocialActivity.Value,
                    SleepHours = (float)nudSleepHours.Value,
                    FamilySupport = (float)nudFamilySupport.Value,
                    Motivation = (float)nudMotivation.Value,
                    SelectedAlgorithm = selectedAlgorithm,
                    Settings = new FieldSettings
                    {
                        UsePreviousGrade = chkUsePreviousGrade.Checked,
                        UseAssignmentCompletion = true,
                        UseOnTimeCompletion = true,
                        UseConferences = chkUseConferences.Checked,
                        UseSocialActivity = chkUseSocialActivity.Checked,
                        UseSleepHours = chkUseSleepHours.Checked,
                        UseFamilySupport = chkUseFamilySupport.Checked,
                        UseMotivation = chkUseMotivation.Checked
                    }
                };

                // Predict возвращает прогноз и метрики именно выбранного алгоритма.
                _currentResult = _mlService.Predict(_currentStudent);
                float gpa = _currentResult.PredictedGPA;
                string conclusion = _recService.GetConclusion(gpa);
                _currentRecs = _recService.Analyze(_currentStudent, gpa);

                if (_editingId > 0)
                {
                    int updatedRecordId = _editingId;
                    _dbService.UpdateStudent(
                        updatedRecordId, _currentStudent, _currentResult, conclusion);
                    _currentRecordId = updatedRecordId;
                    SetStatus($"✏️ Запись «{_currentStudent.StudentName}» обновлена");
                    CancelEdit();
                }
                else
                {
                    _dbService.SaveStudent(_currentStudent, _currentResult, conclusion);

                    // SaveStudent сохраняет запись в SQLite. Получаем её ID из истории,
                    // чтобы последующий Excel/PDF-отчёт был связан именно с этим прогнозом.
                    List<StudentRecord> savedRecords = _dbService.GetAllStudents();
                    _currentRecordId = savedRecords != null && savedRecords.Count > 0
                        ? savedRecords[0].Id
                        : -1;

                    SetStatus($"✅ Балл для «{_currentStudent.StudentName}»: {gpa:F1}/10 — {GetAlgorithmDisplayName(_currentResult.Algorithm)}");
                }

                RefreshResultTab();
                InvalidateDashboardCharts();
                NavigateTo(2);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось рассчитать прогноз. Проверьте введённые данные.\n\n" + ex.Message,
                    "Ошибка прогнозирования", MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetStatus("❌ Ошибка прогнозирования");
            }
        }

        private void RefreshResultTab()
        {
            float gpa = _currentResult.PredictedGPA;

            Color gpaColor =
                gpa >= 9f ? AccentGreen :
                gpa >= 7f ? Color.FromArgb(80, 200, 120) :
                gpa >= 5f ? Color.FromArgb(250, 200, 60) :
                gpa >= 4f ? Color.FromArgb(240, 140, 40) :
                            Color.FromArgb(240, 80, 80);

            lblGPAValue.Text = $"{gpa:F2}";
            lblGPAValue.ForeColor = gpaColor;
            lblGPAName.Text = _currentStudent.StudentName;
            lblGPAName.ForeColor = TextPrimary;
            lblGPAConclusion.Text = _recService.GetConclusion(gpa);
            lblGPAConclusion.ForeColor = gpaColor;
            pnlGPACard.Invalidate();

            lblR2Val.Text = $"{_currentResult.ModelR2:F4}";
            lblMAEVal.Text = $"{_currentResult.ModelMAE:F4}";
            lblRMSEVal.Text = $"{_currentResult.ModelRMSE:F4}";
            lblSelectedAlgorithm.Text = "Метод прогнозирования: " +
                GetAlgorithmDisplayName(_currentResult.Algorithm);

            btnExportExcel.Enabled = true;
            btnExportPdf.Enabled = true;
            btnScenario.Enabled = true;
            RefreshDashboard();

            rtbRecommendations.Clear();
            rtbRecommendations.BackColor = BgCard;

            if (_currentRecs.Count == 0)
            {
                rtbRecommendations.SelectionFont =
                    new Font("Segoe UI", 11f, FontStyle.Bold);
                rtbRecommendations.SelectionColor = AccentGreen;
                rtbRecommendations.AppendText("✅  Все показатели в норме!\n");
                return;
            }

            foreach (var rec in _currentRecs)
            {
                Color hdr =
                    rec.Priority == Priority.Critical ? Color.FromArgb(240, 80, 80) :
                    rec.Priority == Priority.Important ? Color.FromArgb(240, 180, 40) :
                                                        AccentGreen;
                string tag =
                    rec.Priority == Priority.Critical ? "🔴 КРИТИЧНО" :
                    rec.Priority == Priority.Important ? "🟡 ВАЖНО" : "🟢 СОВЕТ";

                rtbRecommendations.SelectionFont =
                    new Font("Segoe UI", 10.5f, FontStyle.Bold);
                rtbRecommendations.SelectionColor = hdr;
                rtbRecommendations.AppendText($"[{tag}]  {rec.Category}\n");

                rtbRecommendations.SelectionFont = new Font("Segoe UI", 10f);
                rtbRecommendations.SelectionColor = TextPrimary;
                rtbRecommendations.AppendText($"      {rec.Text}\n\n");
            }

        }

        // Редактирование

        private void BtnEditStudent_Click(object sender, EventArgs e)
        {
            if (dgvStudents.SelectedRows.Count == 0)
            {
                MessageBox.Show("Выберите студента для редактирования.",
                    "Нет выбора", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int id = (int)dgvStudents.SelectedRows[0].Tag;
            LoadStudentForEdit(id);
        }

        private void DgvStudents_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            int id = (int)dgvStudents.Rows[e.RowIndex].Tag;
            LoadStudentForEdit(id);
        }

        private void LoadStudentForEdit(int id)
        {
            var rec = _dbService.GetById(id);
            if (rec == null) return;

            // После внесения фактической итоговой оценки прогноз становится
            // завершённым наблюдением. Его нельзя пересчитывать в той же записи,
            // иначе сравнение прогноза с фактом потеряет смысл.
            if (rec.HasActualFinalGrade)
            {
                MessageBox.Show(
                    "Для этой записи уже внесена фактическая итоговая оценка. " +
                    "Чтобы сохранить корректность оценки точности, исходный прогноз нельзя изменять. " +
                    "Создайте новую запись, если требуется построить обновлённый прогноз.",
                    "Прогноз уже оценён",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            _editingId = id;

            // Заполняем форму. Для старых записей, созданных до добавления
            // новых академических полей, значения придётся указать вручную.
            txtStudentName.Text = rec.StudentName;
            int storedTotalClasses = rec.TotalClasses > 0 ? rec.TotalClasses : 1;
            nudTotalClasses.Value = Math.Max(nudTotalClasses.Minimum,
                Math.Min(nudTotalClasses.Maximum, storedTotalClasses));
            nudAbsences.Maximum = nudTotalClasses.Value;
            nudAbsences.Value = (decimal)Math.Max(0, Math.Min(
                (float)nudTotalClasses.Value, rec.Absences));
            nudCurrentAverageGrade.Value = (decimal)Math.Max(0, Math.Min(10, rec.CurrentAverageGrade));
            nudPreviousGrade.Value = (decimal)Math.Max(0, Math.Min(10, rec.PreviousGrade));
            nudAssignmentCompletion.Value = (decimal)Math.Max(0, Math.Min(100, rec.AssignmentCompletion));
            nudOnTimeCompletion.Value = (decimal)Math.Max(0, Math.Min(100, rec.OnTimeCompletion));
            nudConferences.Value = (decimal)Math.Max(0, Math.Min(5, rec.Conferences));
            nudSocialActivity.Value = (decimal)Math.Max(0, Math.Min(20, rec.SocialActivity));
            nudSleepHours.Value = (decimal)Math.Max(0, Math.Min(12, rec.SleepHours));
            nudFamilySupport.Value = (decimal)Math.Max(0, Math.Min(10, rec.FamilySupport));
            nudMotivation.Value = (decimal)Math.Max(0, Math.Min(10, rec.Motivation));

            chkUsePreviousGrade.Checked = rec.HasPreviousFinalGrade && rec.UsePreviousGrade;
            nudPreviousGrade.Enabled = chkUsePreviousGrade.Checked;
            chkUseConferences.Checked = rec.UseConferences;
            chkUseSocialActivity.Checked = rec.UseSocialActivity;
            chkUseSleepHours.Checked = rec.UseSleepHours;
            chkUseFamilySupport.Checked = rec.UseFamilySupport;
            chkUseMotivation.Checked = rec.UseMotivation;
            SetInputOptionalExpanded(
                rec.UseConferences || rec.UseSocialActivity || rec.UseSleepHours ||
                rec.UseFamilySupport || rec.UseMotivation);
            cmbPredictionAlgorithm.SelectedIndex = (int)rec.Algorithm;
            UpdateAttendancePreview();

            if (rec.TotalClasses <= 0)
            {
                MessageBox.Show(
                    "Эта запись была создана до обновления математической модели. " +
                    "Общее количество занятий и текущая средняя оценка в старой базе не сохранены. " +
                    "Укажите их вручную перед новым прогнозом.",
                    "Старый формат записи", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            // Показываем режим редактирования
            lblEditMode.Text = $"✏️  Режим редактирования: «{rec.StudentName}»  (ID {id})";
            lblEditMode.Visible = true;

            // Показываем кнопку отмены
            if (btnCancelEdit != null)
                btnCancelEdit.Visible = true;

            btnPredict.Text = "  💾   Сохранить изменения";

            NavigateTo(1);
            SetStatus($"✏️ Редактирование: «{rec.StudentName}»");
        }

        private void CancelEdit()
        {
            _editingId = -1;
            lblEditMode.Visible = false;
            btnPredict.Text = "  Рассчитать и сохранить прогноз";

            if (btnCancelEdit != null)
                btnCancelEdit.Visible = false;

            SetStatus("✅ Редактирование отменено");
        }

        // База данных

        private void RefreshDatabase()
        {
            string query = txtSearch.Text.StartsWith("🔍") ? "" : txtSearch.Text;
            var records = string.IsNullOrWhiteSpace(query)
                ? _dbService.GetAllStudents()
                : _dbService.SearchStudents(query);

            dgvStudents.Rows.Clear();
            int rowNum = records.Count;
            foreach (var r in records)
            {
                dgvStudents.Rows.Add(
                    rowNum--,           // порядковый номер
                    r.StudentName, r.CreatedAt,
                    $"{r.PredictedGPA:F2}",
                    r.HasActualFinalGrade ? $"{r.ActualFinalGrade:F2}" : "—",
                    r.HasActualFinalGrade
                        ? $"{r.ActualFinalGrade - r.PredictedGPA:+0.00;-0.00;0.00}"
                        : "—",
                    GetAlgorithmDisplayName(r.Algorithm),
                    $"{r.Absences:F0}",
                    r.UsePreviousGrade ? $"{r.PreviousGrade:F1}" : "—",
                    r.UseAssignmentCompletion ? $"{r.AssignmentCompletion:F0}%" : "—",
                    r.UseOnTimeCompletion ? $"{r.OnTimeCompletion:F0}%" : "—",
                    r.UseConferences ? $"{r.Conferences:F0}" : "—",
                    r.UseSocialActivity ? $"{r.SocialActivity:F0}" : "—",
                    r.UseSleepHours ? $"{r.SleepHours:F1}" : "—",
                    r.UseFamilySupport ? $"{r.FamilySupport:F0}" : "—",
                    r.UseMotivation ? $"{r.Motivation:F0}" : "—",
                    r.Conclusion);

                // Сохраняем реальный ID в Tag строки для операций
                dgvStudents.Rows[dgvStudents.Rows.Count - 1].Tag = r.Id;
            }

            var (total, avg, max, min) = _dbService.GetStatistics();
            lblDbTotal.Text = total.ToString();
            lblDbAvg.Text = total > 0 ? $"{avg:F1}" : "—";
            lblDbMax.Text = total > 0 ? $"{max:F1}" : "—";
            lblDbMin.Text = total > 0 ? $"{min:F1}" : "—";
        }

        private void BtnOpenPairedForecast_Click(object sender, EventArgs e)
        {
            if (_mlService == null)
            {
                MessageBox.Show(
                    "Модель ещё не готова. Повторите попытку после завершения загрузки.",
                    "Модель не готова",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            if (_currentStudent == null)
            {
                MessageBox.Show(
                    "Сначала перейдите на вкладку «Ввод данных» и рассчитайте обычный прогноз. " +
                    "После этого исходные данные можно будет использовать для попарного сравнения.",
                    "Нет исходных данных",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                NavigateTo(1);
                return;
            }

            using (var form = new PairedForecastForm(
                _dbService, _mlService, _currentStudent, _isDarkTheme))
            {
                form.ShowDialog(this);
            }
        }

        private void BtnActualGrade_Click(object sender, EventArgs e)
        {
            if (dgvStudents.SelectedRows.Count == 0)
            {
                MessageBox.Show(
                    "Выберите прогноз, для которого нужно внести фактическую оценку.",
                    "Нет выбранной записи",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            int id = (int)dgvStudents.SelectedRows[0].Tag;
            StudentRecord record = _dbService.GetById(id);
            if (record == null)
            {
                MessageBox.Show(
                    "Выбранная запись не найдена в базе данных.",
                    "Запись не найдена",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                RefreshDatabase();
                return;
            }

            using (var form = new ActualGradeForm(_dbService, record, _isDarkTheme))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    RefreshDatabase();
                    RefreshActualEvaluation();

                    StudentRecord updated = _dbService.GetById(id);
                    if (updated != null && updated.HasActualFinalGrade)
                    {
                        float error = updated.ActualFinalGrade - updated.PredictedGPA;
                        SetStatus(
                            "✅ Фактическая оценка сохранена. Отклонение: " +
                            error.ToString("+0.00;-0.00;0.00") + " балла.");
                    }
                    else
                    {
                        SetStatus("✅ Фактическая оценка удалена. Прогноз сохранён.");
                    }
                }
            }
        }

        private void BtnDeleteStudent_Click(object sender, EventArgs e)
        {
            if (dgvStudents.SelectedRows.Count == 0) return;
            int id = (int)dgvStudents.SelectedRows[0].Tag;
            string nm = dgvStudents.SelectedRows[0].Cells["StudentName"].Value.ToString();

            if (MessageBox.Show($"Удалить запись «{nm}»?", "Подтверждение",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            _dbService.DeleteStudent(id);
            if (_editingId == id) CancelEdit();
            RefreshDatabase();
            SetStatus($"🗑️ Запись «{nm}» удалена");
        }

        // Импорт студентов из Excel

        private void BtnImportExcel_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog
            {
                Filter = "Excel файлы (*.xlsx)|*.xlsx",
                Title = "Выберите файл с данными студентов"
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;

                try
                {
                    int imported = 0, skipped = 0;

                    using (var workbook = new ClosedXML.Excel.XLWorkbook(dlg.FileName))
                    {
                        var ws = workbook.Worksheet(1);
                        int lastRow = ws.LastRowUsed().RowNumber();
                        int lastCol = ws.LastColumnUsed().ColumnNumber();

                        // Читаем заголовки и определяем индексы столбцов
                        var colMap = new Dictionary<string, int>();

                        for (int col = 1; col <= lastCol; col++)
                        {
                            string header = ws.Cell(1, col).GetString().Trim().ToLower();
                            string field = DetectColumnField(header);
                            if (field != null && !colMap.ContainsKey(field))
                                colMap[field] = col;
                        }

                        // Для новой модели обязательны имя, общее количество занятий,
                        // пропуски, текущая оценка и два показателя выполнения заданий.
                        string[] requiredColumns = { "name", "classes", "abs", "current", "assign", "ontime" };
                        var missingColumns = new List<string>();
                        foreach (string field in requiredColumns)
                            if (!colMap.ContainsKey(field)) missingColumns.Add(field);

                        if (missingColumns.Count > 0)
                        {
                            MessageBox.Show(
                                "В Excel не найдены обязательные столбцы: " +
                                string.Join(", ", missingColumns) + ".\n\n" +
                                "Скачайте новый шаблон Excel и заполните обязательные поля.",
                                "Ошибка импорта", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }

                        SetStatus("⏳ Импорт студентов...");
                        Application.DoEvents();

                        for (int row = 2; row <= lastRow; row++)
                        {
                            try
                            {
                                string name = colMap.ContainsKey("name")
                                    ? ws.Cell(row, colMap["name"]).GetString().Trim()
                                    : "";
                                if (string.IsNullOrEmpty(name)) { skipped++; continue; }

                                // Не принимаем пустые обязательные значения за реальные нули.
                                string[] requiredValues = { "classes", "abs", "current", "assign", "ontime" };
                                bool hasAllRequiredValues = true;
                                foreach (string field in requiredValues)
                                {
                                    if (ws.Cell(row, colMap[field]).IsEmpty())
                                    {
                                        hasAllRequiredValues = false;
                                        break;
                                    }
                                }
                                if (!hasAllRequiredValues)
                                {
                                    skipped++;
                                    continue;
                                }

                                float totalClassesValue = GetCellValue(ws, row, colMap, "classes", 0, 1000);
                                if (Math.Abs(totalClassesValue - (float)Math.Round(totalClassesValue)) > 0.0001f)
                                {
                                    skipped++;
                                    continue;
                                }
                                int totalClasses = (int)totalClassesValue;
                                if (totalClasses <= 0)
                                {
                                    skipped++;
                                    continue;
                                }
                                float absences = GetCellValue(ws, row, colMap, "abs", 0, totalClasses);
                                float currentGrade = GetCellValue(ws, row, colMap, "current", 0, 10);
                                bool hasPreviousGrade = colMap.ContainsKey("prev") &&
                                    !ws.Cell(row, colMap["prev"]).IsEmpty();
                                float prev = hasPreviousGrade
                                    ? GetCellValue(ws, row, colMap, "prev", 0, 10) : 0f;
                                float assign = GetCellValue(ws, row, colMap, "assign", 0, 100);
                                float ontime = GetCellValue(ws, row, colMap, "ontime", 0, 100);
                                float conf = GetCellValue(ws, row, colMap, "conf", 0, 5);
                                float social = GetCellValue(ws, row, colMap, "social", 0, 20);
                                float sleep = GetCellValue(ws, row, colMap, "sleep", 0, 12);
                                float family = GetCellValue(ws, row, colMap, "family", 0, 10);
                                float motiv = GetCellValue(ws, row, colMap, "motiv", 0, 10);

                                var settings = new FieldSettings
                                {
                                    UsePreviousGrade = hasPreviousGrade,
                                    UseAssignmentCompletion = true,
                                    UseOnTimeCompletion = true,
                                    UseConferences = colMap.ContainsKey("conf") && !ws.Cell(row, colMap["conf"]).IsEmpty(),
                                    UseSocialActivity = colMap.ContainsKey("social") && !ws.Cell(row, colMap["social"]).IsEmpty(),
                                    UseSleepHours = colMap.ContainsKey("sleep") && !ws.Cell(row, colMap["sleep"]).IsEmpty(),
                                    UseFamilySupport = colMap.ContainsKey("family") && !ws.Cell(row, colMap["family"]).IsEmpty(),
                                    UseMotivation = colMap.ContainsKey("motiv") && !ws.Cell(row, colMap["motiv"]).IsEmpty()
                                };

                                var input = new StudentInput
                                {
                                    StudentName = name,
                                    TotalClasses = totalClasses,
                                    Absences = absences,
                                    CurrentAverageGrade = currentGrade,
                                    HasPreviousFinalGrade = hasPreviousGrade,
                                    PreviousGrade = prev,
                                    AssignmentCompletion = assign,
                                    OnTimeCompletion = ontime,
                                    Conferences = conf,
                                    SocialActivity = social,
                                    SleepHours = sleep,
                                    FamilySupport = family,
                                    Motivation = motiv,
                                    SelectedAlgorithm = cmbPredictionAlgorithm.SelectedIndex >= 0
                                        ? (PredictionAlgorithm)cmbPredictionAlgorithm.SelectedIndex
                                        : PredictionAlgorithm.SDCA,
                                    Settings = settings
                                };

                                if (totalClasses <= 0 || absences > totalClasses)
                                {
                                    skipped++;
                                    continue;
                                }

                                PredictionResult result = _mlService.Predict(input);
                                float gpa = result.PredictedGPA;

                                _dbService.SaveStudent(input, result,
                                    _recService.GetConclusion(gpa));
                                imported++;
                            }
                            catch { skipped++; }
                        }
                    }

                    RefreshDatabase();
                    SetStatus(
                        $"✅ Импорт завершён: {imported} добавлено, {skipped} пропущено");

                    MessageBox.Show(
                        $"Импорт завершён!\n\n" +
                        $"✅ Добавлено студентов: {imported}\n" +
                        $"⚠️ Пропущено строк: {skipped}\n\n" +
                        $"GPA рассчитан автоматически для каждого студента.",
                        "Импорт завершён",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"Ошибка при чтении файла:\n{ex.Message}",
                        "Ошибка импорта",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        // Определение поля по заголовку столбца

        private string DetectColumnField(string header)
        {

            // Имя
            var nameVariants = new[]
            {
        "имя", "фио", "ф.и.о", "ф.и.о.", "name", "студент",
        "ученик", "учащийся", "фамилия", "фамилия имя",
        "фамилия имя отчество"
    };
            if (ContainsAny(header, nameVariants)) return "name";

            // Н-ки / пропуски
            var absVariants = new[]
            {
        "н-ки", "н-ка", "нки", "нка", "н.к", "пропуск", "пропуски",
        "кол-во пропусков", "кол пропусков", "количество пропусков",
        "количество прогулов", "кол-во прогулов", "прогул", "прогулы",
        "пропущено", "пропуски пар", "количество пропусков пар",
        "пропущенные пары", "отсутствие", "absence", "absences",
        "неявки", "неявка"
    };
            if (ContainsAny(header, absVariants)) return "abs";

            // Общее количество занятий
            var totalClassesVariants = new[]
            {
        "общее количество занятий", "количество занятий", "кол-во занятий",
        "всего занятий", "занятий всего", "total classes", "totalclasses", "classes"
    };
            if (ContainsAny(header, totalClassesVariants)) return "classes";

            // Текущая средняя оценка — отдельно от предыдущей итоговой оценки
            var currentGradeVariants = new[]
            {
        "текущая средняя оценка", "текущий средний балл", "текущая оценка",
        "текущий балл", "средняя текущая оценка", "current average grade",
        "current grade", "currentaveragegrade"
    };
            if (ContainsAny(header, currentGradeVariants)) return "current";

            // Предыдущая итоговая оценка (необязательная)
            var prevVariants = new[]
            {
        "предыдущая итоговая оценка", "предыдущая оценка", "предыдущий балл",
        "пред. балл", "пред балл", "прошлая оценка", "прошлый балл",
        "предыд балл", "предыд. балл", "прошлый gpa"
    };
            if (ContainsAny(header, prevVariants)) return "prev";

            // В срок
            var ontimeVariants = new[]
            {
        "в срок", "срок", "дедлайн", "дедлайны", "в время",
        "вовремя", "во время", "своевременно",
        "в срок выполненные задания",
        "количество выполненных в срок заданий",
        "количество заданий выполненных без просрочки",
        "задания без просрочки", "без просрочки", "просрочка",
        "сдано в срок", "выполнено в срок", "в срок %", "в срок%",
        "ontime", "on time", "deadline", "вср задан", "в ср задан"
    };
            if (ContainsAny(header, ontimeVariants)) return "ontime";

            // Выполнение заданий
            var assignVariants = new[]
            {
        "задания", "задание", "кол-во заданий", "количество заданий",
        "выполненные задания", "выполнение заданий", "кол выполненных",
        "количество выполненных заданий", "выполнено заданий",
        "сдано заданий", "задания %", "задания%", "задан",
        "assignments", "homework", "выполн задан", "вып задан"
    };
            if (ContainsAny(header, assignVariants)) return "assign";

            // Конференции
            var confVariants = new[]
            {
        "конференции", "конференция", "конф", "конф.",
        "количество конференций", "кол-во конференций",
        "научные конференции", "количество научных конференций",
        "участие в конференциях", "количество участий в конференциях",
        "количество участий в научных конференциях",
        "науч конф", "н конф", "conference", "conferences",
        "кол конф", "уч конф", "участие конф"
    };
            if (ContainsAny(header, confVariants)) return "conf";

            // Общественная деятельность
            var socialVariants = new[]
            {
        "общественная деятельность", "общественная",
        "общ деятельность", "общ. деятельность",
        "количество общественной деятельности",
        "кол-во общественной деятельности",
        "общественная активность", "волонтёр", "волонтер",
        "мероприятия", "количество мероприятий", "кол-во мероприятий",
        "общ акт", "обществ деят", "social", "соц деят",
        "соц активность", "обществ акт"
    };
            if (ContainsAny(header, socialVariants)) return "social";

            // Часы сна
            var sleepVariants = new[]
            {
        "сон", "сна", "часы сна", "количество часов сна",
        "кол-во часов сна", "кол часов сна", "ч сна",
        "продолжительность сна", "sleep", "часы отдыха",
        "ч сон", "час сна"
    };
            if (ContainsAny(header, sleepVariants)) return "sleep";

            // Поддержка семьи
            var familyVariants = new[]
            {
        "семья", "семьи", "поддержка семьи", "поддержка",
        "участие в жизни семьи", "семейная поддержка",
        "поддержка со стороны семьи", "участие семьи",
        "family", "support", "сем поддержка", "семья поддержка",
        "пддержка семьи", "под семьи"
    };
            if (ContainsAny(header, familyVariants)) return "family";

            // Мотивация
            var motivVariants = new[]
            {
        "мотивация", "мотив", "рвение к учебе", "рвение к знаниям",
        "рвение к познанию нового", "рвение", "желание учиться",
        "желание", "стремление", "motivation", "заинтересованность",
        "интерес", "мотивированность", "мот", "мотив к учебе",
        "рвен учеба", "рвен знания"
    };
            if (ContainsAny(header, motivVariants)) return "motiv";

            return null;
        }

        //  Проверка совпадения заголовка с вариантами 

        private bool ContainsAny(string header, string[] variants)
        {
            foreach (var v in variants)
            {
                // Полное совпадение
                if (header == v) return true;
                // Заголовок содержит вариант
                if (header.Contains(v)) return true;
                // Вариант содержит заголовок (для сокращений)
                if (v.Contains(header) && header.Length >= 3) return true;
            }
            return false;
        }

        //  Получение значения ячейки 

        private float GetCellValue(
            ClosedXML.Excel.IXLWorksheet ws, int row,
            Dictionary<string, int> colMap, string field,
            float min, float max)
        {
            if (!colMap.ContainsKey(field)) return min;
            return ParseCell(ws.Cell(row, colMap[field]), min, max);
        }

        private float ParseCell(ClosedXML.Excel.IXLCell cell, float min, float max)
        {
            if (cell == null || cell.IsEmpty())
                return min;

            string s = cell.GetString().Trim().TrimEnd('%').Trim();
            float value;
            bool parsed = float.TryParse(s.Replace(',', '.'),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);

            if (!parsed || float.IsNaN(value) || float.IsInfinity(value))
                throw new FormatException("Ячейка содержит нечисловое или недопустимое значение.");

            if (value < min || value > max)
                throw new FormatException("Значение " + value + " должно находиться в диапазоне от " +
                    min + " до " + max + ".");

            return value;
        }

        //  Загрузка шаблона Excel 

        private void BtnDownloadTemplate_Click(object sender, EventArgs e)
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                FileName = "Шаблон_студенты"
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try
                {
                    using (var wb = new ClosedXML.Excel.XLWorkbook())
                    {
                        var ws = wb.Worksheets.Add("Студенты");

                        // Заголовки
                        var headers = new[]
                        {
                    "Имя", "Всего занятий", "Пропуски", "Текущая средняя оценка",
                    "Предыдущая итоговая оценка (необязательно)", "Выполнение заданий %",
                    "Выполнено в срок %", "Конференции", "Общественная деятельность",
                    "Сон", "Поддержка семьи", "Мотивация"
                };
                        for (int i = 0; i < headers.Length; i++)
                        {
                            ws.Cell(1, i + 1).Value = headers[i];
                            ws.Cell(1, i + 1).Style.Font.Bold = true;
                            ws.Cell(1, i + 1).Style.Fill.BackgroundColor =
                                ClosedXML.Excel.XLColor.FromColor(Color.FromArgb(41, 98, 163));
                            ws.Cell(1, i + 1).Style.Font.FontColor =
                                ClosedXML.Excel.XLColor.White;
                        }

                        // Подсказки во второй строке
                        var hints = new[]
                        {
                    "Иванов Иван", "1-1000", "0-число занятий", "0-10",
                    "Можно оставить пустым", "0-100", "0-100", "0-5",
                    "0-20", "0-12", "0-10", "0-10"
                };
                        for (int i = 0; i < hints.Length; i++)
                        {
                            ws.Cell(2, i + 1).Value = hints[i];
                            ws.Cell(2, i + 1).Style.Font.Italic = true;
                            ws.Cell(2, i + 1).Style.Font.FontColor =
                                ClosedXML.Excel.XLColor.Gray;
                        }

                        // Пример данных
                        var example = new object[]
                        {
                    "Петров Пётр", 60, 5, 7.5, 8.0, 90, 85, 2, 8, 7.5, 8, 8
                        };
                        for (int i = 0; i < example.Length; i++)
                            ws.Cell(3, i + 1).Value =
                                ClosedXML.Excel.XLCellValue.FromObject(example[i]);

                        ws.Columns().AdjustToContents();
                        wb.SaveAs(dlg.FileName);
                    }

                    MessageBox.Show(
                        "Шаблон сохранён!\n\n" +
                        "Заполните данные начиная со строки 3\n" +
                        "(строка 2 — подсказки, можно удалить).",
                        "Шаблон готов",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    System.Diagnostics.Process.Start(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка:\n{ex.Message}", "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        // Сравниваем значения истории по их смысловому типу, а не как строки.
        // Это особенно важно для процентов: текстовая сортировка ставила бы 100, 65, 80, 85.
        private void DgvStudents_SortCompare(object sender, DataGridViewSortCompareEventArgs e)
        {
            string columnName = dgvStudents.Columns[e.Column.Index].Name;

            if (columnName == "CreatedAt")
            {
                DateTime leftDate;
                DateTime rightDate;
                bool leftValid = DateTime.TryParse(
                    Convert.ToString(e.CellValue1),
                    System.Globalization.CultureInfo.CurrentCulture,
                    System.Globalization.DateTimeStyles.None,
                    out leftDate);
                bool rightValid = DateTime.TryParse(
                    Convert.ToString(e.CellValue2),
                    System.Globalization.CultureInfo.CurrentCulture,
                    System.Globalization.DateTimeStyles.None,
                    out rightDate);

                if (leftValid && rightValid)
                {
                    e.SortResult = DateTime.Compare(leftDate, rightDate);
                    e.Handled = true;
                    return;
                }
            }

            if (IsNumericHistoryColumn(columnName))
            {
                string leftText = Convert.ToString(e.CellValue1)?.Trim();
                string rightText = Convert.ToString(e.CellValue2)?.Trim();
                bool leftMissing = string.IsNullOrEmpty(leftText) || leftText == "—";
                bool rightMissing = string.IsNullOrEmpty(rightText) || rightText == "—";

                // Отсутствующие значения считаются меньше чисел; направление
                // сортировки DataGridView применяет автоматически.
                if (leftMissing || rightMissing)
                {
                    e.SortResult = leftMissing == rightMissing
                        ? 0
                        : (leftMissing ? -1 : 1);
                    e.Handled = true;
                    return;
                }

                decimal leftNumber;
                decimal rightNumber;
                if (TryParseHistoryNumber(leftText, out leftNumber) &&
                    TryParseHistoryNumber(rightText, out rightNumber))
                {
                    e.SortResult = leftNumber.CompareTo(rightNumber);
                    e.Handled = true;
                    return;
                }
            }

            e.SortResult = string.Compare(
                Convert.ToString(e.CellValue1),
                Convert.ToString(e.CellValue2),
                StringComparison.CurrentCultureIgnoreCase);
            e.Handled = true;
        }

        private static bool IsNumericHistoryColumn(string columnName)
        {
            switch (columnName)
            {
                case "Id":
                case "PredictedGPA":
                case "ActualFinalGrade":
                case "ForecastError":
                case "Absences":
                case "PreviousGrade":
                case "AssignmentCompletion":
                case "OnTimeCompletion":
                case "Conferences":
                case "SocialActivity":
                case "SleepHours":
                case "FamilySupport":
                case "Motivation":
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryParseHistoryNumber(string value, out decimal number)
        {
            if (value == null)
            {
                number = 0m;
                return false;
            }

            string normalized = value.Trim().TrimEnd('%').Trim();
            return decimal.TryParse(
                normalized,
                System.Globalization.NumberStyles.Number | System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.CurrentCulture,
                out number) ||
                decimal.TryParse(
                    normalized,
                    System.Globalization.NumberStyles.Number | System.Globalization.NumberStyles.AllowLeadingSign,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out number);
        }

        private void DgvStudents_CellFormatting(object sender,
            DataGridViewCellFormattingEventArgs e)
        {
            if (e.Value == null) return;

            string columnName = dgvStudents.Columns[e.ColumnIndex].Name;
            if (columnName == "PredictedGPA")
            {
                if (float.TryParse(e.Value.ToString(), out float gpa))
                {
                    e.CellStyle.ForeColor =
                        gpa >= 7f ? AccentGreen :
                        gpa >= 5f ? Color.FromArgb(240, 180, 40) :
                                    Color.FromArgb(240, 80, 80);
                    e.CellStyle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                }
            }
            else if (columnName == "ActualFinalGrade" && e.Value.ToString() != "—")
            {
                e.CellStyle.ForeColor = AccentCyan;
                e.CellStyle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            }
            else if (columnName == "ForecastError" && e.Value.ToString() != "—")
            {
                if (float.TryParse(e.Value.ToString(), out float error))
                {
                    float absoluteError = Math.Abs(error);
                    e.CellStyle.ForeColor = absoluteError <= 0.5f
                        ? AccentGreen
                        : absoluteError <= 1.0f
                            ? Color.FromArgb(240, 180, 40)
                            : Color.FromArgb(240, 80, 80);
                    e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                }
            }
        }

        //  Экспорт 

        // Перед каждым экспортом пользователь выбирает, включать ли имя в документ.
        // «Да» по умолчанию создаёт обезличенную копию данных для передачи третьим лицам.
        private bool TryPrepareExportStudent(
            out StudentInput exportStudent,
            out bool anonymize)
        {
            exportStudent = null;
            anonymize = true;

            DialogResult answer = MessageBox.Show(
                this,
                "Обезличить имя в экспортируемом отчёте?\r\n\r\n" +
                "Да — заменить имя на «Студент (обезличено)».\r\n" +
                "Нет — включить указанное имя.\r\n" +
                "Отмена — не выполнять экспорт.\r\n\r\n" +
                "Даже обезличенный отчёт содержит академические показатели, " +
                "которые могут косвенно идентифицировать человека.",
                "Конфиденциальность отчёта",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1);

            if (answer == DialogResult.Cancel)
                return false;

            anonymize = answer == DialogResult.Yes;
            FieldSettings settings = _currentStudent.Settings ?? new FieldSettings();

            exportStudent = new StudentInput
            {
                StudentName = anonymize
                    ? "Студент (обезличено)"
                    : _currentStudent.StudentName,
                TotalClasses = _currentStudent.TotalClasses,
                Absences = _currentStudent.Absences,
                CurrentAverageGrade = _currentStudent.CurrentAverageGrade,
                AssignmentCompletion = _currentStudent.AssignmentCompletion,
                OnTimeCompletion = _currentStudent.OnTimeCompletion,
                HasPreviousFinalGrade = _currentStudent.HasPreviousFinalGrade,
                PreviousGrade = _currentStudent.PreviousGrade,
                Conferences = _currentStudent.Conferences,
                SocialActivity = _currentStudent.SocialActivity,
                SleepHours = _currentStudent.SleepHours,
                FamilySupport = _currentStudent.FamilySupport,
                Motivation = _currentStudent.Motivation,
                SelectedAlgorithm = _currentStudent.SelectedAlgorithm,
                Settings = new FieldSettings
                {
                    UsePreviousGrade = settings.UsePreviousGrade,
                    UseAssignmentCompletion = settings.UseAssignmentCompletion,
                    UseOnTimeCompletion = settings.UseOnTimeCompletion,
                    UseConferences = settings.UseConferences,
                    UseSocialActivity = settings.UseSocialActivity,
                    UseSleepHours = settings.UseSleepHours,
                    UseFamilySupport = settings.UseFamilySupport,
                    UseMotivation = settings.UseMotivation
                }
            };

            return true;
        }

        private static string BuildExportFileName(
            StudentInput student,
            bool anonymize,
            string extension)
        {
            string name = anonymize
                ? "GPA_обезличенный"
                : "GPA_" + (string.IsNullOrWhiteSpace(student.StudentName)
                    ? "Студент" : student.StudentName);

            foreach (char invalidCharacter in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(invalidCharacter, '_');

            return name + "_" + DateTime.Now.ToString("yyyyMMdd") + "." + extension;
        }

        private void BtnExportExcel_Click(object sender, EventArgs e)
        {
            if (_currentResult == null || _currentStudent == null) return;

            StudentInput exportStudent;
            bool anonymize;
            if (!TryPrepareExportStudent(out exportStudent, out anonymize))
                return;

            using (var dlg = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                DefaultExt = "xlsx",
                AddExtension = true,
                Title = "Сохранить отчёт Excel",
                FileName = BuildExportFileName(exportStudent, anonymize, "xlsx")
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try
                {
                    StudentRecord savedRecord = _currentRecordId > 0
                        ? _dbService.GetById(_currentRecordId)
                        : null;

                    _exportService.ExportToExcel(
                        exportStudent, _currentResult, _currentRecs,
                        savedRecord, dlg.FileName);
                    MessageBox.Show(
                        anonymize
                            ? "Обезличенный отчёт Excel сохранён."
                            : "Отчёт Excel сохранён с именем студента.",
                        "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    System.Diagnostics.Process.Start(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка:\r\n" + ex.Message, "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnExportPdf_Click(object sender, EventArgs e)
        {
            if (_currentResult == null || _currentStudent == null) return;

            StudentInput exportStudent;
            bool anonymize;
            if (!TryPrepareExportStudent(out exportStudent, out anonymize))
                return;

            using (var dlg = new SaveFileDialog
            {
                Filter = "PDF (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                AddExtension = true,
                Title = "Сохранить отчёт PDF",
                FileName = BuildExportFileName(exportStudent, anonymize, "pdf")
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try
                {
                    StudentRecord savedRecord = _currentRecordId > 0
                        ? _dbService.GetById(_currentRecordId)
                        : null;

                    _exportService.ExportToPdf(
                        exportStudent, _currentResult, _currentRecs,
                        savedRecord, dlg.FileName);
                    MessageBox.Show(
                        anonymize
                            ? "Обезличенный отчёт PDF сохранён."
                            : "Отчёт PDF сохранён с именем студента.",
                        "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    System.Diagnostics.Process.Start(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка:\r\n" + ex.Message, "Ошибка",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        // Графики

        private void BtnPredict_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            var btn = sender as Button;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var br = new LinearGradientBrush(btn.ClientRectangle,
                AccentPurple,
                AccentBlue, 35f))
            using (var path = RoundRect(btn.ClientRectangle, 12))
                g.FillPath(br, path);
            using (var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
                g.DrawString(btn.Text,
                    new Font("Segoe UI", 12f, FontStyle.Bold),
                    Brushes.White, btn.ClientRectangle, sf);
        }

        private void PnlGPACard_Paint(object sender, PaintEventArgs e)
        {
            if (_currentResult == null) return;
            var g = e.Graphics;
            var pnl = sender as Panel;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float gpa = _currentResult.PredictedGPA;
            Color edge =
                gpa >= 7f ? AccentGreen :
                gpa >= 5f ? Color.FromArgb(250, 200, 60) :
                            Color.FromArgb(240, 80, 80);
            using (var br = new LinearGradientBrush(
                new Rectangle(0, 0, pnl.Width / 2, pnl.Height),
                Color.FromArgb(30, edge), Color.Transparent,
                LinearGradientMode.Horizontal))
                g.FillRectangle(br, 0, 0, pnl.Width / 2, pnl.Height);
            g.FillRectangle(new SolidBrush(edge), 0, 0, 5, pnl.Height);
        }

        private void RefreshDashboard()
        {
            if (dashboardMetricValues == null || dashboardMetricValues.Length < 4)
                return;

            if (_currentStudent == null)
            {
                dashboardMetricValues[0].Text = "—";
                dashboardMetricValues[1].Text = "—";
                dashboardMetricValues[2].Text = "—";
                dashboardMetricValues[3].Text = "—";
                dashboardMetricHints[0].Text = "Ожидает расчёта";
                dashboardMetricHints[1].Text = "Нет данных";
                dashboardMetricHints[2].Text = "Нет данных";
                dashboardMetricHints[3].Text = "Нет данных";
            }
            else
            {
                dashboardMetricValues[0].Text = _currentResult == null
                    ? "—" : _currentResult.PredictedGPA.ToString("F1") + "/10";
                dashboardMetricValues[1].Text = _currentStudent.AttendanceRate.ToString("F1") + "%";
                dashboardMetricValues[2].Text = _currentStudent.CurrentAverageGrade.ToString("F1") + "/10";
                dashboardMetricValues[3].Text = _currentStudent.AssignmentCompletion.ToString("F0") + "%";

                dashboardMetricHints[0].Text = _currentResult == null
                    ? "Ожидает расчёта" : GetAlgorithmDisplayName(_currentResult.Algorithm);
                dashboardMetricHints[1].Text = _currentStudent.Absences.ToString("F0") +
                    " пропусков из " + _currentStudent.TotalClasses;
                dashboardMetricHints[2].Text = _currentStudent.HasPreviousFinalGrade
                    ? "Предыдущая оценка: " + _currentStudent.PreviousGrade.ToString("F1")
                    : "Предыдущая оценка не указана";
                dashboardMetricHints[3].Text = "Доля выполненных заданий";
            }

            InvalidateDashboardCharts();
        }

        private void PnlAttendanceGauge_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int width = ((Control)sender).ClientSize.Width;
            int height = ((Control)sender).ClientSize.Height;
            if (width < 180 || height < 190) return;

            float attendance = _currentStudent == null ? 0f :
                Math.Max(0f, Math.Min(100f, _currentStudent.AttendanceRate)) / 100f;
            float assignments = _currentStudent == null ? 0f :
                Math.Max(0f, Math.Min(100f, _currentStudent.AssignmentCompletion)) / 100f;
            float onTime = _currentStudent == null ? 0f :
                Math.Max(0f, Math.Min(100f, _currentStudent.OnTimeCompletion)) / 100f;
            float animation = GetChartAnimationEase();

            float centerX = width / 2f;
            float maxRadius = Math.Min(73f, Math.Min((width - 48f) / 2f, (height - 108f) / 2.1f));
            maxRadius = Math.Max(52f, maxRadius);
            float centerY = Math.Min(99f, Math.Max(84f, maxRadius + 18f));
            float[] radii = { maxRadius, maxRadius - 15f, maxRadius - 30f };
            float[] values = { attendance, assignments, onTime };
            Color[] colors = { AccentPurple, AccentBlue, AccentCyan };

            for (int i = 0; i < radii.Length; i++)
            {
                float radius = radii[i];
                RectangleF arcBounds = new RectangleF(
                    centerX - radius, centerY - radius, radius * 2f, radius * 2f);

                using (var track = new Pen(Color.FromArgb(31, 51, 88), 9.5f))
                {
                    track.StartCap = LineCap.Round;
                    track.EndCap = LineCap.Round;
                    g.DrawArc(track, arcBounds, 135f, 270f);
                }

                if (values[i] > 0.001f)
                {
                    using (var progressPen = new Pen(colors[i], 9.5f))
                    {
                        progressPen.StartCap = LineCap.Round;
                        progressPen.EndCap = LineCap.Round;
                        g.DrawArc(progressPen, arcBounds, 135f,
                            270f * values[i] * animation);
                    }
                }
            }

            // В центре оставляем только значение: оно выровнено по геометрическому
            // центру трёх колец и не пересекается с дугами.
            string centerValue = _currentStudent == null
                ? "—" : _currentStudent.AttendanceRate.ToString("F0") + "%";

            using (var valueFont = new Font("Segoe UI", 21f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, centerValue, valueFont,
                    new Rectangle((int)centerX - 62, (int)centerY - 18, 124, 36),
                    TextPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }

            // Легенда центрируется как единая группа по реальной ширине подписей.
            string[] legendLabels = { "Посещаемость", "Задания", "В срок" };
            using (var legendFont = new Font("Segoe UI", 8.8f, FontStyle.Regular))
            {
                int[] labelWidths = new int[legendLabels.Length];
                int totalWidth = 0;
                for (int i = 0; i < legendLabels.Length; i++)
                {
                    labelWidths[i] = TextRenderer.MeasureText(g, legendLabels[i], legendFont,
                        Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                    totalWidth += 10 + 8 + labelWidths[i];
                    if (i < legendLabels.Length - 1) totalWidth += 16;
                }

                int x = Math.Max(8, (width - totalWidth) / 2);
                int legendY = height - 27;
                for (int i = 0; i < legendLabels.Length; i++)
                {
                    using (var markerBrush = new SolidBrush(colors[i]))
                        g.FillEllipse(markerBrush, x, legendY + 5, 9, 9);

                    x += 18;
                    TextRenderer.DrawText(g, legendLabels[i], legendFont,
                        new Rectangle(x, legendY, labelWidths[i] + 3, 20),
                        TextSecond,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    x += labelWidths[i] + 16;
                }
            }
        }

        private void PnlAcademicBars_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int width = ((Control)sender).ClientSize.Width;
            int height = ((Control)sender).ClientSize.Height;
            if (width < 250 || height < 140) return;

            string[] names = { "Посещаемость", "Текущая\nоценка", "Задания", "В срок", "Предыдущая\nоценка" };
            float[] values = _currentStudent == null
                ? new float[] { -1f, -1f, -1f, -1f, -1f }
                : new float[]
                {
                    _currentStudent.AttendanceRate,
                    _currentStudent.CurrentAverageGrade * 10f,
                    _currentStudent.AssignmentCompletion,
                    _currentStudent.OnTimeCompletion,
                    _currentStudent.HasPreviousFinalGrade ? _currentStudent.PreviousGrade * 10f : -1f
                };
            Color[] colors = { AccentPurple, AccentBlue, AccentCyan, AccentGreen, Color.FromArgb(111, 121, 255) };
            float animation = GetChartAnimationEase();

            int left = 44, top = 23, bottom = 54, right = 12;
            int plotWidth = Math.Max(1, width - left - right);
            int plotHeight = Math.Max(1, height - top - bottom);

            using (var gridPen = new Pen(Color.FromArgb(38, 60, 99), 1f))
            using (var axisFont = new Font("Segoe UI", 8.5f))
            using (var nameFont = new Font("Segoe UI", 8.5f))
            using (var valueFont = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = top + plotHeight - (int)(plotHeight * i / 4f);
                    g.DrawLine(gridPen, left, y, left + plotWidth, y);
                    TextRenderer.DrawText(g, (i * 25).ToString() + "%",
                        axisFont, new Rectangle(0, y - 9, left - 8, 18),
                        TextSecond, TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }

                int groupWidth = Math.Max(1, plotWidth / names.Length);
                int barWidth = Math.Min(48, Math.Max(24, groupWidth / 3));
                for (int i = 0; i < names.Length; i++)
                {
                    int center = left + i * groupWidth + groupWidth / 2;
                    float value = values[i];

                    if (value >= 0f)
                    {
                        int barHeight = (int)(plotHeight *
                            Math.Max(0f, Math.Min(100f, value)) / 100f * animation);

                        if (barHeight > 0)
                        {
                            Rectangle bar = new Rectangle(center - barWidth / 2,
                                top + plotHeight - barHeight, barWidth, barHeight);
                            using (var gradient = new LinearGradientBrush(bar,
                                colors[i], Color.FromArgb(145, colors[i]), LinearGradientMode.Vertical))
                            using (var path = RoundRect(bar, Math.Min(8, barWidth / 3)))
                                g.FillPath(gradient, path);
                        }

                        if (animation > 0.78f)
                        {
                            TextRenderer.DrawText(g, value.ToString("F0") + "%",
                                valueFont, new Rectangle(center - 36,
                                    top + plotHeight - barHeight - 23, 72, 20),
                                colors[i], TextFormatFlags.HorizontalCenter |
                                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                                TextFormatFlags.SingleLine);
                        }
                    }
                    else if (animation > 0.78f)
                    {
                        TextRenderer.DrawText(g, "—", valueFont,
                            new Rectangle(center - 25, top + plotHeight - 22, 50, 20),
                            TextSecond, TextFormatFlags.HorizontalCenter |
                            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }

                    TextRenderer.DrawText(g, names[i], nameFont,
                        new Rectangle(left + i * groupWidth - 4,
                            top + plotHeight + 8, groupWidth + 8, 42),
                        TextSecond, TextFormatFlags.HorizontalCenter |
                        TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                        TextFormatFlags.WordBreak);
                }
            }
        }

        private void PnlActivitySummary_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int width = ((Control)sender).ClientSize.Width;
            if (width < 180) return;

            bool hasData = _currentStudent != null;
            float conference = hasData && _currentStudent.Settings.UseConferences
                ? _currentStudent.Conferences / 5f : -1f;
            float social = hasData && _currentStudent.Settings.UseSocialActivity
                ? _currentStudent.SocialActivity / 20f : -1f;
            DrawDashboardProgressRow(g, "Конференции",
                conference < 0f ? "не указано" : _currentStudent.Conferences.ToString("F0") + " / 5",
                conference, AccentPurple, 14, width - 28);
            DrawDashboardProgressRow(g, "Общественные мероприятия",
                social < 0f ? "не указано" : _currentStudent.SocialActivity.ToString("F0") + " / 20",
                social, AccentCyan, 82, width - 28);

            using (var note = new Font("Segoe UI", 8.5f))
            using (var brush = new SolidBrush(TextSecond))
                g.DrawString("Дополнительный профиль, не прямые признаки прогноза",
                    note, brush, new RectangleF(14, 138, width - 24, 16));
        }

        private void PnlModelSummary_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int width = ((Control)sender).ClientSize.Width;
            if (width < 180) return;

            using (var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (var labelFont = new Font("Segoe UI", 8.5f))
            using (var valueFont = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var primary = new SolidBrush(TextPrimary))
            using (var muted = new SolidBrush(TextSecond))
            {
                string algorithm = _currentResult == null ? "Ожидает расчёта" :
                    GetAlgorithmDisplayName(_currentResult.Algorithm);
                using (var algorithmBrush = new SolidBrush(AccentPurple))
                    g.DrawString(algorithm, titleFont, algorithmBrush,
                        new RectangleF(14, 8, width - 28, 34));

                string[] labels = { "R²", "MAE", "RMSE" };
                string[] values = _currentResult == null
                    ? new string[] { "—", "—", "—" }
                    : new string[]
                    {
                        _currentResult.ModelR2.ToString("F3"),
                        _currentResult.ModelMAE.ToString("F3"),
                        _currentResult.ModelRMSE.ToString("F3")
                    };
                int colWidth = (width - 28) / 3;
                for (int i = 0; i < 3; i++)
                {
                    int x = 14 + i * colWidth;
                    g.DrawString(labels[i], labelFont, muted,
                        new RectangleF(x, 78, colWidth, 18));
                    g.DrawString(values[i], valueFont, primary,
                        new RectangleF(x, 98, colWidth, 25));
                }
                g.DrawString("Метрики относятся к выбранной модели",
                    labelFont, muted, new RectangleF(14, 135, width - 28, 16));
            }
        }

        private void PnlRecommendationSummary_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int width = ((Control)sender).ClientSize.Width;
            if (width < 180) return;

            int critical = 0, important = 0, suggestions = 0;
            if (_currentRecs != null)
            {
                foreach (var rec in _currentRecs)
                {
                    if (rec.Priority == Priority.Critical) critical++;
                    else if (rec.Priority == Priority.Important) important++;
                    else suggestions++;
                }
            }
            int total = critical + important + suggestions;

            using (var totalFont = new Font("Segoe UI", 22f, FontStyle.Bold))
            using (var labelFont = new Font("Segoe UI", 9f))
            using (var primary = new SolidBrush(TextPrimary))
            using (var muted = new SolidBrush(TextSecond))
            using (var criticalBrush = new SolidBrush(Color.FromArgb(244, 91, 112)))
            using (var importantBrush = new SolidBrush(Color.FromArgb(245, 180, 75)))
            using (var suggestionBrush = new SolidBrush(AccentCyan))
            {
                g.DrawString(total.ToString(), totalFont, primary, 14, 6);
                g.DrawString("всего", labelFont, muted, 76, 19);
                int y = 48;
                DrawRecommendationCount(g, "Критично", critical, criticalBrush, labelFont, primary, 14, y, width - 28);
                DrawRecommendationCount(g, "Важно", important, importantBrush, labelFont, primary, 14, y + 30, width - 28);
                DrawRecommendationCount(g, "Советы", suggestions, suggestionBrush, labelFont, primary, 14, y + 60, width - 28);
                if (_currentRecs == null)
                    g.DrawString("Рассчитайте прогноз для рекомендаций",
                        labelFont, muted, new RectangleF(14, 137, width - 28, 16));
                else if (total == 0)
                    g.DrawString("Все показатели в порядке",
                        labelFont, muted, new RectangleF(14, 137, width - 28, 16));
            }
        }

        private void DrawDashboardProgressRow(Graphics g, string label, string valueText,
            float ratio, Color color, int top, int width)
        {
            using (var labelFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var valueFont = new Font("Segoe UI", 9f))
            using (var textBrush = new SolidBrush(TextPrimary))
            using (var mutedBrush = new SolidBrush(TextSecond))
            using (var trackBrush = new SolidBrush(Color.FromArgb(27, 46, 82)))
            using (var barBrush = new SolidBrush(color))
            using (var rightFormat = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString(label, labelFont, textBrush, new RectangleF(2, top, width * 0.62f, 18));
                g.DrawString(valueText, valueFont, mutedBrush,
                    new RectangleF(width * 0.58f, top, width * 0.40f, 18), rightFormat);
                Rectangle track = new Rectangle(2, top + 25, width - 4, 8);
                using (var path = RoundRect(track, 4)) g.FillPath(trackBrush, path);
                if (ratio >= 0f)
                {
                    int barWidth = (int)((width - 4) * Math.Max(0f, Math.Min(1f, ratio)) * GetChartAnimationEase());
                    if (barWidth > 0)
                    {
                        Rectangle fill = new Rectangle(2, top + 25, Math.Max(1, barWidth), 8);
                        using (var path = RoundRect(fill, 4)) g.FillPath(barBrush, path);
                    }
                }
            }
        }

        private void DrawRecommendationCount(Graphics g, string label, int count,
            Brush colorBrush, Font font, Brush valueBrush, int x, int y, int width)
        {
            g.FillEllipse(colorBrush, x, y + 4, 8, 8);
            using (var labelBrush = new SolidBrush(TextSecond))
                g.DrawString(label, font, labelBrush, x + 16, y);
            using (var rightFormat = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(count.ToString(), font, valueBrush,
                    new RectangleF(x + width - 32, y, 30, 18), rightFormat);
        }

        private void PnlStudentChart_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int width = pnlStudentChart.ClientSize.Width;
            int height = pnlStudentChart.ClientSize.Height;
            if (width < 180 || height < 130) return;

            int marginLeft = 58, marginTop = 18, marginBottom = 54, marginRight = 18;
            int chartWidth = Math.Max(1, width - marginLeft - marginRight);
            int chartHeight = Math.Max(1, height - marginTop - marginBottom);

            using (var emptyFont = new Font("Segoe UI", 10f))
            using (var smallFont = new Font("Segoe UI", 8.5f))
            using (var labelFont = new Font("Segoe UI", 7.2f))
            using (var valueFont = new Font("Segoe UI", 7.2f, FontStyle.Bold))
            using (var legendFont = new Font("Segoe UI", 9f))
            using (var gridPen = new Pen(Color.FromArgb(48, TextSecond), 1f))
            using (var axisPen = new Pen(BorderColor, 1.2f))
            using (var axisBrush = new SolidBrush(TextSecond))
            using (var baselineBrush = new SolidBrush(Color.FromArgb(62, AccentBlue)))
            using (var missingBrush = new SolidBrush(Color.FromArgb(75, TextSecond)))
            using (var formatCenter = new StringFormat { Alignment = StringAlignment.Center })
            using (var formatRight = new StringFormat { Alignment = StringAlignment.Far })
            {
                if (_currentStudent == null)
                {
                    g.DrawString("Нет данных. Сначала выполните расчёт прогноза.",
                        emptyFont, axisBrush,
                        new RectangleF(marginLeft, marginTop + chartHeight / 2 - 12,
                            chartWidth, 28), formatCenter);
                    return;
                }

                StudentInput studentInput = _currentStudent;
                string[] labels = {
                    "Посещ.", "Тек.балл", "Пред.б.", "Задания", "В срок",
                    "Конф.", "Общ.деят.", "Сон", "Семья", "Мотив."
                };
                float[] student = {
                    studentInput.AttendanceRate / 100f,
                    studentInput.CurrentAverageGrade / 10f,
                    studentInput.HasPreviousFinalGrade ? studentInput.PreviousGrade / 10f : -1f,
                    studentInput.AssignmentCompletion / 100f,
                    studentInput.OnTimeCompletion / 100f,
                    studentInput.Settings.UseConferences ? studentInput.Conferences / 5f : -1f,
                    studentInput.Settings.UseSocialActivity ? studentInput.SocialActivity / 20f : -1f,
                    studentInput.Settings.UseSleepHours ? studentInput.SleepHours / 12f : -1f,
                    studentInput.Settings.UseFamilySupport ? studentInput.FamilySupport / 10f : -1f,
                    studentInput.Settings.UseMotivation ? studentInput.Motivation / 10f : -1f
                };

                // Это условные визуальные ориентиры, а не средние значения реальной группы.
                float[] reference = { 0.85f, 0.65f, 0.55f, 0.75f, 0.70f,
                                      0.30f, 0.25f, 0.60f, 0.50f, 0.50f };
                float progress = GetChartAnimationEase();
                int count = labels.Length;
                int groupWidth = Math.Max(1, chartWidth / count);
                int barWidth = Math.Max(7, (int)(groupWidth * 0.23f));

                for (int i = 0; i <= 4; i++)
                {
                    int y = marginTop + chartHeight - (int)(chartHeight * i / 4f);
                    g.DrawLine(gridPen, marginLeft, y, marginLeft + chartWidth, y);
                    g.DrawString((i * 25).ToString() + "%", smallFont, axisBrush,
                        new RectangleF(4, y - 8, marginLeft - 12, 16), formatRight);
                }

                for (int i = 0; i < count; i++)
                {
                    int center = marginLeft + i * groupWidth + groupWidth / 2;
                    int baselineHeight = (int)(chartHeight * reference[i] * progress);
                    if (baselineHeight > 0)
                        g.FillRectangle(baselineBrush, center - barWidth - 3,
                            marginTop + chartHeight - baselineHeight, barWidth, baselineHeight);

                    if (student[i] < 0f)
                    {
                        int missingHeight = Math.Max(2, (int)(20 * progress));
                        g.FillRectangle(missingBrush, center + 3,
                            marginTop + chartHeight - missingHeight, barWidth, missingHeight);
                        if (progress > 0.72f)
                            g.DrawString("—", smallFont, axisBrush,
                                new RectangleF(center + 3, marginTop + chartHeight - 37,
                                    barWidth, 14), formatCenter);
                    }
                    else
                    {
                        float value = Math.Max(0f, Math.Min(1f, student[i]));
                        int studentHeight = (int)(chartHeight * value * progress);
                        Color barColor = value >= reference[i] + 0.05f ? AccentGreen :
                            value >= reference[i] - 0.05f ? AccentBlue : Color.FromArgb(244, 114, 110);

                        if (studentHeight > 0)
                        {
                            Rectangle barRect = new Rectangle(center + 3,
                                marginTop + chartHeight - studentHeight, barWidth, studentHeight);
                            using (var barBrush = new LinearGradientBrush(barRect, barColor,
                                Color.FromArgb(150, barColor), LinearGradientMode.Vertical))
                                g.FillRectangle(barBrush, barRect);
                        }

                        if (progress > 0.72f)
                        {
                            using (var studentBrush = new SolidBrush(barColor))
                                g.DrawString((value * 100f).ToString("F0") + "%", valueFont,
                                    studentBrush,
                                    new RectangleF(center - 2,
                                        marginTop + chartHeight - studentHeight - 17,
                                        barWidth + 10, 15), formatCenter);
                        }
                    }

                    g.DrawString(labels[i], labelFont, axisBrush,
                        new RectangleF(marginLeft + i * groupWidth,
                            marginTop + chartHeight + 8, groupWidth, 22), formatCenter);
                }

                g.DrawLine(axisPen, marginLeft, marginTop, marginLeft, marginTop + chartHeight);
                g.DrawLine(axisPen, marginLeft, marginTop + chartHeight,
                    marginLeft + chartWidth, marginTop + chartHeight);

                int legendY = marginTop + chartHeight + 34;
                using (var positiveBrush = new SolidBrush(AccentGreen))
                using (var neutralBrush = new SolidBrush(AccentBlue))
                using (var negativeBrush = new SolidBrush(Color.FromArgb(244, 114, 110)))
                {
                    g.FillRectangle(positiveBrush, marginLeft, legendY, 12, 9);
                    g.DrawString("Выше ориентира", legendFont, axisBrush, marginLeft + 17, legendY - 3);
                    g.FillRectangle(neutralBrush, marginLeft + 140, legendY, 12, 9);
                    g.DrawString("Рядом", legendFont, axisBrush, marginLeft + 157, legendY - 3);
                    g.FillRectangle(negativeBrush, marginLeft + 230, legendY, 12, 9);
                    g.DrawString("Ниже ориентира", legendFont, axisBrush, marginLeft + 247, legendY - 3);
                    g.FillRectangle(missingBrush, marginLeft + 375, legendY, 12, 9);
                    g.DrawString("Нет данных", legendFont, axisBrush, marginLeft + 392, legendY - 3);
                }
            }
        }

        private void PnlImportanceChart_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int width = pnlImportanceChart.ClientSize.Width;
            int height = pnlImportanceChart.ClientSize.Height;
            if (width < 240 || height < 115) return;

            int marginLeft = 215, marginTop = 12, marginBottom = 44, marginRight = 46;
            int chartWidth = Math.Max(1, width - marginLeft - marginRight);
            int chartHeight = Math.Max(1, height - marginTop - marginBottom);

            var features = new (string Name, float Weight, Color Col)[]
            {
                ("Текущая средняя оценка", 0.45f, AccentBlue),
                ("Посещаемость",           0.15f, AccentGreen),
                ("Выполнение заданий",     0.15f, Color.FromArgb(245, 158, 80)),
                ("Своевременность",        0.10f, Color.FromArgb(245, 195, 86)),
                ("Предыдущая оценка",      0.15f, Color.FromArgb(79, 205, 176))
            };

            float progress = GetChartAnimationEase();
            int rowHeight = Math.Max(20, Math.Min(34, (chartHeight - 10) / features.Length - 6));
            const float maxWeight = 0.50f;

            using (var smallFont = new Font("Segoe UI", 8.5f))
            using (var labelFont = new Font("Segoe UI", 8.5f))
            using (var valueFont = new Font("Segoe UI", 8f, FontStyle.Bold))
            using (var noteFont = new Font("Segoe UI", 7.5f, FontStyle.Italic))
            using (var gridPen = new Pen(Color.FromArgb(48, TextSecond), 1f))
            using (var textBrush = new SolidBrush(TextSecond))
            using (var formatRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            using (var formatLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            using (var formatCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                for (int i = 0; i <= 5; i++)
                {
                    int x = marginLeft + (int)(chartWidth * i / 5f);
                    g.DrawLine(gridPen, x, marginTop, x, marginTop + chartHeight);
                    g.DrawString((i * 10).ToString() + "%", smallFont, textBrush,
                        new RectangleF(x - 15, marginTop + chartHeight + 5, 30, 16),
                        formatCenter);
                }

                for (int i = 0; i < features.Length; i++)
                {
                    var feature = features[i];
                    int y = marginTop + i * (rowHeight + 7);
                    int fullWidth = (int)(chartWidth * feature.Weight / maxWeight);
                    int animatedWidth = (int)(fullWidth * progress);

                    g.DrawString(feature.Name, labelFont, textBrush,
                        new RectangleF(4, y, marginLeft - 15, rowHeight), formatRight);

                    if (animatedWidth > 0)
                    {
                        Rectangle barRect = new Rectangle(marginLeft, y, animatedWidth, rowHeight);
                        using (var barBrush = new LinearGradientBrush(barRect, feature.Col,
                            Color.FromArgb(135, feature.Col), LinearGradientMode.Horizontal))
                            g.FillRectangle(barBrush, barRect);
                    }

                    if (progress > 0.68f)
                    {
                        bool textInside = animatedWidth > 48;
                        RectangleF valueRect = textInside
                            ? new RectangleF(marginLeft + animatedWidth - 42, y, 36, rowHeight)
                            : new RectangleF(marginLeft + animatedWidth + 5, y, 42, rowHeight);
                        using (var valueBrush = new SolidBrush(textInside ? Color.White : feature.Col))
                            g.DrawString((feature.Weight * 100f).ToString("F0") + "%",
                                valueFont, valueBrush, valueRect, textInside ? formatRight : formatLeft);
                    }
                }

                string note = "Веса экспертной формулы. Для SDCA и FastForest коэффициенты " +
                    "обучаются автоматически; это не график ML-важности признаков.";
                g.DrawString(note, noteFont, textBrush,
                    new RectangleF(marginLeft, height - 23, chartWidth, 18));
            }
        }

        // Панель с двойной буферизацией предотвращает мерцание во время анимации.
        private sealed class BufferedPanel : Panel
        {
            public BufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        // UI вспомогательные методы

        private Panel MakePage()
        {
            return new Panel
            {
                Location = new Point(0, 0),
                Size = pnlContent?.ClientSize ?? new Size(980, 820),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                             AnchorStyles.Left | AnchorStyles.Right,
                BackColor = BgMain,
                Visible = false,
                AutoScroll = true
            };
        }

        private Panel MakeCard(Point loc, Size size)
        {
            var p = new Panel
            {
                Location = loc,
                Size = size,
                BackColor = BgCard,
                Tag = "card"
            };
            p.Paint += (s, e) =>
            {
                if (p.Width < 2 || p.Height < 2) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = RoundRect(new Rectangle(0, 0, p.Width - 1, p.Height - 1), 16))
                using (var pen = new Pen(BorderColor, 1f))
                    e.Graphics.DrawPath(pen, path);
            };
            return p;
        }

        private Panel MakePageHeader(string title, string subtitle)
        {
            var pnl = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(pnlContent?.Width ?? 980, 88),
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            pnl.Controls.Add(new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 19f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(24, 12),
                AutoSize = true,
                BackColor = Color.Transparent
            });
            pnl.Controls.Add(new Label
            {
                Text = subtitle,
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = TextSecond,
                Location = new Point(26, 48),
                Size = new Size(Math.Max(300, (pnlContent?.Width ?? 980) - 56), 30),
                AutoSize = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent
            });
            pnl.Paint += (sender, args) =>
            {
                using (var accent = new LinearGradientBrush(
                    new Rectangle(24, 82, 118, 2), AccentPurple, AccentBlue,
                    LinearGradientMode.Horizontal))
                    args.Graphics.FillRectangle(accent, 24, 82, 118, 2);
            };
            return pnl;
        }

        private Label MakeFieldLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y + 4),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            };
        }

        private Label MakeSectionLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            };
        }

        private NumericUpDown MakeNUD(decimal min, decimal max,
            decimal val, int decimals)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = val,
                DecimalPlaces = decimals,
                Increment = decimals > 0 ? 0.1m : 1,
                Font = new Font("Segoe UI", 10.5f),
                Size = new Size(110, 28),
                BackColor = _isDarkTheme
                    ? Color.FromArgb(38, 38, 60) : Color.White,
                ForeColor = TextPrimary
            };
        }

        private CheckBox MakeUseCheck(bool defaultVal)
        {
            // Стилизованная галочка — рисуем вручную
            var chk = new CheckBox
            {
                Checked = defaultVal,
                Size = new Size(28, 28),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                Appearance = Appearance.Button,
                FlatStyle = FlatStyle.Flat,
                Text = defaultVal ? "✓" : "",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.White
            };
            chk.FlatAppearance.BorderSize = 2;
            chk.FlatAppearance.BorderColor = AccentBlue;
            chk.FlatAppearance.CheckedBackColor = AccentBlue;
            chk.FlatAppearance.MouseOverBackColor =
                Color.FromArgb(60, AccentBlue);
            chk.FlatAppearance.MouseDownBackColor =
                Color.FromArgb(120, AccentBlue);

            chk.CheckedChanged += (s, e) =>
            {
                chk.Text = chk.Checked ? "✓" : "";
                chk.BackColor = Color.Transparent;
                chk.FlatAppearance.CheckedBackColor =
                    chk.Checked ? AccentBlue : Color.Transparent;
                chk.FlatAppearance.BorderColor =
                    chk.Checked ? AccentBlue : TextSecond;
            };
            // Начальное состояние
            if (!defaultVal)
            {
                chk.FlatAppearance.CheckedBackColor = Color.Transparent;
                chk.FlatAppearance.BorderColor = TextSecond;
            }

            return chk;
        }

        // Компактная строка для двухколоночной формы ввода.
        private void AddCompactFieldRow(Panel card, string label,
            string hint, Control ctrl, CheckBox chk,
            int labelX, int controlX, int top, int labelWidth)
        {
            card.Controls.Add(new Label
            {
                Text = label,
                Location = new Point(labelX, top + 2),
                Size = new Size(labelWidth, 20),
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                ForeColor = TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            });

            card.Controls.Add(new Label
            {
                Text = hint,
                Location = new Point(labelX, top + 23),
                Size = new Size(labelWidth, 18),
                Font = new Font("Segoe UI", 7.8f, FontStyle.Italic),
                ForeColor = TextSecond,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            });

            ctrl.Location = new Point(controlX, top + 4);
            card.Controls.Add(ctrl);

            if (chk != null)
            {
                chk.Location = new Point(controlX + ctrl.Width + 6, top + 5);
                card.Controls.Add(chk);
            }
        }

        // Строка поля с галочкой 
        private void AddFieldRow(Panel card, string label,
            string hint, Control ctrl, CheckBox chk, int top)
        {
            // Название поля — крупнее и ярче
            card.Controls.Add(new Label
            {
                Text = label,
                Location = new Point(20, top + 5),
                AutoSize = true,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent
            });

            // Подсказка
            card.Controls.Add(new Label
            {
                Text = hint,
                Location = new Point(20, top + 26),
                AutoSize = true,
                Font = new Font("Segoe UI", 8f, FontStyle.Italic),
                ForeColor = TextSecond,
                BackColor = Color.Transparent
            });

            ctrl.Location = new Point(card.Width - 175, top + 4);
            card.Controls.Add(ctrl);

            if (chk != null)
            {
                // Только галочка, без текста рядом
                chk.Location = new Point(card.Width - 48, top + 8);
                card.Controls.Add(chk);
            }
        }

        private Button MakeAccentButton(string text, int x, int y,
            int w, int h, Color back)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                BackColor = back,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.12f);
            btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(back, 0.12f);
            Action updateRegion = () =>
            {
                if (btn.Width < 2 || btn.Height < 2) return;
                using (var path = RoundRect(new Rectangle(0, 0, btn.Width, btn.Height), 9))
                {
                    Region previous = btn.Region;
                    btn.Region = new Region(path);
                    if (previous != null) previous.Dispose();
                }
            };
            btn.SizeChanged += (sender, args) => updateRegion();
            updateRegion();
            return btn;
        }

        private GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, radius * 2, radius * 2, 180, 90);
            path.AddArc(r.Right - radius * 2, r.Y,
                radius * 2, radius * 2, 270, 90);
            path.AddArc(r.Right - radius * 2, r.Bottom - radius * 2,
                radius * 2, radius * 2, 0, 90);
            path.AddArc(r.X, r.Bottom - radius * 2,
                radius * 2, radius * 2, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void SetStatus(string text)
        {
            if (lblStatus != null) lblStatus.Text = text;
        }
    }


    // Локальный HTTP-сервис браузерного прогнозирования. Он слушает только loopback,
    // поэтому не требует URLACL и не принимает запросы из локальной сети.
    internal sealed class LocalWebPredictionServer : IDisposable
    {
        private readonly Func<MLService> _modelProvider;
        private readonly RecommendationService _recommendationService;
        private TcpListener _listener;
        private CancellationTokenSource _stopToken;

        public LocalWebPredictionServer(Func<MLService> modelProvider, RecommendationService recommendationService)
        {
            if (modelProvider == null) throw new ArgumentNullException("modelProvider");
            if (recommendationService == null) throw new ArgumentNullException("recommendationService");
            _modelProvider = modelProvider;
            _recommendationService = recommendationService;
        }

        public bool IsRunning { get; private set; }
        public int Port { get; private set; }
        public string Address { get { return IsRunning ? "http://127.0.0.1:" + Port + "/" : string.Empty; } }

        public void Start()
        {
            if (IsRunning) return;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start(8);
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _stopToken = new CancellationTokenSource();
            IsRunning = true;
            _ = Task.Run(() => AcceptLoopAsync(listener, _stopToken.Token));
        }

        public void Stop()
        {
            IsRunning = false;
            CancellationTokenSource cts = _stopToken;
            _stopToken = null;
            if (cts != null) { try { cts.Cancel(); } catch { } }
            TcpListener listener = _listener;
            _listener = null;
            if (listener != null) { try { listener.Stop(); } catch { } }
            if (cts != null) cts.Dispose();
            Port = 0;
        }

        public void Dispose() { Stop(); }

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client = null;
                try
                {
                    client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    _ = Task.Run(() => HandleClientAsync(client));
                }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (token.IsCancellationRequested) break; if (client != null) client.Close(); }
                catch { if (client != null) client.Close(); if (token.IsCancellationRequested) break; }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            using (NetworkStream stream = client.GetStream())
            {
                try
                {
                    RequestData request = await ReadRequestAsync(stream).ConfigureAwait(false);
                    if (!IsAllowedRequest(request))
                    {
                        await WriteResponseAsync(stream, 403, "application/json; charset=utf-8",
                            Serialize(new { status = "error", error = "Доступ разрешён только с локального адреса." })).ConfigureAwait(false);
                        return;
                    }

                    string path = request.Path.Split('?')[0];
                    if (request.Method == "GET" && (path == "/" || path == "/index.html"))
                    {
                        await WriteResponseAsync(stream, 200, "text/html; charset=utf-8", BuildHtml()).ConfigureAwait(false);
                        return;
                    }
                    if (request.Method == "GET" && path == "/health")
                    {
                        await WriteResponseAsync(stream, 200, "application/json; charset=utf-8",
                            Serialize(new { status = "ok", localOnly = true })).ConfigureAwait(false);
                        return;
                    }
                    if (request.Method == "GET" && path == "/favicon.ico")
                    {
                        await WriteResponseAsync(stream, 204, "text/plain; charset=utf-8", string.Empty)
                            .ConfigureAwait(false);
                        return;
                    }
                    if (request.Method == "POST" && path == "/api/predict")
                    {
                        try
                        {
                            WebPredictionRequest payload = Newtonsoft.Json.JsonConvert.DeserializeObject<WebPredictionRequest>(
                                Encoding.UTF8.GetString(request.Body ?? new byte[0]));
                            await WriteResponseAsync(stream, 200, "application/json; charset=utf-8",
                                Serialize(CreatePredictionResponse(payload))).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            await WriteResponseAsync(stream, 400, "application/json; charset=utf-8",
                                Serialize(new { status = "error", error = ex.Message })).ConfigureAwait(false);
                        }
                        return;
                    }

                    int status = request.Method == "GET" || request.Method == "POST" ? 404 : 405;
                    await WriteResponseAsync(stream, status, "application/json; charset=utf-8",
                        Serialize(new { status = "error", error = "Запрашиваемый адрес не найден." })).ConfigureAwait(false);
                }
                catch (InvalidDataException ex)
                {
                    try
                    {
                        await WriteResponseAsync(stream, 400, "application/json; charset=utf-8",
                            Serialize(new { status = "error", error = ex.Message })).ConfigureAwait(false);
                    }
                    catch { }
                }
                catch { }
            }
        }

        private bool IsAllowedRequest(RequestData request)
        {
            if (request == null) return false;
            string host;
            if (!request.Headers.TryGetValue("Host", out host) ||
                !string.Equals(host, "127.0.0.1:" + Port, StringComparison.OrdinalIgnoreCase))
                return false;

            string origin;
            if (request.Headers.TryGetValue("Origin", out origin))
            {
                Uri uri;
                if (!Uri.TryCreate(origin, UriKind.Absolute, out uri) ||
                    uri.Scheme != "http" || uri.Host != "127.0.0.1" || uri.Port != Port)
                    return false;
            }
            return true;
        }

        private object CreatePredictionResponse(WebPredictionRequest request)
        {
            if (request == null) throw new ArgumentException("Не удалось прочитать данные формы.");
            if (request.TotalClasses <= 0 || request.TotalClasses > 10000)
                throw new ArgumentOutOfRangeException("TotalClasses", "Количество занятий должно быть от 1 до 10000.");
            ValidateRange(request.Absences, 0, request.TotalClasses, "Количество пропусков");
            ValidateRange(request.CurrentAverageGrade, 0, 10, "Текущая средняя оценка");
            ValidateRange(request.AssignmentCompletion, 0, 100, "Выполнение заданий");
            ValidateRange(request.OnTimeCompletion, 0, 100, "Выполнение в срок");
            if (request.HasPreviousFinalGrade) ValidateRange(request.PreviousGrade, 0, 10, "Предыдущая оценка");
            if (request.UseConferences) ValidateRange(request.Conferences, 0, 5, "Научные конференции");
            if (request.UseSocialActivity) ValidateRange(request.SocialActivity, 0, 20, "Общественная деятельность");
            if (request.UseSleepHours) ValidateRange(request.SleepHours, 0, 12, "Сон");
            if (request.UseFamilySupport) ValidateRange(request.FamilySupport, 0, 10, "Поддержка семьи");
            if (request.UseMotivation) ValidateRange(request.Motivation, 0, 10, "Мотивация");

            PredictionAlgorithm algorithm;
            switch ((request.Algorithm ?? "SDCA").Trim().ToUpperInvariant())
            {
                case "EXPERTFORMULA":
                case "EXPERT": algorithm = PredictionAlgorithm.ExpertFormula; break;
                case "SDCA": algorithm = PredictionAlgorithm.SDCA; break;
                case "FASTFOREST": algorithm = PredictionAlgorithm.FastForest; break;
                default: throw new ArgumentException("Выберите экспертную формулу, SDCA или FastForest.");
            }

            var student = new StudentInput
            {
                StudentName = string.IsNullOrWhiteSpace(request.StudentName) ? "Студент (веб)" : request.StudentName.Trim(),
                TotalClasses = request.TotalClasses,
                Absences = request.Absences,
                CurrentAverageGrade = request.CurrentAverageGrade,
                AssignmentCompletion = request.AssignmentCompletion,
                OnTimeCompletion = request.OnTimeCompletion,
                HasPreviousFinalGrade = request.HasPreviousFinalGrade,
                PreviousGrade = request.HasPreviousFinalGrade ? request.PreviousGrade : 0f,
                Conferences = request.UseConferences ? request.Conferences : 0f,
                SocialActivity = request.UseSocialActivity ? request.SocialActivity : 0f,
                SleepHours = request.UseSleepHours ? request.SleepHours : 0f,
                FamilySupport = request.UseFamilySupport ? request.FamilySupport : 0f,
                Motivation = request.UseMotivation ? request.Motivation : 0f,
                SelectedAlgorithm = algorithm,
                Settings = new FieldSettings
                {
                    UsePreviousGrade = request.HasPreviousFinalGrade,
                    UseAssignmentCompletion = true,
                    UseOnTimeCompletion = true,
                    UseConferences = request.UseConferences,
                    UseSocialActivity = request.UseSocialActivity,
                    UseSleepHours = request.UseSleepHours,
                    UseFamilySupport = request.UseFamilySupport,
                    UseMotivation = request.UseMotivation
                }
            };

            MLService service = _modelProvider();
            if (service == null) throw new InvalidOperationException("Рабочие модели ещё не готовы.");
            PredictionResult result = service.Predict(student);
            List<Recommendation> recommendations = _recommendationService.Analyze(student, result.PredictedGPA);

            var items = new List<object>();
            foreach (Recommendation item in recommendations)
                items.Add(new { category = item.Category, text = item.Text, priority = item.Priority.ToString() });

            string algorithmLabel = result.Algorithm == PredictionAlgorithm.ExpertFormula
                ? "Экспертная формула"
                : result.Algorithm == PredictionAlgorithm.SDCA
                    ? "SDCA — линейная регрессия"
                    : "FastForest";

            return new
            {
                status = "success",
                predictedGpa = result.PredictedGPA,
                algorithm = algorithmLabel,
                conclusion = _recommendationService.GetConclusion(result.PredictedGPA),
                metrics = new { r2 = result.ModelR2, mae = result.ModelMAE, rmse = result.ModelRMSE },
                recommendations = items,
                notice = "Метрики R², MAE и RMSE рассчитаны на тестовой выборке синтетических данных и не являются оценкой точности для этого студента. Данные веб-формы не сохраняются в SQLite и не добавляются в историю."
            };
        }

        private static void ValidateRange(float value, float min, float max, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
                throw new ArgumentOutOfRangeException(name, name + ": допустимый диапазон от " + min + " до " + max + ".");
        }

        private static async Task<RequestData> ReadRequestAsync(NetworkStream stream)
        {
            const int maxHeader = 16384;
            const int maxBody = 65536;
            byte[] one = new byte[1];
            var bytes = new List<byte>();
            int matched = 0;

            while (bytes.Count < maxHeader)
            {
                int count = await stream.ReadAsync(one, 0, 1).ConfigureAwait(false);
                if (count == 0) throw new InvalidDataException("Соединение закрыто до получения HTTP-запроса.");
                byte b = one[0];
                bytes.Add(b);
                if (b == 13 && matched == 0) matched = 1;
                else if (b == 10 && matched == 1) matched = 2;
                else if (b == 13 && matched == 2) matched = 3;
                else if (b == 10 && matched == 3) matched = 4;
                else matched = b == 13 ? 1 : 0;
                if (matched == 4) break;
            }
            if (matched != 4) throw new InvalidDataException("Заголовки HTTP-запроса слишком большие или некорректны.");

            string[] lines = Encoding.ASCII.GetString(bytes.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] parts = lines[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) throw new InvalidDataException("Некорректная строка HTTP-запроса.");

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0) headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }

            int length = 0;
            string lengthText;
            if (headers.TryGetValue("Content-Length", out lengthText) && !int.TryParse(lengthText, out length))
                throw new InvalidDataException("Некорректный Content-Length.");
            if (length < 0 || length > maxBody) throw new InvalidDataException("Тело HTTP-запроса превышает допустимый размер.");

            byte[] body = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int count = await stream.ReadAsync(body, offset, length - offset).ConfigureAwait(false);
                if (count == 0) throw new InvalidDataException("Тело HTTP-запроса получено не полностью.");
                offset += count;
            }

            return new RequestData { Method = parts[0].ToUpperInvariant(), Path = parts[1], Headers = headers, Body = body };
        }

        private static async Task WriteResponseAsync(NetworkStream stream, int status, string contentType, string content)
        {
            string reason = status == 200 ? "OK" : status == 204 ? "No Content" :
                status == 400 ? "Bad Request" : status == 403 ? "Forbidden" :
                status == 404 ? "Not Found" : status == 405 ? "Method Not Allowed" : "Error";
            byte[] body = Encoding.UTF8.GetBytes(content ?? string.Empty);
            string header =
                "HTTP/1.1 " + status + " " + reason + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n" +
                "Cache-Control: no-store\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "X-Frame-Options: DENY\r\n" +
                "Referrer-Policy: no-referrer\r\n" +
                "Content-Security-Policy: default-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\n\r\n";
            byte[] head = Encoding.ASCII.GetBytes(header);
            await stream.WriteAsync(head, 0, head.Length).ConfigureAwait(false);
            if (body.Length > 0) await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
        }

        private static string Serialize(object value)
        {
            return Newtonsoft.Json.JsonConvert.SerializeObject(value);
        }

        private static string BuildHtml()
        {
            return @"<!DOCTYPE html>
<html lang=""ru""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>Прогноз успеваемости</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#f3f6fb;color:#17243a;font:15px/1.5 Segoe UI,Arial,sans-serif}
header{background:#101d39;color:#fff;padding:22px max(22px,calc((100vw - 1060px)/2))}header small{display:block;color:#aab8d2}
.wrap{max-width:1060px;margin:26px auto;padding:0 18px}.intro{color:#66758c}.layout{display:grid;grid-template-columns:minmax(0,1.3fr) minmax(280px,.7fr);gap:18px}
.card{background:#fff;border:1px solid #e1e8f2;border-radius:16px;padding:22px;box-shadow:0 8px 26px rgba(23,36,58,.05)}
h2{font-size:18px;margin:0 0 16px}.section{font-size:12px;letter-spacing:.07em;color:#63728b;font-weight:700;margin:22px 0 10px}
.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:13px}.field{min-width:0}.field.full{grid-column:1/-1}
label{display:block;font-weight:600;font-size:13px;margin:0 0 6px}input,select{width:100%;height:42px;border:1px solid #ccd7e6;border-radius:9px;padding:8px 11px;font:inherit;background:#fff;color:#17243a}
.check{display:flex;align-items:center;gap:8px;font-size:13px;color:#66758c;margin-top:8px}.check input{width:16px;height:16px}
.actions{display:flex;flex-wrap:wrap;gap:10px;margin-top:20px}button{border:0;border-radius:10px;padding:12px 18px;font:600 14px Segoe UI,Arial,sans-serif;cursor:pointer;background:#275dff;color:#fff}
button:disabled{opacity:.55;cursor:wait}.hint{font-size:12px;color:#66758c}.score{font-size:46px;font-weight:750;color:#275dff;line-height:1.15;margin:5px 0 8px}
.pill{display:inline-block;background:#edf2ff;color:#3154ae;border-radius:999px;padding:4px 10px;font-size:12px;font-weight:700}
.metrics{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin:18px 0}.metric{background:#f4f7fc;border-radius:10px;padding:10px}.metric b{display:block;font-size:18px}.metric span{font-size:11px;color:#66758c}
#result{display:none}#recommendations{padding-left:18px}#recommendations li{margin:10px 0}.notice{font-size:12px;color:#66758c;border-top:1px solid #e1e8f2;padding-top:12px;margin-top:18px}
#error{display:none;margin-top:14px;padding:12px;border-radius:9px;background:#fff0f0;color:#a52a35}
@media(max-width:820px){.layout{grid-template-columns:1fr}}@media(max-width:540px){.grid{grid-template-columns:1fr}.field.full{grid-column:auto}.metrics{grid-template-columns:1fr}}
</style></head>
<body><header><strong>Student Performance Predictor</strong><small>Локальное интерактивное прогнозирование успеваемости</small></header>
<main class=""wrap""><p class=""intro"">Заполните учебные показатели и выберите алгоритм. Используется та же рабочая модель, что и в настольной программе.</p>
<div class=""layout""><section class=""card""><h2>Данные студента</h2><form id=""predictionForm""><div class=""grid"">
<div class=""field full""><label for=""studentName"">Имя или обезличенный ID (необязательно)</label><input id=""studentName"" maxlength=""100"" placeholder=""Например, Студент 01""></div>
<div class=""field""><label for=""totalClasses"">Всего занятий</label><input id=""totalClasses"" type=""number"" min=""1"" max=""10000"" step=""1"" value=""60"" required></div>
<div class=""field""><label for=""absences"">Пропуски</label><input id=""absences"" type=""number"" min=""0"" step=""1"" value=""5"" required></div>
<div class=""field""><label>Посещаемость</label><input id=""attendance"" value=""91.7%"" readonly><div class=""hint"">Рассчитывается автоматически</div></div>
<div class=""field""><label for=""currentAverageGrade"">Текущая средняя оценка (0–10)</label><input id=""currentAverageGrade"" type=""number"" min=""0"" max=""10"" step=""0.1"" value=""7.5"" required></div>
<div class=""field""><label for=""assignmentCompletion"">Выполнение заданий (%)</label><input id=""assignmentCompletion"" type=""number"" min=""0"" max=""100"" step=""1"" value=""90"" required></div>
<div class=""field""><label for=""onTimeCompletion"">Выполнение в срок (%)</label><input id=""onTimeCompletion"" type=""number"" min=""0"" max=""100"" step=""1"" value=""85"" required></div>
<div class=""field full""><label class=""check""><input id=""hasPreviousFinalGrade"" type=""checkbox"" checked> Есть предыдущая итоговая оценка</label><input id=""previousGrade"" type=""number"" min=""0"" max=""10"" step=""0.1"" value=""8.0""></div>
</div><div class=""section"">Дополнительные сведения для рекомендаций</div><div class=""grid"">
<div class=""field""><label class=""check""><input id=""useConferences"" type=""checkbox""> Научные конференции</label><input id=""conferences"" type=""number"" min=""0"" max=""5"" step=""1"" value=""0"" disabled></div>
<div class=""field""><label class=""check""><input id=""useSocialActivity"" type=""checkbox""> Общественная деятельность</label><input id=""socialActivity"" type=""number"" min=""0"" max=""20"" step=""1"" value=""0"" disabled></div>
<div class=""field""><label class=""check""><input id=""useSleepHours"" type=""checkbox""> Сон (ч/сутки)</label><input id=""sleepHours"" type=""number"" min=""0"" max=""12"" step=""0.5"" value=""7"" disabled></div>
<div class=""field""><label class=""check""><input id=""useFamilySupport"" type=""checkbox""> Поддержка семьи (0–10)</label><input id=""familySupport"" type=""number"" min=""0"" max=""10"" step=""1"" value=""5"" disabled></div>
<div class=""field""><label class=""check""><input id=""useMotivation"" type=""checkbox""> Мотивация (0–10)</label><input id=""motivation"" type=""number"" min=""0"" max=""10"" step=""1"" value=""5"" disabled></div>
<div class=""field""><label for=""algorithm"">Алгоритм прогнозирования</label><select id=""algorithm""><option value=""SDCA"" selected>SDCA — линейная регрессия</option><option value=""ExpertFormula"">Экспертная формула</option><option value=""FastForest"">FastForest — деревья решений</option></select></div>
</div><div class=""actions""><button id=""submitButton"" type=""submit"">Получить прогноз</button><button type=""reset"" style=""background:#e8edf5;color:#27364e"">Сбросить форму</button></div><div id=""error"" role=""alert""></div></form></section>
<aside class=""card""><h2>Результат прогнозирования</h2><div id=""placeholder"" class=""hint"">После отправки формы здесь появятся прогноз, метрики выбранного метода и рекомендации.</div><div id=""result"">
<span class=""pill"" id=""algorithmLabel""></span><div class=""score"" id=""predictedGpa"">—</div><div id=""conclusion""></div>
<div class=""metrics""><div class=""metric""><b id=""r2"">—</b><span>R² модели</span></div><div class=""metric""><b id=""mae"">—</b><span>MAE, баллы</span></div><div class=""metric""><b id=""rmse"">—</b><span>RMSE, баллы</span></div></div>
<h2>Рекомендации</h2><ul id=""recommendations""></ul><div class=""notice"" id=""notice""></div></div></aside></div></main>
<script>
const form=document.getElementById('predictionForm'),get=id=>document.getElementById(id),num=id=>Number(get(id).value);
function refreshAttendance(){const t=num('totalClasses'),a=num('absences');get('attendance').value=t>0&&a>=0&&a<=t?((t-a)/t*100).toFixed(1)+'%':'—';}
get('totalClasses').addEventListener('input',refreshAttendance);get('absences').addEventListener('input',refreshAttendance);
function toggle(c,i){get(c).addEventListener('change',()=>get(i).disabled=!get(c).checked);}
toggle('hasPreviousFinalGrade','previousGrade');toggle('useConferences','conferences');toggle('useSocialActivity','socialActivity');toggle('useSleepHours','sleepHours');toggle('useFamilySupport','familySupport');toggle('useMotivation','motivation');
form.addEventListener('reset',()=>setTimeout(()=>{
 refreshAttendance();
 ['hasPreviousFinalGrade:previousGrade','useConferences:conferences','useSocialActivity:socialActivity','useSleepHours:sleepHours','useFamilySupport:familySupport','useMotivation:motivation'].forEach(pair=>{
  const parts=pair.split(':');get(parts[1]).disabled=!get(parts[0]).checked;
 });
},0));
form.addEventListener('submit',async e=>{e.preventDefault();get('error').style.display='none';get('result').style.display='none';get('placeholder').style.display='block';
const b=get('submitButton');b.disabled=true;b.textContent='Расчёт...';
const p={studentName:get('studentName').value,totalClasses:num('totalClasses'),absences:num('absences'),currentAverageGrade:num('currentAverageGrade'),assignmentCompletion:num('assignmentCompletion'),onTimeCompletion:num('onTimeCompletion'),hasPreviousFinalGrade:get('hasPreviousFinalGrade').checked,previousGrade:num('previousGrade'),useConferences:get('useConferences').checked,conferences:num('conferences'),useSocialActivity:get('useSocialActivity').checked,socialActivity:num('socialActivity'),useSleepHours:get('useSleepHours').checked,sleepHours:num('sleepHours'),useFamilySupport:get('useFamilySupport').checked,familySupport:num('familySupport'),useMotivation:get('useMotivation').checked,motivation:num('motivation'),algorithm:get('algorithm').value};
try{const r=await fetch('/api/predict',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(p)}),d=await r.json();if(!r.ok||d.status!=='success')throw new Error(d.error||'Не удалось рассчитать прогноз.');
get('placeholder').style.display='none';get('result').style.display='block';get('algorithmLabel').textContent=d.algorithm;get('predictedGpa').textContent=Number(d.predictedGpa).toFixed(2)+'/10';get('conclusion').textContent=d.conclusion||'';get('r2').textContent=Number(d.metrics.r2).toFixed(4);get('mae').textContent=Number(d.metrics.mae).toFixed(4);get('rmse').textContent=Number(d.metrics.rmse).toFixed(4);
const list=get('recommendations');list.replaceChildren();if(d.recommendations.length===0){const li=document.createElement('li');li.textContent='Отдельные рекомендации по заданным показателям не сформированы.';list.appendChild(li);}
d.recommendations.forEach(x=>{const li=document.createElement('li'),b=document.createElement('strong');b.textContent=x.category+': ';li.appendChild(b);li.appendChild(document.createTextNode(x.text));list.appendChild(li);});get('notice').textContent=d.notice;
}catch(ex){get('error').textContent=ex.message;get('error').style.display='block';}finally{b.disabled=false;b.textContent='Получить прогноз';}});
refreshAttendance();
</script></body></html>";
        }

        private sealed class RequestData
        {
            public string Method { get; set; }
            public string Path { get; set; }
            public Dictionary<string, string> Headers { get; set; }
            public byte[] Body { get; set; }
        }

        private sealed class WebPredictionRequest
        {
            public string StudentName { get; set; }
            public int TotalClasses { get; set; }
            public float Absences { get; set; }
            public float CurrentAverageGrade { get; set; }
            public float AssignmentCompletion { get; set; }
            public float OnTimeCompletion { get; set; }
            public bool HasPreviousFinalGrade { get; set; }
            public float PreviousGrade { get; set; }
            public bool UseConferences { get; set; }
            public float Conferences { get; set; }
            public bool UseSocialActivity { get; set; }
            public float SocialActivity { get; set; }
            public bool UseSleepHours { get; set; }
            public float SleepHours { get; set; }
            public bool UseFamilySupport { get; set; }
            public float FamilySupport { get; set; }
            public bool UseMotivation { get; set; }
            public float Motivation { get; set; }
            public string Algorithm { get; set; }
        }
    }

}
