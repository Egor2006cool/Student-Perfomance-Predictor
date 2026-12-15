using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Globalization;
using ClosedXML.Excel;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    // Резолвер шрифтов Windows для PdfSharp.
    // Для кириллицы используется Arial, установленный в Windows.
    public class WindowsFontResolver : IFontResolver
    {
        private readonly string _fontsFolder =
            Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

        public string DefaultFontName => "arial";

        public FontResolverInfo ResolveTypeface(
            string familyName, bool isBold, bool isItalic)
        {
            string name = (familyName ?? string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();

            if (name == "arial" || name == "helvetica" || name.Length == 0)
            {
                if (isBold && isItalic) return new FontResolverInfo("arialbi");
                if (isBold) return new FontResolverInfo("arialbd");
                if (isItalic) return new FontResolverInfo("ariali");
                return new FontResolverInfo("arial");
            }

            // Для остальных семейств используем Arial, чтобы отчёт
            // не зависел от наличия конкретного шрифта на компьютере.
            if (isBold && isItalic) return new FontResolverInfo("arialbi");
            if (isBold) return new FontResolverInfo("arialbd");
            if (isItalic) return new FontResolverInfo("ariali");
            return new FontResolverInfo("arial");
        }

        public byte[] GetFont(string faceName)
        {
            string path = Path.Combine(_fontsFolder, faceName + ".ttf");
            if (File.Exists(path))
                return File.ReadAllBytes(path);

            // Запасной вариант: обычный Arial.
            string fallback = Path.Combine(_fontsFolder, "arial.ttf");
            if (File.Exists(fallback))
                return File.ReadAllBytes(fallback);

            throw new FileNotFoundException(
                "Не найден шрифт Arial. Проверьте, что Arial установлен в Windows.",
                fallback);
        }
    }

    public class ExportService
    {
        private const int BlueR = 41;
        private const int BlueG = 98;
        private const int BlueB = 163;

        public ExportService()
        {
            // PdfSharp требует зарегистрировать резолвер до создания XFont.
            if (GlobalFontSettings.FontResolver == null)
                GlobalFontSettings.FontResolver = new WindowsFontResolver();
        }

        // Совместимость с прежними вызовами: отчёт формируется без фактической оценки,
        // если сохранённая запись истории не передана.
        public void ExportToExcel(
            StudentInput student,
            PredictionResult result,
            List<Recommendation> recommendations,
            string filePath)
        {
            ExportToExcel(student, result, recommendations, null, filePath);
        }

        // Экспорт отчёта с привязкой к сохранённой записи истории.
        // Если фактическая оценка уже внесена, в отчёт также попадают отклонение и дата внесения.
        public void ExportToExcel(
            StudentInput student,
            PredictionResult result,
            List<Recommendation> recommendations,
            StudentRecord savedRecord,
            string filePath)
        {
            ValidateArguments(student, result, filePath);
            ValidateSavedRecord(result, savedRecord);

            List<Recommendation> orderedRecommendations =
                PrepareRecommendations(recommendations);

            using (var workbook = new XLWorkbook())
            {
                // Лист 1. Исходные данные и результат прогноза.
                var ws = workbook.Worksheets.Add("Данные и прогноз");
                ws.Style.Font.FontName = "Arial";
                ws.Style.Font.FontSize = 10;

                ws.Cell(1, 1).Value = "ОТЧЁТ ОБ УСПЕВАЕМОСТИ СТУДЕНТА";
                ws.Range(1, 1, 1, 3).Merge();
                ws.Cell(1, 1).Style.Font.Bold = true;
                ws.Cell(1, 1).Style.Font.FontSize = 16;
                ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromColor(
                    Color.FromArgb(BlueR, BlueG, BlueB));
                ws.Row(1).Height = 28;

                DateTime reportDate = DateTime.Now;
                ws.Cell(2, 1).Value = "Дата формирования:";
                ws.Cell(2, 2).Value = reportDate;
                ws.Cell(2, 2).Style.DateFormat.Format = "dd.MM.yyyy HH:mm";
                ws.Range(2, 2, 2, 3).Merge();
                ws.Cell(2, 1).Style.Font.Italic = true;
                ws.Cell(2, 2).Style.Font.Italic = true;

                ws.Cell(3, 1).Value = "Студент:";
                ws.Cell(3, 2).SetValue(SafeStudentName(student));
                ws.Range(3, 2, 3, 3).Merge();
                ws.Cell(3, 1).Style.Font.Bold = true;
                ws.Cell(3, 2).Style.Font.Bold = true;

                ws.Cell(4, 1).Value = "Метод прогнозирования:";
                ws.Cell(4, 2).Value = GetAlgorithmName(result.Algorithm);
                ws.Range(4, 2, 4, 3).Merge();
                ws.Cell(4, 1).Style.Font.Bold = true;
                ws.Cell(4, 2).Style.Font.Bold = true;

                ws.Cell(5, 1).Value = "Показатель";
                ws.Cell(5, 2).Value = "Значение";
                ws.Cell(5, 3).Value = "Учитывается в прогнозе";
                StyleExcelHeader(ws.Range(5, 1, 5, 3));

                List<ReportDataRow> dataRows = BuildDataRows(student);
                int firstDataRow = 6;

                for (int i = 0; i < dataRows.Count; i++)
                {
                    int row = firstDataRow + i;
                    ReportDataRow item = dataRows[i];

                    ws.Cell(row, 1).Value = item.Label;
                    if (item.IsMissing)
                    {
                        ws.Cell(row, 2).Value = "—";
                        ws.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    }
                    else
                    {
                        ws.Cell(row, 2).Value = item.Value;
                        ws.Cell(row, 2).Style.NumberFormat.Format = item.NumberFormat;
                    }
                    ws.Cell(row, 3).Value = item.Used;

                    if (i % 2 == 0)
                    {
                        ws.Range(row, 1, row, 3).Style.Fill.BackgroundColor =
                            XLColor.FromColor(Color.FromArgb(240, 245, 255));
                    }

                    ws.Row(row).Height = 21;
                }

                int forecastRow = firstDataRow + dataRows.Count + 1;
                ws.Cell(forecastRow, 1).Value = "ПРОГНОЗИРУЕМЫЙ БАЛЛ (ИЗ 10)";
                ws.Cell(forecastRow, 2).Value = GetExcelDisplayPredictedGpa(result.PredictedGPA);
                ws.Cell(forecastRow, 2).Style.NumberFormat.Format = "0.0";
                ws.Cell(forecastRow, 1).Style.Font.Bold = true;
                ws.Cell(forecastRow, 2).Style.Font.Bold = true;
                ws.Cell(forecastRow, 1).Style.Font.FontSize = 12;
                ws.Cell(forecastRow, 2).Style.Font.FontSize = 15;
                ws.Range(forecastRow, 1, forecastRow, 3).Style.Fill.BackgroundColor =
                    GetExcelGpaColor(result.PredictedGPA);
                ws.Row(forecastRow).Height = 30;

                ws.Cell(forecastRow + 1, 1).Value =
                    "Прогноз является оценкой модели, а не гарантированной итоговой оценкой студента.";
                ws.Range(forecastRow + 1, 1, forecastRow + 1, 3).Merge();
                ws.Cell(forecastRow + 1, 1).Style.Font.Italic = true;
                ws.Cell(forecastRow + 1, 1).Style.Font.FontColor = XLColor.FromColor(Color.DarkGray);
                ws.Cell(forecastRow + 1, 1).Style.Alignment.WrapText = true;
                ws.Row(forecastRow + 1).Height = 30;

                int actualSectionNextRow = WriteExcelActualGradeSection(
                    ws, forecastRow + 3, savedRecord, result);

                int metricsTitleRow = actualSectionNextRow + 1;
                ws.Cell(metricsTitleRow, 1).Value = "ПОКАЗАТЕЛИ КАЧЕСТВА МОДЕЛИ: " + GetAlgorithmName(result.Algorithm).ToUpper();
                ws.Range(metricsTitleRow, 1, metricsTitleRow, 3).Merge();
                ws.Cell(metricsTitleRow, 1).Style.Font.Bold = true;
                ws.Cell(metricsTitleRow, 1).Style.Font.FontSize = 12;

                int metricsHeaderRow = metricsTitleRow + 1;
                ws.Cell(metricsHeaderRow, 1).Value = "Метрика";
                ws.Cell(metricsHeaderRow, 2).Value = "Значение";
                ws.Cell(metricsHeaderRow, 3).Value = "Как интерпретировать";
                StyleExcelHeader(ws.Range(metricsHeaderRow, 1, metricsHeaderRow, 3));

                AddMetricRow(ws, metricsHeaderRow + 1, "R²",
                    result.ModelR2,
                    "Коэффициент детерминации. Чем ближе к 1, тем лучше; отрицательное значение возможно.");
                AddMetricRow(ws, metricsHeaderRow + 2, "MAE",
                    result.ModelMAE,
                    "Средняя абсолютная ошибка прогноза, в баллах.");
                AddMetricRow(ws, metricsHeaderRow + 3, "RMSE",
                    result.ModelRMSE,
                    "Среднеквадратичная ошибка; сильнее учитывает крупные ошибки, в баллах.");

                int noteRow = metricsHeaderRow + 5;
                ws.Cell(noteRow, 1).Value =
                    MetricsNoticeText;
                ws.Range(noteRow, 1, noteRow, 3).Merge();
                ws.Cell(noteRow, 1).Style.Alignment.WrapText = true;
                ws.Cell(noteRow, 1).Style.Font.Italic = true;
                ws.Cell(noteRow, 1).Style.Font.FontColor = XLColor.FromColor(Color.DarkGray);
                ws.Row(noteRow).Height = 50;

                ws.Column(1).Width = 39;
                ws.Column(2).Width = 22;
                ws.Column(3).Width = 58;
                ws.Column(1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws.Column(2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws.Column(3).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws.Column(3).Style.Alignment.WrapText = true;
                ws.Range(5, 1, firstDataRow + dataRows.Count - 1, 3).SetAutoFilter();
                ws.SheetView.FreezeRows(5);

                // Лист 2. Список рекомендаций с приоритетами.
                var ws2 = workbook.Worksheets.Add("Рекомендации");
                ws2.Style.Font.FontName = "Arial";
                ws2.Style.Font.FontSize = 10;

                ws2.Cell(1, 1).Value = "РЕКОМЕНДАЦИИ ДЛЯ СТУДЕНТА";
                ws2.Range(1, 1, 1, 3).Merge();
                ws2.Cell(1, 1).Style.Font.Bold = true;
                ws2.Cell(1, 1).Style.Font.FontSize = 16;
                ws2.Cell(1, 1).Style.Font.FontColor = XLColor.FromColor(
                    Color.FromArgb(BlueR, BlueG, BlueB));
                ws2.Row(1).Height = 28;

                int criticalCount;
                int importantCount;
                int suggestionCount;
                CountRecommendations(orderedRecommendations,
                    out criticalCount, out importantCount, out suggestionCount);

                ws2.Cell(2, 1).Value = "Критично: " + criticalCount;
                ws2.Cell(2, 2).Value = "Важно: " + importantCount;
                ws2.Cell(2, 3).Value = "Совет: " + suggestionCount;
                ws2.Row(2).Style.Font.Bold = true;

                int recommendationRow = 4;
                List<Recommendation> academicRecommendations =
                    GetRecommendationsBySection(orderedRecommendations,
                        RecommendationSection.Academic);
                List<Recommendation> portfolioRecommendations =
                    GetRecommendationsBySection(orderedRecommendations,
                        RecommendationSection.Portfolio);

                recommendationRow = WriteExcelRecommendationGroup(
                    ws2, recommendationRow, "УЧЕБНЫЕ РЕКОМЕНДАЦИИ",
                    academicRecommendations,
                    "По текущим данным отдельные учебные рекомендации не сформированы.");

                recommendationRow += 1;
                recommendationRow = WriteExcelRecommendationGroup(
                    ws2, recommendationRow, "РАЗВИТИЕ ПОРТФОЛИО",
                    portfolioRecommendations,
                    "Дополнительные предложения по развитию портфолио не сформированы.");

                ws2.Column(1).Width = 17;
                ws2.Column(2).Width = 27;
                ws2.Column(3).Width = 78;
                ws2.Column(3).Style.Alignment.WrapText = true;
                ws2.Column(1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws2.Column(2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws2.Column(3).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws2.SheetView.FreezeRows(3);

                PrepareOutputDirectory(filePath);
                workbook.SaveAs(filePath);
            }
        }

        // Совместимость с прежними вызовами экспорта PDF.
        public void ExportToPdf(
            StudentInput student,
            PredictionResult result,
            List<Recommendation> recommendations,
            string filePath)
        {
            ExportToPdf(student, result, recommendations, null, filePath);
        }

        // Экспорт PDF с фактическим результатом для выбранной записи истории.
        public void ExportToPdf(
            StudentInput student,
            PredictionResult result,
            List<Recommendation> recommendations,
            StudentRecord savedRecord,
            string filePath)
        {
            ValidateArguments(student, result, filePath);
            ValidateSavedRecord(result, savedRecord);

            List<Recommendation> orderedRecommendations =
                PrepareRecommendations(recommendations);
            DateTime reportDate = DateTime.Now;
            string studentName = SafeStudentName(student);

            var document = new PdfDocument();
            document.Info.Title = "Отчёт об успеваемости: " + studentName;
            document.Info.Subject = "Прогноз успеваемости и рекомендации";

            XFont fontTitle = new XFont("arial", 17, XFontStyleEx.Bold);
            XFont fontH2 = new XFont("arial", 12, XFontStyleEx.Bold);
            XFont fontNormal = new XFont("arial", 9, XFontStyleEx.Regular);
            XFont fontBold = new XFont("arial", 9, XFontStyleEx.Bold);
            XFont fontSmall = new XFont("arial", 8, XFontStyleEx.Regular);
            XFont fontGpa = new XFont("arial", 23, XFontStyleEx.Bold);

            PdfPage page;
            XGraphics gfx;
            double y;
            page = AddPdfPage(document, studentName, reportDate, false, out gfx, out y);

            double x = 45;
            double w = page.Width.Point - 90;

            // Блок с прогнозом.
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 72,
                studentName, reportDate);
            XColor gpaColor = GetPdfGpaColor(result.PredictedGPA);
            gfx.DrawRectangle(new XSolidBrush(gpaColor), x - 5, y - 4, w + 10, 59);
            gfx.DrawString("Прогнозируемый балл  ·  " + GetAlgorithmName(result.Algorithm), fontBold, XBrushes.Black,
                new XRect(x, y, w, 14), XStringFormats.TopLeft);
            gfx.DrawString(FormatPredictedGpa(result.PredictedGPA) + " / 10",
                fontGpa, XBrushes.Black,
                new XRect(x, y + 15, w, 34), XStringFormats.TopLeft);
            y += 68;

            List<string> forecastNoteLines = WrapPdfText(gfx,
                "Прогноз является оценкой модели, а не гарантированной итоговой оценкой студента.",
                fontSmall, w);
            foreach (string line in forecastNoteLines)
            {
                gfx.DrawString(line, fontSmall, XBrushes.DarkSlateGray,
                    new XRect(x, y, w, 12), XStringFormats.TopLeft);
                y += 12;
            }
            y += 8;

            // Сверка с фактическим результатом выполняется только для сохранённой записи,
            // к которой привязан этот прогноз.
            DrawPdfActualGradeSection(
                document, ref page, ref gfx, ref y,
                savedRecord, result, x, w,
                fontH2, fontBold, fontSmall,
                studentName, reportDate);
            y += 8;

            // Метрики ниже относятся к тестовой выборке синтетических данных.
            // Они не подменяют фактическую ошибку по конкретной записи.
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 78,
                studentName, reportDate);
            DrawPdfSectionTitle(gfx, "Показатели качества: " + GetAlgorithmName(result.Algorithm), x, y, w, fontH2);
            y += 22;

            y += DrawPdfMetric(gfx, "R²", result.ModelR2.ToString("0.000"),
                "Коэффициент детерминации: ближе к 1 — лучше; значение может быть отрицательным.",
                x, y, w, fontBold, fontSmall) + 3;
            y += DrawPdfMetric(gfx, "MAE", result.ModelMAE.ToString("0.000"),
                "Средняя абсолютная ошибка прогноза, измеряется в баллах.",
                x, y, w, fontBold, fontSmall) + 3;
            y += DrawPdfMetric(gfx, "RMSE", result.ModelRMSE.ToString("0.000"),
                "Среднеквадратичная ошибка; сильнее учитывает крупные ошибки, измеряется в баллах.",
                x, y, w, fontBold, fontSmall) + 8;

            List<string> metricNoteLines = WrapPdfText(gfx,
                MetricsNoticeText,
                fontSmall, w);
            foreach (string line in metricNoteLines)
            {
                EnsurePdfSpace(document, ref page, ref gfx, ref y, 13,
                    studentName, reportDate);
                gfx.DrawString(line, fontSmall, XBrushes.Gray,
                    new XRect(x, y, w, 12), XStringFormats.TopLeft);
                y += 12;
            }
            y += 8;

            // Введённые параметры студента.
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 205,
                studentName, reportDate);
            DrawPdfSectionTitle(gfx, "Введённые данные студента", x, y, w, fontH2);
            y += 23;

            List<ReportDataRow> dataRows = BuildDataRows(student);
            for (int i = 0; i < dataRows.Count; i++)
            {
                EnsurePdfSpace(document, ref page, ref gfx, ref y, 20,
                    studentName, reportDate);

                ReportDataRow item = dataRows[i];
                if (i % 2 == 0)
                {
                    gfx.DrawRectangle(
                        new XSolidBrush(XColor.FromArgb(245, 247, 252)),
                        x - 5, y - 2, w + 10, 17);
                }

                gfx.DrawString(item.Label, fontBold, XBrushes.Black,
                    new XRect(x, y, 220, 14), XStringFormats.TopLeft);
                gfx.DrawString(FormatDataValue(item), fontNormal, XBrushes.Black,
                    new XRect(x + 225, y, 95, 14), XStringFormats.TopLeft);
                gfx.DrawString(item.Used, fontSmall,
                    item.Used.StartsWith("Да", StringComparison.Ordinal)
                        ? XBrushes.DarkGreen : XBrushes.Gray,
                    new XRect(x + 325, y, w - 325, 14), XStringFormats.TopLeft);
                y += 18;
            }

            y += 12;
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 32,
                studentName, reportDate);
            gfx.DrawLine(new XPen(XColors.LightGray, 1),
                new XPoint(x, y), new XPoint(x + w, y));
            y += 15;

            // Рекомендации выводятся двумя самостоятельными блоками:
            // учебная деятельность и развитие портфолио.
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 28,
                studentName, reportDate);
            DrawPdfSectionTitle(gfx, "Рекомендации для студента", x, y, w, fontH2);
            y += 23;

            List<Recommendation> academicRecommendations =
                GetRecommendationsBySection(orderedRecommendations,
                    RecommendationSection.Academic);
            List<Recommendation> portfolioRecommendations =
                GetRecommendationsBySection(orderedRecommendations,
                    RecommendationSection.Portfolio);

            DrawPdfRecommendationGroup(
                document, ref page, ref gfx, ref y,
                "Учебные рекомендации", academicRecommendations,
                "По текущим данным отдельные учебные рекомендации не сформированы.",
                x, w, fontH2, fontBold, fontSmall, studentName, reportDate);

            DrawPdfRecommendationGroup(
                document, ref page, ref gfx, ref y,
                "Развитие портфолио", portfolioRecommendations,
                "Дополнительные предложения по развитию портфолио не сформированы.",
                x, w, fontH2, fontBold, fontSmall, studentName, reportDate);

            PrepareOutputDirectory(filePath);
            gfx.Dispose();
            document.Save(filePath);
        }

        /// <summary>
        /// Полный отчёт по контролируемому эксперименту: метрики, тестовые прогнозы,
        /// PFI, gain FastForest, SHAP и коэффициенты SDCA.
        /// </summary>
        public void ExportAcademicExperimentToExcel(
            AcademicModelExperimentResult result,
            string filePath)
        {
            if (result == null)
                throw new ArgumentNullException("result");
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Не указан путь для сохранения отчёта.", "filePath");

            using (var workbook = new XLWorkbook())
            {
                // 1. Метрики моделей.
                var metrics = workbook.Worksheets.Add("Метрики моделей");
                PrepareExperimentWorksheet(metrics, "МЕТРИКИ МОДЕЛЕЙ", 10);
                WriteExperimentHeader(metrics, 3, new[]
                {
                    "Модель", "Тип", "Train MAE", "Test MAE", "Train RMSE",
                    "Test RMSE", "Train R²", "Test R²", "Обучающих записей", "Тестовых записей"
                });

                int row = 4;
                foreach (AcademicModelEvaluation item in result.Evaluations ?? new List<AcademicModelEvaluation>())
                {
                    metrics.Cell(row, 1).Value = item.ModelName;
                    metrics.Cell(row, 2).Value = item.ModelType;
                    metrics.Cell(row, 3).Value = item.TrainMAE;
                    metrics.Cell(row, 4).Value = item.MAE;
                    metrics.Cell(row, 5).Value = item.TrainRMSE;
                    metrics.Cell(row, 6).Value = item.RMSE;
                    metrics.Cell(row, 7).Value = item.TrainR2;
                    metrics.Cell(row, 8).Value = item.R2;
                    metrics.Cell(row, 9).Value = item.TrainingRecordCount;
                    metrics.Cell(row, 10).Value = item.TestRecordCount;
                    row++;
                }
                FormatExperimentTable(metrics, 3, row - 1, 10, 9, 10);

                // 2. Прогнозы на одной тестовой выборке и ошибки каждого метода.
                var predictions = workbook.Worksheets.Add("Прогнозы теста");
                PrepareExperimentWorksheet(predictions, "ПРОГНОЗЫ НА ТЕСТОВОЙ ВЫБОРКЕ", 8);
                WriteExperimentHeader(predictions, 3, new[]
                {
                    "№", "Фактическая оценка", "Экспертная формула", "Ошибка экспертной формулы",
                    "SDCA", "Ошибка SDCA", "FastForest", "Ошибка FastForest"
                });

                row = 4;
                int index = 1;
                foreach (AcademicPredictionComparison item in result.PredictionComparisons ??
                    new List<AcademicPredictionComparison>())
                {
                    predictions.Cell(row, 1).Value = index++;
                    predictions.Cell(row, 2).Value = item.ActualFinalGrade;
                    predictions.Cell(row, 3).Value = item.WeightedBaselinePrediction;
                    predictions.Cell(row, 4).Value = item.ActualFinalGrade - item.WeightedBaselinePrediction;
                    predictions.Cell(row, 5).Value = item.LinearRegressionPrediction;
                    predictions.Cell(row, 6).Value = item.ActualFinalGrade - item.LinearRegressionPrediction;
                    predictions.Cell(row, 7).Value = item.FastForestPrediction;
                    predictions.Cell(row, 8).Value = item.ActualFinalGrade - item.FastForestPrediction;
                    row++;
                }
                FormatExperimentTable(predictions, 3, row - 1, 8, 1);

                // 3. Gain деревьев и PFI.
                var importance = workbook.Worksheets.Add("Важность PFI и gain");
                PrepareExperimentWorksheet(importance, "ВСТРОЕННАЯ ВАЖНОСТЬ FASTFOREST И PFI", 9);
                WriteExperimentHeader(importance, 3, new[]
                {
                    "Признак", "FastForest gain", "Доля gain, %",
                    "SDCA ΔR²", "SDCA ΔMAE", "SDCA доля, %",
                    "FastForest ΔR²", "FastForest ΔMAE", "FastForest доля, %"
                });

                var gainByFeature = (result.FastForestSplitGainImportance ??
                    new List<FastForestSplitGainItem>())
                    .Where(x => x != null)
                    .ToDictionary(x => x.FeatureKey, StringComparer.Ordinal);
                var linearPfiByFeature = (result.LinearFeatureImportance ??
                    new List<FeatureImportanceItem>())
                    .Where(x => x != null)
                    .ToDictionary(x => x.FeatureKey, StringComparer.Ordinal);
                var forestPfiByFeature = (result.FastForestFeatureImportance ??
                    new List<FeatureImportanceItem>())
                    .Where(x => x != null)
                    .ToDictionary(x => x.FeatureKey, StringComparer.Ordinal);

                string[] featureKeys = AcademicModelConfiguration.GetFeatureColumnNames();
                string[] featureNames = AcademicModelConfiguration.GetFeatureDisplayNames();
                row = 4;

                for (int i = 0; i < featureKeys.Length && i < featureNames.Length; i++)
                {
                    FastForestSplitGainItem gain;
                    FeatureImportanceItem linearPfi;
                    FeatureImportanceItem forestPfi;
                    gainByFeature.TryGetValue(featureKeys[i], out gain);
                    linearPfiByFeature.TryGetValue(featureKeys[i], out linearPfi);
                    forestPfiByFeature.TryGetValue(featureKeys[i], out forestPfi);

                    importance.Cell(row, 1).Value = featureNames[i];
                    importance.Cell(row, 2).Value = gain == null ? 0.0 : gain.SplitGain;
                    importance.Cell(row, 3).Value = gain == null ? 0.0 : gain.SharePercent;
                    importance.Cell(row, 4).Value = linearPfi == null ? 0.0 : linearPfi.DeltaR2;
                    importance.Cell(row, 5).Value = linearPfi == null ? 0.0 : linearPfi.DeltaMAE;
                    importance.Cell(row, 6).Value = linearPfi == null ? 0.0 : linearPfi.NormalizedSharePercent;
                    importance.Cell(row, 7).Value = forestPfi == null ? 0.0 : forestPfi.DeltaR2;
                    importance.Cell(row, 8).Value = forestPfi == null ? 0.0 : forestPfi.DeltaMAE;
                    importance.Cell(row, 9).Value = forestPfi == null ? 0.0 : forestPfi.NormalizedSharePercent;
                    row++;
                }
                FormatExperimentTable(importance, 3, row - 1, 9);
                importance.Cell(row + 1, 1).Value =
                    "Gain — накопленный выигрыш разбиений регрессионных деревьев; PFI — изменение метрик после перестановки признака. Показатели не доказывают причинное влияние.";
                importance.Range(row + 1, 1, row + 2, 9).Merge();
                importance.Range(row + 1, 1, row + 2, 9).Style.Alignment.WrapText = true;
                importance.Row(row + 1).Height = 34;

                // 4. SHAP: глобальная важность и среднее направление вклада.
                var shap = workbook.Worksheets.Add("SHAP");
                PrepareExperimentWorksheet(shap, "SHAP — ГЛОБАЛЬНАЯ ВАЖНОСТЬ ПРИЗНАКОВ", 6);
                WriteExperimentHeader(shap, 3, new[]
                {
                    "Модель", "Признак / группа", "Среднее |SHAP|",
                    "Среднее SHAP", "Объяснённых наблюдений", "Фоновых наблюдений"
                });

                row = 4;
                foreach (ShapFeatureImportanceItem item in result.ShapFeatureImportance ??
                    new List<ShapFeatureImportanceItem>())
                {
                    shap.Cell(row, 1).Value = item.ModelName;
                    shap.Cell(row, 2).Value = item.DisplayName;
                    shap.Cell(row, 3).Value = item.MeanAbsoluteShapValue;
                    shap.Cell(row, 4).Value = item.MeanShapValue;
                    shap.Cell(row, 5).Value = item.ExplainedObservationCount;
                    shap.Cell(row, 6).Value = item.BackgroundObservationCount;
                    row++;
                }
                FormatExperimentTable(shap, 3, row - 1, 6, 5, 6);
                shap.Cell(row + 1, 1).Value =
                    "SHAP рассчитан по точным значениям Шепли для всех коалиций пяти логических групп признаков, на конечном фоне из обучающей выборки. Предыдущая оценка и признак её наличия объединены. Глобальная важность — среднее абсолютное SHAP по выбранным тестовым наблюдениям.";
                shap.Range(row + 1, 1, row + 3, 6).Merge();
                shap.Range(row + 1, 1, row + 3, 6).Style.Alignment.WrapText = true;
                shap.Row(row + 1).Height = 48;

                // 5. Коэффициенты линейной модели.
                var weights = workbook.Worksheets.Add("Коэффициенты SDCA");
                PrepareExperimentWorksheet(weights, "КОЭФФИЦИЕНТЫ ЛИНЕЙНОЙ МОДЕЛИ SDCA", 2);
                WriteExperimentHeader(weights, 3, new[] { "Признак", "Вес на 1 стандартное отклонение" });
                row = 4;
                foreach (LinearModelWeightItem item in result.LinearModelWeights ??
                    new List<LinearModelWeightItem>())
                {
                    weights.Cell(row, 1).Value = item.DisplayName;
                    weights.Cell(row, 2).Value = item.Weight;
                    row++;
                }
                weights.Cell(row, 1).Value = "Свободный член (bias)";
                weights.Cell(row, 2).Value = result.LinearModelBias;
                FormatExperimentTable(weights, 3, row, 2);
                weights.Range(row, 1, row, 2).Style.Font.Bold = true;

                // 6. Методика, параметры и источник данных.
                var methodology = workbook.Worksheets.Add("Методика");
                PrepareExperimentWorksheet(methodology, "ПАСПОРТ ЭКСПЕРИМЕНТА", 2);
                WriteExperimentHeader(methodology, 3, new[] { "Параметр", "Значение" });

                string[,] info =
                {
                    { "Сценарий", result.ScenarioName ?? string.Empty },
                    { "Описание сценария", result.ScenarioDescription ?? string.Empty },
                    { "Целевая зависимость", result.TargetFormulaDescription ?? string.Empty },
                    { "Источник данных", result.DataSourceDescription ?? string.Empty },
                    { "Всего наблюдений", result.TotalRecordCount.ToString() },
                    { "Обучающая выборка", result.TrainingRecordCount.ToString() },
                    { "Тестовая выборка", result.TestRecordCount.ToString() },
                    { "DataSeed", result.DataSeed.ToString() },
                    { "SplitSeed", result.Seed.ToString() },
                    { "Ограничения", result.MethodologyNotice ?? string.Empty }
                };

                for (int i = 0; i < info.GetLength(0); i++)
                {
                    methodology.Cell(i + 4, 1).Value = info[i, 0];
                    methodology.Cell(i + 4, 2).Value = info[i, 1];
                    methodology.Cell(i + 4, 2).Style.Alignment.WrapText = true;
                    methodology.Row(i + 4).Height = 34;
                }
                FormatExperimentTable(methodology, 3, 3 + info.GetLength(0), 2);
                methodology.Column(1).Width = 28;
                methodology.Column(2).Width = 100;
                methodology.Column(2).Style.Alignment.WrapText = true;

                PrepareOutputDirectory(filePath);
                workbook.SaveAs(filePath);
            }
        }

        private static void PrepareExperimentWorksheet(
            IXLWorksheet worksheet, string title, int columnCount)
        {
            if (columnCount <= 0 || columnCount > 16)
                throw new ArgumentOutOfRangeException("columnCount");
            worksheet.Style.Font.FontName = "Arial";
            worksheet.Style.Font.FontSize = 10;
            worksheet.Cell(1, 1).Value = title;
            worksheet.Range(1, 1, 1, columnCount).Merge();
            worksheet.Cell(1, 1).Style.Font.Bold = true;
            worksheet.Cell(1, 1).Style.Font.FontSize = 15;
            worksheet.Cell(1, 1).Style.Font.FontColor =
                XLColor.FromColor(Color.FromArgb(BlueR, BlueG, BlueB));
            worksheet.Row(1).Height = 28;
            worksheet.Cell(2, 1).Value =
                "Student Performance Predictor — синтетический эксперимент. Данные не являются записями реальных студентов.";
            worksheet.Range(2, 1, 2, columnCount).Merge();
            worksheet.Cell(2, 1).Style.Font.Italic = true;
            worksheet.Cell(2, 1).Style.Font.FontColor = XLColor.FromColor(Color.DarkGray);
            worksheet.Range(2, 1, 2, 10).Style.Alignment.WrapText = true;
        }

        private static void WriteExperimentHeader(
            IXLWorksheet worksheet, int row, string[] headers)
        {
            for (int column = 0; column < headers.Length; column++)
                worksheet.Cell(row, column + 1).Value = headers[column];

            StyleExcelHeader(worksheet.Range(row, 1, row, headers.Length));
            worksheet.Row(row).Height = 32;
            worksheet.Range(row, 1, row, headers.Length).Style.Alignment.WrapText = true;
        }

        private static void FormatExperimentTable(
            IXLWorksheet worksheet,
            int headerRow,
            int lastRow,
            int columnCount,
            params int[] integerColumns)
        {
            for (int column = 1; column <= columnCount; column++)
            {
                worksheet.Column(column).AdjustToContents(12, 42);
                worksheet.Column(column).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }

            if (lastRow >= headerRow + 1)
            {
                worksheet.Range(headerRow + 1, 1, lastRow, columnCount)
                    .Style.NumberFormat.Format = "0.0000";

                if (integerColumns != null)
                {
                    foreach (int integerColumn in integerColumns)
                    {
                        if (integerColumn >= 1 && integerColumn <= columnCount)
                        {
                            worksheet.Range(
                                headerRow + 1, integerColumn, lastRow, integerColumn)
                                .Style.NumberFormat.Format = "0";
                        }
                    }
                }

                for (int dataRow = headerRow + 1; dataRow <= lastRow; dataRow++)
                {
                    if ((dataRow - headerRow) % 2 == 0)
                    {
                        worksheet.Range(dataRow, 1, dataRow, columnCount).Style.Fill.BackgroundColor =
                            XLColor.FromColor(Color.FromArgb(240, 245, 255));
                    }
                }
            }

            worksheet.SheetView.FreezeRows(headerRow);
            if (lastRow > headerRow)
                worksheet.Range(headerRow, 1, lastRow, columnCount).SetAutoFilter();
        }

        private static void ValidateSavedRecord(
            PredictionResult result,
            StudentRecord savedRecord)
        {
            if (savedRecord == null)
                return;

            if (savedRecord.Id <= 0)
                throw new ArgumentException(
                    "У выбранной записи отсутствует корректный идентификатор.", "savedRecord");

            if (savedRecord.Algorithm != result.Algorithm ||
                Math.Abs(savedRecord.PredictedGPA - result.PredictedGPA) > 0.01f)
            {
                throw new ArgumentException(
                    "Сохранённая запись не соответствует переданному прогнозу. " +
                    "Проверьте, что фактическая оценка привязана к тому же прогнозу.",
                    "savedRecord");
            }

            if (savedRecord.HasActualFinalGrade &&
                (float.IsNaN(savedRecord.ActualFinalGrade) ||
                 float.IsInfinity(savedRecord.ActualFinalGrade) ||
                 savedRecord.ActualFinalGrade < 0f ||
                 savedRecord.ActualFinalGrade > 10f))
            {
                throw new ArgumentException(
                    "Фактическая оценка в выбранной записи выходит за диапазон от 0 до 10.",
                    "savedRecord");
            }
        }

        private static int WriteExcelActualGradeSection(
            IXLWorksheet worksheet,
            int startRow,
            StudentRecord savedRecord,
            PredictionResult result)
        {
            worksheet.Range(startRow, 1, startRow, 3).Merge();
            worksheet.Cell(startRow, 1).Value = "СВЕРКА ПРОГНОЗА С ФАКТИЧЕСКИМ РЕЗУЛЬТАТОМ";
            worksheet.Cell(startRow, 1).Style.Font.Bold = true;
            worksheet.Cell(startRow, 1).Style.Font.FontSize = 12;
            worksheet.Cell(startRow, 1).Style.Font.FontColor =
                XLColor.FromColor(Color.FromArgb(BlueR, BlueG, BlueB));
            worksheet.Range(startRow, 1, startRow, 3).Style.Fill.BackgroundColor =
                XLColor.FromColor(Color.FromArgb(226, 236, 250));
            worksheet.Row(startRow).Height = 24;

            int headerRow = startRow + 1;
            worksheet.Cell(headerRow, 1).Value = "Показатель";
            worksheet.Cell(headerRow, 2).Value = "Значение";
            worksheet.Cell(headerRow, 3).Value = "Пояснение";
            StyleExcelHeader(worksheet.Range(headerRow, 1, headerRow, 3));
            worksheet.Row(headerRow).Height = 24;

            bool hasRecord = savedRecord != null;
            bool hasActual = hasRecord && savedRecord.HasActualFinalGrade;
            double signedError = hasActual
                ? savedRecord.ActualFinalGrade - result.PredictedGPA
                : 0.0;
            double absoluteError = Math.Abs(signedError);

            int row = headerRow + 1;
            WriteExcelActualRow(worksheet, row++, "ID записи",
                hasRecord ? (object)savedRecord.Id : "—",
                hasRecord ? "Идентификатор записи в истории прогнозов." :
                    "Отчёт не привязан к сохранённой записи истории.", false);
            WriteExcelActualRow(worksheet, row++, "Дата прогноза",
                hasRecord ? (object)(savedRecord.CreatedAt ?? string.Empty) : "—",
                "Дата создания сохранённого прогноза.", false);
            WriteExcelActualRow(worksheet, row++, "Фактическая итоговая оценка (из 10)",
                !hasRecord ? "Запись не выбрана" :
                    hasActual ? (object)(double)savedRecord.ActualFinalGrade : "Не внесена",
                !hasRecord ? "Отчёт пока не привязан к записи из истории прогнозов." :
                    hasActual ? "Оценка внесена после завершения учебного периода." :
                    "Фактическая оценка пока не зарегистрирована.", hasActual);
            WriteExcelActualRow(worksheet, row++, "Отклонение (факт − прогноз)",
                hasActual ? (object)signedError : "—",
                "Положительное значение: прогноз оказался ниже факта; отрицательное: выше факта.", hasActual);
            WriteExcelActualRow(worksheet, row++, "Абсолютная ошибка |факт − прогноз|",
                hasActual ? (object)absoluteError : "—",
                "Модуль отклонения в баллах; это ошибка только данной записи.", hasActual);
            WriteExcelActualRow(worksheet, row++, "Дата внесения фактической оценки",
                hasActual ? (object)(savedRecord.ActualFinalGradeRecordedAt ?? string.Empty) : "—",
                "Время последнего сохранения фактической оценки.", false);

            return row;
        }

        private static void WriteExcelActualRow(
            IXLWorksheet worksheet,
            int row,
            string label,
            object value,
            string explanation,
            bool numericGrade)
        {
            worksheet.Cell(row, 1).Value = label;
            if (value is double)
            {
                worksheet.Cell(row, 2).Value = (double)value;
                worksheet.Cell(row, 2).Style.NumberFormat.Format = "0.00";
            }
            else if (value is int)
            {
                worksheet.Cell(row, 2).Value = (int)value;
                worksheet.Cell(row, 2).Style.NumberFormat.Format = "0";
            }
            else
            {
                worksheet.Cell(row, 2).Value = Convert.ToString(value);
            }
            worksheet.Cell(row, 3).Value = explanation;
            worksheet.Range(row, 1, row, 3).Style.Alignment.Vertical =
                XLAlignmentVerticalValues.Center;
            worksheet.Cell(row, 3).Style.Alignment.WrapText = true;
            if (numericGrade)
                worksheet.Range(row, 1, row, 3).Style.Fill.BackgroundColor =
                    XLColor.FromColor(Color.FromArgb(232, 245, 235));
            worksheet.Row(row).Height = 30;
        }

        private static void DrawPdfActualGradeSection(
            PdfDocument document,
            ref PdfPage page,
            ref XGraphics gfx,
            ref double y,
            StudentRecord savedRecord,
            PredictionResult result,
            double x,
            double width,
            XFont fontSection,
            XFont fontBold,
            XFont fontSmall,
            string studentName,
            DateTime reportDate)
        {
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 42,
                studentName, reportDate);
            DrawPdfSectionTitle(gfx,
                "Сверка прогноза с фактическим результатом",
                x, y, width, fontSection);
            y += 22;

            bool hasRecord = savedRecord != null;
            bool hasActual = hasRecord && savedRecord.HasActualFinalGrade;
            double signedError = hasActual
                ? savedRecord.ActualFinalGrade - result.PredictedGPA
                : 0.0;

            string[,] rows = new string[,]
            {
                { "ID записи", hasRecord ? savedRecord.Id.ToString() : "—" },
                { "Дата прогноза", hasRecord ? (savedRecord.CreatedAt ?? "—") : "—" },
                { "Фактическая итоговая оценка", !hasRecord
                    ? "Запись не выбрана"
                    : hasActual
                        ? savedRecord.ActualFinalGrade.ToString("0.0") + " / 10"
                        : "Не внесена" },
                { "Отклонение (факт − прогноз)", hasActual
                    ? signedError.ToString("+0.00;-0.00;0.00")
                    : "—" },
                { "Абсолютная ошибка", hasActual
                    ? Math.Abs(signedError).ToString("0.00")
                    : "—" },
                { "Дата внесения фактической оценки", hasActual
                    ? (savedRecord.ActualFinalGradeRecordedAt ?? "—")
                    : "—" }
            };

            for (int i = 0; i < rows.GetLength(0); i++)
            {
                EnsurePdfSpace(document, ref page, ref gfx, ref y, 19,
                    studentName, reportDate);
                if (i % 2 == 0)
                {
                    gfx.DrawRectangle(
                        new XSolidBrush(XColor.FromArgb(245, 247, 252)),
                        x - 5, y - 2, width + 10, 17);
                }

                gfx.DrawString(rows[i, 0], fontBold, XBrushes.Black,
                    new XRect(x, y, 220, 14), XStringFormats.TopLeft);
                gfx.DrawString(rows[i, 1], fontSmall, XBrushes.DarkSlateGray,
                    new XRect(x + 225, y, width - 225, 14), XStringFormats.TopLeft);
                y += 18;
            }

            EnsurePdfSpace(document, ref page, ref gfx, ref y, 27,
                studentName, reportDate);
            string notice = hasActual
                ? "Отклонение рассчитано для одной записи и не является общей метрикой качества алгоритма. " +
                  "Общие показатели по реальным наблюдениям рассчитываются отдельно на странице «Реальная оценка»."
                : !hasRecord
                    ? "Отчёт не связан с конкретной записью из истории. Отклонение не рассчитывается."
                    : "Фактическая оценка для этой записи ещё не внесена. Отклонение не рассчитывается.";
            foreach (string line in WrapPdfText(gfx, notice, fontSmall, width))
            {
                EnsurePdfSpace(document, ref page, ref gfx, ref y, 13,
                    studentName, reportDate);
                gfx.DrawString(line, fontSmall, XBrushes.Gray,
                    new XRect(x, y, width, 12), XStringFormats.TopLeft);
                y += 12;
            }
        }

        private static void ValidateArguments(
            StudentInput student,
            PredictionResult result,
            string filePath)
        {
            if (student == null)
                throw new ArgumentNullException("student");
            if (result == null)
                throw new ArgumentNullException("result");
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Не указан путь для сохранения отчёта.", "filePath");
        }

        private static void PrepareOutputDirectory(string filePath)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);
        }

        // Оба формата используют одну и ту же строку округления. Для Excel
        // она также преобразуется обратно в число, чтобы формат ячейки не
        // округлял исходное двоичное float-значение иначе, чем PDF.
        private static string FormatPredictedGpa(float predictedGpa)
        {
            return predictedGpa.ToString("0.0", CultureInfo.CurrentCulture);
        }

        private static double GetExcelDisplayPredictedGpa(float predictedGpa)
        {
            return double.Parse(
                FormatPredictedGpa(predictedGpa), CultureInfo.CurrentCulture);
        }

        private static string SafeStudentName(StudentInput student)
        {
            return string.IsNullOrWhiteSpace(student.StudentName)
                ? "Не указано" : student.StudentName.Trim();
        }

        private static List<Recommendation> PrepareRecommendations(
            List<Recommendation> recommendations)
        {
            var result = recommendations == null
                ? new List<Recommendation>()
                : new List<Recommendation>(recommendations);

            result.RemoveAll(item => item == null);
            return result
                .OrderBy(item => item.Section)
                .ThenBy(item => item.Priority)
                .ToList();
        }

        private static List<Recommendation> GetRecommendationsBySection(
            List<Recommendation> recommendations,
            RecommendationSection section)
        {
            var result = new List<Recommendation>();
            foreach (Recommendation recommendation in recommendations)
            {
                if (recommendation.Section == section)
                    result.Add(recommendation);
            }
            return result;
        }

        private static int WriteExcelRecommendationGroup(
            IXLWorksheet worksheet,
            int startRow,
            string sectionTitle,
            List<Recommendation> recommendations,
            string emptyMessage)
        {
            worksheet.Range(startRow, 1, startRow, 3).Merge();
            worksheet.Cell(startRow, 1).Value = sectionTitle;
            worksheet.Cell(startRow, 1).Style.Font.Bold = true;
            worksheet.Cell(startRow, 1).Style.Font.FontSize = 12;
            worksheet.Cell(startRow, 1).Style.Font.FontColor =
                XLColor.FromColor(Color.FromArgb(BlueR, BlueG, BlueB));
            worksheet.Range(startRow, 1, startRow, 3).Style.Fill.BackgroundColor =
                XLColor.FromColor(Color.FromArgb(226, 236, 250));
            worksheet.Row(startRow).Height = 24;

            int headerRow = startRow + 1;
            worksheet.Cell(headerRow, 1).Value = "Приоритет";
            worksheet.Cell(headerRow, 2).Value = "Категория";
            worksheet.Cell(headerRow, 3).Value = "Рекомендация";
            StyleExcelHeader(worksheet.Range(headerRow, 1, headerRow, 3));
            worksheet.Row(headerRow).Height = 24;

            int row = headerRow + 1;
            if (recommendations.Count == 0)
            {
                worksheet.Cell(row, 1).Value = emptyMessage;
                worksheet.Range(row, 1, row, 3).Merge();
                worksheet.Cell(row, 1).Style.Alignment.WrapText = true;
                worksheet.Cell(row, 1).Style.Font.Italic = true;
                worksheet.Cell(row, 1).Style.Font.FontColor =
                    XLColor.FromColor(Color.DarkGray);
                worksheet.Row(row).Height = 32;
                return row + 1;
            }

            foreach (Recommendation recommendation in recommendations)
            {
                string category = string.IsNullOrWhiteSpace(recommendation.Category)
                    ? "Без категории" : recommendation.Category;
                string recommendationText = recommendation.Text ?? string.Empty;

                worksheet.Cell(row, 1).Value = GetPriorityText(recommendation.Priority);
                worksheet.Cell(row, 2).Value = category;
                worksheet.Cell(row, 3).Value = recommendationText;
                worksheet.Range(row, 1, row, 3).Style.Fill.BackgroundColor =
                    GetExcelPriorityColor(recommendation.Priority);
                worksheet.Range(row, 1, row, 3).Style.Alignment.Vertical =
                    XLAlignmentVerticalValues.Center;
                worksheet.Cell(row, 3).Style.Alignment.WrapText = true;

                double estimatedLines = Math.Max(1,
                    Math.Ceiling(recommendationText.Length / 82.0));
                worksheet.Row(row).Height = Math.Min(150,
                    Math.Max(30, estimatedLines * 15 + 12));
                row++;
            }

            return row;
        }

        private static void CountRecommendations(
            List<Recommendation> recommendations,
            out int critical,
            out int important,
            out int suggestion)
        {
            critical = 0;
            important = 0;
            suggestion = 0;

            foreach (Recommendation rec in recommendations)
            {
                if (rec.Priority == Priority.Critical) critical++;
                else if (rec.Priority == Priority.Important) important++;
                else suggestion++;
            }
        }

        private static string GetPriorityText(Priority priority)
        {
            if (priority == Priority.Critical) return "КРИТИЧНО";
            if (priority == Priority.Important) return "ВАЖНО";
            return "СОВЕТ";
        }

        private static string GetPriorityTag(Priority priority)
        {
            if (priority == Priority.Critical) return "[КРИТИЧНО]";
            if (priority == Priority.Important) return "[ВАЖНО]";
            return "[СОВЕТ]";
        }

        private const string ProfileOnlyText = "Нет (профиль и рекомендации)";

        private const string MetricsNoticeText =
            "Метрики рассчитаны для выбранного метода на тестовой выборке СИНТЕТИЧЕСКИХ данных " +
            "(данные сгенерированы программой, а не получены от реальных студентов). " +
            "Они показывают качество модели в рамках этого эксперимента и не означают точность " +
            "прогноза для данного студента.";

        private static string GetAlgorithmName(PredictionAlgorithm algorithm)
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
                    return "Неизвестный метод";
            }
        }

        private static List<ReportDataRow> BuildDataRows(StudentInput student)
        {
            var settings = student.Settings;
            bool hasPrevious = student.HasPreviousFinalGrade;
            bool useConferences = settings != null && settings.UseConferences;
            bool useSocial = settings != null && settings.UseSocialActivity;
            bool useSleep = settings != null && settings.UseSleepHours;
            bool useFamily = settings != null && settings.UseFamilySupport;
            bool useMotivation = settings != null && settings.UseMotivation;

            return new List<ReportDataRow>
            {
                new ReportDataRow("Общее количество занятий", student.TotalClasses, "0", "Да (для расчёта посещаемости)"),
                new ReportDataRow("Количество пропусков", student.Absences, "0", "Да (для расчёта посещаемости)"),
                new ReportDataRow("Посещаемость (%)", student.AttendanceRate, "0.0", "Да (вычисляется автоматически)"),
                new ReportDataRow("Текущая средняя оценка (из 10)", student.CurrentAverageGrade, "0.0", "Да"),
                new ReportDataRow("Выполнение заданий (%)", student.AssignmentCompletion, "0", "Да"),
                new ReportDataRow("Выполнение в срок (%)", student.OnTimeCompletion, "0", "Да"),
                new ReportDataRow("Предыдущая итоговая оценка (из 10)", student.PreviousGrade, "0.0",
                    hasPrevious ? "Да" : "Нет (оценка не указана)", !hasPrevious),
                new ReportDataRow("Научные конференции", student.Conferences, "0", ProfileOnlyText, !useConferences),
                new ReportDataRow("Общественная деятельность", student.SocialActivity, "0", ProfileOnlyText, !useSocial),
                new ReportDataRow("Сон (ч/сутки)", student.SleepHours, "0.0", ProfileOnlyText, !useSleep),
                new ReportDataRow("Поддержка семьи (из 10)", student.FamilySupport, "0", ProfileOnlyText, !useFamily),
                new ReportDataRow("Мотивация (из 10)", student.Motivation, "0", ProfileOnlyText, !useMotivation)
            };
        }

        private static string GetUsedText(bool used)
        {
            return used ? "Да" : "Нет (исключён)";
        }

        private static string FormatDataValue(ReportDataRow row)
        {
            if (row.IsMissing)
                return "—";

            string formatted = row.Value.ToString(
                row.NumberFormat == "0" ? "0" : "0.0");

            if (row.Label.IndexOf("(%)", StringComparison.Ordinal) >= 0)
                return formatted + "%";
            if (row.Label.IndexOf("ч/сутки", StringComparison.Ordinal) >= 0)
                return formatted + " ч/сут";
            if (row.Label.IndexOf("из 10", StringComparison.Ordinal) >= 0)
                return formatted + " / 10";
            return formatted;
        }

        private static void StyleExcelHeader(IXLRange range)
        {
            range.Style.Font.Bold = true;
            range.Style.Font.FontColor = XLColor.White;
            range.Style.Fill.BackgroundColor = XLColor.FromColor(
                Color.FromArgb(BlueR, BlueG, BlueB));
            range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            range.Style.Alignment.WrapText = true;
        }

        private static void AddMetricRow(
            IXLWorksheet ws,
            int row,
            string label,
            double value,
            string explanation)
        {
            ws.Cell(row, 1).Value = label;
            ws.Cell(row, 2).Value = value;
            ws.Cell(row, 2).Style.NumberFormat.Format = "0.000";
            ws.Cell(row, 3).Value = explanation;
            ws.Cell(row, 3).Style.Alignment.WrapText = true;
            ws.Row(row).Height = 32;
        }

        private static XLColor GetExcelGpaColor(float gpa)
        {
            if (gpa >= 7f)
                return XLColor.FromColor(Color.FromArgb(200, 240, 200));
            if (gpa >= 5f)
                return XLColor.FromColor(Color.FromArgb(255, 243, 180));
            return XLColor.FromColor(Color.FromArgb(255, 205, 205));
        }

        private static XLColor GetExcelPriorityColor(Priority priority)
        {
            if (priority == Priority.Critical)
                return XLColor.FromColor(Color.FromArgb(255, 205, 205));
            if (priority == Priority.Important)
                return XLColor.FromColor(Color.FromArgb(255, 243, 180));
            return XLColor.FromColor(Color.FromArgb(220, 238, 220));
        }

        private static XColor GetPdfGpaColor(float gpa)
        {
            if (gpa >= 7f) return XColor.FromArgb(200, 240, 200);
            if (gpa >= 5f) return XColor.FromArgb(255, 243, 180);
            return XColor.FromArgb(255, 205, 205);
        }

        private static XColor GetPdfPriorityColor(Priority priority)
        {
            if (priority == Priority.Critical)
                return XColor.FromArgb(255, 205, 205);
            if (priority == Priority.Important)
                return XColor.FromArgb(255, 243, 180);
            return XColor.FromArgb(220, 238, 220);
        }

        private static PdfPage AddPdfPage(
            PdfDocument document,
            string studentName,
            DateTime reportDate,
            bool continuation,
            out XGraphics gfx,
            out double y)
        {
            PdfPage page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            gfx = XGraphics.FromPdfPage(page);

            double x = 45;
            double w = page.Width.Point - 90;
            y = 42;

            gfx.DrawRectangle(
                new XSolidBrush(XColor.FromArgb(BlueR, BlueG, BlueB)),
                x - 5, y - 5, w + 10, 57);

            string title = continuation
                ? "Отчёт об успеваемости — продолжение"
                : "Отчёт об успеваемости студента";
            gfx.DrawString(title, new XFont("arial", 16, XFontStyleEx.Bold),
                XBrushes.White, new XRect(x, y, w, 25), XStringFormats.TopLeft);
            y += 25;
            gfx.DrawString(
                "Студент: " + studentName + "   |   " +
                "Дата: " + reportDate.ToString("dd.MM.yyyy HH:mm"),
                new XFont("arial", 8, XFontStyleEx.Regular),
                XBrushes.White, new XRect(x, y, w, 16), XStringFormats.TopLeft);
            y += 42;

            return page;
        }

        private static void EnsurePdfSpace(
            PdfDocument document,
            ref PdfPage page,
            ref XGraphics gfx,
            ref double y,
            double requiredHeight,
            string studentName,
            DateTime reportDate)
        {
            if (y + requiredHeight <= page.Height.Point - 42)
                return;

            gfx.Dispose();
            page = AddPdfPage(document, studentName, reportDate,
                true, out gfx, out y);
        }

        private static void DrawPdfRecommendationGroup(
            PdfDocument document,
            ref PdfPage page,
            ref XGraphics gfx,
            ref double y,
            string sectionTitle,
            List<Recommendation> recommendations,
            string emptyMessage,
            double x,
            double width,
            XFont fontSection,
            XFont fontBold,
            XFont fontSmall,
            string studentName,
            DateTime reportDate)
        {
            // Оставляем место под заголовок и начало первого элемента,
            // чтобы название раздела не оказалось внизу страницы отдельно.
            EnsurePdfSpace(document, ref page, ref gfx, ref y, 48,
                studentName, reportDate);
            DrawPdfSectionTitle(gfx, sectionTitle, x, y, width, fontSection);
            y += 22;

            if (recommendations.Count == 0)
            {
                List<string> emptyLines = WrapPdfText(
                    gfx, emptyMessage, fontSmall, width);
                foreach (string line in emptyLines)
                {
                    EnsurePdfSpace(document, ref page, ref gfx, ref y, 15,
                        studentName, reportDate);
                    gfx.DrawString(line, fontSmall, XBrushes.DarkSlateGray,
                        new XRect(x, y, width, 13), XStringFormats.TopLeft);
                    y += 13;
                }
                y += 8;
                return;
            }

            foreach (Recommendation recommendation in recommendations)
            {
                string category = string.IsNullOrWhiteSpace(recommendation.Category)
                    ? "Без категории" : recommendation.Category;
                string tag = GetPriorityTag(recommendation.Priority);

                EnsurePdfSpace(document, ref page, ref gfx, ref y, 24,
                    studentName, reportDate);
                gfx.DrawRectangle(
                    new XSolidBrush(GetPdfPriorityColor(recommendation.Priority)),
                    x - 5, y - 2, width + 10, 19);
                gfx.DrawString(tag + "  " + category, fontBold, XBrushes.Black,
                    new XRect(x, y, width, 15), XStringFormats.TopLeft);
                y += 22;

                List<string> lines = WrapPdfText(
                    gfx, recommendation.Text ?? string.Empty, fontSmall, width - 12);
                if (lines.Count == 0)
                    lines.Add(string.Empty);

                foreach (string line in lines)
                {
                    EnsurePdfSpace(document, ref page, ref gfx, ref y, 15,
                        studentName, reportDate);
                    gfx.DrawString(line, fontSmall, XBrushes.DarkSlateGray,
                        new XRect(x + 8, y, width - 8, 13), XStringFormats.TopLeft);
                    y += 13;
                }

                y += 9;
            }
        }

        private static void DrawPdfSectionTitle(
            XGraphics gfx,
            string title,
            double x,
            double y,
            double width,
            XFont font)
        {
            gfx.DrawString(title, font,
                new XSolidBrush(XColor.FromArgb(BlueR, BlueG, BlueB)),
                new XRect(x, y, width, 18), XStringFormats.TopLeft);
        }

        private static double DrawPdfMetric(
            XGraphics gfx,
            string name,
            string value,
            string explanation,
            double x,
            double y,
            double width,
            XFont fontBold,
            XFont fontSmall)
        {
            gfx.DrawString(name + " = " + value, fontBold, XBrushes.Black,
                new XRect(x, y, 75, 14), XStringFormats.TopLeft);

            List<string> explanationLines = WrapPdfText(
                gfx, explanation, fontSmall, width - 80);
            double lineY = y;
            foreach (string line in explanationLines)
            {
                gfx.DrawString(line, fontSmall, XBrushes.DarkSlateGray,
                    new XRect(x + 80, lineY, width - 80, 12), XStringFormats.TopLeft);
                lineY += 11;
            }

            return Math.Max(16, lineY - y + 2);
        }

        private static List<string> WrapPdfText(
            XGraphics gfx,
            string text,
            XFont font,
            double maxWidth)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text))
                return lines;

            string normalized = text.Replace("\r", string.Empty);
            string[] paragraphs = normalized.Split('\n');

            foreach (string paragraph in paragraphs)
            {
                string[] words = paragraph.Split(
                    new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                string currentLine = string.Empty;

                foreach (string word in words)
                {
                    string candidate = currentLine.Length == 0
                        ? word : currentLine + " " + word;

                    if (gfx.MeasureString(candidate, font).Width <= maxWidth)
                    {
                        currentLine = candidate;
                        continue;
                    }

                    if (currentLine.Length > 0)
                    {
                        lines.Add(currentLine);
                        currentLine = string.Empty;
                    }

                    if (gfx.MeasureString(word, font).Width <= maxWidth)
                    {
                        currentLine = word;
                        continue;
                    }

                    // Разбиваем очень длинное слово без пробелов на части,
                    // чтобы оно также не выходило за пределы страницы.
                    string part = string.Empty;
                    foreach (char character in word)
                    {
                        string candidatePart = part + character;
                        if (part.Length > 0 &&
                            gfx.MeasureString(candidatePart, font).Width > maxWidth)
                        {
                            lines.Add(part);
                            part = character.ToString();
                        }
                        else
                        {
                            part = candidatePart;
                        }
                    }
                    currentLine = part;
                }

                if (currentLine.Length > 0)
                    lines.Add(currentLine);
                else if (words.Length == 0)
                    lines.Add(string.Empty);
            }

            return lines;
        }

        private class ReportDataRow
        {
            public string Label { get; private set; }
            public double Value { get; private set; }
            public string NumberFormat { get; private set; }
            public string Used { get; private set; }
            public bool IsMissing { get; private set; }

            public ReportDataRow(
                string label,
                double value,
                string numberFormat,
                string used,
                bool isMissing = false)
            {
                IsMissing = isMissing;
                Label = label;
                Value = value;
                NumberFormat = numberFormat;
                Used = used;
            }
        }
    }
}