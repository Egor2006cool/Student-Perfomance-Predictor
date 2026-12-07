using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor
{
    /// <summary>
    /// Рабочее окно учебного журнала: веса категорий, назначения,
    /// попытки сдачи и текущая взвешенная успеваемость.
    /// </summary>
    internal sealed class JournalAssessmentForm : Form
    {
        private readonly TeacherWorkspaceDataService _data;
        private readonly WorkspaceJournalRow _journal;
        private readonly Color _background = Color.FromArgb(8, 14, 32);
        private readonly Color _surface = Color.FromArgb(15, 28, 58);
        private readonly Color _surfaceAlt = Color.FromArgb(20, 38, 73);
        private readonly Color _accent = Color.FromArgb(45, 111, 245);
        private readonly Color _text = Color.FromArgb(237, 243, 255);
        private readonly Color _muted = Color.FromArgb(178, 191, 212);
        private readonly DataGridView _studentsGrid;
        private readonly DataGridView _assignmentsGrid;
        private readonly Label _selectedStudentLabel;
        private Button _assignLibraryButton;
        private Button _newTaskButton;
        private bool _refreshing;

        public JournalAssessmentForm(TeacherWorkspaceDataService data, WorkspaceJournalRow journal)
        {
            _data = data ?? throw new ArgumentNullException("data");
            _journal = journal ?? throw new ArgumentNullException("journal");

            Text = "Учебный журнал — " + journal.DisciplineName + " — " + journal.GroupCode;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1380, 900);
            MinimumSize = new Size(1120, 720);
            BackColor = _background;
            ForeColor = _text;
            Font = new Font("Segoe UI", 9.5f);

            _studentsGrid = CreateGrid();
            _assignmentsGrid = CreateGrid();
            _selectedStudentLabel = new Label
            {
                Text = "Выберите студента, чтобы посмотреть его задания.",
                Dock = DockStyle.Right,
                Width = 440,
                ForeColor = _muted,
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true
            };

            BuildLayout();
            RefreshAll();
        }

        private void BuildLayout()
        {
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 82,
                BackColor = _background,
                Padding = new Padding(24, 12, 24, 8)
            };
            var title = new Label
            {
                Text = _journal.DisciplineName + " · " + _journal.GroupCode,
                Font = new Font("Segoe UI", 19f, FontStyle.Bold),
                ForeColor = _text,
                AutoSize = true,
                Location = new Point(20, 8)
            };
            var subtitle = new Label
            {
                Text = _journal.PeriodName + "   |   " + (_journal.IsIndependentSettings ? "Независимые настройки оценивания" : "Общие настройки оценивания"),
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = _muted,
                AutoSize = true,
                Location = new Point(23, 48)
            };
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = _background,
                Padding = new Padding(18, 7, 18, 5),
                WrapContents = false,
                AutoScroll = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty
            };
            AddToolbarButton(toolbar, "Веса категорий", () => EditCategoryWeights());
            _assignLibraryButton = AddToolbarButton(toolbar, "Назначить из библиотеки", () => ShowAssignmentDialog(true));
            _newTaskButton = AddToolbarButton(toolbar, "Новое задание", () => ShowAssignmentDialog(false));
            AddToolbarButton(toolbar, "Добавить попытку", () => AddAttempt());
            AddToolbarButton(toolbar, "История попыток", () => ShowAttemptHistory());
            AddToolbarButton(toolbar, "Обновить", () => RefreshAll());

            var split = new SplitContainer
            {
                // Initial dimensions are required before SplitterDistance and PanelMinSize
                // are applied. Docking will resize it when the root layout is arranged.
                Size = new Size(1260, 700),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 270,
                Panel1MinSize = 190,
                Panel2MinSize = 250,
                BackColor = _background,
                BorderStyle = BorderStyle.None,
                Margin = Padding.Empty
            };

            var studentsCard = CreateCard();
            var studentsTitle = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = _surface
            };
            var studentsCaption = new Label
            {
                Text = "Текущая успеваемость по студентам",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = _text,
                Dock = DockStyle.Left,
                Width = 360,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0)
            };
            studentsTitle.Controls.Add(_selectedStudentLabel);
            studentsTitle.Controls.Add(studentsCaption);
            studentsCard.Controls.Add(_studentsGrid);
            _studentsGrid.Dock = DockStyle.Fill;
            studentsCard.Controls.Add(studentsTitle);
            studentsTitle.BringToFront();
            split.Panel1.Controls.Add(studentsCard);

            var assignmentsCard = CreateCard();
            var assignmentsTitle = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = _surface
            };
            assignmentsTitle.Controls.Add(new Label
            {
                Text = "Назначенные задания и учитываемые попытки",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = _text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0)
            });
            assignmentsCard.Controls.Add(_assignmentsGrid);
            _assignmentsGrid.Dock = DockStyle.Fill;
            assignmentsCard.Controls.Add(assignmentsTitle);
            assignmentsTitle.BringToFront();
            split.Panel2.Controls.Add(assignmentsCard);

            // Use explicit layout rows instead of overlapping Dock=Top/Dock=Fill
            // controls. This guarantees the header and action bar remain visible.
            var rootLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = _background,
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82f));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54f));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            header.Dock = DockStyle.Fill;
            toolbar.Dock = DockStyle.Fill;
            split.Dock = DockStyle.Fill;
            rootLayout.Controls.Add(header, 0, 0);
            rootLayout.Controls.Add(toolbar, 0, 1);
            rootLayout.Controls.Add(split, 0, 2);
            Controls.Add(rootLayout);

            _studentsGrid.SelectionChanged += (s, e) =>
            {
                if (!_refreshing) RefreshAssignmentsForSelectedStudent();
            };
        }

        private Panel CreateCard()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _surface,
                Padding = new Padding(10),
                Margin = new Padding(6)
            };
            panel.Paint += (s, e) =>
            {
                Rectangle bounds = panel.ClientRectangle;
                bounds.Width = Math.Max(0, bounds.Width - 1);
                bounds.Height = Math.Max(0, bounds.Height - 1);
                using (var pen = new Pen(Color.FromArgb(42, 63, 98)))
                    e.Graphics.DrawRectangle(pen, bounds);
            };
            return panel;
        }

        private DataGridView CreateGrid()
        {
            return new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = _surface,
                BorderStyle = BorderStyle.None,
                GridColor = Color.FromArgb(39, 55, 82),
                ForeColor = _text,
                Font = new Font("Segoe UI", 9f),
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AutoGenerateColumns = true,
                EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeight = 40,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ScrollBars = ScrollBars.Both,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(27, 45, 76),
                    ForeColor = Color.FromArgb(237, 243, 255),
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    SelectionBackColor = Color.FromArgb(27, 45, 76),
                    SelectionForeColor = Color.White,
                    Padding = new Padding(10, 4, 8, 4)
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(11, 20, 38),
                    ForeColor = Color.FromArgb(237, 243, 255),
                    SelectionBackColor = Color.FromArgb(38, 91, 166),
                    SelectionForeColor = Color.White,
                    Padding = new Padding(10, 5, 8, 5)
                },
                AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(14, 25, 46),
                    ForeColor = Color.FromArgb(237, 243, 255),
                    SelectionBackColor = Color.FromArgb(38, 91, 166),
                    SelectionForeColor = Color.White,
                    Padding = new Padding(10, 5, 8, 5)
                },
                RowTemplate = { Height = 36 }
            };
        }

        private Button AddToolbarButton(FlowLayoutPanel toolbar, string caption, Action action)
        {
            var button = new Button
            {
                Text = caption,
                AutoSize = false,
                Size = new Size(Math.Max(128, TextRenderer.MeasureText(caption, Font).Width + 28), 36),
                Margin = new Padding(0, 0, 9, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = _accent,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(68, 127, 250);
            button.Click += (s, e) => action();
            toolbar.Controls.Add(button);
            return button;
        }

        private void RefreshAll()
        {
            string previousStudentId = SelectedStudentId();
            try
            {
                _refreshing = true;
                List<WorkspaceJournalStudentRow> journalStudents = _data.GetJournalStudents(_journal.Id);
                List<WorkspaceLookup> journalCategories = _data.GetJournalCategories(_journal.Id);
                List<WorkspaceTaskTemplateRow> journalTemplates = _data.GetJournalTemplates(_journal.Id);
                if (_newTaskButton != null)
                    _newTaskButton.Enabled = journalStudents.Count > 0 && journalCategories.Count > 0;
                if (_assignLibraryButton != null)
                    _assignLibraryButton.Enabled = journalStudents.Count > 0 && journalCategories.Count > 0 && journalTemplates.Count > 0;
                _studentsGrid.DataSource = _data.GetJournalStudentSummaries(_journal.Id);
                ConfigureGridColumns(_studentsGrid, new Dictionary<string, string>
                {
                    { "FullName", "Студент" },
                    { "CurrentAverageText", "Текущая средняя" },
                    { "GradedTasks", "Работ в расчёте" },
                    { "AssignedTasks", "Назначено" },
                    { "CoverageText", "Покрытие весов" }
                }, new[] { "StudentId" });

                DataGridViewRow rowToSelect = null;
                if (!String.IsNullOrEmpty(previousStudentId))
                {
                    foreach (DataGridViewRow row in _studentsGrid.Rows)
                    {
                        var student = row.DataBoundItem as WorkspaceStudentAssessmentSummary;
                        if (student != null && student.StudentId == previousStudentId)
                        {
                            rowToSelect = row;
                            break;
                        }
                    }
                }
                if (rowToSelect == null && _studentsGrid.Rows.Count > 0)
                    rowToSelect = _studentsGrid.Rows[0];

                if (rowToSelect != null)
                {
                    DataGridViewCell firstVisibleCell = rowToSelect.Cells.Cast<DataGridViewCell>().FirstOrDefault(cell => cell.Visible);
                    if (firstVisibleCell != null) _studentsGrid.CurrentCell = firstVisibleCell;
                }
                else
                {
                    _studentsGrid.ClearSelection();
                    _studentsGrid.CurrentCell = null;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось рассчитать текущую успеваемость:\n" + ex.Message,
                    "Учебный журнал", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _refreshing = false;
            }
            RefreshAssignmentsForSelectedStudent();
        }

        private void ConfigureGridColumns(DataGridView grid, Dictionary<string, string> headers, string[] hidden)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                string key = String.IsNullOrEmpty(column.DataPropertyName) ? column.Name : column.DataPropertyName;
                string header;
                if (headers.TryGetValue(key, out header)) column.HeaderText = header;
                column.DefaultCellStyle.Padding = new Padding(10, 5, 8, 5);
                if (hidden.Contains(key)) column.Visible = false;
            }
        }

        private string SelectedStudentId()
        {
            if (_studentsGrid.CurrentRow == null) return null;
            var item = _studentsGrid.CurrentRow.DataBoundItem as WorkspaceStudentAssessmentSummary;
            return item == null ? null : item.StudentId;
        }

        private void RefreshAssignmentsForSelectedStudent()
        {
            string studentId = SelectedStudentId();
            _assignmentsGrid.DataSource = _data.GetJournalAssignments(_journal.Id, studentId);
            ConfigureGridColumns(_assignmentsGrid, new Dictionary<string, string>
            {
                { "StudentName", "Студент" },
                { "CategoryName", "Категория" },
                { "TaskTitle", "Задание" },
                { "Importance", "Важность" },
                { "DueDate", "Срок" },
                { "SelectedGradeText", "Учитываемая оценка" },
                { "AttemptCount", "Попыток" },
                { "SelectedAttemptNumber", "Попытка в расчёте" }
            }, new[] { "Id", "StudentId", "CategoryId", "SelectedGrade" });

            if (studentId == null)
                _selectedStudentLabel.Text = "Показаны задания всех студентов";
            else
            {
                var student = _studentsGrid.CurrentRow.DataBoundItem as WorkspaceStudentAssessmentSummary;
                _selectedStudentLabel.Text = student == null
                    ? "Выберите студента"
                    : "Выбран: " + student.FullName + " · средняя: " + student.CurrentAverageText + " · покрытие: " + student.CoverageText;
            }
        }

        private WorkspaceAssignmentRow SelectedAssignment()
        {
            return _assignmentsGrid.CurrentRow == null
                ? null
                : _assignmentsGrid.CurrentRow.DataBoundItem as WorkspaceAssignmentRow;
        }

        private void EditCategoryWeights()
        {
            var categories = _data.GetJournalCategoryWeights(_journal.Id);
            if (categories.Count == 0)
            {
                MessageBox.Show(this, "Сначала создайте хотя бы одну категорию в библиотеке этой дисциплины.",
                    "Веса категорий", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "Веса категорий — " + _journal.DisciplineName;
                dialog.Size = new Size(620, 650);
                dialog.MinimumSize = new Size(540, 500);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.Sizable;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                var note = MakeLabel(
                    _journal.IsIndependentSettings
                        ? "Эти веса действуют только для текущего журнала."
                        : "Это общие веса для всех журналов этой дисциплины и учебного периода.",
                    18, 15, 560, 42);
                note.Font = new Font("Segoe UI", 9.5f);
                var sumLabel = MakeLabel("", 18, 60, 560, 28);
                sumLabel.Font = new Font("Segoe UI", 10f, FontStyle.Bold);

                var rowsPanel = new FlowLayoutPanel
                {
                    Location = new Point(18, 96),
                    Size = new Size(560, 455),
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    AutoScroll = true,
                    BackColor = _surface
                };
                var editors = new Dictionary<int, NumericUpDown>();

                foreach (var category in categories)
                {
                    var row = new Panel
                    {
                        Size = new Size(530, 44),
                        BackColor = _surfaceAlt,
                        Margin = new Padding(0, 0, 0, 7)
                    };
                    var label = MakeLabel(category.CategoryName, 12, 0, 380, 44);
                    label.TextAlign = ContentAlignment.MiddleLeft;
                    var value = new NumericUpDown
                    {
                        Minimum = 0,
                        Maximum = 100,
                        Value = category.WeightPercent,
                        Location = new Point(420, 7),
                        Size = new Size(90, 30),
                        BackColor = _surface,
                        ForeColor = _text,
                        BorderStyle = BorderStyle.FixedSingle,
                        TextAlign = HorizontalAlignment.Center
                    };
                    editors[category.CategoryId] = value;
                    value.ValueChanged += (s, e) => UpdateSum();
                    row.Controls.Add(label);
                    row.Controls.Add(value);
                    rowsPanel.Controls.Add(row);
                }

                void UpdateSum()
                {
                    int total = editors.Values.Sum(x => Decimal.ToInt32(x.Value));
                    sumLabel.Text = "Сумма весов: " + total + "%  (необходимо ровно 100%)";
                    sumLabel.ForeColor = total == 100 ? Color.FromArgb(55, 205, 145) : Color.FromArgb(255, 190, 90);
                }

                var save = MakeButton("Сохранить веса", _accent);
                save.Size = new Size(150, 36);
                save.Location = new Point(300, 565);
                save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                var cancel = MakeButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Size = new Size(110, 36);
                cancel.Location = new Point(465, 565);
                cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                save.Click += (s, e) =>
                {
                    var values = categories.Select(category => new WorkspaceCategoryWeightRow
                    {
                        CategoryId = category.CategoryId,
                        CategoryName = category.CategoryName,
                        WeightPercent = Decimal.ToInt32(editors[category.CategoryId].Value)
                    }).ToList();
                    try
                    {
                        _data.SaveJournalCategoryWeights(_journal.Id, values);
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, ex.Message, "Проверка весов", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                };
                cancel.Click += (s, e) => dialog.Close();
                dialog.Controls.AddRange(new Control[] { note, sumLabel, rowsPanel, save, cancel });
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                UpdateSum();
                if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAll();
            }
        }

        private void ShowAssignmentDialog(bool fromLibrary)
        {
            List<WorkspaceJournalStudentRow> students = _data.GetJournalStudents(_journal.Id);
            List<WorkspaceLookup> categories = _data.GetJournalCategories(_journal.Id);
            if (students.Count == 0)
            {
                MessageBox.Show(this, "В выбранной группе нет студентов за этот учебный период.",
                    "Назначение задания", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (categories.Count == 0)
            {
                MessageBox.Show(this, "Сначала создайте категории в библиотеке выбранной дисциплины.",
                    "Назначение задания", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<WorkspaceTaskTemplateRow> templates = fromLibrary
                ? _data.GetJournalTemplates(_journal.Id)
                : new List<WorkspaceTaskTemplateRow>();
            if (fromLibrary && templates.Count == 0)
            {
                MessageBox.Show(this, "В библиотеке этой дисциплины пока нет шаблонов заданий. Создайте задание вручную или добавьте шаблон в библиотеке.",
                    "Назначение из библиотеки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = fromLibrary ? "Назначить задание из библиотеки" : "Создать и назначить новое задание";
                dialog.Size = new Size(850, 790);
                dialog.MinimumSize = new Size(760, 700);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.Sizable;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                int y = 18;
                ComboBox templateBox = null;
                if (fromLibrary)
                {
                    dialog.Controls.Add(MakeLabel("Шаблон из библиотеки", 20, y, 780, 22));
                    templateBox = MakeCombo(templates, 20, y + 24, 780, "Title");
                    dialog.Controls.Add(templateBox);
                    y += 78;
                }

                dialog.Controls.Add(MakeLabel("Название задания", 20, y, 380, 22));
                var titleBox = new TextBox
                {
                    Location = new Point(20, y + 24),
                    Size = new Size(380, 30),
                    BackColor = _background,
                    ForeColor = _text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = Font
                };
                dialog.Controls.Add(titleBox);

                dialog.Controls.Add(MakeLabel("Категория", 425, y, 370, 22));
                var categoryBox = MakeCombo(categories, 425, y + 24, 370);
                dialog.Controls.Add(categoryBox);
                y += 70;

                dialog.Controls.Add(MakeLabel("Описание", 20, y, 780, 22));
                var descriptionBox = new TextBox
                {
                    Location = new Point(20, y + 24),
                    Size = new Size(780, 72),
                    Multiline = true,
                    ScrollBars = ScrollBars.Vertical,
                    BackColor = _background,
                    ForeColor = _text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = Font
                };
                dialog.Controls.Add(descriptionBox);
                y += 112;

                dialog.Controls.Add(MakeLabel("Относительная важность (1–100)", 20, y, 330, 22));
                var importance = new NumericUpDown
                {
                    Minimum = 1,
                    Maximum = 100,
                    Value = 50,
                    Location = new Point(20, y + 24),
                    Size = new Size(120, 30),
                    BackColor = _background,
                    ForeColor = _text
                };
                dialog.Controls.Add(importance);

                dialog.Controls.Add(MakeLabel("Срок сдачи (необязательно)", 180, y, 300, 22));
                var dueDate = new DateTimePicker
                {
                    Location = new Point(180, y + 24),
                    Size = new Size(180, 30),
                    Format = DateTimePickerFormat.Short,
                    ShowCheckBox = true,
                    Checked = false
                };
                dialog.Controls.Add(dueDate);
                y += 70;

                dialog.Controls.Add(MakeLabel("Кому назначить? Отметьте одного или нескольких студентов.", 20, y, 650, 22));
                var all = MakeButton("Выбрать всех", Color.FromArgb(48, 73, 112));
                all.Location = new Point(665, y - 3);
                all.Size = new Size(135, 30);
                dialog.Controls.Add(all);
                var none = MakeButton("Снять выбор", Color.FromArgb(48, 73, 112));
                none.Location = new Point(665, y + 31);
                none.Size = new Size(135, 30);
                dialog.Controls.Add(none);

                var studentList = new CheckedListBox
                {
                    Location = new Point(20, y + 28),
                    Size = new Size(625, 220),
                    CheckOnClick = true,
                    BackColor = _background,
                    ForeColor = _text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = Font,
                    IntegralHeight = false,
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
                };
                foreach (var student in students) studentList.Items.Add(student, false);
                all.Click += (s, e) =>
                {
                    for (int i = 0; i < studentList.Items.Count; i++) studentList.SetItemChecked(i, true);
                };
                none.Click += (s, e) =>
                {
                    for (int i = 0; i < studentList.Items.Count; i++) studentList.SetItemChecked(i, false);
                };
                dialog.Controls.Add(studentList);

                CheckBox saveToLibrary = null;
                if (!fromLibrary)
                {
                    saveToLibrary = new CheckBox
                    {
                        Text = "Сохранить это задание в библиотеку дисциплины",
                        Location = new Point(20, 690),
                        AutoSize = true,
                        ForeColor = _text,
                        BackColor = Color.Transparent,
                        Anchor = AnchorStyles.Bottom | AnchorStyles.Left
                    };
                    dialog.Controls.Add(saveToLibrary);
                }

                var save = MakeButton("Назначить", _accent);
                save.Size = new Size(130, 36);
                save.Location = new Point(520, 690);
                save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                var cancel = MakeButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Size = new Size(110, 36);
                cancel.Location = new Point(665, 690);
                cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                dialog.Controls.AddRange(new Control[] { save, cancel });

                Action applyTemplate = () =>
                {
                    if (!fromLibrary || templateBox.SelectedItem == null) return;
                    var template = (WorkspaceTaskTemplateRow)templateBox.SelectedItem;
                    titleBox.Text = template.Title;
                    descriptionBox.Text = template.Description;
                    importance.Value = Math.Max(1, Math.Min(100, template.DefaultImportance));
                    int index = categories.FindIndex(x => x.Id == template.CategoryId);
                    if (index >= 0) categoryBox.SelectedIndex = index;
                };

                if (fromLibrary)
                {
                    templateBox.SelectedIndexChanged += (s, e) => applyTemplate();
                    templateBox.SelectedIndex = 0;
                    applyTemplate();
                }

                save.Click += (s, e) =>
                {
                    var selectedStudents = studentList.CheckedItems.Cast<WorkspaceJournalStudentRow>()
                        .Select(x => x.StudentId).Distinct().ToList();
                    if (selectedStudents.Count == 0)
                    {
                        MessageBox.Show(dialog, "Отметьте хотя бы одного студента.", "Назначение задания", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (categoryBox.SelectedItem == null || String.IsNullOrWhiteSpace(titleBox.Text))
                    {
                        MessageBox.Show(dialog, "Укажите название задания и выберите категорию.", "Назначение задания", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    var category = (WorkspaceLookup)categoryBox.SelectedItem;
                    var template = fromLibrary ? (WorkspaceTaskTemplateRow)templateBox.SelectedItem : null;
                    try
                    {
                        _data.AssignTaskToStudents(
                            _journal.Id,
                            category.Id,
                            template == null ? (int?)null : template.Id,
                            titleBox.Text.Trim(),
                            descriptionBox.Text,
                            Decimal.ToInt32(importance.Value),
                            dueDate.Checked ? (DateTime?)dueDate.Value.Date : null,
                            selectedStudents,
                            saveToLibrary != null && saveToLibrary.Checked);
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, "Не удалось назначить задание:\n" + ex.Message,
                            "Назначение задания", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                cancel.Click += (s, e) => dialog.Close();
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;

                if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAll();
            }
        }

        private void AddAttempt()
        {
            WorkspaceAssignmentRow assignment = SelectedAssignment();
            if (assignment == null)
            {
                MessageBox.Show(this, "Сначала выберите назначенное задание.", "Новая попытка", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "Добавить попытку — " + assignment.TaskTitle;
                dialog.Size = new Size(560, 390);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                var dateLabel = MakeLabel("Дата сдачи", 22, 18, 480, 22);
                var date = new DateTimePicker { Location = new Point(22, 43), Width = 180, Format = DateTimePickerFormat.Short, Value = DateTime.Today };
                var gradeCheck = new CheckBox
                {
                    Text = "Оценка уже выставлена",
                    Location = new Point(22, 92),
                    AutoSize = true,
                    ForeColor = _text,
                    BackColor = Color.Transparent
                };
                var grade = new NumericUpDown
                {
                    Minimum = 0,
                    Maximum = 10,
                    Value = 5,
                    Location = new Point(22, 126),
                    Size = new Size(90, 30),
                    Enabled = false,
                    BackColor = _background,
                    ForeColor = _text
                };
                gradeCheck.CheckedChanged += (s, e) => grade.Enabled = gradeCheck.Checked;
                var feedbackLabel = MakeLabel("Комментарий преподавателя (необязательно)", 22, 175, 480, 22);
                var feedback = new TextBox
                {
                    Location = new Point(22, 200),
                    Size = new Size(490, 85),
                    Multiline = true,
                    ScrollBars = ScrollBars.Vertical,
                    BackColor = _background,
                    ForeColor = _text,
                    BorderStyle = BorderStyle.FixedSingle
                };
                var save = MakeButton("Сохранить попытку", _accent);
                save.Location = new Point(280, 310);
                save.Size = new Size(145, 36);
                var cancel = MakeButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(435, 310);
                cancel.Size = new Size(90, 36);
                save.Click += (s, e) =>
                {
                    try
                    {
                        _data.AddTaskAttempt(assignment.Id, date.Value.Date, gradeCheck.Checked ? (int?)Decimal.ToInt32(grade.Value) : null, feedback.Text);
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, ex.Message, "Новая попытка", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                cancel.Click += (s, e) => dialog.Close();
                dialog.Controls.AddRange(new Control[] { dateLabel, date, gradeCheck, grade, feedbackLabel, feedback, save, cancel });
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAll();
            }
        }

        private void ShowAttemptHistory()
        {
            WorkspaceAssignmentRow assignment = SelectedAssignment();
            if (assignment == null)
            {
                MessageBox.Show(this, "Сначала выберите назначенное задание.", "История попыток", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var dialog = new TaskAttemptHistoryForm(_data, assignment))
                dialog.ShowDialog(this);
            RefreshAll();
        }

        private Label MakeLabel(string text, int x, int y, int width, int height)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, height),
                ForeColor = _muted,
                Font = new Font("Segoe UI", 9.5f),
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        private Button MakeButton(string text, Color color)
        {
            var button = new Button
            {
                Text = text,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = color,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, 0.12f);
            return button;
        }

        private ComboBox MakeCombo<T>(List<T> items, int x, int y, int width, string displayMember = null)
        {
            var combo = new DarkComboBox
            {
                Location = new Point(x, y),
                Width = width,
                Height = 32,
                DropDownStyle = ComboBoxStyle.DropDownList,
                DrawMode = DrawMode.OwnerDrawFixed,
                FlatStyle = FlatStyle.Flat,
                BackColor = _surfaceAlt,
                ForeColor = _text,
                ItemHeight = 25,
                Font = new Font("Segoe UI", 9.5f),
                DataSource = items
            };
            if (!String.IsNullOrEmpty(displayMember)) combo.DisplayMember = displayMember;
            combo.DrawItem += DrawComboItem;
            if (items.Count > 0) combo.SelectedIndex = 0;
            return combo;
        }

        private void DrawComboItem(object sender, DrawItemEventArgs e)
        {
            var combo = sender as ComboBox;
            if (combo == null || e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != DrawItemState.None;
            Color back = selected ? Color.FromArgb(39, 68, 112) : _surfaceAlt;
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font,
                new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height),
                _text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class TaskAttemptHistoryForm : Form
    {
        private readonly TeacherWorkspaceDataService _data;
        private readonly WorkspaceAssignmentRow _assignment;
        private readonly DataGridView _grid;
        private readonly Color _surface = Color.FromArgb(15, 28, 58);
        private readonly Color _background = Color.FromArgb(8, 14, 32);
        private readonly Color _accent = Color.FromArgb(45, 111, 245);
        private readonly Color _text = Color.FromArgb(237, 243, 255);

        public TaskAttemptHistoryForm(TeacherWorkspaceDataService data, WorkspaceAssignmentRow assignment)
        {
            _data = data;
            _assignment = assignment;
            Text = "История попыток — " + assignment.TaskTitle;
            Size = new Size(850, 560);
            MinimumSize = new Size(720, 440);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = _surface;
            ForeColor = _text;

            var title = new Label
            {
                Text = assignment.StudentName + " · " + assignment.TaskTitle,
                Location = new Point(20, 16),
                Size = new Size(790, 32),
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = _text
            };
            _grid = CreateGrid();
            _grid.Location = new Point(20, 58);
            _grid.Size = new Size(790, 390);
            _grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            var grade = CreateButton("Выставить / изменить оценку", _accent);
            grade.Location = new Point(385, 470);
            grade.Size = new Size(205, 36);
            grade.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            grade.Click += (s, e) => GradeSelectedAttempt();

            var select = CreateButton("Сделать учитываемой", Color.FromArgb(38, 145, 112));
            select.Location = new Point(600, 470);
            select.Size = new Size(145, 36);
            select.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            select.Click += (s, e) => SelectAttempt();

            var close = CreateButton("Закрыть", Color.FromArgb(60, 75, 100));
            close.Location = new Point(755, 470);
            close.Size = new Size(60, 36);
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            close.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { title, _grid, grade, select, close });
            RefreshAttempts();
        }

        private DataGridView CreateGrid()
        {
            return new DataGridView
            {
                BackgroundColor = _surface,
                BorderStyle = BorderStyle.None,
                GridColor = Color.FromArgb(39, 55, 82),
                ForeColor = _text,
                Font = new Font("Segoe UI", 9f),
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AutoGenerateColumns = true,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeight = 38,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(27, 45, 76),
                    ForeColor = _text,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    SelectionBackColor = Color.FromArgb(27, 45, 76),
                    SelectionForeColor = _text,
                    Padding = new Padding(8, 4, 8, 4)
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(11, 20, 38),
                    ForeColor = _text,
                    SelectionBackColor = Color.FromArgb(38, 91, 166),
                    SelectionForeColor = Color.White,
                    Padding = new Padding(8, 4, 8, 4)
                },
                RowTemplate = { Height = 36 }
            };
        }

        private void RefreshAttempts()
        {
            _grid.DataSource = _data.GetTaskAttempts(_assignment.Id);
            foreach (DataGridViewColumn column in _grid.Columns)
            {
                string name = column.DataPropertyName;
                if (name == "AttemptNumber") column.HeaderText = "Попытка";
                else if (name == "SubmittedAt") column.HeaderText = "Дата сдачи";
                else if (name == "GradeText") column.HeaderText = "Оценка";
                else if (name == "Feedback") column.HeaderText = "Комментарий";
                else if (name == "SelectedText") column.HeaderText = "Статус";
                else if (name == "Id" || name == "Grade" || name == "IsSelected") column.Visible = false;
            }
        }

        private WorkspaceAttemptRow SelectedAttempt()
        {
            return _grid.CurrentRow == null ? null : _grid.CurrentRow.DataBoundItem as WorkspaceAttemptRow;
        }

        private void GradeSelectedAttempt()
        {
            WorkspaceAttemptRow attempt = SelectedAttempt();
            if (attempt == null)
            {
                MessageBox.Show(this, "Выберите попытку.", "Оценивание", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "Оценка за попытку №" + attempt.AttemptNumber;
                dialog.Size = new Size(500, 300);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                var gradeLabel = new Label { Text = "Оценка (целое число от 0 до 10)", Location = new Point(20, 18), Size = new Size(440, 24), ForeColor = _text };
                var value = new NumericUpDown
                {
                    Location = new Point(20, 48),
                    Size = new Size(100, 30),
                    Minimum = 0,
                    Maximum = 10,
                    Value = attempt.Grade.HasValue ? attempt.Grade.Value : 5,
                    BackColor = _background,
                    ForeColor = _text
                };
                var commentLabel = new Label { Text = "Комментарий", Location = new Point(20, 96), Size = new Size(440, 24), ForeColor = _text };
                var comment = new TextBox
                {
                    Location = new Point(20, 124),
                    Size = new Size(440, 70),
                    Multiline = true,
                    BackColor = _background,
                    ForeColor = _text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Text = attempt.Feedback
                };
                var save = CreateButton("Сохранить", _accent);
                save.Location = new Point(260, 215);
                save.Size = new Size(95, 34);
                var cancel = CreateButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(365, 215);
                cancel.Size = new Size(95, 34);
                save.Click += (s, e) =>
                {
                    try
                    {
                        _data.UpdateTaskAttemptGrade(attempt.Id, Decimal.ToInt32(value.Value), comment.Text);
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, ex.Message, "Оценивание", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                cancel.Click += (s, e) => dialog.Close();
                dialog.Controls.AddRange(new Control[] { gradeLabel, value, commentLabel, comment, save, cancel });
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAttempts();
            }
        }

        private void SelectAttempt()
        {
            WorkspaceAttemptRow attempt = SelectedAttempt();
            if (attempt == null)
            {
                MessageBox.Show(this, "Выберите попытку.", "Выбор учитываемой оценки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                _data.SelectTaskAttempt(_assignment.Id, attempt.Id);
                RefreshAttempts();
                MessageBox.Show(this, "Попытка №" + attempt.AttemptNumber + " теперь участвует в расчёте текущей средней оценки.",
                    "Учитываемая попытка", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Учитываемая попытка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private Button CreateButton(string caption, Color color)
        {
            var button = new Button
            {
                Text = caption,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = color,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }
    }
}