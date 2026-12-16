using System.Globalization;
using ClosedXML.Excel;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Services;

/// <summary>
/// Creates individual student reports from the current journal snapshot.
/// The report clearly separates synthetic model-test metrics from the student's
/// live academic indicators and predicted grades.
/// </summary>
public sealed class JournalReportService
{
    private static readonly object FontResolverSync = new();

    public byte[] CreateExcel(
        JournalDetailHeader journal,
        JournalPredictionInputRow input,
        AcademicPredictionRow prediction,
        AcademicPredictionMetrics metrics,
        IReadOnlyList<AcademicRecommendationRow> recommendations)
    {
        Validate(journal, input, prediction, metrics);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Прогноз");
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 10;

        sheet.Cell(1, 1).SetValue( "ОТЧЁТ ОБ УСПЕВАЕМОСТИ СТУДЕНТА");
        sheet.Range(1, 1, 1, 4).Merge();
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 16;
        sheet.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#2862A3");
        sheet.Row(1).Height = 28;

        AddInfoRow(sheet, 3, "Дата формирования", DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture));
        AddInfoRow(sheet, 4, "Студент", input.FullName);
        AddInfoRow(sheet, 5, "Дисциплина", journal.DisciplineName);
        AddInfoRow(sheet, 6, "Группа", journal.GroupCode);
        AddInfoRow(sheet, 7, "Учебный период", journal.PeriodName);

        AddSectionTitle(sheet, 9, "Исходные академические показатели");
        AddTableHeader(sheet, 10, "Показатель", "Значение", "Единица / пояснение");
        int row = 11;
        AddMetricRow(sheet, ref row, "Посещаемость", input.HasAttendanceData ? input.AttendanceRate : null, "%");
        AddMetricRow(sheet, ref row, "Текущая средняя оценка", input.CurrentAverageValue, "из 10");
        AddMetricRow(sheet, ref row, "Задания с выбранной оценкой", input.AssignmentCompletionRate, "% от назначенных");
        AddMetricRow(sheet, ref row, "В срок среди учтённых завершённых заданий со сроком", input.CompletedDueDateAssignments > 0 ? input.OnTimeCompletionRate : null, "%");
        AddMetricRow(sheet, ref row, "Предыдущая итоговая оценка", input.PreviousFinalGrade, input.HasPreviousFinalGrade ? input.PreviousPeriodName : "Нет записи за завершённый период");

        row += 1;
        AddSectionTitle(sheet, row, "Прогнозы трёх моделей");
        row++;
        AddTableHeader(sheet, row, "Алгоритм", "Прогноз", "Диапазон");
        row++;
        AddPredictionRow(sheet, row++, "Экспертная формула", prediction.ExpertFormulaPrediction);
        AddPredictionRow(sheet, row++, "SDCA", prediction.SdcaPrediction);
        AddPredictionRow(sheet, row++, "FastForest", prediction.FastForestPrediction);

        row += 1;
        AddSectionTitle(sheet, row, "Тестовые метрики моделей");
        row++;
        AddTableHeader(sheet, row, "Алгоритм", "R²", "MAE", "RMSE");
        row++;
        AddModelMetricRow(sheet, row++, "Экспертная формула", metrics.ExpertFormula);
        AddModelMetricRow(sheet, row++, "SDCA", metrics.Sdca);
        AddModelMetricRow(sheet, row++, "FastForest", metrics.FastForest);

        row += 1;
        AddSectionTitle(sheet, row, "Учебные рекомендации");
        row++;
        if (recommendations.Count == 0)
        {
            sheet.Cell(row, 1).SetValue( "По текущим данным рекомендации не сформированы.");
            sheet.Range(row, 1, row, 4).Merge();
            row++;
        }
        else
        {
            foreach (var item in recommendations)
            {
                sheet.Cell(row, 1).SetValue(item.Priority);
                sheet.Cell(row, 2).SetValue(item.Title);
                sheet.Cell(row, 3).SetValue($"Правило {item.RuleId}: {item.RuleCondition}. {item.Text}");
                sheet.Range(row, 3, row, 4).Merge();
                sheet.Cell(row, 3).Style.Alignment.WrapText = true;
                sheet.Row(row).Height = 54;
                row++;
            }
        }

        row += 1;
        sheet.Cell(row, 1).SetValue( "Важно: R², MAE и RMSE рассчитаны на тестовой части синтетической выборки. Они описывают экспериментальное качество моделей и не подтверждают точность прогноза для конкретного студента.");
        sheet.Range(row, 1, row + 1, 4).Merge();
        sheet.Cell(row, 1).Style.Alignment.WrapText = true;
        sheet.Cell(row, 1).Style.Font.Italic = true;
        sheet.Cell(row, 1).Style.Font.FontColor = XLColor.DarkSlateGray;
        sheet.Row(row).Height = 30;

        sheet.Column(1).Width = 34;
        sheet.Column(2).Width = 26;
        sheet.Column(3).Width = 38;
        sheet.Column(4).Width = 38;
        sheet.SheetView.FreezeRows(10);
        var usedRange = sheet.RangeUsed();
        if (usedRange is not null)
        {
            usedRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            usedRange.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
        }
        sheet.Range(10, 1, 10, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#E6EEF8");
        sheet.Range(10, 1, 10, 3).Style.Font.Bold = true;

        var modelSheet = workbook.Worksheets.Add("Методика");
        modelSheet.Cell(1, 1).SetValue( "Методика и ограничения");
        modelSheet.Cell(1, 1).Style.Font.Bold = true;
        modelSheet.Cell(1, 1).Style.Font.FontSize = 14;
        modelSheet.Cell(3, 1).SetValue( "Модели обучены на воспроизводимой синтетической выборке. Данные реальных студентов используются как входные признаки для получения прогноза, но не используются для обучения или расчёта тестовых метрик.");
        modelSheet.Cell(5, 1).SetValue( "Текущая средняя, посещаемость, выполнение и своевременность рассчитаны по данным выбранного журнала. Предыдущая итоговая оценка учитывается только при наличии соответствующей записи за более ранний завершившийся учебный период.");
        modelSheet.Cell(7, 1).SetValue( "Рекомендации основаны на прозрачных пороговых правилах. Пороги являются внутренними аналитическими ориентирами системы, а не официальными нормативами университета.");
        modelSheet.Column(1).Width = 115;
        modelSheet.Range(1, 1, 1, 1).Style.Font.Bold = true;
        modelSheet.Range(3, 1, 3, 7).Merge();
        modelSheet.Range(5, 1, 5, 7).Merge();
        modelSheet.Range(7, 1, 7, 7).Merge();
        foreach (int r in new[] { 3, 5, 7 })
        {
            modelSheet.Range(r, 1, r, 7).Style.Alignment.WrapText = true;
            modelSheet.Row(r).Height = 48;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public byte[] CreatePdf(
        JournalDetailHeader journal,
        JournalPredictionInputRow input,
        AcademicPredictionRow prediction,
        AcademicPredictionMetrics metrics,
        IReadOnlyList<AcademicRecommendationRow> recommendations)
    {
        Validate(journal, input, prediction, metrics);
        EnsureFontResolver();

        using var document = new PdfDocument();
        document.Info.Title = "Отчёт об успеваемости — " + input.FullName;
        document.Info.Subject = "Академические показатели и прогноз";

        PdfPage page = document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        XGraphics graphics = XGraphics.FromPdfPage(page);
        XFont titleFont = new("Arial", 16, XFontStyleEx.Bold);
        XFont headingFont = new("Arial", 11, XFontStyleEx.Bold);
        XFont normalFont = new("Arial", 9, XFontStyleEx.Regular);
        XFont smallFont = new("Arial", 7.5, XFontStyleEx.Regular);
        double x = 42;
        double width = page.Width.Point - 84;
        double y = 42;

        void NewPage()
        {
            graphics.Dispose();
            page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            graphics = XGraphics.FromPdfPage(page);
            y = 42;
        }

        void EnsureSpace(double height)
        {
            if (y + height > page.Height.Point - 48)
                NewPage();
        }

        void DrawWrapped(string text, XFont font, XBrush brush, double lineHeight = 13)
        {
            foreach (string line in Wrap(text, 100))
            {
                EnsureSpace(lineHeight + 2);
                graphics.DrawString(line, font, brush, new XRect(x, y, width, lineHeight), XStringFormats.TopLeft);
                y += lineHeight;
            }
        }

        graphics.DrawString("ОТЧЁТ ОБ УСПЕВАЕМОСТИ СТУДЕНТА", titleFont, XBrushes.DarkSlateBlue,
            new XRect(x, y, width, 25), XStringFormats.TopLeft);
        y += 34;
        DrawWrapped("Студент: " + input.FullName, headingFont, XBrushes.Black);
        DrawWrapped("Дисциплина: " + journal.DisciplineName + " · Группа: " + journal.GroupCode, normalFont, XBrushes.Black);
        DrawWrapped("Учебный период: " + journal.PeriodName, normalFont, XBrushes.Black);
        DrawWrapped("Дата формирования: " + DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture), normalFont, XBrushes.Black);
        y += 8;

        DrawSection("Исходные академические показатели", headingFont, EnsureSpace, graphics, x, width, ref y);
        DrawWrapped("Посещаемость: " + (input.HasAttendanceData ? input.AttendanceRate.ToString("0.#") + "%" : "нет данных"), normalFont, XBrushes.Black);
        DrawWrapped("Текущая средняя оценка: " + (input.CurrentAverageValue?.ToString("0.00") ?? "нет данных") + " из 10", normalFont, XBrushes.Black);
        DrawWrapped("Задания с выбранной оценкой: " + input.AssignmentCompletionRate.ToString("0.#") + "% от назначенных", normalFont, XBrushes.Black);
        DrawWrapped("В срок среди учтённых завершённых заданий со сроком: " + (input.CompletedDueDateAssignments > 0 ? input.OnTimeCompletionRate.ToString("0.#") + "%" : "нет данных"), normalFont, XBrushes.Black);
        DrawWrapped("Предыдущая итоговая оценка: " + (input.PreviousFinalGrade?.ToString("0.##") ?? "нет записи") + (input.HasPreviousFinalGrade ? " (" + input.PreviousPeriodName + ")" : ""), normalFont, XBrushes.Black);
        y += 8;

        DrawSection("Прогнозы трёх моделей", headingFont, EnsureSpace, graphics, x, width, ref y);
        DrawWrapped("Экспертная формула: " + prediction.ExpertFormulaPrediction.ToString("0.00") + " / 10", normalFont, XBrushes.Black);
        DrawWrapped("SDCA: " + prediction.SdcaPrediction.ToString("0.00") + " / 10", normalFont, XBrushes.Black);
        DrawWrapped("FastForest: " + prediction.FastForestPrediction.ToString("0.00") + " / 10", normalFont, XBrushes.Black);
        y += 8;

        DrawSection("Тестовые метрики моделей", headingFont, EnsureSpace, graphics, x, width, ref y);
        DrawWrapped("Экспертная формула — R² " + metrics.ExpertFormula.R2.ToString("0.000") + ", MAE " + metrics.ExpertFormula.MAE.ToString("0.00") + ", RMSE " + metrics.ExpertFormula.RMSE.ToString("0.00"), normalFont, XBrushes.Black);
        DrawWrapped("SDCA — R² " + metrics.Sdca.R2.ToString("0.000") + ", MAE " + metrics.Sdca.MAE.ToString("0.00") + ", RMSE " + metrics.Sdca.RMSE.ToString("0.00"), normalFont, XBrushes.Black);
        DrawWrapped("FastForest — R² " + metrics.FastForest.R2.ToString("0.000") + ", MAE " + metrics.FastForest.MAE.ToString("0.00") + ", RMSE " + metrics.FastForest.RMSE.ToString("0.00"), normalFont, XBrushes.Black);
        y += 8;

        DrawSection("Учебные рекомендации", headingFont, EnsureSpace, graphics, x, width, ref y);
        foreach (var item in recommendations)
        {
            DrawWrapped(item.Priority + " · " + item.Title, headingFont, item.IsCritical ? XBrushes.DarkRed : XBrushes.DarkSlateBlue);
            DrawWrapped("Правило " + item.RuleId + ": " + item.RuleCondition, smallFont, XBrushes.DarkSlateGray, 11);
            DrawWrapped(item.Text, normalFont, XBrushes.Black);
            y += 4;
        }

        y += 8;
        DrawWrapped("Важно: R², MAE и RMSE рассчитаны на тестовой части синтетической выборки. Они описывают экспериментальное качество моделей и не подтверждают точность прогноза для конкретного студента.", smallFont, XBrushes.DarkSlateGray, 11);
        DrawWrapped("Рекомендации основаны на прозрачных пороговых правилах. Пороги являются аналитическими ориентирами системы, а не официальными нормативами университета.", smallFont, XBrushes.DarkSlateGray, 11);

        graphics.Dispose();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static void Validate(
        JournalDetailHeader journal,
        JournalPredictionInputRow input,
        AcademicPredictionRow prediction,
        AcademicPredictionMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(prediction);
        ArgumentNullException.ThrowIfNull(metrics);
        if (!input.CanPredict)
            throw new InvalidOperationException("Для формирования отчёта недостаточно данных журнала.");
    }

    private static void AddInfoRow(IXLWorksheet sheet, int row, string label, string value)
    {
        sheet.Cell(row, 1).SetValue( label);
        sheet.Cell(row, 2).SetValue( SafeText(value));
        sheet.Range(row, 2, row, 4).Merge();
        sheet.Cell(row, 1).Style.Font.Bold = true;
    }

    private static void AddSectionTitle(IXLWorksheet sheet, int row, string title)
    {
        sheet.Cell(row, 1).SetValue( title);
        sheet.Range(row, 1, row, 4).Merge();
        sheet.Cell(row, 1).Style.Font.Bold = true;
        sheet.Cell(row, 1).Style.Font.FontSize = 12;
        sheet.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE7F5");
    }

    private static void AddTableHeader(IXLWorksheet sheet, int row, params string[] labels)
    {
        for (int i = 0; i < labels.Length; i++)
            sheet.Cell(row, i + 1).SetValue( labels[i]);
        sheet.Range(row, 1, row, labels.Length).Style.Font.Bold = true;
        sheet.Range(row, 1, row, labels.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#EDF2F8");
    }

    private static void AddMetricRow(IXLWorksheet sheet, ref int row, string name, decimal? value, string unit)
    {
        sheet.Cell(row, 1).SetValue( name);
        if (value.HasValue) sheet.Cell(row, 2).Value = value.Value;
        else sheet.Cell(row, 2).SetValue( "—");
        sheet.Cell(row, 3).SetValue( unit);
        row++;
    }

    private static void AddMetricRow(IXLWorksheet sheet, ref int row, string name, float? value, string unit)
    {
        sheet.Cell(row, 1).SetValue( name);
        if (value.HasValue) sheet.Cell(row, 2).Value = value.Value;
        else sheet.Cell(row, 2).SetValue( "—");
        sheet.Cell(row, 3).SetValue( unit);
        row++;
    }

    private static void AddPredictionRow(IXLWorksheet sheet, int row, string algorithm, float value)
    {
        sheet.Cell(row, 1).SetValue( algorithm);
        sheet.Cell(row, 2).Value = value;
        sheet.Cell(row, 3).SetValue( "0–10");
    }

    private static void AddModelMetricRow(IXLWorksheet sheet, int row, string algorithm, AcademicPredictionMetric metric)
    {
        sheet.Cell(row, 1).SetValue( algorithm);
        sheet.Cell(row, 2).Value = metric.R2;
        sheet.Cell(row, 3).Value = metric.MAE;
        sheet.Cell(row, 4).Value = metric.RMSE;
        sheet.Range(row, 2, row, 4).Style.NumberFormat.Format = "0.000";
    }

    private static string SafeText(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length > 0 && (text[0] == '=' || text[0] == '+' || text[0] == '-' || text[0] == '@' || text[0] == '\t' || text[0] == '\r'))
            text = "'" + text;
        return text;
    }

    private static IEnumerable<string> Wrap(string text, int maxLength)
    {
        string remaining = text ?? "";
        while (remaining.Length > maxLength)
        {
            int split = remaining.LastIndexOf(' ', maxLength, maxLength);
            if (split <= 0) split = maxLength;
            yield return remaining.Substring(0, split);
            remaining = remaining.Substring(split).TrimStart();
        }
        if (remaining.Length > 0)
            yield return remaining;
    }

    private static void DrawSection(
        string title,
        XFont font,
        Action<double> ensureSpace,
        XGraphics graphics,
        double x,
        double width,
        ref double y)
    {
        ensureSpace(22);
        graphics.DrawString(title, font, XBrushes.DarkSlateBlue,
            new XRect(x, y, width, 17), XStringFormats.TopLeft);
        y += 21;
    }

    private static void EnsureFontResolver()
    {
        lock (FontResolverSync)
        {
            if (GlobalFontSettings.FontResolver is null)
                GlobalFontSettings.FontResolver = new WindowsArialFontResolver();
        }
    }

    private sealed class WindowsArialFontResolver : IFontResolver
    {
        private readonly string _fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        public string DefaultFontName => "Arial";

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            string face = isBold && isItalic ? "arialbi"
                : isBold ? "arialbd"
                : isItalic ? "ariali"
                : "arial";
            return new FontResolverInfo(face);
        }

        public byte[]? GetFont(string faceName)
        {
            string path = Path.Combine(_fontsFolder, faceName + ".ttf");
            if (File.Exists(path))
                return File.ReadAllBytes(path);
            string fallback = Path.Combine(_fontsFolder, "arial.ttf");
            if (File.Exists(fallback))
                return File.ReadAllBytes(fallback);
            throw new FileNotFoundException("Шрифт Arial не найден. Установите Arial в Windows.", fallback);
        }
    }
}
