using System;
using System.Drawing;
using System.Windows.Forms;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Окно для внесения, исправления или удаления фактической итоговой оценки
    /// для конкретного сохранённого прогноза.
    /// </summary>
    public class ActualGradeForm : Form
    {
        private readonly DatabaseService _databaseService;
        private readonly StudentRecord _record;
        private readonly bool _darkTheme;

        private NumericUpDown _nudActualGrade;
        private Label _lblCurrentStatus;
        private Button _btnClear;

        private Color BackgroundColor
        {
            get { return _darkTheme ? Color.FromArgb(18, 18, 28) : Color.FromArgb(245, 247, 252); }
        }

        private Color CardColor
        {
            get { return _darkTheme ? Color.FromArgb(28, 28, 45) : Color.White; }
        }

        private Color MainTextColor
        {
            get { return _darkTheme ? Color.FromArgb(240, 240, 255) : Color.FromArgb(25, 35, 55); }
        }

        private Color SecondaryTextColor
        {
            get { return _darkTheme ? Color.FromArgb(165, 175, 200) : Color.FromArgb(85, 100, 125); }
        }

        private Color BorderColor
        {
            get { return _darkTheme ? Color.FromArgb(55, 60, 85) : Color.FromArgb(215, 222, 235); }
        }

        public ActualGradeForm(
            DatabaseService databaseService,
            StudentRecord record,
            bool darkTheme)
        {
            if (databaseService == null)
                throw new ArgumentNullException("databaseService");
            if (record == null)
                throw new ArgumentNullException("record");
            if (record.Id <= 0)
                throw new ArgumentException("У записи должен быть корректный идентификатор.", "record");

            _databaseService = databaseService;
            _record = record;
            _darkTheme = darkTheme;

            BuildUi();
        }

        private void BuildUi()
        {
            Text = "Фактическая итоговая оценка";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(560, 350);
            BackColor = BackgroundColor;
            ForeColor = MainTextColor;
            Font = new Font("Segoe UI", 9.5f);

            var header = new Label
            {
                Text = "Фактический результат обучения",
                Location = new Point(24, 20),
                Size = new Size(510, 32),
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                ForeColor = MainTextColor,
                BackColor = Color.Transparent
            };
            Controls.Add(header);

            var subtitle = new Label
            {
                Text = "Запись №" + _record.Id + "  ·  " + (_record.StudentName ?? "Студент"),
                Location = new Point(26, 58),
                Size = new Size(505, 24),
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = SecondaryTextColor,
                BackColor = Color.Transparent
            };
            Controls.Add(subtitle);

            var card = new Panel
            {
                Location = new Point(22, 98),
                Size = new Size(516, 158),
                BackColor = CardColor
            };
            card.Paint += (sender, e) =>
            {
                using (var pen = new Pen(BorderColor, 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            Controls.Add(card);

            var lblForecastTitle = new Label
            {
                Text = "Сохранённый прогноз",
                Location = new Point(18, 17),
                Size = new Size(220, 22),
                ForeColor = SecondaryTextColor,
                BackColor = Color.Transparent
            };
            card.Controls.Add(lblForecastTitle);

            var lblForecastValue = new Label
            {
                Text = _record.PredictedGPA.ToString("F1") + " / 10",
                Location = new Point(18, 42),
                Size = new Size(220, 43),
                Font = new Font("Segoe UI", 23f, FontStyle.Bold),
                ForeColor = Color.FromArgb(99, 149, 255),
                BackColor = Color.Transparent
            };
            card.Controls.Add(lblForecastValue);

            var lblAlgorithm = new Label
            {
                Text = "Метод: " + GetAlgorithmName(_record.Algorithm),
                Location = new Point(18, 100),
                Size = new Size(470, 22),
                ForeColor = MainTextColor,
                BackColor = Color.Transparent
            };
            card.Controls.Add(lblAlgorithm);

            var separator = new Panel
            {
                Location = new Point(258, 16),
                Size = new Size(1, 126),
                BackColor = BorderColor
            };
            card.Controls.Add(separator);

            var lblActualTitle = new Label
            {
                Text = "Фактическая оценка",
                Location = new Point(280, 17),
                Size = new Size(210, 22),
                ForeColor = SecondaryTextColor,
                BackColor = Color.Transparent
            };
            card.Controls.Add(lblActualTitle);

            _nudActualGrade = new NumericUpDown
            {
                Location = new Point(280, 48),
                Size = new Size(190, 38),
                Minimum = 0m,
                Maximum = 10m,
                DecimalPlaces = 1,
                Increment = 0.1m,
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center,
                BackColor = _darkTheme ? Color.FromArgb(38, 42, 62) : Color.White,
                ForeColor = MainTextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Value = _record.HasActualFinalGrade
                    ? ClampDecimal((decimal)_record.ActualFinalGrade, 0m, 10m)
                    : 0m
            };
            card.Controls.Add(_nudActualGrade);

            _lblCurrentStatus = new Label
            {
                Text = BuildStatusText(),
                Location = new Point(280, 96),
                Size = new Size(215, 43),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = _record.HasActualFinalGrade
                    ? Color.FromArgb(52, 190, 135)
                    : SecondaryTextColor,
                BackColor = Color.Transparent
            };
            card.Controls.Add(_lblCurrentStatus);

            var note = new Label
            {
                Text = "Фактическая оценка фиксируется отдельно и не участвует в расчёте исходного прогноза.",
                Location = new Point(26, 268),
                Size = new Size(510, 35),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = SecondaryTextColor,
                BackColor = Color.Transparent
            };
            Controls.Add(note);

            var btnSave = CreateButton(
                _record.HasActualFinalGrade ? "Сохранить изменения" : "Сохранить оценку",
                new Point(22, 310),
                new Size(190, 34),
                Color.FromArgb(45, 105, 210));
            btnSave.Click += BtnSave_Click;
            Controls.Add(btnSave);

            _btnClear = CreateButton(
                "Удалить оценку",
                new Point(222, 310),
                new Size(145, 34),
                Color.FromArgb(170, 65, 75));
            _btnClear.Enabled = _record.HasActualFinalGrade;
            _btnClear.Click += BtnClear_Click;
            Controls.Add(_btnClear);

            var btnCancel = CreateButton(
                "Закрыть",
                new Point(377, 310),
                new Size(161, 34),
                _darkTheme ? Color.FromArgb(65, 70, 90) : Color.FromArgb(115, 125, 145));
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            try
            {
                _databaseService.RecordActualFinalGrade(
                    _record.Id,
                    (float)_nudActualGrade.Value);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось сохранить фактическую оценку:\r\n\r\n" + ex.Message,
                    "Ошибка сохранения",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void BtnClear_Click(object sender, EventArgs e)
        {
            DialogResult answer = MessageBox.Show(
                "Удалить фактическую оценку для этой записи? Сам прогноз останется в истории.",
                "Подтверждение",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer != DialogResult.Yes)
                return;

            try
            {
                _databaseService.ClearActualFinalGrade(_record.Id);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось удалить фактическую оценку:\r\n\r\n" + ex.Message,
                    "Ошибка удаления",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private Button CreateButton(string text, Point location, Size size, Color color)
        {
            var button = new Button
            {
                Text = text,
                Location = location,
                Size = size,
                BackColor = color,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color);
            return button;
        }

        private string BuildStatusText()
        {
            if (!_record.HasActualFinalGrade)
                return "Пока не внесена";

            string recordedAt = string.IsNullOrWhiteSpace(_record.ActualFinalGradeRecordedAt)
                ? string.Empty
                : "\r\nДата: " + _record.ActualFinalGradeRecordedAt;

            return "Сейчас: " + _record.ActualFinalGrade.ToString("F1") + " / 10" + recordedAt;
        }

        private static decimal ClampDecimal(decimal value, decimal minimum, decimal maximum)
        {
            if (value < minimum) return minimum;
            if (value > maximum) return maximum;
            return value;
        }

        private static string GetAlgorithmName(PredictionAlgorithm algorithm)
        {
            switch (algorithm)
            {
                case PredictionAlgorithm.ExpertFormula:
                    return "Экспертная формула";
                case PredictionAlgorithm.SDCA:
                    return "Линейная регрессия SDCA";
                case PredictionAlgorithm.FastForest:
                    return "Случайный лес FastForest";
                default:
                    return algorithm.ToString();
            }
        }
    }
}
