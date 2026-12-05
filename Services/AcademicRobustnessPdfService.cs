using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using StudentPerformancePredictor.Services;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Формирует многостраничный PDF-отчёт по повторным экспериментам.
    /// </summary>
    public static class AcademicRobustnessPdfService
    {
        private static readonly XColor Accent = XColor.FromArgb(41, 98, 163);
        private static readonly XColor LightFill = XColor.FromArgb(239, 244, 250);
        private static readonly XColor Grid = XColor.FromArgb(215, 222, 232);
        private static readonly XColor Text = XColor.FromArgb(38, 45, 56);
        private static readonly XColor Muted = XColor.FromArgb(100, 110, 125);

        public static void ExportToPdf(AcademicRobustnessResult result, string filePath)
        {
            if (result == null)
                throw new ArgumentNullException("result");
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Не указан путь для сохранения PDF.", "filePath");
            if (result.Summaries == null || result.Summaries.Count == 0)
                throw new InvalidOperationException("Нет результатов для формирования отчёта.");

            EnsureFontResolver();

            PdfDocument document = new PdfDocument();
            document.Info.Title = "Отчёт о проверке устойчивости моделей прогнозирования успеваемости";
            document.Info.Subject = "Повторные вычислительные эксперименты на синтетических данных";
            document.Info.Creator = "StudentPerformancePredictor";

            List<XImage> embeddedImages = new List<XImage>();
            List<MemoryStream> imageStreams = new List<MemoryStream>();
            try
            {
                DrawSummaryPage(document, result);
                DrawChartsPage(document, result, embeddedImages, imageStreams);
                DrawSensitivityPage(document, result);
                DrawDetailsPage(document, result);

                document.Save(filePath);
            }
            finally
            {
                foreach (XImage image in embeddedImages)
                    image.Dispose();
                foreach (MemoryStream stream in imageStreams)
                    stream.Dispose();
                document.Dispose();
            }
        }

        /// <summary>
        /// Формирует отдельный PDF-отчёт по независимой проверке FastForest 200/50.
        /// </summary>
        public static void ExportIndependentValidationToPdf(
            AcademicIndependentValidationResult result,
            string filePath)
        {
            if (result == null)
                throw new ArgumentNullException("result");
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Не указан путь для сохранения PDF.", "filePath");
            if (result.Summaries == null || result.Summaries.Count == 0 ||
                result.RunDetails == null || result.RunDetails.Count == 0)
                throw new InvalidOperationException("Нет результатов независимой проверки для формирования отчёта.");

            EnsureFontResolver();

            PdfDocument document = new PdfDocument();
            document.Info.Title = "Независимая проверка FastForest 200/50";
            document.Info.Subject = "Повторная оценка моделей на новых синтетических выборках";
            document.Info.Creator = "StudentPerformancePredictor";

            List<XImage> embeddedImages = new List<XImage>();
            List<MemoryStream> imageStreams = new List<MemoryStream>();
            try
            {
                DrawIndependentSummaryPage(document, result);
                DrawIndependentChartsPage(document, result, embeddedImages, imageStreams);
                DrawIndependentDetailsPage(document, result);
                document.Save(filePath);
            }
            finally
            {
                foreach (XImage image in embeddedImages)
                    image.Dispose();
                foreach (MemoryStream stream in imageStreams)
                    stream.Dispose();
                document.Dispose();
            }
        }

        private static void DrawIndependentSummaryPage(
            PdfDocument document,
            AcademicIndependentValidationResult result)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 17, XFontStyleEx.Bold);
            XFont headerFont = new XFont("arial", 10, XFontStyleEx.Bold);
            XFont normalFont = new XFont("arial", 9, XFontStyleEx.Regular);
            XFont smallFont = new XFont("arial", 8, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "НЕЗАВИСИМАЯ ПРОВЕРКА МОДЕЛЕЙ ПРОГНОЗИРОВАНИЯ", titleFont);
            double x = 38;
            double y = 76;
            double width = page.Width.Point - 76;

            AcademicRobustnessRunDetail firstRun = result.RunDetails[0];
            int actualTrainingCount = firstRun.TrainingRecordCount;
            int actualTestCount = firstRun.TestRecordCount;
            double actualTestPercentage = result.RecordCount > 0
                ? actualTestCount * 100.0 / result.RecordCount
                : 0.0;
            double actualTrainingPercentage = result.RecordCount > 0
                ? actualTrainingCount * 100.0 / result.RecordCount
                : 0.0;

            string parameters = "Дата: " + result.GeneratedAt.ToString("dd.MM.yyyy HH:mm") +
                ". Сценарий: нелинейный. DataSeed (генерация данных): " + string.Join(", ", result.Seeds) +
                ". SplitSeed (разбиение): " + result.SplitSeed +
                ". Всего наблюдений: " + result.RecordCount +
                ". Задано для теста: " + (result.TestFraction * 100.0).ToString("F0") + "%" +
                ". Фактически: обучение — " + actualTrainingCount + " (" +
                actualTrainingPercentage.ToString("F2") + "%), тест — " + actualTestCount + " (" +
                actualTestPercentage.ToString("F2") + "%).";
            DrawParagraph(gfx, parameters, normalFont, new XSolidBrush(Text),
                new XRect(x, y, width, 58));
            y += 66;

            string forestParameters = "Зафиксированная FastForest: " + result.FastForestNumberOfTrees +
                " деревьев, " + result.FastForestNumberOfLeaves + " листьев, минимум " +
                result.FastForestMinimumExampleCountPerLeaf + " примеров в листе.";
            DrawParagraph(gfx, forestParameters, normalFont, new XSolidBrush(Text),
                new XRect(x, y, width, 24));
            y += 34;

            gfx.DrawString("Сводные результаты (среднее ± выборочное стандартное отклонение)",
                headerFont, new XSolidBrush(Accent), new XRect(x, y, width, 18), XStringFormats.TopLeft);
            y += 24;

            double[] widths = { 220, 182, 182, 182 };
            string[] headers = { "Модель", "MAE: среднее ± SD", "RMSE: среднее ± SD", "R²: среднее ± SD" };
            y = DrawTableHeader(gfx, x, y, widths, headers, headerFont);

            int rowIndex = 0;
            foreach (AcademicRobustnessSummary summary in result.Summaries)
            {
                AcademicMetricStatistics stats = summary.Statistics;
                string[] cells =
                {
                    summary.ModelName,
                    FormatPair(stats.MeanMAE, stats.StandardDeviationMAE),
                    FormatPair(stats.MeanRMSE, stats.StandardDeviationRMSE),
                    FormatPair(stats.MeanR2, stats.StandardDeviationR2)
                };
                y = DrawTableRow(gfx, x, y, widths, cells, normalFont, 31, rowIndex++);
            }

            y += 28;
            gfx.DrawString("Методика и ограничения", headerFont,
                new XSolidBrush(Accent), new XRect(x, y, width, 18), XStringFormats.TopLeft);
            y += 23;
            DrawParagraph(gfx, result.MethodologyNotice, smallFont,
                new XSolidBrush(Text), new XRect(x, y, width, page.Height.Point - y - 34));

            DrawPageNumber(gfx, page, 1, 3);
        }

        private static void DrawIndependentChartsPage(
            PdfDocument document,
            AcademicIndependentValidationResult result,
            IList<XImage> embeddedImages,
            IList<MemoryStream> imageStreams)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 16, XFontStyleEx.Bold);
            XFont smallFont = new XFont("arial", 8, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "ГРАФИЧЕСКОЕ СРАВНЕНИЕ НА НОВЫХ НАБОРАХ ДАННЫХ", titleFont);
            double x = 34;
            double chartWidth = page.Width.Point - 68;
            double chartHeight = 150;
            double y = 64;

            DrawChartImage(gfx,
                AcademicIndependentValidationChartRenderer.RenderMae(result.Summaries, 1100, 220),
                x, y, chartWidth, chartHeight, embeddedImages, imageStreams);
            y += chartHeight + 8;
            DrawChartImage(gfx,
                AcademicIndependentValidationChartRenderer.RenderRmse(result.Summaries, 1100, 220),
                x, y, chartWidth, chartHeight, embeddedImages, imageStreams);
            y += chartHeight + 8;
            DrawChartImage(gfx,
                AcademicIndependentValidationChartRenderer.RenderR2(result.Summaries, 1100, 220),
                x, y, chartWidth, chartHeight, embeddedImages, imageStreams);

            gfx.DrawString("Столбцы показывают средние значения, усики — ± одно стандартное отклонение.",
                smallFont, new XSolidBrush(Muted),
                new XRect(35, page.Height.Point - 27, 650, 14), XStringFormats.TopLeft);
            DrawPageNumber(gfx, page, 2, 3);
        }

        private static void DrawIndependentDetailsPage(
            PdfDocument document,
            AcademicIndependentValidationResult result)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 15, XFontStyleEx.Bold);
            XFont headerFont = new XFont("arial", 8, XFontStyleEx.Bold);
            XFont cellFont = new XFont("arial", 8, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "ПРИЛОЖЕНИЕ. РЕЗУЛЬТАТЫ ОТДЕЛЬНЫХ ПОВТОРОВ", titleFont);
            double x = 32;
            double y = 78;
            double[] widths = { 82, 82, 225, 75, 58, 75, 75, 65 };
            string[] headers = { "DataSeed", "SplitSeed", "Модель", "Обучение", "Тест", "MAE", "RMSE", "R²" };
            y = DrawTableHeader(gfx, x, y, widths, headers, headerFont);

            int rowIndex = 0;
            foreach (AcademicRobustnessRunDetail detail in result.RunDetails)
            {
                string[] cells =
                {
                    detail.Seed.ToString(),
                    result.SplitSeed.ToString(),
                    detail.ModelName,
                    detail.TrainingRecordCount.ToString(),
                    detail.TestRecordCount.ToString(),
                    detail.MAE.ToString("F4"),
                    detail.RMSE.ToString("F4"),
                    detail.R2.ToString("F4")
                };
                y = DrawTableRow(gfx, x, y, widths, cells, cellFont, 22, rowIndex++);
            }

            DrawPageNumber(gfx, page, 3, 3);
        }

        private static void EnsureFontResolver()
        {
            if (GlobalFontSettings.FontResolver == null)
                GlobalFontSettings.FontResolver = new WindowsFontResolver();
        }

        private static void DrawSummaryPage(PdfDocument document, AcademicRobustnessResult result)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 18, XFontStyleEx.Bold);
            XFont headerFont = new XFont("arial", 10, XFontStyleEx.Bold);
            XFont normalFont = new XFont("arial", 9, XFontStyleEx.Regular);
            XFont smallFont = new XFont("arial", 8, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "ОТЧЁТ О ПРОВЕРКЕ УСТОЙЧИВОСТИ МОДЕЛЕЙ", titleFont);
            double x = 38;
            double y = 82;
            double width = page.Width.Point - 76;

            gfx.DrawString("Дата формирования: " + result.GeneratedAt.ToString("dd.MM.yyyy HH:mm"),
                normalFont, new XSolidBrush(Muted), new XRect(x, y, width, 16), XStringFormats.TopLeft);
            y += 20;

            string parameters = "Наблюдений в одном прогоне: " + result.RecordCount +
                "; доля тестовой выборки: " + (result.TestFraction * 100.0).ToString("F0") + "%" +
                "; Seed: " + string.Join(", ", result.Seeds) +
                "; выполнено прогонов: " + result.CompletedExperimentCount + ".";
            gfx.DrawString(parameters, normalFont, new XSolidBrush(Text),
                new XRect(x, y, width, 18), XStringFormats.TopLeft);
            y += 28;

            gfx.DrawString("1. Сводные результаты по сценариям", headerFont,
                new XSolidBrush(Accent), new XRect(x, y, width, 18), XStringFormats.TopLeft);
            y += 23;

            double[] widths = { 170, 220, 130, 130, 100 };
            string[] headers = { "Сценарий", "Модель", "MAE: среднее ± SD", "RMSE: среднее ± SD", "R²: среднее ± SD" };
            y = DrawTableHeader(gfx, x, y, widths, headers, headerFont);

            XFont cellFont = new XFont("arial", 8, XFontStyleEx.Regular);
            int rowIndex = 0;
            foreach (AcademicRobustnessSummary summary in result.Summaries)
            {
                AcademicMetricStatistics s = summary.Statistics;
                string[] cells =
                {
                    summary.ScenarioName,
                    summary.ModelName,
                    FormatPair(s.MeanMAE, s.StandardDeviationMAE),
                    FormatPair(s.MeanRMSE, s.StandardDeviationRMSE),
                    FormatPair(s.MeanR2, s.StandardDeviationR2)
                };
                y = DrawTableRow(gfx, x, y, widths, cells, cellFont, 29, rowIndex++);
            }

            y += 15;
            gfx.DrawString("Методика и интерпретация", headerFont,
                new XSolidBrush(Accent), new XRect(x, y, width, 18), XStringFormats.TopLeft);
            y += 22;

            string interpretation = result.MethodologyNotice +
                " MAE и RMSE измеряют ошибку прогноза в баллах: меньше — лучше. R² показывает долю объяснённой " +
                "вариации и может быть отрицательным. Среднее отражает типичный результат, SD — разброс между Seed.";
            DrawParagraph(gfx, interpretation, smallFont,
                new XSolidBrush(Text), new XRect(x, y, width, page.Height.Point - y - 32));

            DrawPageNumber(gfx, page, 1, 4);
        }

        private static void DrawChartsPage(
            PdfDocument document,
            AcademicRobustnessResult result,
            IList<XImage> embeddedImages,
            IList<MemoryStream> imageStreams)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 16, XFontStyleEx.Bold);
            XFont smallFont = new XFont("arial", 8, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "ГРАФИЧЕСКОЕ СРАВНЕНИЕ МОДЕЛЕЙ", titleFont);
            double x = 34;
            double chartWidth = page.Width.Point - 68;
            double chartHeight = 155;
            double y = 63;

            DrawChartImage(gfx, AcademicRobustnessChartRenderer.RenderMae(result.Summaries, 1100, 220),
                x, y, chartWidth, chartHeight, embeddedImages, imageStreams);
            y += chartHeight + 10;
            DrawChartImage(gfx, AcademicRobustnessChartRenderer.RenderRmse(result.Summaries, 1100, 220),
                x, y, chartWidth, chartHeight, embeddedImages, imageStreams);
            y += chartHeight + 10;
            DrawChartImage(gfx, AcademicRobustnessChartRenderer.RenderR2(result.Summaries, 1100, 220),
                x, y, chartWidth, chartHeight, embeddedImages, imageStreams);

            gfx.DrawString("Усики соответствуют интервалу ± одно стандартное отклонение. R² сравнивайте только внутри одного сценария.",
                smallFont, new XSolidBrush(Muted),
                new XRect(35, page.Height.Point - 27, 600, 14), XStringFormats.TopLeft);
            DrawPageNumber(gfx, page, 2, 4);
        }

        private static void DrawSensitivityPage(PdfDocument document, AcademicRobustnessResult result)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 16, XFontStyleEx.Bold);
            XFont headerFont = new XFont("arial", 10, XFontStyleEx.Bold);
            XFont normalFont = new XFont("arial", 9, XFontStyleEx.Regular);
            XFont cellFont = new XFont("arial", 9, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "АНАЛИЗ ЧУВСТВИТЕЛЬНОСТИ FASTFOREST", titleFont);
            double x = 38;
            double y = 78;
            double[] widths = { 120, 80, 80, 135, 125, 125, 90 };
            string[] headers =
            {
                "Сценарий", "Деревьев", "Листьев", "Мин. примеров в листе",
                "MAE: среднее ± SD", "RMSE: среднее ± SD", "R²: среднее ± SD"
            };
            y = DrawTableHeader(gfx, x, y, widths, headers, headerFont);

            int rowIndex = 0;
            foreach (FastForestSensitivitySummary summary in result.FastForestSensitivity)
            {
                AcademicMetricStatistics s = summary.Statistics;
                string[] cells =
                {
                    "Нелинейный",
                    summary.NumberOfTrees.ToString(),
                    summary.NumberOfLeaves.ToString(),
                    summary.MinimumExampleCountPerLeaf.ToString(),
                    FormatPair(s.MeanMAE, s.StandardDeviationMAE),
                    FormatPair(s.MeanRMSE, s.StandardDeviationRMSE),
                    FormatPair(s.MeanR2, s.StandardDeviationR2)
                };
                y = DrawTableRow(gfx, x, y, widths, cells, cellFont, 32, rowIndex++);
            }

            y += 26;
            gfx.DrawString("Интерпретация", headerFont, new XSolidBrush(Accent),
                new XRect(x, y, page.Width.Point - 76, 18), XStringFormats.TopLeft);
            y += 25;

            string note = "Таблица показывает, как меняются метрики FastForest при изменении числа деревьев " +
                "и числа листьев. В первой группе фиксировано 25 листьев и изменяется количество деревьев; " +
                "во второй группе фиксировано 200 деревьев и изменяется количество листьев. Для каждой " +
                "конфигурации используются одни и те же пять Seed. Сравнение является анализом " +
                "чувствительности параметров. Оно не доказывает, что конфигурация с лучшей средней метрикой " +
                "будет лучшей на новых реальных данных.";
            DrawParagraph(gfx, note, normalFont, new XSolidBrush(Text),
                new XRect(x, y, page.Width.Point - 76, 82));

            DrawPageNumber(gfx, page, 3, 4);
        }

        private static void DrawDetailsPage(PdfDocument document, AcademicRobustnessResult result)
        {
            PdfPage page = CreateLandscapePage(document);
            XGraphics gfx = XGraphics.FromPdfPage(page);
            XFont titleFont = new XFont("arial", 15, XFontStyleEx.Bold);
            XFont headerFont = new XFont("arial", 7.5, XFontStyleEx.Bold);
            XFont cellFont = new XFont("arial", 7.5, XFontStyleEx.Regular);

            DrawPageHeader(gfx, page, "ПРИЛОЖЕНИЕ. РЕЗУЛЬТАТЫ ОТДЕЛЬНЫХ ПОВТОРОВ", titleFont);
            double x = 27;
            double y = 73;
            double[] widths = { 150, 48, 260, 75, 58, 75, 75, 65 };
            string[] headers =
            {
                "Сценарий", "Seed", "Модель", "Обучение", "Тест", "MAE", "RMSE", "R²"
            };
            y = DrawTableHeader(gfx, x, y, widths, headers, headerFont);

            int rowIndex = 0;
            foreach (AcademicRobustnessRunDetail detail in result.RunDetails)
            {
                string[] cells =
                {
                    detail.ScenarioName,
                    detail.Seed.ToString(),
                    detail.ModelName,
                    detail.TrainingRecordCount.ToString(),
                    detail.TestRecordCount.ToString(),
                    detail.MAE.ToString("F4"),
                    detail.RMSE.ToString("F4"),
                    detail.R2.ToString("F4")
                };
                y = DrawTableRow(gfx, x, y, widths, cells, cellFont, 10.2, rowIndex++);
            }

            DrawPageNumber(gfx, page, 4, 4);
        }

        private static PdfPage CreateLandscapePage(PdfDocument document)
        {
            PdfPage page = document.AddPage();
            page.Size = PageSize.A4;
            page.Orientation = PageOrientation.Landscape;
            return page;
        }

        private static void DrawPageHeader(XGraphics gfx, PdfPage page, string title, XFont font)
        {
            double margin = 30;
            double width = page.Width.Point - margin * 2;
            gfx.DrawRectangle(new XSolidBrush(Accent), margin, 22, width, 34);
            gfx.DrawString(title, font, XBrushes.White,
                new XRect(margin + 12, 27, width - 24, 24), XStringFormats.CenterLeft);
        }

        private static double DrawTableHeader(
            XGraphics gfx, double x, double y, double[] widths, string[] headers, XFont font)
        {
            double currentX = x;
            double height = 28;
            for (int i = 0; i < widths.Length; i++)
            {
                gfx.DrawRectangle(new XSolidBrush(Accent), currentX, y, widths[i], height);
                gfx.DrawRectangle(new XPen(XColors.White, 0.5), currentX, y, widths[i], height);
                gfx.DrawString(headers[i], font, XBrushes.White,
                    new XRect(currentX + 4, y + 2, widths[i] - 8, height - 4), XStringFormats.CenterLeft);
                currentX += widths[i];
            }
            return y + height;
        }

        private static double DrawTableRow(
            XGraphics gfx,
            double x,
            double y,
            double[] widths,
            string[] cells,
            XFont font,
            double height,
            int rowIndex)
        {
            double currentX = x;
            for (int i = 0; i < widths.Length; i++)
            {
                XColor fill = rowIndex % 2 == 0 ? LightFill : XColors.White;
                gfx.DrawRectangle(new XSolidBrush(fill), currentX, y, widths[i], height);
                gfx.DrawRectangle(new XPen(Grid, 0.5), currentX, y, widths[i], height);
                gfx.DrawString(cells[i] ?? string.Empty, font, new XSolidBrush(Text),
                    new XRect(currentX + 4, y + 1, widths[i] - 8, height - 2), XStringFormats.CenterLeft);
                currentX += widths[i];
            }
            return y + height;
        }

        private static void DrawParagraph(
            XGraphics gfx,
            string text,
            XFont font,
            XBrush brush,
            XRect area)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            string[] words = text.Replace("\r", " ").Replace("\n", " ")
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string line = string.Empty;
            double y = area.Y;
            double lineHeight = font.Size * 1.6;

            foreach (string word in words)
            {
                string candidate = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && gfx.MeasureString(candidate, font).Width > area.Width)
                {
                    if (y + lineHeight > area.Bottom)
                        return;

                    gfx.DrawString(line, font, brush,
                        new XRect(area.X, y, area.Width, lineHeight), XStringFormats.TopLeft);
                    y += lineHeight;
                    line = word;
                }
                else
                {
                    line = candidate;
                }
            }

            if (line.Length > 0 && y + lineHeight <= area.Bottom)
            {
                gfx.DrawString(line, font, brush,
                    new XRect(area.X, y, area.Width, lineHeight), XStringFormats.TopLeft);
            }
        }

        private static void DrawChartImage(
            XGraphics gfx,
            System.Drawing.Bitmap bitmap,
            double x,
            double y,
            double width,
            double height,
            IList<XImage> embeddedImages,
            IList<MemoryStream> imageStreams)
        {
            using (bitmap)
            {
                MemoryStream stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                stream.Position = 0;
                XImage image = XImage.FromStream(stream);
                imageStreams.Add(stream);
                embeddedImages.Add(image);
                gfx.DrawImage(image, x, y, width, height);
            }
        }

        private static string FormatPair(double mean, double deviation)
        {
            return mean.ToString("F4") + " ± " + deviation.ToString("F4");
        }

        private static void DrawPageNumber(XGraphics gfx, PdfPage page, int pageNumber, int totalPages)
        {
            XFont font = new XFont("arial", 7, XFontStyleEx.Regular);
            gfx.DrawString("Страница " + pageNumber + " из " + totalPages,
                font, new XSolidBrush(Muted),
                new XRect(0, page.Height.Point - 20, page.Width.Point - 28, 12),
                XStringFormats.TopRight);
        }
    }
}
