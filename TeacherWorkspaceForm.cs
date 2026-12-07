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
    /// Первая рабочая версия кабинета преподавателя.
    /// Управляет учебными периодами, группами, студентами, дисциплинами,
    /// библиотекой категорий и шаблонов, а также учебными журналами.
    /// Старые формы прогнозирования остаются независимыми.
    /// </summary>
    public sealed class TeacherWorkspaceForm : Form
    {
        private readonly TeacherWorkspaceDataService _data;
        private readonly Panel _tabHost;
        private readonly FlowLayoutPanel _tabHeader;
        private readonly Panel _tabContent;
        private readonly List<Panel> _workspacePages = new List<Panel>();
        private readonly List<Button> _workspaceTabButtons = new List<Button>();
        private readonly Dictionary<DataGridView, Label> _emptyStateLabels = new Dictionary<DataGridView, Label>();
        private int _selectedWorkspaceTab = -1;
        private readonly Label _summaryGroups;
        private readonly Label _summaryStudents;
        private readonly Label _summaryDisciplines;
        private readonly Label _summaryJournals;
        private readonly DataGridView _groupsGrid;
        private readonly DataGridView _membersGrid;
        private readonly DataGridView _yearsGrid;
        private readonly DataGridView _periodsGrid;
        private readonly DataGridView _disciplinesGrid;
        private readonly DataGridView _categoriesGrid;
        private readonly DataGridView _templatesGrid;
        private readonly DataGridView _journalsGrid;
        private readonly DarkComboBox _disciplineSelector;
        private readonly Color _background = Color.FromArgb(8, 14, 32);
        private readonly Color _surface = Color.FromArgb(15, 28, 58);
        private readonly Color _surfaceAlt = Color.FromArgb(20, 38, 73);
        private readonly Color _accent = Color.FromArgb(45, 111, 245);
        private readonly Color _text = Color.FromArgb(237, 243, 255);
        private readonly Color _muted = Color.FromArgb(151, 168, 198);
        private readonly Color _emptyStateText = Color.FromArgb(178, 191, 212);

        public TeacherWorkspaceForm()
        {
            _data = new TeacherWorkspaceDataService();
            Text = "Student Performance Predictor — кабинет преподавателя";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1380, 900);
            MinimumSize = new Size(1080, 720);
            BackColor = _background;
            ForeColor = _text;
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.Sizable;

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 94,
                BackColor = _background,
                Padding = new Padding(28, 18, 24, 12)
            };
            var title = new Label
            {
                Text = "Кабинет преподавателя",
                Font = new Font("Segoe UI", 21f, FontStyle.Bold),
                ForeColor = _text,
                AutoSize = true,
                Location = new Point(24, 13)
            };
            var subtitle = new Label
            {
                Text = "Учебные группы, дисциплины, библиотека заданий и журналы в одном месте",
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = _muted,
                AutoSize = true,
                Location = new Point(27, 55)
            };
            var refresh = CreateButton("Обновить данные", Color.FromArgb(37, 61, 105));
            refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refresh.Size = new Size(160, 38);
            refresh.Location = new Point(Width - 205, 29);
            refresh.Click += (s, e) => RefreshAll();
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            header.Controls.Add(refresh);
            header.Resize += (s, e) => refresh.Location = new Point(header.ClientSize.Width - refresh.Width - 24, 29);
            Controls.Add(header);

            _tabHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _background
            };
            _tabContent = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _background
            };
            _tabHeader = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = _background,
                Padding = new Padding(18, 5, 18, 5),
                Margin = Padding.Empty,
                WrapContents = false,
                AutoScroll = false,
                FlowDirection = FlowDirection.LeftToRight
            };
            _tabHeader.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(34, 52, 82)))
                    e.Graphics.DrawLine(pen, 0, _tabHeader.Height - 1, _tabHeader.Width, _tabHeader.Height - 1);
            };
            _tabHost.Controls.Add(_tabContent);
            _tabHost.Controls.Add(_tabHeader);
            Controls.Add(_tabHost);
            _tabHost.BringToFront();

            _summaryGroups = new Label();
            _summaryStudents = new Label();
            _summaryDisciplines = new Label();
            _summaryJournals = new Label();

            _groupsGrid = CreateGrid();
            _membersGrid = CreateGrid();
            _yearsGrid = CreateGrid();
            _periodsGrid = CreateGrid();
            _disciplinesGrid = CreateGrid();
            _categoriesGrid = CreateGrid();
            _templatesGrid = CreateGrid();
            _journalsGrid = CreateGrid();
            _disciplineSelector = new DarkComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                DrawMode = DrawMode.OwnerDrawFixed,
                FlatStyle = FlatStyle.Flat,
                BackColor = _surfaceAlt,
                ForeColor = _text,
                Width = 330,
                Height = 34,
                ItemHeight = 26,
                Font = new Font("Segoe UI", 9.5f)
            };
            _disciplineSelector.DrawItem += DrawLookupComboItem;

            BuildOverviewTab();
            BuildGroupsTab();
            BuildPeriodsTab();
            BuildLibraryTab();
            BuildJournalsTab();
            RefreshAll();
        }

        private void BuildOverviewTab()
        {
            var page = NewTab("Обзор");
            var intro = new Label
            {
                Text = "Рабочая область начинается с учебной структуры. Сначала создайте периоды, группы и дисциплины, затем заполните библиотеку и откройте учебные журналы.",
                ForeColor = _muted,
                Font = new Font("Segoe UI", 10f),
                AutoSize = false,
                Location = new Point(24, 22),
                Size = new Size(1043, 48)
            };
            page.Controls.Add(intro);

            var cards = new[]
            {
                CreateMetricCard("Учебные группы", _summaryGroups, 24),
                CreateMetricCard("Студенты", _summaryStudents, 290),
                CreateMetricCard("Дисциплины", _summaryDisciplines, 556),
                CreateMetricCard("Учебные журналы", _summaryJournals, 822)
            };
            foreach (var card in cards) page.Controls.Add(card);

            var workflow = CreateCard(new Point(24, 205), new Size(1043, 250));
            workflow.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            AddSubtleOutline(workflow);
            workflow.Controls.Add(new Label
            {
                Text = "Рекомендуемый порядок настройки",
                ForeColor = _text,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(22, 18)
            });
            string[] steps =
            {
                "1. Создайте учебный год и семестр или другой учебный период.",
                "2. Создайте учебные группы и добавьте в них студентов.",
                "3. Создайте дисциплины, категории и шаблоны заданий в личной библиотеке.",
                "4. Создайте учебный журнал для сочетания дисциплины, группы и периода."
            };
            for (int i = 0; i < steps.Length; i++)
            {
                workflow.Controls.Add(new Label
                {
                    Text = steps[i],
                    ForeColor = _muted,
                    Font = new Font("Segoe UI", 10f),
                    AutoSize = false,
                    Location = new Point(24, 62 + i * 38),
                    Size = new Size(990, 28)
                });
            }
            page.Controls.Add(workflow);

            var note = new Label
            {
                Text = "Это первый рабочий слой новой системы. Старые прогнозы, история, эксперименты, мониторинг и веб-интерфейс пока сохранены отдельно и не затрагиваются.",
                ForeColor = Color.FromArgb(190, 202, 222),
                Font = new Font("Segoe UI", 9f),
                AutoSize = false,
                Location = new Point(28, 480),
                Size = new Size(1039, 45)
            };
            page.Controls.Add(note);
        }

        private Panel CreateMetricCard(string caption, Label value, int x)
        {
            var card = CreateCard(new Point(x, 100), new Size(245, 82));
            card.BackColor = _surfaceAlt;
            AddSubtleOutline(card);
            card.Controls.Add(new Label
            {
                Text = caption,
                ForeColor = _muted,
                Font = new Font("Segoe UI", 9f),
                AutoSize = true,
                Location = new Point(16, 12)
            });
            value.Text = "0";
            value.ForeColor = _text;
            value.Font = new Font("Segoe UI", 21f, FontStyle.Bold);
            value.AutoSize = true;
            value.Location = new Point(16, 34);
            card.Controls.Add(value);
            return card;
        }

        private void BuildGroupsTab()
        {
            var page = NewTab("Группы и студенты");
            var toolbar = CreateToolbar(page);
            AddToolbarButton(toolbar, "Добавить группу", () => AddGroup());
            AddToolbarButton(toolbar, "Добавить студента", () => AddStudent());
            AddToolbarButton(toolbar, "Обновить", () => RefreshGroups());

            var split = new SplitContainer
            {
                // Задаём достаточный начальный размер до SplitterDistance и MinSize:
                // при создании у SplitContainer по умолчанию очень маленькая ширина.
                Size = new Size(1200, 700),
                Orientation = Orientation.Vertical,
                Panel1MinSize = 260,
                Panel2MinSize = 420,
                SplitterDistance = 390,
                BackColor = _background,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill
            };
            var left = CreateCard(new Point(0, 0), new Size(360, 500));
            left.Dock = DockStyle.Fill;
            left.Controls.Add(CreateGridHost(_groupsGrid, "Список групп пуст. Нажмите «Добавить группу», чтобы создать первую группу."));
            AddCardTitle(left, "Учебные группы");
            AddSubtleOutline(left);
            _groupsGrid.SelectionChanged += (s, e) => RefreshMembers();
            split.Panel1.Controls.Add(left);

            var right = CreateCard(new Point(0, 0), new Size(600, 500));
            right.Dock = DockStyle.Fill;
            right.Controls.Add(CreateGridHost(_membersGrid, "Выберите группу слева,\nчтобы увидеть список студентов."));
            AddCardTitle(right, "Студенты выбранной группы");
            AddSubtleOutline(right);
            split.Panel2.Controls.Add(right);

            page.Controls.Add(split);
            toolbar.BringToFront();
        }

        private void BuildPeriodsTab()
        {
            ConfigurePeriodGridColumns();
            var page = NewTab("Учебные периоды");
            var toolbar = CreateToolbar(page);
            AddToolbarButton(toolbar, "Создать учебный год", () => AddAcademicYear());
            AddToolbarButton(toolbar, "Добавить период", () => AddStudyPeriod());
            AddToolbarButton(toolbar, "Обновить", () => RefreshPeriods());
            _yearsGrid.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0)
                    RefreshStudyPeriods(SelectedGridId(_yearsGrid));
            };

            var split = new SplitContainer
            {
                // Сначала задаём рабочую высоту, затем минимумы и положение разделителя.
                Size = new Size(1200, 700),
                Orientation = Orientation.Horizontal,
                Panel1MinSize = 145,
                Panel2MinSize = 180,
                SplitterDistance = 150,
                BackColor = _background,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill
            };
            var yearsCard = CreatePeriodTableCard(
                "Учебные годы",
                _yearsGrid,
                "Учебные годы ещё не созданы. Нажмите «Создать учебный год».",
                new[] { "Учебный год", "Дата начала", "Дата окончания" },
                new[] { 42f, 29f, 29f });
            yearsCard.Dock = DockStyle.Fill;
            AddSubtleOutline(yearsCard);
            split.Panel1.Controls.Add(yearsCard);

            var periodsCard = CreatePeriodTableCard(
                "Семестры и другие периоды",
                _periodsGrid,
                "Добавьте или выберите учебный год, затем создайте учебный период.",
                new[] { "Учебный год", "Период", "Начало", "Окончание", "Состояние" },
                new[] { 25f, 25f, 17f, 17f, 16f });
            periodsCard.Dock = DockStyle.Fill;
            AddSubtleOutline(periodsCard);
            split.Panel2.Controls.Add(periodsCard);
            page.Controls.Add(split);
            toolbar.BringToFront();
        }

        private void BuildLibraryTab()
        {
            var page = NewTab("Библиотека");
            var toolbar = CreateToolbar(page);
            var addDiscipline = CreateButton("Новая дисциплина", _accent);
            addDiscipline.Size = new Size(154, 36);
            addDiscipline.Location = new Point(14, 8);
            addDiscipline.Click += (s, e) => AddDiscipline();
            toolbar.Controls.Add(addDiscipline);

            var selectorLabel = new Label
            {
                Text = "Дисциплина:",
                ForeColor = _muted,
                AutoSize = true,
                Location = new Point(184, 17)
            };
            toolbar.Controls.Add(selectorLabel);
            _disciplineSelector.Location = new Point(270, 8);
            toolbar.Controls.Add(_disciplineSelector);
            _disciplineSelector.SelectedIndexChanged += (s, e) => RefreshLibraryTables();

            // Дублируем основные действия библиотеки в верхней панели.
            // Они остаются видимыми даже если внутренняя панель карточки
            // категорий или шаблонов сжимается.
            var addCategoryTop = CreateButton("Добавить категорию", _accent);
            addCategoryTop.Size = new Size(148, 36);
            addCategoryTop.Location = new Point(615, 8);
            addCategoryTop.Click += (s, e) => AddCategory();
            toolbar.Controls.Add(addCategoryTop);

            var addTemplateTop = CreateButton("Новое задание", Color.FromArgb(37, 61, 105));
            addTemplateTop.Size = new Size(132, 36);
            addTemplateTop.Location = new Point(773, 8);
            addTemplateTop.Click += (s, e) => AddTaskTemplate();
            toolbar.Controls.Add(addTemplateTop);

            var moveTemplateCategory = CreateButton("Изменить категорию", Color.FromArgb(37, 61, 105));
            moveTemplateCategory.Size = new Size(154, 36);
            moveTemplateCategory.Location = new Point(915, 8);
            moveTemplateCategory.Click += (s, e) => MoveSelectedTemplateCategory();
            toolbar.Controls.Add(moveTemplateCategory);

            _categoriesGrid.SelectionChanged += (s, e) => RefreshLibraryTemplates();

            var split = new SplitContainer
            {
                // Начальный размер необходим, чтобы SplitterDistance не проверялся
                // относительно стандартной ширины 150 px при создании контрола.
                Size = new Size(1200, 700),
                Orientation = Orientation.Vertical,
                Panel1MinSize = 290,
                Panel2MinSize = 420,
                SplitterDistance = 430,
                BackColor = _background,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill
            };

            var categoriesCard = CreateCard(new Point(0, 0), new Size(400, 500));
            categoriesCard.Dock = DockStyle.Fill;
            var catToolbar = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Color.Transparent };
            catToolbar.Controls.Add(CreateSectionTitle("Категории дисциплины"));
            var addCategory = CreateButton("+ Категория", _accent);
            addCategory.Size = new Size(112, 32);
            addCategory.Location = new Point(260, 8);
            addCategory.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            addCategory.Click += (s, e) => AddCategory();
            catToolbar.Controls.Add(addCategory);
            categoriesCard.Controls.Add(CreateGridHost(_categoriesGrid, "Категорий пока нет. Нажмите «Добавить категорию» в верхней панели или «+ Категория» над списком."));
            AddSubtleOutline(categoriesCard);
            categoriesCard.Controls.Add(catToolbar);
            catToolbar.BringToFront();
            split.Panel1.Controls.Add(categoriesCard);

            var templatesCard = CreateCard(new Point(0, 0), new Size(600, 500));
            templatesCard.Dock = DockStyle.Fill;
            var taskToolbar = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Color.Transparent };
            taskToolbar.Controls.Add(CreateSectionTitle("Шаблоны заданий"));
            var addTemplate = CreateButton("+ Задание", _accent);
            addTemplate.Size = new Size(112, 32);
            addTemplate.Location = new Point(430, 8);
            addTemplate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            addTemplate.Click += (s, e) => AddTaskTemplate();
            taskToolbar.Controls.Add(addTemplate);
            templatesCard.Controls.Add(CreateGridHost(_templatesGrid, "Шаблонов заданий пока нет. Нажмите «+ Задание», чтобы добавить первое."));
            AddSubtleOutline(templatesCard);
            templatesCard.Controls.Add(taskToolbar);
            taskToolbar.BringToFront();
            split.Panel2.Controls.Add(templatesCard);

            page.Controls.Add(split);
            toolbar.BringToFront();
        }

        private void BuildJournalsTab()
        {
            var page = NewTab("Учебные журналы");
            var toolbar = CreateToolbar(page);
            AddToolbarButton(toolbar, "Создать учебный журнал", () => AddJournal());
            AddToolbarButton(toolbar, "Открыть журнал", () => OpenSelectedJournal());
            AddToolbarButton(toolbar, "Обновить", () => RefreshJournals());

            var card = CreateCard(new Point(0, 0), new Size(1000, 520));
            card.Dock = DockStyle.Fill;
            card.Controls.Add(CreateGridHost(_journalsGrid, "Учебных журналов пока нет. Нажмите «Создать учебный журнал», чтобы начать."));
            AddCardTitle(card, "Дисциплина · группа · учебный период");
            AddSubtleOutline(card);
            page.Controls.Add(card);
            toolbar.BringToFront();
        }

        private Panel NewTab(string title)
        {
            int index = _workspacePages.Count;
            var page = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _background,
                Padding = new Padding(18),
                Visible = index == 0
            };

            var tabButton = new Button
            {
                Text = title,
                AutoSize = false,
                Size = new Size(TextRenderer.MeasureText(title, new Font("Segoe UI", 10f, FontStyle.Bold)).Width + 34, 38),
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = index == 0 ? _surfaceAlt : _background,
                ForeColor = index == 0 ? _text : _muted,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand
            };
            tabButton.FlatAppearance.BorderSize = 0;
            tabButton.FlatAppearance.MouseOverBackColor = _surfaceAlt;
            tabButton.Click += (s, e) => SelectWorkspaceTab(index);

            _workspacePages.Add(page);
            _workspaceTabButtons.Add(tabButton);
            _tabContent.Controls.Add(page);
            _tabHeader.Controls.Add(tabButton);

            if (index == 0) SelectWorkspaceTab(0);
            return page;
        }

        private void SelectWorkspaceTab(int index)
        {
            if (index < 0 || index >= _workspacePages.Count) return;
            _selectedWorkspaceTab = index;

            for (int i = 0; i < _workspacePages.Count; i++)
            {
                bool selected = i == index;
                _workspacePages[i].Visible = selected;
                if (selected) _workspacePages[i].BringToFront();

                Button button = _workspaceTabButtons[i];
                button.BackColor = selected ? _surfaceAlt : _background;
                button.ForeColor = selected ? _text : _muted;
                button.FlatAppearance.MouseOverBackColor = _surfaceAlt;
            }
        }

        private Panel CreateToolbar(Control parent)
        {
            var toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                BackColor = _background,
                Padding = new Padding(12, 8, 12, 8),
                Tag = 14
            };
            parent.Controls.Add(toolbar);
            return toolbar;
        }

        private void AddToolbarButton(Panel toolbar, string caption, Action action)
        {
            var button = CreateButton(caption, _accent);
            int width = Math.Max(132, TextRenderer.MeasureText(caption, button.Font).Width + 30);
            int x = toolbar.Tag is int ? (int)toolbar.Tag : 14;
            button.AutoSize = false;
            button.Size = new Size(width, 36);
            button.Location = new Point(x, 8);
            button.Margin = new Padding(0);
            button.Click += (s, e) => action();
            toolbar.Controls.Add(button);
            toolbar.Tag = x + width + 10;
        }

        private void AddCardTitle(Panel card, string caption)
        {
            var title = CreateSectionTitle(caption);
            title.Dock = DockStyle.Top;
            title.Height = 40;
            title.AutoSize = false;
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Padding = new Padding(4, 0, 0, 0);
            card.Controls.Add(title);
            title.BringToFront();
        }

        private Panel CreatePeriodTableCard(string title, DataGridView grid, string emptyText, string[] headers, float[] columnWeights)
        {
            if (headers == null || columnWeights == null || headers.Length == 0 || headers.Length != columnWeights.Length)
                throw new ArgumentException("Для шапки таблицы нужно передать одинаковое количество названий и весов колонок.");

            if (grid.Columns.Count != headers.Length)
                throw new InvalidOperationException("Количество колонок таблицы не совпадает с количеством заголовков.");

            var card = CreateCard(new Point(0, 0), new Size(900, 300));

            // Fixed rows prevent overlapping controls: title, external header, small gap, data.
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = _surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 5f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var titleLabel = new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 0, 0),
                Margin = Padding.Empty,
                BackColor = _surface,
                ForeColor = _text,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold)
            };

            var headerHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            var headerBar = new Panel
            {
                Location = Point.Empty,
                Size = new Size(0, 40),
                BackColor = Color.FromArgb(27, 45, 76),
                Margin = Padding.Empty
            };
            var headerLabels = new List<Label>();

            for (int i = 0; i < headers.Length; i++)
            {
                var headerLabel = new Label
                {
                    Text = headers[i],
                    Location = Point.Empty,
                    Size = new Size(0, 40),
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(10, 0, 8, 0),
                    Margin = Padding.Empty,
                    BackColor = Color.FromArgb(27, 45, 76),
                    ForeColor = _text,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    AutoEllipsis = true
                };
                headerLabels.Add(headerLabel);
                headerBar.Controls.Add(headerLabel);
            }
            headerHost.Controls.Add(headerBar);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            grid.Dock = DockStyle.Fill;
            grid.ColumnHeadersVisible = false;
            grid.AutoGenerateColumns = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = _surface;
            grid.BorderStyle = BorderStyle.None;
            grid.DefaultCellStyle.BackColor = Color.FromArgb(10, 18, 34);
            grid.DefaultCellStyle.ForeColor = _text;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(38, 91, 166);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.DefaultCellStyle.Padding = new Padding(10, 6, 8, 6);

            grid.RowsDefaultCellStyle.BackColor = Color.FromArgb(10, 18, 34);
            grid.RowsDefaultCellStyle.ForeColor = _text;
            grid.RowsDefaultCellStyle.SelectionBackColor = Color.FromArgb(38, 91, 166);
            grid.RowsDefaultCellStyle.SelectionForeColor = Color.White;
            grid.RowsDefaultCellStyle.Padding = new Padding(10, 6, 8, 6);

            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(13, 23, 41);
            grid.AlternatingRowsDefaultCellStyle.ForeColor = _text;
            grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = Color.FromArgb(38, 91, 166);
            grid.AlternatingRowsDefaultCellStyle.SelectionForeColor = Color.White;
            grid.AlternatingRowsDefaultCellStyle.Padding = new Padding(10, 6, 8, 6);
            grid.RowTemplate.Height = 40;
            body.Controls.Add(grid);

            // Match header label bounds to the real DataGridView column pixel widths.
            // This also accounts for the vertical scrollbar, unlike percentage-only layouts.
            Action syncHeaderWidths = () =>
            {
                if (grid.IsDisposed || headerBar.IsDisposed || grid.Columns.Count != headerLabels.Count)
                    return;

                int x = 0;
                for (int i = 0; i < grid.Columns.Count; i++)
                {
                    int width = Math.Max(0, grid.Columns[i].Width);
                    headerLabels[i].SetBounds(x, 0, width, 40);
                    x += width;
                }

                headerBar.Width = x;
                headerBar.Height = 40;
            };

            grid.ColumnWidthChanged += (s, e) => syncHeaderWidths();
            grid.ClientSizeChanged += (s, e) => syncHeaderWidths();
            grid.SizeChanged += (s, e) => syncHeaderWidths();
            grid.DataBindingComplete += (s, e) => syncHeaderWidths();
            headerHost.SizeChanged += (s, e) => syncHeaderWidths();
            layout.SizeChanged += (s, e) => syncHeaderWidths();

            var emptyLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = emptyText,
                ForeColor = _emptyStateText,
                BackColor = _surface,
                Font = new Font("Segoe UI", 10f),
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(28),
                Visible = grid.Rows.Count == 0
            };
            body.Controls.Add(emptyLabel);
            emptyLabel.BringToFront();

            layout.Controls.Add(titleLabel, 0, 0);
            layout.Controls.Add(headerHost, 0, 1);
            layout.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = _surface }, 0, 2);
            layout.Controls.Add(body, 0, 3);
            card.Controls.Add(layout);

            _emptyStateLabels[grid] = emptyLabel;
            grid.DataBindingComplete += (s, e) =>
            {
                UpdateGridEmptyState(grid);
                syncHeaderWidths();
            };
            grid.RowsAdded += (s, e) => UpdateGridEmptyState(grid);
            grid.RowsRemoved += (s, e) => UpdateGridEmptyState(grid);

            card.SizeChanged += (s, e) => syncHeaderWidths();
            card.HandleCreated += (s, e) => syncHeaderWidths();
            return card;
        }

        private Panel CreateGridHost(DataGridView grid, string emptyText)
        {
            var host = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _surface,
                Padding = new Padding(4, 4, 6, 4)
            };

            grid.Dock = DockStyle.Fill;
            host.Controls.Add(grid);

            var emptyLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = emptyText,
                ForeColor = _emptyStateText,
                BackColor = _surface,
                Font = new Font("Segoe UI", 10f),
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(28),
                Visible = grid.Rows.Count == 0
            };
            host.Controls.Add(emptyLabel);
            emptyLabel.BringToFront();

            _emptyStateLabels[grid] = emptyLabel;
            grid.DataBindingComplete += (s, e) => UpdateGridEmptyState(grid);
            grid.RowsAdded += (s, e) => UpdateGridEmptyState(grid);
            grid.RowsRemoved += (s, e) => UpdateGridEmptyState(grid);
            return host;
        }

        private void UpdateGridEmptyState(DataGridView grid)
        {
            Label label;
            if (!_emptyStateLabels.TryGetValue(grid, out label)) return;
            bool empty = grid.Rows.Count == 0;
            label.Visible = empty;
            if (empty) label.BringToFront();
        }

        private void SetGridEmptyText(DataGridView grid, string message)
        {
            Label label;
            if (_emptyStateLabels.TryGetValue(grid, out label))
                label.Text = message;
            UpdateGridEmptyState(grid);
        }

        private void AddSubtleOutline(Panel panel)
        {
            panel.Paint += (s, e) =>
            {
                Rectangle bounds = panel.ClientRectangle;
                bounds.Width = Math.Max(0, bounds.Width - 1);
                bounds.Height = Math.Max(0, bounds.Height - 1);
                using (var pen = new Pen(Color.FromArgb(42, 63, 98)))
                    e.Graphics.DrawRectangle(pen, bounds);
            };
        }

        private void DrawLookupComboItem(object sender, DrawItemEventArgs e)
        {
            var combo = sender as ComboBox;
            if (combo == null) return;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color back = selected ? Color.FromArgb(39, 68, 112) : _surfaceAlt;
            using (var brush = new SolidBrush(back))
                e.Graphics.FillRectangle(brush, e.Bounds);

            // При пустом списке тоже закрашиваем закрытую область тёмным цветом.
            if (e.Index < 0) return;

            string text = combo.GetItemText(combo.Items[e.Index]);
            var textBounds = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                combo.Font,
                textBounds,
                _text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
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
                Cursor = Cursors.Hand,
                Padding = new Padding(10, 0, 10, 0),
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, 0.12f);
            return button;
        }

        private Panel CreateCard(Point location, Size size)
        {
            return new Panel
            {
                Location = location,
                Size = size,
                BackColor = _surface,
                Padding = new Padding(12)
            };
        }

        private Label CreateSectionTitle(string caption)
        {
            return new Label
            {
                Text = caption,
                ForeColor = _text,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 12),
                BackColor = Color.Transparent
            };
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
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeight = 42,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ScrollBars = ScrollBars.Vertical,
                ColumnHeadersVisible = true,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(27, 45, 76),
                    ForeColor = _text,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    SelectionBackColor = Color.FromArgb(27, 45, 76),
                    SelectionForeColor = _text,
                    Padding = new Padding(10, 4, 8, 4)
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(11, 20, 38),
                    ForeColor = _text,
                    SelectionBackColor = Color.FromArgb(38, 91, 166),
                    SelectionForeColor = Color.White,
                    Padding = new Padding(14, 4, 8, 4)
                },
                AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(14, 25, 46),
                    ForeColor = _text,
                    SelectionBackColor = Color.FromArgb(38, 91, 166),
                    SelectionForeColor = Color.White,
                    Padding = new Padding(14, 4, 8, 4)
                },
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
                RowTemplate = { Height = 36 }
            };
        }

        private void RefreshAll()
        {
            try
            {
                WorkspaceSummary summary = _data.GetSummary();
                _summaryGroups.Text = summary.Groups.ToString();
                _summaryStudents.Text = summary.Students.ToString();
                _summaryDisciplines.Text = summary.Disciplines.ToString();
                _summaryJournals.Text = summary.Journals.ToString();
                RefreshGroups();
                RefreshPeriods();
                RefreshLibrarySelectors();
                RefreshJournals();
            }
            catch (Exception ex)
            {
                ShowError("Не удалось загрузить учебную базу", ex);
            }
        }

        private void RefreshGroups()
        {
            _groupsGrid.DataSource = _data.GetGroups();
            SetHeaders(_groupsGrid, new Dictionary<string, string>
            {
                { "Code", "Номер группы" }, { "Name", "Название" }, { "StudentCount", "Студентов" }
            });
            HideColumn(_groupsGrid, "Id");
            SetGridEmptyText(_groupsGrid, "Список групп пуст. Нажмите «Добавить группу», чтобы создать первую группу.");
            RefreshMembers();
        }

        private void RefreshMembers()
        {
            int groupId = SelectedGridId(_groupsGrid);
            if (groupId <= 0)
            {
                _membersGrid.DataSource = new List<WorkspaceMembershipRow>();
            }
            else
            {
                _membersGrid.DataSource = _data.GetMemberships(groupId);
            }
            SetHeaders(_membersGrid, new Dictionary<string, string>
            {
                { "FullName", "ФИО студента" }, { "PeriodName", "Учебный период" }, { "CreatedAt", "Добавлен" }
            });
            HideColumn(_membersGrid, "StudentId");
            HideColumn(_membersGrid, "GroupId");
            SetGridEmptyText(_membersGrid, groupId <= 0
                ? "Выберите группу слева, чтобы увидеть список студентов."
                : "В выбранной группе пока нет студентов. Нажмите «Добавить студента».");
        }

        private void ConfigurePeriodGridColumns()
        {
            // Для этих двух таблиц используем явные колонки: так заголовки не зависят
            // от времени генерации колонок после назначения DataSource в WinForms.
            _yearsGrid.AutoGenerateColumns = false;
            _yearsGrid.Columns.Clear();
            _yearsGrid.Columns.Add(CreateTextColumn("Name", "Учебный год", 42f));
            _yearsGrid.Columns.Add(CreateTextColumn("StartDate", "Начало", 29f));
            _yearsGrid.Columns.Add(CreateTextColumn("EndDate", "Окончание", 29f));

            _periodsGrid.AutoGenerateColumns = false;
            _periodsGrid.Columns.Clear();
            _periodsGrid.Columns.Add(CreateTextColumn("YearName", "Учебный год", 25f));
            _periodsGrid.Columns.Add(CreateTextColumn("Name", "Период", 25f));
            _periodsGrid.Columns.Add(CreateTextColumn("StartDate", "Начало", 17f));
            _periodsGrid.Columns.Add(CreateTextColumn("EndDate", "Окончание", 17f));
            _periodsGrid.Columns.Add(CreateTextColumn("IsClosedText", "Состояние", 16f));
        }

        private DataGridViewTextBoxColumn CreateTextColumn(string propertyName, string headerText, float fillWeight)
        {
            var column = new DataGridViewTextBoxColumn
            {
                Name = propertyName,
                DataPropertyName = propertyName,
                HeaderText = headerText,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = fillWeight,
                MinimumWidth = 90
            };
            column.DefaultCellStyle.Padding = new Padding(10, 6, 8, 6);
            column.HeaderCell.Style.Padding = new Padding(10, 4, 8, 4);
            return column;
        }

        private void RefreshPeriods()
        {
            _yearsGrid.DataSource = _data.GetAcademicYears();

            int initialYearId = SelectedGridId(_yearsGrid);
            _yearsGrid.ClearSelection();
            _yearsGrid.CurrentCell = null;
            _yearsGrid.DefaultCellStyle.BackColor = Color.FromArgb(10, 18, 34);
            _yearsGrid.RowsDefaultCellStyle.BackColor = Color.FromArgb(10, 18, 34);

            SetHeaders(_yearsGrid, new Dictionary<string, string>
            {
                { "Name", "Учебный год" }, { "StartDate", "Начало" }, { "EndDate", "Окончание" }
            });
            // The period tables have their own external header row. Keep native
            // DataGridView headers disabled to prevent a duplicate second header.
            _yearsGrid.ColumnHeadersVisible = false;
            HideColumn(_yearsGrid, "Id");
            SetGridEmptyText(_yearsGrid, "Учебные годы ещё не созданы. Нажмите «Создать учебный год».");

            RefreshStudyPeriods(initialYearId);
        }

        private void RefreshStudyPeriods(int yearId)
        {
            _periodsGrid.DataSource = _data.GetStudyPeriods(yearId);
            _periodsGrid.ClearSelection();
            _periodsGrid.CurrentCell = null;
            _periodsGrid.DefaultCellStyle.BackColor = Color.FromArgb(10, 18, 34);
            _periodsGrid.RowsDefaultCellStyle.BackColor = Color.FromArgb(10, 18, 34);

            SetHeaders(_periodsGrid, new Dictionary<string, string>
            {
                { "YearName", "Учебный год" }, { "Name", "Период" }, { "StartDate", "Начало" }, { "EndDate", "Окончание" }, { "IsClosedText", "Состояние" }
            });
            _periodsGrid.ColumnHeadersVisible = false;
            HideColumn(_periodsGrid, "Id");
            HideColumn(_periodsGrid, "AcademicYearId");
            SetGridEmptyText(_periodsGrid, yearId <= 0
                ? "Создайте и выберите учебный год, чтобы добавить периоды."
                : "Для выбранного учебного года пока нет периодов. Нажмите «Добавить период».");
        }

        private void RefreshLibrarySelectors()
        {
            List<WorkspaceLookup> disciplines = _data.GetDisciplineLookups();
            int previousId = SelectedLookupId(_disciplineSelector);
            _disciplineSelector.DataSource = null;
            _disciplineSelector.DataSource = disciplines;
            _disciplineSelector.DisplayMember = "Name";
            if (previousId > 0)
            {
                for (int i = 0; i < disciplines.Count; i++)
                    if (disciplines[i].Id == previousId) _disciplineSelector.SelectedIndex = i;
            }
            RefreshLibraryTables();
            _disciplinesGrid.DataSource = _data.GetDisciplines();
            SetHeaders(_disciplinesGrid, new Dictionary<string, string>
            {
                { "Name", "Дисциплина" }, { "Description", "Описание" }
            });
            HideColumn(_disciplinesGrid, "Id");
        }

        private void RefreshLibraryTables()
        {
            int disciplineId = SelectedLookupId(_disciplineSelector);
            _categoriesGrid.DataSource = disciplineId > 0
                ? (object)_data.GetCategories(disciplineId)
                : new List<WorkspaceCategoryRow>();
            SetHeaders(_categoriesGrid, new Dictionary<string, string>
            {
                { "Name", "Категория" }, { "CreatedAt", "Создана" }
            });
            HideColumn(_categoriesGrid, "Id");
            HideColumn(_categoriesGrid, "DisciplineId");
            SetGridEmptyText(_categoriesGrid, disciplineId <= 0
                ? "Сначала создайте или выберите дисциплину."
                : "Категорий пока нет. Нажмите «Добавить категорию», чтобы создать первую.");

            RefreshLibraryTemplates();
        }

        private void RefreshLibraryTemplates()
        {
            int disciplineId = SelectedLookupId(_disciplineSelector);
            int categoryId = SelectedGridId(_categoriesGrid);
            _templatesGrid.DataSource = disciplineId > 0
                ? (object)_data.GetTaskTemplates(disciplineId, categoryId)
                : new List<WorkspaceTaskTemplateRow>();
            SetHeaders(_templatesGrid, new Dictionary<string, string>
            {
                { "Title", "Задание" }, { "CategoryName", "Категория" }, { "DefaultImportance", "Важность (1–100)" }, { "Description", "Описание" }
            });
            HideColumn(_templatesGrid, "Id");
            HideColumn(_templatesGrid, "DisciplineId");
            HideColumn(_templatesGrid, "CategoryId");
            SetGridEmptyText(_templatesGrid, disciplineId <= 0
                ? "Сначала выберите дисциплину."
                : categoryId <= 0
                    ? "Выберите категорию слева, чтобы увидеть её шаблоны."
                    : "В этой категории пока нет шаблонов заданий. Нажмите «Новое задание».");
        }

        private void OpenSelectedJournal()
        {
            if (_journalsGrid.CurrentRow == null || _journalsGrid.CurrentRow.DataBoundItem == null)
            {
                MessageBox.Show(this, "Сначала выберите учебный журнал.", "Учебный журнал", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var journal = _journalsGrid.CurrentRow.DataBoundItem as WorkspaceJournalRow;
            if (journal == null) return;

            using (var form = new JournalAssessmentForm(_data, journal))
                form.ShowDialog(this);

            RefreshJournals();
            WorkspaceSummary summary = _data.GetSummary();
            _summaryGroups.Text = summary.Groups.ToString();
            _summaryStudents.Text = summary.Students.ToString();
            _summaryDisciplines.Text = summary.Disciplines.ToString();
            _summaryJournals.Text = summary.Journals.ToString();
        }

        private void RefreshJournals()
        {
            _journalsGrid.DataSource = _data.GetJournals();
            SetHeaders(_journalsGrid, new Dictionary<string, string>
            {
                { "DisciplineName", "Дисциплина" }, { "GroupCode", "Группа" }, { "PeriodName", "Учебный период" }, { "SettingsModeText", "Настройки оценивания" }, { "CreatedAt", "Создан" }
            });
            HideColumn(_journalsGrid, "Id");
            HideColumn(_journalsGrid, "DisciplineId");
            HideColumn(_journalsGrid, "GroupId");
            HideColumn(_journalsGrid, "StudyPeriodId");
            HideColumn(_journalsGrid, "IsIndependentSettings");
            SetGridEmptyText(_journalsGrid, "Учебных журналов пока нет. Нажмите «Создать учебный журнал», чтобы начать.");
        }

        private int SelectedGridId(DataGridView grid)
        {
            if (grid.CurrentRow == null || grid.CurrentRow.DataBoundItem == null) return 0;
            var property = grid.CurrentRow.DataBoundItem.GetType().GetProperty("Id");
            if (property == null) return 0;
            object value = property.GetValue(grid.CurrentRow.DataBoundItem, null);
            return value == null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        private int SelectedLookupId(ComboBox combo)
        {
            var item = combo.SelectedItem as WorkspaceLookup;
            return item == null ? 0 : item.Id;
        }

        private void SetHeaders(DataGridView grid, Dictionary<string, string> headers)
        {
            // Применяем подписи и единые отступы после назначения DataSource.
            // Видимость встроенной шапки здесь не меняем: её задаёт конкретный экран.
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersHeight = 42;
            if (grid.Columns.Count == 0)
            {
                grid.Invalidate();
                return;
            }

            foreach (DataGridViewColumn column in grid.Columns)
            {
                string header;
                string propertyName = String.IsNullOrEmpty(column.DataPropertyName)
                    ? column.Name
                    : column.DataPropertyName;

                if (headers.TryGetValue(propertyName, out header))
                    column.HeaderText = header;

                column.DefaultCellStyle.Padding = new Padding(8, 4, 8, 4);
            }

            grid.Invalidate();
        }

        private void HideColumn(DataGridView grid, string name)
        {
            if (grid.Columns.Contains(name)) grid.Columns[name].Visible = false;
        }

        private void AddGroup()
        {
            string[] values;
            if (!PromptFields("Новая учебная группа",
                new[] { "Номер группы (например, ИС-21)", "Название или направление (необязательно)" },
                new[] { "", "" }, out values)) return;

            if (String.IsNullOrWhiteSpace(values[0]))
            {
                MessageBox.Show(this, "Укажите номер группы.", "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                _data.CreateGroup(values[0].Trim(), values[1].Trim());
                RefreshAll();
            }
            catch (Exception ex) { ShowError("Не удалось создать группу", ex); }
        }

        private void AddStudent()
        {
            List<WorkspaceLookup> groups = _data.GetGroupLookups();
            List<WorkspaceLookup> periods = _data.GetPeriodLookups();
            if (groups.Count == 0)
            {
                MessageBox.Show(this, "Сначала создайте учебную группу.", "Добавление студента", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (periods.Count == 0)
            {
                MessageBox.Show(this, "Сначала создайте учебный год и учебный период.", "Добавление студента", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "Добавить студента в группу";
                dialog.Size = new Size(500, 300);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                var nameLabel = DialogLabel("ФИО студента", 22, 20);
                var nameBox = DialogTextBox(22, 44, 430);
                var groupLabel = DialogLabel("Учебная группа", 22, 82);
                var groupBox = DialogCombo(groups, 22, 106, 430);
                var periodLabel = DialogLabel("Учебный период", 22, 146);
                var periodBox = DialogCombo(periods, 22, 170, 430);
                var ok = CreateButton("Добавить", _accent);
                ok.Location = new Point(270, 218);
                ok.Size = new Size(90, 34);
                var cancel = CreateButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(365, 218);
                cancel.Size = new Size(87, 34);
                ok.DialogResult = DialogResult.OK;
                cancel.DialogResult = DialogResult.Cancel;

                dialog.Controls.AddRange(new Control[] { nameLabel, nameBox, groupLabel, groupBox, periodLabel, periodBox, ok, cancel });
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (String.IsNullOrWhiteSpace(nameBox.Text) || groupBox.SelectedItem == null || periodBox.SelectedItem == null)
                {
                    MessageBox.Show(this, "Заполните ФИО, группу и учебный период.", "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var group = (WorkspaceLookup)groupBox.SelectedItem;
                var period = (WorkspaceLookup)periodBox.SelectedItem;
                try
                {
                    bool reuse = false;
                    string existingId = _data.FindStudentId(nameBox.Text.Trim());
                    if (!String.IsNullOrEmpty(existingId))
                    {
                        reuse = MessageBox.Show(this,
                            "Студент с таким ФИО уже есть в базе. Использовать существующую карточку для нового учебного периода?",
                            "Найден существующий студент",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                    }

                    _data.AddStudentToGroup(nameBox.Text.Trim(), group.Id, period.Id, reuse);
                    RefreshAll();
                }
                catch (Exception ex) { ShowError("Не удалось добавить студента", ex); }
            }
        }

        private void AddAcademicYear()
        {
            string[] values;
            if (!PromptFields("Новый учебный год",
                new[] { "Название (например, 2026/2027)", "Дата начала (дд.мм.гггг)", "Дата окончания (дд.мм.гггг)" },
                new[] { "", "01.09.2026", "31.08.2027" }, out values)) return;

            DateTime start, end;
            if (!DateTime.TryParse(values[1], CultureInfo.CurrentCulture, DateTimeStyles.None, out start) ||
                !DateTime.TryParse(values[2], CultureInfo.CurrentCulture, DateTimeStyles.None, out end) ||
                end < start || String.IsNullOrWhiteSpace(values[0]))
            {
                MessageBox.Show(this, "Проверьте название и даты учебного года.", "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { _data.CreateAcademicYear(values[0].Trim(), start, end); RefreshAll(); }
            catch (Exception ex) { ShowError("Не удалось создать учебный год", ex); }
        }

        private void AddStudyPeriod()
        {
            int yearId = SelectedGridId(_yearsGrid);
            if (yearId <= 0)
            {
                MessageBox.Show(this, "Сначала создайте и выберите учебный год.", "Новый учебный период", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string[] values;
            if (!PromptFields("Новый учебный период",
                new[] { "Название периода", "Дата начала (дд.мм.гггг)", "Дата окончания (дд.мм.гггг)" },
                new[] { "Первый семестр", "01.09.2026", "31.12.2026" }, out values)) return;

            DateTime start, end;
            if (String.IsNullOrWhiteSpace(values[0]) ||
                !DateTime.TryParse(values[1], CultureInfo.CurrentCulture, DateTimeStyles.None, out start) ||
                !DateTime.TryParse(values[2], CultureInfo.CurrentCulture, DateTimeStyles.None, out end) || end < start)
            {
                MessageBox.Show(this, "Проверьте название и даты периода.", "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { _data.CreateStudyPeriod(yearId, values[0].Trim(), start, end); RefreshAll(); }
            catch (Exception ex) { ShowError("Не удалось создать учебный период", ex); }
        }

        private void AddDiscipline()
        {
            string[] values;
            if (!PromptFields("Новая дисциплина",
                new[] { "Название дисциплины", "Описание (необязательно)" },
                new[] { "", "" }, out values)) return;
            if (String.IsNullOrWhiteSpace(values[0])) return;
            try { _data.CreateDiscipline(values[0].Trim(), values[1].Trim()); RefreshAll(); }
            catch (Exception ex) { ShowError("Не удалось создать дисциплину", ex); }
        }

        private void AddCategory()
        {
            int disciplineId = SelectedLookupId(_disciplineSelector);
            if (disciplineId <= 0)
            {
                MessageBox.Show(this, "Сначала создайте или выберите дисциплину.", "Новая категория", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string name = PromptText("Новая категория", "Название категории:");
            if (String.IsNullOrWhiteSpace(name)) return;
            try { _data.CreateCategory(disciplineId, name.Trim()); RefreshLibraryTables(); }
            catch (Exception ex) { ShowError("Не удалось создать категорию", ex); }
        }

        private void AddTaskTemplate()
        {
            int disciplineId = SelectedLookupId(_disciplineSelector);
            if (disciplineId <= 0)
            {
                MessageBox.Show(this, "Сначала создайте или выберите дисциплину.", "Новое задание",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<WorkspaceCategoryRow> categories = _data.GetCategories(disciplineId);
            if (categories.Count == 0)
            {
                MessageBox.Show(this, "Сначала создайте хотя бы одну категорию для этой дисциплины.",
                    "Новое задание", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "Новый шаблон задания";
                dialog.Size = new Size(640, 480);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                dialog.Controls.Add(DialogLabel("Название задания", 22, 18));
                var titleBox = DialogTextBox(22, 42, 570);
                dialog.Controls.Add(titleBox);

                dialog.Controls.Add(DialogLabel("Категория", 22, 84));
                var categoryItems = categories.ConvertAll(c => new WorkspaceLookup { Id = c.Id, Name = c.Name });
                var categoryBox = DialogCombo(categoryItems, 22, 108, 570);
                int currentCategoryId = SelectedGridId(_categoriesGrid);
                for (int i = 0; i < categoryBox.Items.Count; i++)
                {
                    var item = categoryBox.Items[i] as WorkspaceLookup;
                    if (item != null && item.Id == currentCategoryId)
                    {
                        categoryBox.SelectedIndex = i;
                        break;
                    }
                }
                dialog.Controls.Add(categoryBox);

                dialog.Controls.Add(DialogLabel("Описание (необязательно)", 22, 150));
                var descriptionBox = new TextBox
                {
                    Location = new Point(22, 174),
                    Size = new Size(570, 112),
                    Multiline = true,
                    ScrollBars = ScrollBars.Vertical,
                    BackColor = _background,
                    ForeColor = _text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 9.5f)
                };
                dialog.Controls.Add(descriptionBox);

                dialog.Controls.Add(DialogLabel("Относительная важность (1–100)", 22, 300));
                var importance = new NumericUpDown
                {
                    Location = new Point(22, 326),
                    Size = new Size(120, 32),
                    Minimum = 1,
                    Maximum = 100,
                    Value = 50,
                    BackColor = _background,
                    ForeColor = _text
                };
                dialog.Controls.Add(importance);

                var note = new Label
                {
                    Text = "Важность влияет на вес задания внутри выбранной категории и не является процентом.",
                    Location = new Point(165, 328),
                    Size = new Size(425, 30),
                    ForeColor = _muted,
                    Font = new Font("Segoe UI", 8.5f),
                    TextAlign = ContentAlignment.MiddleLeft
                };
                dialog.Controls.Add(note);

                var save = CreateButton("Сохранить шаблон", _accent);
                save.Location = new Point(350, 390);
                save.Size = new Size(145, 34);
                var cancel = CreateButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(505, 390);
                cancel.Size = new Size(87, 34);

                save.Click += (s, e) =>
                {
                    if (String.IsNullOrWhiteSpace(titleBox.Text) || categoryBox.SelectedItem == null)
                    {
                        MessageBox.Show(dialog, "Укажите название задания и выберите категорию.",
                            "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    var category = (WorkspaceLookup)categoryBox.SelectedItem;
                    try
                    {
                        _data.CreateTaskTemplate(disciplineId, category.Id, titleBox.Text.Trim(),
                            descriptionBox.Text.Trim(), Decimal.ToInt32(importance.Value));
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, "Не удалось создать шаблон задания:\n" + ex.Message,
                            "Библиотека", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.Add(save);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;

                if (dialog.ShowDialog(this) == DialogResult.OK)
                    RefreshLibraryTables();
            }
        }

        private void MoveSelectedTemplateCategory()
        {
            var template = _templatesGrid.CurrentRow == null
                ? null
                : _templatesGrid.CurrentRow.DataBoundItem as WorkspaceTaskTemplateRow;
            if (template == null)
            {
                MessageBox.Show(this, "Сначала выберите шаблон задания в таблице справа.",
                    "Изменить категорию", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<WorkspaceCategoryRow> categories = _data.GetCategories(template.DisciplineId);
            if (categories.Count == 0)
            {
                MessageBox.Show(this, "Для этой дисциплины пока нет категорий.",
                    "Изменить категорию", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var items = categories.ConvertAll(c => new WorkspaceLookup { Id = c.Id, Name = c.Name });
            using (var dialog = new Form())
            {
                dialog.Text = "Изменить категорию шаблона";
                dialog.Size = new Size(500, 190);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                dialog.Controls.Add(DialogLabel("Новая категория для «" + template.Title + "»", 22, 18));
                var categoryBox = DialogCombo(items, 22, 48, 440);
                for (int i = 0; i < categoryBox.Items.Count; i++)
                {
                    var item = categoryBox.Items[i] as WorkspaceLookup;
                    if (item != null && item.Id == template.CategoryId)
                    {
                        categoryBox.SelectedIndex = i;
                        break;
                    }
                }
                dialog.Controls.Add(categoryBox);

                var save = CreateButton("Сохранить", _accent);
                save.Location = new Point(270, 105);
                save.Size = new Size(90, 34);
                var cancel = CreateButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(370, 105);
                cancel.Size = new Size(92, 34);
                save.Click += (s, e) =>
                {
                    if (categoryBox.SelectedItem == null) return;
                    try
                    {
                        _data.UpdateTaskTemplateCategory(template.Id, ((WorkspaceLookup)categoryBox.SelectedItem).Id);
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dialog, "Не удалось изменить категорию:\n" + ex.Message,
                            "Библиотека", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.Add(save);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;

                if (dialog.ShowDialog(this) == DialogResult.OK)
                    RefreshLibraryTables();
            }
        }

        private void AddJournal()
        {
            List<WorkspaceLookup> disciplines = _data.GetDisciplineLookups();
            List<WorkspaceLookup> groups = _data.GetGroupLookups();
            List<WorkspaceLookup> periods = _data.GetPeriodLookups();
            if (disciplines.Count == 0 || groups.Count == 0 || periods.Count == 0)
            {
                MessageBox.Show(this, "Для создания журнала нужны дисциплина, группа и учебный период. Сначала заполните соответствующие разделы.",
                    "Создание учебного журнала", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Form())
            {
                dialog.Text = "Создать учебный журнал";
                dialog.Size = new Size(510, 330);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;

                var disciplineLabel = DialogLabel("Дисциплина", 22, 18);
                var disciplineBox = DialogCombo(disciplines, 22, 42, 440);
                var groupLabel = DialogLabel("Группа", 22, 84);
                var groupBox = DialogCombo(groups, 22, 108, 440);
                var periodLabel = DialogLabel("Учебный период", 22, 150);
                var periodBox = DialogCombo(periods, 22, 174, 440);
                var overrideBox = new CheckBox
                {
                    Text = "Использовать независимые настройки оценивания для этого журнала",
                    ForeColor = _text,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(22, 216)
                };
                var ok = CreateButton("Создать журнал", _accent);
                ok.Location = new Point(265, 254);
                ok.Size = new Size(125, 34);
                var cancel = CreateButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(400, 254);
                cancel.Size = new Size(62, 34);
                ok.DialogResult = DialogResult.OK;
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.AddRange(new Control[] { disciplineLabel, disciplineBox, groupLabel, groupBox,
                    periodLabel, periodBox, overrideBox, ok, cancel });
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (disciplineBox.SelectedItem == null || groupBox.SelectedItem == null || periodBox.SelectedItem == null) return;
                try
                {
                    _data.CreateJournal(
                        ((WorkspaceLookup)disciplineBox.SelectedItem).Id,
                        ((WorkspaceLookup)groupBox.SelectedItem).Id,
                        ((WorkspaceLookup)periodBox.SelectedItem).Id,
                        overrideBox.Checked);
                    RefreshAll();
                }
                catch (Exception ex) { ShowError("Не удалось создать журнал", ex); }
            }
        }

        private bool PromptFields(string title, string[] labels, string[] defaults, out string[] values)
        {
            values = null;
            using (var dialog = new Form())
            {
                dialog.Text = title;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.BackColor = _surface;
                dialog.ForeColor = _text;
                dialog.Size = new Size(520, 160 + labels.Length * 52);
                var boxes = new List<TextBox>();
                for (int i = 0; i < labels.Length; i++)
                {
                    int y = 18 + i * 52;
                    dialog.Controls.Add(DialogLabel(labels[i], 22, y));
                    var box = DialogTextBox(22, y + 23, 455);
                    box.Text = i < defaults.Length ? defaults[i] : "";
                    dialog.Controls.Add(box);
                    boxes.Add(box);
                }

                int buttonY = 30 + labels.Length * 52;
                var ok = CreateButton("Сохранить", _accent);
                ok.Location = new Point(285, buttonY);
                ok.Size = new Size(90, 34);
                ok.DialogResult = DialogResult.OK;
                var cancel = CreateButton("Отмена", Color.FromArgb(60, 75, 100));
                cancel.Location = new Point(385, buttonY);
                cancel.Size = new Size(92, 34);
                cancel.DialogResult = DialogResult.Cancel;
                dialog.Controls.Add(ok);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;

                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                values = boxes.ConvertAll(b => b.Text.Trim()).ToArray();
                return true;
            }
        }

        private string PromptText(string title, string label)
        {
            string[] values;
            return PromptFields(title, new[] { label }, new[] { "" }, out values) ? values[0] : null;
        }

        private Label DialogLabel(string caption, int x, int y)
        {
            return new Label
            {
                Text = caption,
                ForeColor = _muted,
                AutoSize = true,
                Location = new Point(x, y)
            };
        }

        private TextBox DialogTextBox(int x, int y, int width)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Width = width,
                Height = 30,
                BackColor = _surfaceAlt,
                ForeColor = _text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };
        }

        private ComboBox DialogCombo(List<WorkspaceLookup> items, int x, int y, int width)
        {
            var combo = new DarkComboBox
            {
                Location = new Point(x, y),
                Width = width,
                Height = 34,
                DropDownStyle = ComboBoxStyle.DropDownList,
                DrawMode = DrawMode.OwnerDrawFixed,
                FlatStyle = FlatStyle.Flat,
                BackColor = _surfaceAlt,
                ForeColor = _text,
                ItemHeight = 26,
                DisplayMember = "Name",
                Font = new Font("Segoe UI", 9.5f)
            };

            combo.DrawItem += DrawLookupComboItem;

            // Заполняем Items напрямую, без DataSource: так SelectedIndex
            // всегда проверяется по фактическому содержимому ComboBox.
            if (items != null)
            {
                foreach (WorkspaceLookup item in items)
                {
                    if (item != null)
                        combo.Items.Add(item);
                }
            }

            // Устанавливаем первый элемент только после заполнения списка.
            // При пустом списке оставляем SelectedIndex = -1.
            if (combo.Items.Count > 0)
                combo.SelectedIndex = 0;

            return combo;
        }

        private void ShowError(string caption, Exception ex)
        {
            MessageBox.Show(this, caption + ":\n" + ex.Message, "Кабинет преподавателя", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// ComboBox with a dark-painted drop-down button and border.
    /// Keeps the standard WinForms drop-down behavior.
    /// </summary>
    internal sealed class DarkComboBox : ComboBox
    {
        private const int WmPaint = 0x000F;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);

            if (m.Msg == WmPaint && IsHandleCreated && Width > 0 && Height > 0)
                PaintDarkChrome();
        }

        private void PaintDarkChrome()
        {
            using (Graphics graphics = Graphics.FromHwnd(Handle))
            {
                int buttonWidth = Math.Min(26, Math.Max(20, SystemInformation.VerticalScrollBarWidth));
                Rectangle buttonBounds = new Rectangle(
                    Math.Max(0, ClientSize.Width - buttonWidth - 1),
                    1,
                    Math.Min(buttonWidth, ClientSize.Width),
                    Math.Max(0, ClientSize.Height - 2));

                Color buttonColor = Enabled ? BackColor : Color.FromArgb(28, 38, 55);
                Color borderColor = Focused
                    ? Color.FromArgb(70, 101, 148)
                    : Color.FromArgb(55, 74, 105);
                Color arrowColor = Enabled
                    ? Color.FromArgb(225, 233, 246)
                    : Color.FromArgb(125, 137, 156);

                using (var buttonBrush = new SolidBrush(buttonColor))
                    graphics.FillRectangle(buttonBrush, buttonBounds);

                using (var separatorPen = new Pen(Color.FromArgb(48, 67, 96)))
                    graphics.DrawLine(separatorPen, buttonBounds.Left, 3, buttonBounds.Left, ClientSize.Height - 4);

                int centerX = buttonBounds.Left + buttonBounds.Width / 2;
                int centerY = ClientSize.Height / 2;
                Point[] arrow =
                {
                    new Point(centerX - 4, centerY - 2),
                    new Point(centerX + 4, centerY - 2),
                    new Point(centerX, centerY + 3)
                };

                using (var arrowBrush = new SolidBrush(arrowColor))
                    graphics.FillPolygon(arrowBrush, arrow);

                using (var borderPen = new Pen(borderColor))
                    graphics.DrawRectangle(borderPen, 0, 0, Math.Max(0, ClientSize.Width - 1), Math.Max(0, ClientSize.Height - 1));
            }
        }
    }

}

namespace StudentPerformancePredictor.Services
{
    using Microsoft.Data.Sqlite;

    /// <summary>
    /// Хранилище новой учебной структуры. Использует тот же локальный файл students.db,
    /// но собственные таблицы с префиксом Workspace, не меняя таблицы старых прогнозов.
    /// </summary>
    internal sealed class TeacherWorkspaceDataService
    {
        private readonly string _connectionString;

        public TeacherWorkspaceDataService()
        {
            string dbPath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "StudentPerformancePredictor",
                "students.db");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dbPath));
            _connectionString = "Data Source=" + dbPath + ";";
            Migrate();
        }

        private SqliteConnection OpenConnection()
        {
            var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = ON;";
                pragma.ExecuteNonQuery();
            }
            return connection;
        }

        private void Migrate()
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
CREATE TABLE IF NOT EXISTS WorkspaceGroups (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL COLLATE NOCASE UNIQUE,
    Name TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS WorkspaceAcademicYears (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL COLLATE NOCASE UNIQUE,
    StartDate TEXT NOT NULL,
    EndDate TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS WorkspaceStudyPeriods (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AcademicYearId INTEGER NOT NULL,
    Name TEXT NOT NULL,
    StartDate TEXT NOT NULL,
    EndDate TEXT NOT NULL,
    IsClosed INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL,
    FOREIGN KEY(AcademicYearId) REFERENCES WorkspaceAcademicYears(Id) ON DELETE RESTRICT,
    UNIQUE(AcademicYearId, Name)
);
CREATE TABLE IF NOT EXISTS WorkspaceStudents (
    Id TEXT PRIMARY KEY,
    FullName TEXT NOT NULL COLLATE NOCASE,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS WorkspaceGroupMemberships (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    StudentId TEXT NOT NULL,
    GroupId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    CreatedAt TEXT NOT NULL,
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT,
    FOREIGN KEY(GroupId) REFERENCES WorkspaceGroups(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT,
    UNIQUE(StudentId, StudyPeriodId)
);
CREATE TABLE IF NOT EXISTS WorkspaceDisciplines (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL COLLATE NOCASE UNIQUE,
    Description TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS WorkspaceCategories (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DisciplineId INTEGER NOT NULL,
    Name TEXT NOT NULL COLLATE NOCASE,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    UNIQUE(DisciplineId, Name)
);
CREATE TABLE IF NOT EXISTS WorkspaceTaskTemplates (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DisciplineId INTEGER NOT NULL,
    CategoryId INTEGER NULL,
    Title TEXT NOT NULL,
    Description TEXT NOT NULL DEFAULT '',
    DefaultImportance INTEGER NOT NULL DEFAULT 50,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT,
    CHECK(DefaultImportance BETWEEN 1 AND 100)
);
CREATE TABLE IF NOT EXISTS WorkspaceJournals (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DisciplineId INTEGER NOT NULL,
    GroupId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    SettingsMode INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(GroupId) REFERENCES WorkspaceGroups(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT,
    UNIQUE(DisciplineId, GroupId, StudyPeriodId)
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceMemberships_GroupPeriod ON WorkspaceGroupMemberships(GroupId, StudyPeriodId);
CREATE INDEX IF NOT EXISTS IX_WorkspaceTaskTemplates_Discipline ON WorkspaceTaskTemplates(DisciplineId, CategoryId);
CREATE INDEX IF NOT EXISTS IX_WorkspaceJournals_Period ON WorkspaceJournals(StudyPeriodId);

CREATE TABLE IF NOT EXISTS WorkspaceSharedCategoryWeights (
    DisciplineId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    CategoryId INTEGER NOT NULL,
    WeightPercent INTEGER NOT NULL CHECK(WeightPercent BETWEEN 0 AND 100),
    UpdatedAt TEXT NOT NULL,
    PRIMARY KEY(DisciplineId, StudyPeriodId, CategoryId),
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS WorkspaceJournalCategoryWeights (
    JournalId INTEGER NOT NULL,
    CategoryId INTEGER NOT NULL,
    WeightPercent INTEGER NOT NULL CHECK(WeightPercent BETWEEN 0 AND 100),
    UpdatedAt TEXT NOT NULL,
    PRIMARY KEY(JournalId, CategoryId),
    FOREIGN KEY(JournalId) REFERENCES WorkspaceJournals(Id) ON DELETE CASCADE,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS WorkspaceAssignedTasks (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    BatchId TEXT NOT NULL,
    JournalId INTEGER NOT NULL,
    StudentId TEXT NOT NULL,
    TemplateId INTEGER NULL,
    CategoryId INTEGER NOT NULL,
    TitleSnapshot TEXT NOT NULL,
    DescriptionSnapshot TEXT NOT NULL DEFAULT '',
    Importance INTEGER NOT NULL CHECK(Importance BETWEEN 1 AND 100),
    DueDate TEXT NULL,
    CreatedAt TEXT NOT NULL,
    SelectedAttemptId INTEGER NULL,
    FOREIGN KEY(JournalId) REFERENCES WorkspaceJournals(Id) ON DELETE CASCADE,
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT,
    FOREIGN KEY(TemplateId) REFERENCES WorkspaceTaskTemplates(Id) ON DELETE SET NULL,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS WorkspaceTaskAttempts (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AssignedTaskId INTEGER NOT NULL,
    AttemptNumber INTEGER NOT NULL,
    SubmittedAt TEXT NOT NULL,
    Grade INTEGER NULL CHECK(Grade IS NULL OR Grade BETWEEN 0 AND 10),
    Feedback TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UNIQUE(AssignedTaskId, AttemptNumber),
    FOREIGN KEY(AssignedTaskId) REFERENCES WorkspaceAssignedTasks(Id) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceAssignedTasks_JournalStudent ON WorkspaceAssignedTasks(JournalId, StudentId);
CREATE INDEX IF NOT EXISTS IX_WorkspaceTaskAttempts_Assignment ON WorkspaceTaskAttempts(AssignedTaskId, AttemptNumber);
";
                command.ExecuteNonQuery();
            }
        }

        private string Now()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        public WorkspaceSummary GetSummary()
        {
            var summary = new WorkspaceSummary();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT
 (SELECT COUNT(*) FROM WorkspaceGroups WHERE IsArchived = 0),
 (SELECT COUNT(DISTINCT StudentId) FROM WorkspaceGroupMemberships),
 (SELECT COUNT(*) FROM WorkspaceDisciplines WHERE IsArchived = 0),
 (SELECT COUNT(*) FROM WorkspaceJournals WHERE IsArchived = 0);";
                using (var reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        summary.Groups = reader.GetInt32(0);
                        summary.Students = reader.GetInt32(1);
                        summary.Disciplines = reader.GetInt32(2);
                        summary.Journals = reader.GetInt32(3);
                    }
                }
            }
            return summary;
        }

        public List<WorkspaceGroupRow> GetGroups()
        {
            var list = new List<WorkspaceGroupRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT g.Id, g.Code, g.Name, COUNT(DISTINCT m.StudentId) AS StudentCount
FROM WorkspaceGroups g
LEFT JOIN WorkspaceGroupMemberships m ON m.GroupId = g.Id
WHERE g.IsArchived = 0
GROUP BY g.Id, g.Code, g.Name
ORDER BY g.Code;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceGroupRow
                        {
                            Id = reader.GetInt32(0),
                            Code = reader.GetString(1),
                            Name = reader.GetString(2),
                            StudentCount = reader.GetInt32(3)
                        });
            }
            return list;
        }

        public List<WorkspaceMembershipRow> GetMemberships(int groupId)
        {
            var list = new List<WorkspaceMembershipRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT s.Id AS StudentId, m.GroupId, s.FullName, p.Name || ' · ' || y.Name AS PeriodName,
       m.CreatedAt
FROM WorkspaceGroupMemberships m
JOIN WorkspaceStudents s ON s.Id = m.StudentId
JOIN WorkspaceStudyPeriods p ON p.Id = m.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
WHERE m.GroupId = @groupId
ORDER BY s.FullName, p.StartDate;";
                command.Parameters.AddWithValue("@groupId", groupId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceMembershipRow
                        {
                            StudentId = reader.GetString(0),
                            GroupId = reader.GetInt32(1),
                            FullName = reader.GetString(2),
                            PeriodName = reader.GetString(3),
                            CreatedAt = reader.GetString(4)
                        });
            }
            return list;
        }

        public List<WorkspaceYearRow> GetAcademicYears()
        {
            var list = new List<WorkspaceYearRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id, Name, StartDate, EndDate FROM WorkspaceAcademicYears ORDER BY StartDate DESC;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceYearRow
                        {
                            Id = reader.GetInt32(0),
                            Name = reader.GetString(1),
                            StartDate = reader.GetString(2),
                            EndDate = reader.GetString(3)
                        });
            }
            return list;
        }

        public List<WorkspacePeriodRow> GetStudyPeriods(int yearId)
        {
            var list = new List<WorkspacePeriodRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT p.Id, p.AcademicYearId, y.Name, p.Name, p.StartDate, p.EndDate,
       CASE WHEN p.IsClosed = 1 THEN 'Завершён' ELSE 'Открыт' END
FROM WorkspaceStudyPeriods p
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
WHERE (@yearId = 0 OR p.AcademicYearId = @yearId)
ORDER BY p.StartDate DESC;";
                command.Parameters.AddWithValue("@yearId", yearId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspacePeriodRow
                        {
                            Id = reader.GetInt32(0),
                            AcademicYearId = reader.GetInt32(1),
                            YearName = reader.GetString(2),
                            Name = reader.GetString(3),
                            StartDate = reader.GetString(4),
                            EndDate = reader.GetString(5),
                            IsClosedText = reader.GetString(6)
                        });
            }
            return list;
        }

        public List<WorkspaceLookup> GetGroupLookups()
        {
            var list = new List<WorkspaceLookup>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id, Code || CASE WHEN Name = '' THEN '' ELSE ' — ' || Name END FROM WorkspaceGroups WHERE IsArchived = 0 ORDER BY Code;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) list.Add(new WorkspaceLookup { Id = reader.GetInt32(0), Name = reader.GetString(1) });
            }
            return list;
        }

        public List<WorkspaceLookup> GetPeriodLookups()
        {
            var list = new List<WorkspaceLookup>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT p.Id, p.Name || ' · ' || y.Name FROM WorkspaceStudyPeriods p JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId WHERE p.IsClosed = 0 ORDER BY p.StartDate DESC;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) list.Add(new WorkspaceLookup { Id = reader.GetInt32(0), Name = reader.GetString(1) });
            }
            return list;
        }

        public List<WorkspaceLookup> GetDisciplineLookups()
        {
            var list = new List<WorkspaceLookup>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id, Name FROM WorkspaceDisciplines WHERE IsArchived = 0 ORDER BY Name;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) list.Add(new WorkspaceLookup { Id = reader.GetInt32(0), Name = reader.GetString(1) });
            }
            return list;
        }

        public List<WorkspaceDisciplineRow> GetDisciplines()
        {
            var list = new List<WorkspaceDisciplineRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id, Name, Description FROM WorkspaceDisciplines WHERE IsArchived = 0 ORDER BY Name;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceDisciplineRow { Id = reader.GetInt32(0), Name = reader.GetString(1), Description = reader.GetString(2) });
            }
            return list;
        }

        public List<WorkspaceCategoryRow> GetCategories(int disciplineId)
        {
            var list = new List<WorkspaceCategoryRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id, DisciplineId, Name, CreatedAt FROM WorkspaceCategories WHERE DisciplineId = @discipline AND IsArchived = 0 ORDER BY Name;";
                command.Parameters.AddWithValue("@discipline", disciplineId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceCategoryRow
                        {
                            Id = reader.GetInt32(0),
                            DisciplineId = reader.GetInt32(1),
                            Name = reader.GetString(2),
                            CreatedAt = reader.GetString(3)
                        });
            }
            return list;
        }

        public List<WorkspaceTaskTemplateRow> GetTaskTemplates(int disciplineId, int categoryId)
        {
            var list = new List<WorkspaceTaskTemplateRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT t.Id, t.DisciplineId, IFNULL(t.CategoryId, 0), t.Title,
       IFNULL(c.Name, 'Без категории'), t.DefaultImportance, t.Description
FROM WorkspaceTaskTemplates t
LEFT JOIN WorkspaceCategories c ON c.Id = t.CategoryId
WHERE t.DisciplineId = @discipline AND t.IsArchived = 0
  AND (@category = 0 OR t.CategoryId = @category)
ORDER BY c.Name, t.Title;";
                command.Parameters.AddWithValue("@discipline", disciplineId);
                command.Parameters.AddWithValue("@category", categoryId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceTaskTemplateRow
                        {
                            Id = reader.GetInt32(0),
                            DisciplineId = reader.GetInt32(1),
                            CategoryId = reader.GetInt32(2),
                            Title = reader.GetString(3),
                            CategoryName = reader.GetString(4),
                            DefaultImportance = reader.GetInt32(5),
                            Description = reader.GetString(6)
                        });
            }
            return list;
        }

        public List<WorkspaceJournalRow> GetJournals()
        {
            var list = new List<WorkspaceJournalRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT j.Id, j.DisciplineId, j.GroupId, j.StudyPeriodId,
       d.Name, g.Code, p.Name || ' · ' || y.Name,
       CASE WHEN j.SettingsMode = 1 THEN 'Независимые настройки' ELSE 'Общие настройки' END,
       j.CreatedAt, j.SettingsMode
FROM WorkspaceJournals j
JOIN WorkspaceDisciplines d ON d.Id = j.DisciplineId
JOIN WorkspaceGroups g ON g.Id = j.GroupId
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
WHERE j.IsArchived = 0
ORDER BY j.CreatedAt DESC;";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceJournalRow
                        {
                            Id = reader.GetInt32(0),
                            DisciplineId = reader.GetInt32(1),
                            GroupId = reader.GetInt32(2),
                            StudyPeriodId = reader.GetInt32(3),
                            DisciplineName = reader.GetString(4),
                            GroupCode = reader.GetString(5),
                            PeriodName = reader.GetString(6),
                            SettingsModeText = reader.GetString(7),
                            CreatedAt = reader.GetString(8),
                            IsIndependentSettings = reader.GetInt32(9) == 1
                        });
            }
            return list;
        }

        public string FindStudentId(string fullName)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id FROM WorkspaceStudents WHERE FullName = @name COLLATE NOCASE LIMIT 1;";
                command.Parameters.AddWithValue("@name", fullName);
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        public void CreateGroup(string code, string name)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO WorkspaceGroups(Code, Name, CreatedAt) VALUES(@code, @name, @created);";
                command.Parameters.AddWithValue("@code", code);
                command.Parameters.AddWithValue("@name", name ?? "");
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }

        public void CreateAcademicYear(string name, DateTime start, DateTime end)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO WorkspaceAcademicYears(Name, StartDate, EndDate, CreatedAt) VALUES(@name, @start, @end, @created);";
                command.Parameters.AddWithValue("@name", name);
                command.Parameters.AddWithValue("@start", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }

        public void CreateStudyPeriod(int yearId, string name, DateTime start, DateTime end)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO WorkspaceStudyPeriods(AcademicYearId, Name, StartDate, EndDate, CreatedAt) VALUES(@year, @name, @start, @end, @created);";
                command.Parameters.AddWithValue("@year", yearId);
                command.Parameters.AddWithValue("@name", name);
                command.Parameters.AddWithValue("@start", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }

        public void AddStudentToGroup(string fullName, int groupId, int periodId, bool reuseExisting)
        {
            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                string studentId = null;
                if (reuseExisting)
                {
                    using (var find = connection.CreateCommand())
                    {
                        find.Transaction = transaction;
                        find.CommandText = "SELECT Id FROM WorkspaceStudents WHERE FullName = @name COLLATE NOCASE LIMIT 1;";
                        find.Parameters.AddWithValue("@name", fullName);
                        object value = find.ExecuteScalar();
                        if (value != null && value != DBNull.Value) studentId = Convert.ToString(value, CultureInfo.InvariantCulture);
                    }
                }

                if (String.IsNullOrEmpty(studentId))
                {
                    studentId = Guid.NewGuid().ToString("D");
                    using (var insert = connection.CreateCommand())
                    {
                        insert.Transaction = transaction;
                        insert.CommandText = "INSERT INTO WorkspaceStudents(Id, FullName, CreatedAt) VALUES(@id, @name, @created);";
                        insert.Parameters.AddWithValue("@id", studentId);
                        insert.Parameters.AddWithValue("@name", fullName);
                        insert.Parameters.AddWithValue("@created", Now());
                        insert.ExecuteNonQuery();
                    }
                }

                using (var existing = connection.CreateCommand())
                {
                    existing.Transaction = transaction;
                    existing.CommandText = "SELECT GroupId FROM WorkspaceGroupMemberships WHERE StudentId = @student AND StudyPeriodId = @period;";
                    existing.Parameters.AddWithValue("@student", studentId);
                    existing.Parameters.AddWithValue("@period", periodId);
                    object previousGroup = existing.ExecuteScalar();
                    if (previousGroup != null && previousGroup != DBNull.Value)
                    {
                        int oldGroup = Convert.ToInt32(previousGroup, CultureInfo.InvariantCulture);
                        if (oldGroup == groupId)
                            throw new InvalidOperationException("Этот студент уже добавлен в выбранную группу за данный учебный период.");
                        using (var move = connection.CreateCommand())
                        {
                            move.Transaction = transaction;
                            move.CommandText = "UPDATE WorkspaceGroupMemberships SET GroupId = @group, CreatedAt = @created WHERE StudentId = @student AND StudyPeriodId = @period;";
                            move.Parameters.AddWithValue("@group", groupId);
                            move.Parameters.AddWithValue("@created", Now());
                            move.Parameters.AddWithValue("@student", studentId);
                            move.Parameters.AddWithValue("@period", periodId);
                            move.ExecuteNonQuery();
                        }
                    }
                    else
                    {
                        using (var insertMembership = connection.CreateCommand())
                        {
                            insertMembership.Transaction = transaction;
                            insertMembership.CommandText = "INSERT INTO WorkspaceGroupMemberships(StudentId, GroupId, StudyPeriodId, CreatedAt) VALUES(@student, @group, @period, @created);";
                            insertMembership.Parameters.AddWithValue("@student", studentId);
                            insertMembership.Parameters.AddWithValue("@group", groupId);
                            insertMembership.Parameters.AddWithValue("@period", periodId);
                            insertMembership.Parameters.AddWithValue("@created", Now());
                            insertMembership.ExecuteNonQuery();
                        }
                    }
                }
                transaction.Commit();
            }
        }

        public void CreateDiscipline(string name, string description)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO WorkspaceDisciplines(Name, Description, CreatedAt) VALUES(@name, @description, @created);";
                command.Parameters.AddWithValue("@name", name);
                command.Parameters.AddWithValue("@description", description ?? "");
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }

        public void CreateCategory(int disciplineId, string name)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO WorkspaceCategories(DisciplineId, Name, CreatedAt) VALUES(@discipline, @name, @created);";
                command.Parameters.AddWithValue("@discipline", disciplineId);
                command.Parameters.AddWithValue("@name", name);
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }

        public void CreateTaskTemplate(int disciplineId, int categoryId, string title, string description, int importance)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO WorkspaceTaskTemplates(DisciplineId, CategoryId, Title, Description, DefaultImportance, CreatedAt)
VALUES(@discipline, @category, @title, @description, @importance, @created);";
                command.Parameters.AddWithValue("@discipline", disciplineId);
                command.Parameters.AddWithValue("@category", categoryId > 0 ? (object)categoryId : DBNull.Value);
                command.Parameters.AddWithValue("@title", title);
                command.Parameters.AddWithValue("@description", description ?? "");
                command.Parameters.AddWithValue("@importance", importance);
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }

        public void UpdateTaskTemplateCategory(int templateId, int categoryId)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
UPDATE WorkspaceTaskTemplates
SET CategoryId = @category
WHERE Id = @template
  AND DisciplineId = (SELECT DisciplineId FROM WorkspaceCategories WHERE Id = @category AND IsArchived = 0);";
                command.Parameters.AddWithValue("@category", categoryId);
                command.Parameters.AddWithValue("@template", templateId);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("Шаблон или выбранная категория не найдены либо относятся к разным дисциплинам.");
            }
        }

        public List<WorkspaceJournalStudentRow> GetJournalStudents(int journalId)
        {
            var list = new List<WorkspaceJournalStudentRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT s.Id, s.FullName
FROM WorkspaceJournals j
JOIN WorkspaceGroupMemberships m ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
JOIN WorkspaceStudents s ON s.Id = m.StudentId
WHERE j.Id = @journal AND s.IsArchived = 0
ORDER BY s.FullName;";
                command.Parameters.AddWithValue("@journal", journalId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceJournalStudentRow
                        {
                            StudentId = reader.GetString(0),
                            FullName = reader.GetString(1)
                        });
            }
            return list;
        }

        public List<WorkspaceLookup> GetJournalCategories(int journalId)
        {
            var list = new List<WorkspaceLookup>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT c.Id, c.Name
FROM WorkspaceJournals j
JOIN WorkspaceCategories c ON c.DisciplineId = j.DisciplineId
WHERE j.Id = @journal AND c.IsArchived = 0
ORDER BY c.Name;";
                command.Parameters.AddWithValue("@journal", journalId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceLookup { Id = reader.GetInt32(0), Name = reader.GetString(1) });
            }
            return list;
        }

        public List<WorkspaceTaskTemplateRow> GetJournalTemplates(int journalId)
        {
            var list = new List<WorkspaceTaskTemplateRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT t.Id, t.DisciplineId, IFNULL(t.CategoryId, 0), t.Title,
       IFNULL(c.Name, 'Без категории'), t.DefaultImportance, t.Description
FROM WorkspaceJournals j
JOIN WorkspaceTaskTemplates t ON t.DisciplineId = j.DisciplineId
LEFT JOIN WorkspaceCategories c ON c.Id = t.CategoryId
WHERE j.Id = @journal AND t.IsArchived = 0
ORDER BY c.Name, t.Title;";
                command.Parameters.AddWithValue("@journal", journalId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceTaskTemplateRow
                        {
                            Id = reader.GetInt32(0),
                            DisciplineId = reader.GetInt32(1),
                            CategoryId = reader.GetInt32(2),
                            Title = reader.GetString(3),
                            CategoryName = reader.GetString(4),
                            DefaultImportance = reader.GetInt32(5),
                            Description = reader.GetString(6)
                        });
            }
            return list;
        }

        private Dictionary<int, int> ReadWeights(SqliteConnection connection, string tableName, string filterSql, Action<SqliteCommand> addParameters)
        {
            var result = new Dictionary<int, int>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT CategoryId, WeightPercent FROM " + tableName + " WHERE " + filterSql + ";";
                addParameters(command);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        result[reader.GetInt32(0)] = reader.GetInt32(1);
            }
            return result;
        }

        private void InsertWeight(SqliteConnection connection, string tableName, string keyColumns, string keyValues, int categoryId, int weight, Action<SqliteCommand> addKeyParameters, SqliteTransaction transaction = null)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT OR REPLACE INTO " + tableName +
                    "(" + keyColumns + ", CategoryId, WeightPercent, UpdatedAt) VALUES(" + keyValues + ", @category, @weight, @updated);";
                command.Transaction = transaction;
                addKeyParameters(command);
                command.Parameters.AddWithValue("@category", categoryId);
                command.Parameters.AddWithValue("@weight", weight);
                command.Parameters.AddWithValue("@updated", Now());
                command.ExecuteNonQuery();
            }
        }

        private Dictionary<int, int> EnsureSharedCategoryWeights(SqliteConnection connection, int disciplineId, int periodId, List<WorkspaceLookup> categories)
        {
            var weights = ReadWeights(connection, "WorkspaceSharedCategoryWeights",
                "DisciplineId = @discipline AND StudyPeriodId = @period",
                command =>
                {
                    command.Parameters.AddWithValue("@discipline", disciplineId);
                    command.Parameters.AddWithValue("@period", periodId);
                });

            var active = new HashSet<int>();
            foreach (var category in categories) active.Add(category.Id);
            var activeExistingCount = 0;
            foreach (int id in weights.Keys) if (active.Contains(id)) activeExistingCount++;

            if (activeExistingCount == 0 && categories.Count > 0)
            {
                int baseWeight = 100 / categories.Count;
                int remainder = 100 % categories.Count;
                for (int i = 0; i < categories.Count; i++)
                {
                    int weight = baseWeight + (i < remainder ? 1 : 0);
                    InsertWeight(connection, "WorkspaceSharedCategoryWeights",
                        "DisciplineId, StudyPeriodId", "@discipline, @period", categories[i].Id, weight,
                        command =>
                        {
                            command.Parameters.AddWithValue("@discipline", disciplineId);
                            command.Parameters.AddWithValue("@period", periodId);
                        });
                    weights[categories[i].Id] = weight;
                }
            }
            else
            {
                foreach (var category in categories)
                {
                    if (!weights.ContainsKey(category.Id))
                    {
                        InsertWeight(connection, "WorkspaceSharedCategoryWeights",
                            "DisciplineId, StudyPeriodId", "@discipline, @period", category.Id, 0,
                            command =>
                            {
                                command.Parameters.AddWithValue("@discipline", disciplineId);
                                command.Parameters.AddWithValue("@period", periodId);
                            });
                        weights[category.Id] = 0;
                    }
                }
            }

            return weights;
        }

        public List<WorkspaceCategoryWeightRow> GetJournalCategoryWeights(int journalId)
        {
            int disciplineId;
            int periodId;
            bool independent;
            using (var connection = OpenConnection())
            {
                using (var info = connection.CreateCommand())
                {
                    info.CommandText = "SELECT DisciplineId, StudyPeriodId, SettingsMode FROM WorkspaceJournals WHERE Id = @id AND IsArchived = 0;";
                    info.Parameters.AddWithValue("@id", journalId);
                    using (var reader = info.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("Учебный журнал не найден.");
                        disciplineId = reader.GetInt32(0);
                        periodId = reader.GetInt32(1);
                        independent = reader.GetInt32(2) == 1;
                    }
                }

                List<WorkspaceLookup> categories = GetJournalCategories(journalId);
                Dictionary<int, int> weights;
                if (independent)
                {
                    weights = ReadWeights(connection, "WorkspaceJournalCategoryWeights", "JournalId = @journal",
                        command => command.Parameters.AddWithValue("@journal", journalId));

                    int activeCount = 0;
                    var activeIds = new HashSet<int>();
                    foreach (var category in categories) activeIds.Add(category.Id);
                    foreach (int id in weights.Keys) if (activeIds.Contains(id)) activeCount++;

                    if (activeCount == 0 && categories.Count > 0)
                    {
                        var shared = EnsureSharedCategoryWeights(connection, disciplineId, periodId, categories);
                        foreach (var category in categories)
                        {
                            int value = shared.ContainsKey(category.Id) ? shared[category.Id] : 0;
                            InsertWeight(connection, "WorkspaceJournalCategoryWeights",
                                "JournalId", "@journal", category.Id, value,
                                command => command.Parameters.AddWithValue("@journal", journalId));
                            weights[category.Id] = value;
                        }
                    }
                    else
                    {
                        foreach (var category in categories)
                        {
                            if (!weights.ContainsKey(category.Id))
                            {
                                InsertWeight(connection, "WorkspaceJournalCategoryWeights",
                                    "JournalId", "@journal", category.Id, 0,
                                    command => command.Parameters.AddWithValue("@journal", journalId));
                                weights[category.Id] = 0;
                            }
                        }
                    }
                }
                else
                {
                    weights = EnsureSharedCategoryWeights(connection, disciplineId, periodId, categories);
                }

                var result = new List<WorkspaceCategoryWeightRow>();
                foreach (var category in categories)
                    result.Add(new WorkspaceCategoryWeightRow
                    {
                        CategoryId = category.Id,
                        CategoryName = category.Name,
                        WeightPercent = weights.ContainsKey(category.Id) ? weights[category.Id] : 0
                    });
                return result;
            }
        }

        public void SaveJournalCategoryWeights(int journalId, IList<WorkspaceCategoryWeightRow> values)
        {
            if (values == null || values.Count == 0)
                throw new InvalidOperationException("В дисциплине пока нет категорий. Сначала создайте категории в библиотеке.");

            int total = 0;
            foreach (var value in values)
            {
                if (value.WeightPercent < 0 || value.WeightPercent > 100)
                    throw new InvalidOperationException("Вес каждой категории должен находиться от 0 до 100%.");
                total += value.WeightPercent;
            }
            if (total != 100)
                throw new InvalidOperationException("Сумма весов категорий должна составлять ровно 100%. Сейчас: " + total + "%.");

            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                int disciplineId;
                int periodId;
                bool independent;
                using (var info = connection.CreateCommand())
                {
                    info.Transaction = transaction;
                    info.CommandText = "SELECT DisciplineId, StudyPeriodId, SettingsMode FROM WorkspaceJournals WHERE Id = @id;";
                    info.Parameters.AddWithValue("@id", journalId);
                    using (var reader = info.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("Учебный журнал не найден.");
                        disciplineId = reader.GetInt32(0);
                        periodId = reader.GetInt32(1);
                        independent = reader.GetInt32(2) == 1;
                    }
                }

                var categories = new HashSet<int>();
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "SELECT Id FROM WorkspaceCategories WHERE DisciplineId = @discipline AND IsArchived = 0;";
                    command.Parameters.AddWithValue("@discipline", disciplineId);
                    using (var reader = command.ExecuteReader())
                        while (reader.Read()) categories.Add(reader.GetInt32(0));
                }

                var suppliedCategoryIds = new HashSet<int>();
                foreach (var value in values)
                {
                    if (!categories.Contains(value.CategoryId))
                        throw new InvalidOperationException("Одна из категорий больше не относится к этой дисциплине.");
                    if (!suppliedCategoryIds.Add(value.CategoryId))
                        throw new InvalidOperationException("Одна и та же категория указана несколько раз.");
                }
                if (suppliedCategoryIds.Count != categories.Count)
                    throw new InvalidOperationException("Нужно указать вес для каждой активной категории дисциплины.");

                string table = independent ? "WorkspaceJournalCategoryWeights" : "WorkspaceSharedCategoryWeights";
                using (var delete = connection.CreateCommand())
                {
                    delete.Transaction = transaction;
                    delete.CommandText = independent
                        ? "DELETE FROM WorkspaceJournalCategoryWeights WHERE JournalId = @journal;"
                        : "DELETE FROM WorkspaceSharedCategoryWeights WHERE DisciplineId = @discipline AND StudyPeriodId = @period;";
                    if (independent) delete.Parameters.AddWithValue("@journal", journalId);
                    else
                    {
                        delete.Parameters.AddWithValue("@discipline", disciplineId);
                        delete.Parameters.AddWithValue("@period", periodId);
                    }
                    delete.ExecuteNonQuery();
                }

                foreach (var value in values)
                {
                    InsertWeight(connection, table,
                        independent ? "JournalId" : "DisciplineId, StudyPeriodId",
                        independent ? "@journal" : "@discipline, @period",
                        value.CategoryId, value.WeightPercent,
                        command =>
                        {
                            if (independent) command.Parameters.AddWithValue("@journal", journalId);
                            else
                            {
                                command.Parameters.AddWithValue("@discipline", disciplineId);
                                command.Parameters.AddWithValue("@period", periodId);
                            }
                        },
                        transaction);
                }
                transaction.Commit();
            }
        }

        public List<WorkspaceAssignmentRow> GetJournalAssignments(int journalId, string studentId)
        {
            var list = new List<WorkspaceAssignmentRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT a.Id, a.StudentId, s.FullName, a.CategoryId, c.Name, a.TitleSnapshot,
       a.Importance, IFNULL(a.DueDate, ''), selected.Grade,
       (SELECT COUNT(*) FROM WorkspaceTaskAttempts allAttempts WHERE allAttempts.AssignedTaskId = a.Id),
       IFNULL(selected.AttemptNumber, 0)
FROM WorkspaceAssignedTasks a
JOIN WorkspaceStudents s ON s.Id = a.StudentId
JOIN WorkspaceCategories c ON c.Id = a.CategoryId
LEFT JOIN WorkspaceTaskAttempts selected ON selected.Id = a.SelectedAttemptId AND selected.AssignedTaskId = a.Id
WHERE a.JournalId = @journal AND (@student IS NULL OR a.StudentId = @student)
ORDER BY s.FullName, c.Name, a.CreatedAt, a.TitleSnapshot;";
                command.Parameters.AddWithValue("@journal", journalId);
                command.Parameters.AddWithValue("@student", (object)studentId ?? DBNull.Value);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceAssignmentRow
                        {
                            Id = reader.GetInt32(0),
                            StudentId = reader.GetString(1),
                            StudentName = reader.GetString(2),
                            CategoryId = reader.GetInt32(3),
                            CategoryName = reader.GetString(4),
                            TaskTitle = reader.GetString(5),
                            Importance = reader.GetInt32(6),
                            DueDate = reader.GetString(7),
                            SelectedGrade = reader.IsDBNull(8) ? (int?)null : reader.GetInt32(8),
                            AttemptCount = reader.GetInt32(9),
                            SelectedAttemptNumber = reader.GetInt32(10)
                        });
            }
            return list;
        }

        public List<WorkspaceStudentAssessmentSummary> GetJournalStudentSummaries(int journalId)
        {
            var students = GetJournalStudents(journalId);
            var weights = GetJournalCategoryWeights(journalId);
            var weightMap = new Dictionary<int, int>();
            foreach (var weight in weights) weightMap[weight.CategoryId] = weight.WeightPercent;
            var assignments = GetJournalAssignments(journalId, null);

            var result = new List<WorkspaceStudentAssessmentSummary>();
            foreach (var student in students)
            {
                var studentTasks = assignments.FindAll(a => a.StudentId == student.StudentId);
                var categoryNumerators = new Dictionary<int, decimal>();
                var categoryDenominators = new Dictionary<int, decimal>();
                int graded = 0;

                foreach (var task in studentTasks)
                {
                    if (!task.SelectedGrade.HasValue || task.Importance <= 0) continue;
                    decimal importance = task.Importance;
                    if (!categoryNumerators.ContainsKey(task.CategoryId))
                    {
                        categoryNumerators[task.CategoryId] = 0m;
                        categoryDenominators[task.CategoryId] = 0m;
                    }
                    categoryNumerators[task.CategoryId] += task.SelectedGrade.Value * importance;
                    categoryDenominators[task.CategoryId] += importance;
                    graded++;
                }

                decimal weightedTotal = 0m;
                decimal availableCategoryWeight = 0m;
                foreach (var pair in categoryNumerators)
                {
                    int categoryWeight = weightMap.ContainsKey(pair.Key) ? weightMap[pair.Key] : 0;
                    if (categoryWeight <= 0 || categoryDenominators[pair.Key] <= 0) continue;
                    decimal categoryAverage = pair.Value / categoryDenominators[pair.Key];
                    weightedTotal += categoryAverage * categoryWeight;
                    availableCategoryWeight += categoryWeight;
                }

                string averageText = availableCategoryWeight > 0
                    ? (weightedTotal / availableCategoryWeight).ToString("0.00", CultureInfo.CurrentCulture)
                    : "—";
                result.Add(new WorkspaceStudentAssessmentSummary
                {
                    StudentId = student.StudentId,
                    FullName = student.FullName,
                    CurrentAverageText = averageText,
                    GradedTasks = graded,
                    AssignedTasks = studentTasks.Count,
                    CoverageText = availableCategoryWeight.ToString("0") + "%"
                });
            }
            return result;
        }

        public void AssignTaskToStudents(int journalId, int categoryId, int? templateId, string title, string description,
            int importance, DateTime? dueDate, IList<string> studentIds, bool saveToLibrary)
        {
            if (String.IsNullOrWhiteSpace(title)) throw new InvalidOperationException("Укажите название задания.");
            if (importance < 1 || importance > 100) throw new InvalidOperationException("Важность задания должна быть от 1 до 100.");
            if (studentIds == null || studentIds.Count == 0) throw new InvalidOperationException("Выберите хотя бы одного студента.");
            if (categoryId <= 0) throw new InvalidOperationException("Выберите категорию задания.");

            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                int disciplineId;
                int groupId;
                int periodId;
                using (var journalCommand = connection.CreateCommand())
                {
                    journalCommand.Transaction = transaction;
                    journalCommand.CommandText = "SELECT DisciplineId, GroupId, StudyPeriodId FROM WorkspaceJournals WHERE Id = @journal AND IsArchived = 0;";
                    journalCommand.Parameters.AddWithValue("@journal", journalId);
                    using (var reader = journalCommand.ExecuteReader())
                    {
                        if (!reader.Read()) throw new InvalidOperationException("Учебный журнал не найден или архивирован.");
                        disciplineId = reader.GetInt32(0);
                        groupId = reader.GetInt32(1);
                        periodId = reader.GetInt32(2);
                    }
                }

                using (var categoryCommand = connection.CreateCommand())
                {
                    categoryCommand.Transaction = transaction;
                    categoryCommand.CommandText = "SELECT COUNT(*) FROM WorkspaceCategories WHERE Id = @category AND DisciplineId = @discipline AND IsArchived = 0;";
                    categoryCommand.Parameters.AddWithValue("@category", categoryId);
                    categoryCommand.Parameters.AddWithValue("@discipline", disciplineId);
                    if (Convert.ToInt32(categoryCommand.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                        throw new InvalidOperationException("Выбранная категория не относится к дисциплине этого журнала.");
                }

                if (saveToLibrary)
                {
                    using (var templateCommand = connection.CreateCommand())
                    {
                        templateCommand.Transaction = transaction;
                        templateCommand.CommandText = @"INSERT INTO WorkspaceTaskTemplates(DisciplineId, CategoryId, Title, Description, DefaultImportance, CreatedAt)
VALUES(@discipline, @category, @title, @description, @importance, @created);";
                        templateCommand.Parameters.AddWithValue("@discipline", disciplineId);
                        templateCommand.Parameters.AddWithValue("@category", categoryId);
                        templateCommand.Parameters.AddWithValue("@title", title.Trim());
                        templateCommand.Parameters.AddWithValue("@description", description ?? "");
                        templateCommand.Parameters.AddWithValue("@importance", importance);
                        templateCommand.Parameters.AddWithValue("@created", Now());
                        templateCommand.ExecuteNonQuery();
                    }
                    using (var idCommand = connection.CreateCommand())
                    {
                        idCommand.Transaction = transaction;
                        idCommand.CommandText = "SELECT last_insert_rowid();";
                        templateId = Convert.ToInt32(idCommand.ExecuteScalar(), CultureInfo.InvariantCulture);
                    }
                }
                else if (templateId.HasValue)
                {
                    using (var templateCheck = connection.CreateCommand())
                    {
                        templateCheck.Transaction = transaction;
                        templateCheck.CommandText = "SELECT COUNT(*) FROM WorkspaceTaskTemplates WHERE Id = @id AND DisciplineId = @discipline;";
                        templateCheck.Parameters.AddWithValue("@id", templateId.Value);
                        templateCheck.Parameters.AddWithValue("@discipline", disciplineId);
                        if (Convert.ToInt32(templateCheck.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                            throw new InvalidOperationException("Выбранный шаблон не относится к дисциплине этого журнала.");
                    }
                }

                var uniqueStudents = new HashSet<string>(studentIds);
                string batchId = Guid.NewGuid().ToString("D");
                foreach (string studentId in uniqueStudents)
                {
                    using (var memberCheck = connection.CreateCommand())
                    {
                        memberCheck.Transaction = transaction;
                        memberCheck.CommandText = "SELECT COUNT(*) FROM WorkspaceGroupMemberships WHERE StudentId = @student AND GroupId = @group AND StudyPeriodId = @period;";
                        memberCheck.Parameters.AddWithValue("@student", studentId);
                        memberCheck.Parameters.AddWithValue("@group", groupId);
                        memberCheck.Parameters.AddWithValue("@period", periodId);
                        if (Convert.ToInt32(memberCheck.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                            throw new InvalidOperationException("Один из выбранных студентов не состоит в группе этого журнала.");
                    }

                    using (var insert = connection.CreateCommand())
                    {
                        insert.Transaction = transaction;
                        insert.CommandText = @"INSERT INTO WorkspaceAssignedTasks
(BatchId, JournalId, StudentId, TemplateId, CategoryId, TitleSnapshot, DescriptionSnapshot, Importance, DueDate, CreatedAt)
VALUES(@batch, @journal, @student, @template, @category, @title, @description, @importance, @due, @created);";
                        insert.Parameters.AddWithValue("@batch", batchId);
                        insert.Parameters.AddWithValue("@journal", journalId);
                        insert.Parameters.AddWithValue("@student", studentId);
                        insert.Parameters.AddWithValue("@template", templateId.HasValue ? (object)templateId.Value : DBNull.Value);
                        insert.Parameters.AddWithValue("@category", categoryId);
                        insert.Parameters.AddWithValue("@title", title.Trim());
                        insert.Parameters.AddWithValue("@description", description ?? "");
                        insert.Parameters.AddWithValue("@importance", importance);
                        insert.Parameters.AddWithValue("@due", dueDate.HasValue ? (object)dueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : DBNull.Value);
                        insert.Parameters.AddWithValue("@created", Now());
                        insert.ExecuteNonQuery();
                    }
                }
                transaction.Commit();
            }
        }

        public int AddTaskAttempt(int assignedTaskId, DateTime submittedAt, int? grade, string feedback)
        {
            if (grade.HasValue && (grade.Value < 0 || grade.Value > 10))
                throw new InvalidOperationException("Оценка должна быть целым числом от 0 до 10.");

            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                int nextNumber;
                using (var number = connection.CreateCommand())
                {
                    number.Transaction = transaction;
                    number.CommandText = "SELECT COALESCE(MAX(AttemptNumber), 0) + 1 FROM WorkspaceTaskAttempts WHERE AssignedTaskId = @id;";
                    number.Parameters.AddWithValue("@id", assignedTaskId);
                    nextNumber = Convert.ToInt32(number.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                using (var insert = connection.CreateCommand())
                {
                    insert.Transaction = transaction;
                    insert.CommandText = @"INSERT INTO WorkspaceTaskAttempts(AssignedTaskId, AttemptNumber, SubmittedAt, Grade, Feedback, CreatedAt)
VALUES(@assignment, @number, @submitted, @grade, @feedback, @created);";
                    insert.Parameters.AddWithValue("@assignment", assignedTaskId);
                    insert.Parameters.AddWithValue("@number", nextNumber);
                    insert.Parameters.AddWithValue("@submitted", submittedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    insert.Parameters.AddWithValue("@grade", grade.HasValue ? (object)grade.Value : DBNull.Value);
                    insert.Parameters.AddWithValue("@feedback", feedback ?? "");
                    insert.Parameters.AddWithValue("@created", Now());
                    insert.ExecuteNonQuery();
                }

                using (var id = connection.CreateCommand())
                {
                    id.Transaction = transaction;
                    id.CommandText = "SELECT last_insert_rowid();";
                    int attemptId = Convert.ToInt32(id.ExecuteScalar(), CultureInfo.InvariantCulture);
                    transaction.Commit();
                    return attemptId;
                }
            }
        }

        public List<WorkspaceAttemptRow> GetTaskAttempts(int assignedTaskId)
        {
            var list = new List<WorkspaceAttemptRow>();
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT a.Id, a.AttemptNumber, a.SubmittedAt, a.Grade, a.Feedback,
       CASE WHEN t.SelectedAttemptId = a.Id THEN 1 ELSE 0 END
FROM WorkspaceTaskAttempts a
JOIN WorkspaceAssignedTasks t ON t.Id = a.AssignedTaskId
WHERE a.AssignedTaskId = @assignment
ORDER BY a.AttemptNumber;";
                command.Parameters.AddWithValue("@assignment", assignedTaskId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        list.Add(new WorkspaceAttemptRow
                        {
                            Id = reader.GetInt32(0),
                            AttemptNumber = reader.GetInt32(1),
                            SubmittedAt = reader.GetString(2),
                            Grade = reader.IsDBNull(3) ? (int?)null : reader.GetInt32(3),
                            Feedback = reader.GetString(4),
                            IsSelected = reader.GetInt32(5) == 1
                        });
            }
            return list;
        }

        public void UpdateTaskAttemptGrade(int attemptId, int grade, string feedback)
        {
            if (grade < 0 || grade > 10) throw new InvalidOperationException("Оценка должна быть целым числом от 0 до 10.");
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE WorkspaceTaskAttempts SET Grade = @grade, Feedback = @feedback WHERE Id = @id;";
                command.Parameters.AddWithValue("@grade", grade);
                command.Parameters.AddWithValue("@feedback", feedback ?? "");
                command.Parameters.AddWithValue("@id", attemptId);
                if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("Попытка не найдена.");
            }
        }

        public void SelectTaskAttempt(int assignedTaskId, int attemptId)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
UPDATE WorkspaceAssignedTasks
SET SelectedAttemptId = @attempt
WHERE Id = @assignment
  AND EXISTS (
      SELECT 1 FROM WorkspaceTaskAttempts a
      WHERE a.Id = @attempt AND a.AssignedTaskId = @assignment AND a.Grade IS NOT NULL
  );";
                command.Parameters.AddWithValue("@attempt", attemptId);
                command.Parameters.AddWithValue("@assignment", assignedTaskId);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("Выбранная попытка не найдена или в ней ещё не выставлена оценка.");
            }
        }

        public void CreateJournal(int disciplineId, int groupId, int periodId, bool independentSettings)
        {
            using (var connection = OpenConnection())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"INSERT INTO WorkspaceJournals(DisciplineId, GroupId, StudyPeriodId, SettingsMode, CreatedAt)
VALUES(@discipline, @group, @period, @mode, @created);";
                command.Parameters.AddWithValue("@discipline", disciplineId);
                command.Parameters.AddWithValue("@group", groupId);
                command.Parameters.AddWithValue("@period", periodId);
                command.Parameters.AddWithValue("@mode", independentSettings ? 1 : 0);
                command.Parameters.AddWithValue("@created", Now());
                command.ExecuteNonQuery();
            }
        }
    }
}

namespace StudentPerformancePredictor.Models
{
    internal sealed class WorkspaceSummary
    {
        public int Groups { get; set; }
        public int Students { get; set; }
        public int Disciplines { get; set; }
        public int Journals { get; set; }
    }

    internal sealed class WorkspaceLookup
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public override string ToString() { return Name; }
    }

    internal sealed class WorkspaceGroupRow
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public int StudentCount { get; set; }
    }

    internal sealed class WorkspaceMembershipRow
    {
        public string StudentId { get; set; }
        public int GroupId { get; set; }
        public string FullName { get; set; }
        public string PeriodName { get; set; }
        public string CreatedAt { get; set; }
    }

    internal sealed class WorkspaceYearRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string StartDate { get; set; }
        public string EndDate { get; set; }
    }

    internal sealed class WorkspacePeriodRow
    {
        public int Id { get; set; }
        public int AcademicYearId { get; set; }
        public string YearName { get; set; }
        public string Name { get; set; }
        public string StartDate { get; set; }
        public string EndDate { get; set; }
        public string IsClosedText { get; set; }
    }

    internal sealed class WorkspaceDisciplineRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
    }

    internal sealed class WorkspaceCategoryRow
    {
        public int Id { get; set; }
        public int DisciplineId { get; set; }
        public string Name { get; set; }
        public string CreatedAt { get; set; }
    }

    internal sealed class WorkspaceTaskTemplateRow
    {
        public int Id { get; set; }
        public int DisciplineId { get; set; }
        public int CategoryId { get; set; }
        public string Title { get; set; }
        public string CategoryName { get; set; }
        public int DefaultImportance { get; set; }
        public string Description { get; set; }
    }

    internal sealed class WorkspaceJournalRow
    {
        public int Id { get; set; }
        public int DisciplineId { get; set; }
        public int GroupId { get; set; }
        public int StudyPeriodId { get; set; }
        public string DisciplineName { get; set; }
        public string GroupCode { get; set; }
        public string PeriodName { get; set; }
        public string SettingsModeText { get; set; }
        public string CreatedAt { get; set; }
        public bool IsIndependentSettings { get; set; }
    }

    internal sealed class WorkspaceJournalStudentRow
    {
        public string StudentId { get; set; }
        public string FullName { get; set; }
        public override string ToString() { return FullName; }
    }

    internal sealed class WorkspaceCategoryWeightRow
    {
        public int CategoryId { get; set; }
        public string CategoryName { get; set; }
        public int WeightPercent { get; set; }
    }

    internal sealed class WorkspaceAssignmentRow
    {
        public int Id { get; set; }
        public string StudentId { get; set; }
        public string StudentName { get; set; }
        public int CategoryId { get; set; }
        public string CategoryName { get; set; }
        public string TaskTitle { get; set; }
        public int Importance { get; set; }
        public string DueDate { get; set; }
        public int? SelectedGrade { get; set; }
        public int AttemptCount { get; set; }
        public int SelectedAttemptNumber { get; set; }
        public string SelectedGradeText { get { return SelectedGrade.HasValue ? SelectedGrade.Value.ToString(CultureInfo.CurrentCulture) : "—"; } }
    }

    internal sealed class WorkspaceAttemptRow
    {
        public int Id { get; set; }
        public int AttemptNumber { get; set; }
        public string SubmittedAt { get; set; }
        public int? Grade { get; set; }
        public string GradeText { get { return Grade.HasValue ? Grade.Value.ToString(CultureInfo.CurrentCulture) : "Не оценено"; } }
        public string Feedback { get; set; }
        public bool IsSelected { get; set; }
        public string SelectedText { get { return IsSelected ? "Учитывается" : ""; } }
    }

    internal sealed class WorkspaceStudentAssessmentSummary
    {
        public string StudentId { get; set; }
        public string FullName { get; set; }
        public string CurrentAverageText { get; set; }
        public int GradedTasks { get; set; }
        public int AssignedTasks { get; set; }
        public string CoverageText { get; set; }
    }
}
