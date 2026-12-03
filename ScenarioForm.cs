using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Окно сценария «что если». Показатели студента копируются, изменяются в копии,
    /// после чего прогноз пересчитывается всеми тремя методами. Исходная запись
    /// студента не изменяется.
    ///
    /// Результат — это изменение выхода модели при изменении входа, а не доказанный
    /// причинный эффект: реальное вмешательство может дать другой результат.
    /// </summary>
    public class ScenarioForm : Form
    {
        private readonly MLService _ml;
        private readonly StudentInput _base;
        private readonly bool _dark;
        private bool _loading;

        private NumericUpDown nudAbsences, nudCurrent, nudAssign, nudOnTime, nudPrev;
        private CheckBox chkPrev;
        private Label lblAttendance;
        private DataGridView dgvScenario, dgvSens;

        private static readonly PredictionAlgorithm[] Algorithms =
        {
            PredictionAlgorithm.ExpertFormula,
            PredictionAlgorithm.SDCA,
            PredictionAlgorithm.FastForest
        };

        private static readonly string[] AlgorithmNames =
        {
            "Экспертная формула",
            "SDCA — линейная регрессия",
            "FastForest — ансамбль деревьев"
        };

        private Color BgColor { get { return _dark ? Color.FromArgb(7, 12, 31) : Color.FromArgb(244, 247, 252); } }
        private Color CardColor { get { return _dark ? Color.FromArgb(13, 25, 55) : Color.White; } }
        private Color TextColor { get { return _dark ? Color.FromArgb(239, 244, 255) : Color.FromArgb(25, 38, 58); } }
        private Color MutedColor { get { return _dark ? Color.FromArgb(139, 154, 184) : Color.FromArgb(91, 105, 126); } }
        private Color BorderColor { get { return _dark ? Color.FromArgb(24, 42, 79) : Color.FromArgb(220, 227, 237); } }
        private Color AccentColor { get { return Color.FromArgb(39, 93, 255); } }
        private Color GoodColor { get { return Color.FromArgb(42, 197, 145); } }
        private Color BadColor { get { return Color.FromArgb(244, 91, 112); } }

        public ScenarioForm(MLService ml, StudentInput baseStudent, bool darkTheme)
        {
            if (ml == null) throw new ArgumentNullException("ml");
            if (baseStudent == null) throw new ArgumentNullException("baseStudent");

            _ml = ml;
            _base = baseStudent;
            _dark = darkTheme;

            BuildUi();
            LoadBase();
            Recalculate();
        }

        // Построение интерфейса

        private void BuildUi()
        {
            Text = "Сценарий «что если»";
            Size = new Size(1000, 780);
            MinimumSize = new Size(880, 680);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BgColor;
            ForeColor = TextColor;
            Font = new Font("Segoe UI", 10f);

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                BackColor = BgColor,
                Padding = new Padding(14, 8, 14, 10)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));   // заголовок
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 150f));  // поля ввода
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));   // подпись 1
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 38f));    // таблица 1
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));   // подпись 2
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 62f));    // таблица 2
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));   // примечание
            Controls.Add(table);

            table.Controls.Add(MakeLabel(
                "Сценарий «что если»  ·  " + _base.StudentName,
                new Font("Segoe UI", 14f, FontStyle.Bold), TextColor), 0, 0);

            table.Controls.Add(BuildInputPanel(), 0, 1);

            table.Controls.Add(MakeLabel(
                "Прогноз по трём методам: исходный профиль и сценарий",
                new Font("Segoe UI", 10f, FontStyle.Bold), TextColor), 0, 2);

            dgvScenario = MakeGrid();
            AddColumn(dgvScenario, "Метод", false);
            AddColumn(dgvScenario, "Исходный", true);
            AddColumn(dgvScenario, "Сценарий", true);
            AddColumn(dgvScenario, "Изменение", true);
            table.Controls.Add(dgvScenario, 0, 3);

            table.Controls.Add(MakeLabel(
                "Чувствительность: изменение прогноза при одиночном сдвиге показателя от профиля сценария",
                new Font("Segoe UI", 10f, FontStyle.Bold), TextColor), 0, 4);

            dgvSens = MakeGrid();
            AddColumn(dgvSens, "Показатель", false);
            AddColumn(dgvSens, "Применённый сдвиг", true);
            AddColumn(dgvSens, "Δ Экспертная", true);
            AddColumn(dgvSens, "Δ SDCA", true);
            AddColumn(dgvSens, "Δ FastForest", true);
            table.Controls.Add(dgvSens, 0, 5);

            table.Controls.Add(MakeLabel(
                "Это модельный сценарий: показано, как меняется выход каждой модели при изменении входных " +
                "показателей, а не гарантированный эффект реальных действий. Метрики качества моделей получены " +
                "на синтетических данных.",
                new Font("Segoe UI", 8.5f, FontStyle.Italic), MutedColor), 0, 6);
        }

        private Control BuildInputPanel()
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = CardColor };
            panel.Paint += (sender, args) =>
            {
                using (var pen = new Pen(BorderColor, 1f))
                    args.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
            };

            int x = 16;
            int step = 178;

            nudAbsences = MakeNud(0, Math.Max(1, _base.TotalClasses), 0);
            AddInputColumn(panel, "Пропуски (из " + _base.TotalClasses + " занятий)", nudAbsences, x,
                "исходно: " + _base.Absences.ToString("F0"));
            x += step;

            nudCurrent = MakeNud(0, 10, 1);
            AddInputColumn(panel, "Текущая оценка (0–10)", nudCurrent, x,
                "исходно: " + _base.CurrentAverageGrade.ToString("F1"));
            x += step;

            nudAssign = MakeNud(0, 100, 0);
            AddInputColumn(panel, "Выполнение заданий, %", nudAssign, x,
                "исходно: " + _base.AssignmentCompletion.ToString("F0"));
            x += step;

            nudOnTime = MakeNud(0, 100, 0);
            AddInputColumn(panel, "Своевременность, %", nudOnTime, x,
                "исходно: " + _base.OnTimeCompletion.ToString("F0"));
            x += step;

            nudPrev = MakeNud(0, 10, 1);
            AddInputColumn(panel, "Предыдущая оценка (0–10)", nudPrev, x,
                _base.HasPreviousFinalGrade
                    ? "исходно: " + _base.PreviousGrade.ToString("F1")
                    : "исходно: не указана");

            chkPrev = new CheckBox
            {
                Text = "есть",
                Location = new Point(x + 125, 36),
                AutoSize = true,
                ForeColor = TextColor,
                BackColor = Color.Transparent
            };
            chkPrev.CheckedChanged += (sender, args) =>
            {
                nudPrev.Enabled = chkPrev.Checked;
                Recalculate();
            };
            panel.Controls.Add(chkPrev);

            var btnReset = new Button
            {
                Text = "Сбросить к исходным",
                Location = new Point(16, 104),
                Size = new Size(190, 32),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = AccentColor,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            btnReset.FlatAppearance.BorderSize = 0;
            btnReset.Click += (sender, args) =>
            {
                LoadBase();
                Recalculate();
            };
            panel.Controls.Add(btnReset);

            lblAttendance = new Label
            {
                Location = new Point(222, 104),
                Size = new Size(720, 32),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = MutedColor,
                BackColor = Color.Transparent
            };
            panel.Controls.Add(lblAttendance);

            nudAbsences.ValueChanged += OnInputChanged;
            nudCurrent.ValueChanged += OnInputChanged;
            nudAssign.ValueChanged += OnInputChanged;
            nudOnTime.ValueChanged += OnInputChanged;
            nudPrev.ValueChanged += OnInputChanged;

            return panel;
        }

        private void AddInputColumn(Panel panel, string title, NumericUpDown nud, int x, string baseText)
        {
            panel.Controls.Add(new Label
            {
                Text = title,
                Location = new Point(x, 10),
                Size = new Size(170, 20),
                ForeColor = TextColor,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                BackColor = Color.Transparent
            });

            nud.Location = new Point(x, 34);
            panel.Controls.Add(nud);

            panel.Controls.Add(new Label
            {
                Text = baseText,
                Location = new Point(x, 68),
                Size = new Size(170, 20),
                ForeColor = MutedColor,
                Font = new Font("Segoe UI", 8.5f),
                BackColor = Color.Transparent
            });
        }

        private NumericUpDown MakeNud(decimal min, decimal max, int decimals)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Increment = decimals > 0 ? 0.1m : 1m,
                Size = new Size(118, 28),
                Font = new Font("Segoe UI", 10.5f),
                BackColor = _dark ? Color.FromArgb(38, 38, 60) : Color.White,
                ForeColor = TextColor
            };
        }

        private Label MakeLabel(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                Font = font,
                ForeColor = color,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        private DataGridView MakeGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                EnableHeadersVisualStyles = false,
                BackgroundColor = CardColor,
                GridColor = BorderColor,
                Font = new Font("Segoe UI", 9.5f)
            };
            grid.ColumnHeadersHeight = 36;
            grid.RowTemplate.Height = 32;
            grid.ColumnHeadersDefaultCellStyle.BackColor =
                _dark ? Color.FromArgb(28, 43, 66) : Color.FromArgb(40, 77, 132);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor =
                grid.ColumnHeadersDefaultCellStyle.BackColor;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            grid.DefaultCellStyle.BackColor = CardColor;
            grid.DefaultCellStyle.ForeColor = TextColor;
            grid.DefaultCellStyle.SelectionBackColor = CardColor;
            grid.DefaultCellStyle.SelectionForeColor = TextColor;
            return grid;
        }

        private static void AddColumn(DataGridView grid, string header, bool numeric)
        {
            int index = grid.Columns.Add("col" + grid.Columns.Count, header);
            grid.Columns[index].SortMode = DataGridViewColumnSortMode.NotSortable;
            if (numeric)
            {
                grid.Columns[index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                grid.Columns[index].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
        }

        // Данные сценария

        private void LoadBase()
        {
            _loading = true;
            try
            {
                nudAbsences.Value = ClampTo(_base.Absences, nudAbsences);
                nudCurrent.Value = ClampTo(_base.CurrentAverageGrade, nudCurrent);
                nudAssign.Value = ClampTo(_base.AssignmentCompletion, nudAssign);
                nudOnTime.Value = ClampTo(_base.OnTimeCompletion, nudOnTime);
                chkPrev.Checked = _base.HasPreviousFinalGrade;
                nudPrev.Value = ClampTo(_base.PreviousGrade, nudPrev);
                nudPrev.Enabled = chkPrev.Checked;
            }
            finally
            {
                _loading = false;
            }
        }

        private static decimal ClampTo(float value, NumericUpDown nud)
        {
            decimal d = (decimal)value;
            if (d < nud.Minimum) return nud.Minimum;
            if (d > nud.Maximum) return nud.Maximum;
            return Math.Round(d, nud.DecimalPlaces);
        }

        private static StudentInput Clone(StudentInput source)
        {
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
                Settings = source.Settings
            };
        }

        private StudentInput BuildScenario()
        {
            StudentInput scenario = Clone(_base);
            scenario.Absences = (float)nudAbsences.Value;
            scenario.CurrentAverageGrade = (float)nudCurrent.Value;
            scenario.AssignmentCompletion = (float)nudAssign.Value;
            scenario.OnTimeCompletion = (float)nudOnTime.Value;
            scenario.HasPreviousFinalGrade = chkPrev.Checked;
            scenario.PreviousGrade = chkPrev.Checked ? (float)nudPrev.Value : 0f;
            return scenario;
        }

        private float Predict(StudentInput student, PredictionAlgorithm algorithm)
        {
            student.SelectedAlgorithm = algorithm;
            return _ml.PredictGPA(student);
        }

        // Пересчёт

        private void OnInputChanged(object sender, EventArgs e)
        {
            Recalculate();
        }

        private void Recalculate()
        {
            if (_loading) return;

            try
            {
                StudentInput scenario = BuildScenario();

                lblAttendance.Text = "Посещаемость в сценарии: " +
                    scenario.AttendanceRate.ToString("F1") + "%  (исходная: " +
                    _base.AttendanceRate.ToString("F1") + "%)";

                dgvScenario.Rows.Clear();
                for (int i = 0; i < Algorithms.Length; i++)
                {
                    float before = Predict(Clone(_base), Algorithms[i]);
                    float after = Predict(Clone(scenario), Algorithms[i]);
                    float delta = after - before;

                    int row = dgvScenario.Rows.Add(
                        AlgorithmNames[i],
                        before.ToString("F2"),
                        after.ToString("F2"),
                        FormatDelta(delta));
                    ColorDelta(dgvScenario.Rows[row].Cells[3], delta);
                }

                FillSensitivity(scenario);
            }
            catch (Exception ex)
            {
                lblAttendance.Text = "Не удалось выполнить расчёт: " + ex.Message;
            }
        }

        private void FillSensitivity(StudentInput scenario)
        {
            dgvSens.Rows.Clear();

            float[] baseline = new float[Algorithms.Length];
            for (int i = 0; i < Algorithms.Length; i++)
                baseline[i] = Predict(Clone(scenario), Algorithms[i]);

            var factors = new List<KeyValuePair<string, Func<StudentInput, string>>>();

            factors.Add(new KeyValuePair<string, Func<StudentInput, string>>(
                "Посещаемость +10 п.п.", s =>
                {
                    if (s.TotalClasses <= 0) return null;
                    float before = s.Absences;
                    float after = Math.Max(0f, before - 0.10f * s.TotalClasses);
                    if (before - after < 1e-6f) return null;
                    s.Absences = after;
                    return "+" + ((before - after) / s.TotalClasses * 100f).ToString("F1") + " п.п.";
                }));

            factors.Add(new KeyValuePair<string, Func<StudentInput, string>>(
                "Текущая оценка +1 балл", s =>
                {
                    float before = s.CurrentAverageGrade;
                    float after = Math.Min(10f, before + 1f);
                    if (after - before < 1e-6f) return null;
                    s.CurrentAverageGrade = after;
                    return "+" + (after - before).ToString("F1") + " балл";
                }));

            factors.Add(new KeyValuePair<string, Func<StudentInput, string>>(
                "Выполнение заданий +10 п.п.", s =>
                {
                    float before = s.AssignmentCompletion;
                    float after = Math.Min(100f, before + 10f);
                    if (after - before < 1e-6f) return null;
                    s.AssignmentCompletion = after;
                    return "+" + (after - before).ToString("F1") + " п.п.";
                }));

            factors.Add(new KeyValuePair<string, Func<StudentInput, string>>(
                "Своевременность +10 п.п.", s =>
                {
                    float before = s.OnTimeCompletion;
                    float after = Math.Min(100f, before + 10f);
                    if (after - before < 1e-6f) return null;
                    s.OnTimeCompletion = after;
                    return "+" + (after - before).ToString("F1") + " п.п.";
                }));

            factors.Add(new KeyValuePair<string, Func<StudentInput, string>>(
                "Предыдущая оценка +1 балл", s =>
                {
                    if (!s.HasPreviousFinalGrade) return null;
                    float before = s.PreviousGrade;
                    float after = Math.Min(10f, before + 1f);
                    if (after - before < 1e-6f) return null;
                    s.PreviousGrade = after;
                    return "+" + (after - before).ToString("F1") + " балл";
                }));

            foreach (KeyValuePair<string, Func<StudentInput, string>> factor in factors)
            {
                StudentInput changed = Clone(scenario);
                string applied = factor.Value(changed);

                if (applied == null)
                {
                    dgvSens.Rows.Add(factor.Key, "не применимо", "—", "—", "—");
                    continue;
                }

                int row = dgvSens.Rows.Add(factor.Key, applied, "", "", "");
                for (int i = 0; i < Algorithms.Length; i++)
                {
                    float delta = Predict(Clone(changed), Algorithms[i]) - baseline[i];
                    DataGridViewCell cell = dgvSens.Rows[row].Cells[2 + i];
                    cell.Value = FormatDelta(delta);
                    ColorDelta(cell, delta);
                }
            }
        }

        private static string FormatDelta(float delta)
        {
            if (Math.Abs(delta) < 0.005f) return "0.00";
            return (delta > 0f ? "+" : "") + delta.ToString("F2");
        }

        private void ColorDelta(DataGridViewCell cell, float delta)
        {
            if (Math.Abs(delta) < 0.005f)
                cell.Style.ForeColor = MutedColor;
            else
                cell.Style.ForeColor = delta > 0f ? GoodColor : BadColor;

            cell.Style.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        }
    }
}