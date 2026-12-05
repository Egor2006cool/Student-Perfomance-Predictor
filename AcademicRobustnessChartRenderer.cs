using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Рисует сопоставимые диаграммы для окна анализа и PDF-отчёта.
    /// Усики показывают интервал в одно стандартное отклонение от среднего.
    /// </summary>
    public static class AcademicRobustnessChartRenderer
    {
        private sealed class ChartMetric
        {
            public string Title { get; set; }
            public Func<AcademicMetricStatistics, double> Mean { get; set; }
            public Func<AcademicMetricStatistics, double> Deviation { get; set; }
            public string AxisLabel { get; set; }
            public bool StartsAtZero { get; set; }
        }

        private static readonly Color[] ModelColors =
        {
            Color.FromArgb(230, 153, 55),
            Color.FromArgb(65, 130, 220),
            Color.FromArgb(54, 166, 120)
        };

        public static Bitmap RenderMae(IList<AcademicRobustnessSummary> summaries, int width, int height)
        {
            return Render(summaries, new ChartMetric
            {
                Title = "Сравнение средней абсолютной ошибки (MAE)",
                Mean = x => x.MeanMAE,
                Deviation = x => x.StandardDeviationMAE,
                AxisLabel = "MAE, балла",
                StartsAtZero = true
            }, width, height);
        }

        public static Bitmap RenderRmse(IList<AcademicRobustnessSummary> summaries, int width, int height)
        {
            return Render(summaries, new ChartMetric
            {
                Title = "Сравнение среднеквадратичной ошибки (RMSE)",
                Mean = x => x.MeanRMSE,
                Deviation = x => x.StandardDeviationRMSE,
                AxisLabel = "RMSE, балла",
                StartsAtZero = true
            }, width, height);
        }

        public static Bitmap RenderR2(IList<AcademicRobustnessSummary> summaries, int width, int height)
        {
            return Render(summaries, new ChartMetric
            {
                Title = "Сравнение коэффициента детерминации (R²)",
                Mean = x => x.MeanR2,
                Deviation = x => x.StandardDeviationR2,
                AxisLabel = "R²",
                StartsAtZero = false
            }, width, height);
        }

        private static Bitmap Render(
            IList<AcademicRobustnessSummary> summaries,
            ChartMetric metric,
            int width,
            int height)
        {
            if (width < 400) width = 400;
            if (height < 180) height = 180;

            Bitmap bitmap = new Bitmap(width, height);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Font titleFont = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (Font axisFont = new Font("Segoe UI", 8f, FontStyle.Regular))
            using (Font valueFont = new Font("Segoe UI", 7.5f, FontStyle.Regular))
            using (Font legendFont = new Font("Segoe UI", 8f, FontStyle.Regular))
            using (Pen gridPen = new Pen(Color.FromArgb(225, 229, 236), 1f))
            using (Pen axisPen = new Pen(Color.FromArgb(95, 105, 120), 1.2f))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(45, 50, 60)))
            using (SolidBrush mutedBrush = new SolidBrush(Color.FromArgb(110, 118, 130)))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                graphics.Clear(Color.White);

                using (StringFormat centered = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                {
                    graphics.DrawString(metric.Title, titleFont, textBrush,
                        new RectangleF(10, 4, width - 20, 23), centered);
                }

                if (summaries == null || summaries.Count == 0)
                {
                    graphics.DrawString("Нет результатов для построения графика.", axisFont,
                        mutedBrush, new PointF(20, 45));
                    return bitmap;
                }

                int left = 58;
                int right = 22;
                int top = 38;
                int bottom = 54;
                float plotWidth = width - left - right;
                float plotHeight = height - top - bottom;

                double minimum = metric.StartsAtZero
                    ? 0.0
                    : summaries.Min(x => metric.Mean(x.Statistics) - metric.Deviation(x.Statistics));
                double maximum = summaries.Max(x => metric.Mean(x.Statistics) + metric.Deviation(x.Statistics));

                if (metric.StartsAtZero)
                    maximum = Math.Max(0.1, maximum * 1.18);
                else
                {
                    minimum = Math.Min(0.0, minimum);
                    maximum = Math.Max(0.0, maximum);
                    double range = maximum - minimum;
                    if (range < 0.1) range = 0.1;
                    minimum -= range * 0.08;
                    maximum += range * 0.12;
                }

                if (maximum <= minimum)
                    maximum = minimum + 1.0;

                Func<double, float> toY = value =>
                    top + (float)((maximum - value) / (maximum - minimum) * plotHeight);

                // Горизонтальная сетка и подписи шкалы.
                const int gridCount = 4;
                for (int i = 0; i <= gridCount; i++)
                {
                    double value = maximum - (maximum - minimum) * i / gridCount;
                    float y = top + plotHeight * i / gridCount;
                    graphics.DrawLine(gridPen, left, y, left + plotWidth, y);
                    graphics.DrawString(value.ToString("F2"), valueFont, mutedBrush,
                        new RectangleF(4, y - 8, left - 10, 16),
                        new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
                }

                graphics.DrawLine(axisPen, left, top, left, top + plotHeight);
                graphics.DrawLine(axisPen, left, top + plotHeight, left + plotWidth, top + plotHeight);
                graphics.DrawString(metric.AxisLabel, axisFont, mutedBrush,
                    new PointF(5, top - 15));

                string[] scenarioNames = { "Контроль", "Линейный", "Нелинейный" };
                SyntheticAcademicScenario[] scenarios =
                {
                    SyntheticAcademicScenario.WeightedControl,
                    SyntheticAcademicScenario.IndependentLinear,
                    SyntheticAcademicScenario.Nonlinear
                };
                string[] modelNames = { "Экспертная", "SDCA", "FastForest" };

                float groupWidth = plotWidth / 3f;
                float barWidth = Math.Min(30f, groupWidth / 5.0f);
                float innerGap = Math.Max(5f, barWidth * 0.22f);
                float totalBarsWidth = barWidth * 3f + innerGap * 2f;

                for (int scenarioIndex = 0; scenarioIndex < scenarios.Length; scenarioIndex++)
                {
                    float groupStart = left + scenarioIndex * groupWidth;
                    float firstBar = groupStart + (groupWidth - totalBarsWidth) / 2f;

                    for (int modelIndex = 0; modelIndex < modelNames.Length; modelIndex++)
                    {
                        AcademicRobustnessSummary summary = summaries.FirstOrDefault(item =>
                            item.Scenario == scenarios[scenarioIndex] &&
                            item.ModelShortName == modelNames[modelIndex]);

                        if (summary == null)
                            continue;

                        double mean = metric.Mean(summary.Statistics);
                        double deviation = metric.Deviation(summary.Statistics);
                        float x = firstBar + modelIndex * (barWidth + innerGap);
                        float yMean = toY(mean);
                        float yZero = toY(Math.Max(0.0, minimum));
                        float barTop = Math.Min(yMean, yZero);
                        float barHeight = Math.Max(1f, Math.Abs(yZero - yMean));

                        using (SolidBrush barBrush = new SolidBrush(ModelColors[modelIndex]))
                            graphics.FillRectangle(barBrush, x, barTop, barWidth, barHeight);

                        // Усик: среднее ± одно стандартное отклонение.
                        float whiskerTop = toY(mean + deviation);
                        float whiskerBottom = toY(mean - deviation);
                        float centerX = x + barWidth / 2f;
                        using (Pen whiskerPen = new Pen(Color.FromArgb(65, 65, 75), 1.2f))
                        {
                            graphics.DrawLine(whiskerPen, centerX, whiskerTop, centerX, whiskerBottom);
                            graphics.DrawLine(whiskerPen, centerX - 4, whiskerTop, centerX + 4, whiskerTop);
                            graphics.DrawLine(whiskerPen, centerX - 4, whiskerBottom, centerX + 4, whiskerBottom);
                        }

                        string label = mean.ToString("F3");
                        SizeF labelSize = graphics.MeasureString(label, valueFont);
                        float labelY = Math.Max(top - 1, Math.Min(barTop, whiskerTop) - labelSize.Height - 1);
                        graphics.DrawString(label, valueFont, textBrush,
                            new PointF(centerX - labelSize.Width / 2f, labelY));
                    }

                    using (StringFormat centered = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    })
                    {
                        graphics.DrawString(scenarioNames[scenarioIndex], axisFont, textBrush,
                            new RectangleF(groupStart, top + plotHeight + 5, groupWidth, 18), centered);
                    }
                }

                // Легенда.
                float legendY = height - 23;
                float legendX = Math.Max(left, (width - 405) / 2f);
                for (int i = 0; i < modelNames.Length; i++)
                {
                    using (SolidBrush swatch = new SolidBrush(ModelColors[i]))
                        graphics.FillRectangle(swatch, legendX, legendY + 2, 12, 12);
                    graphics.DrawString(modelNames[i], legendFont, textBrush,
                        new PointF(legendX + 17, legendY));
                    legendX += i == 0 ? 135 : 130;
                }
            }

            return bitmap;
        }
    }

    /// <summary>
    /// Диагностические графики одного контролируемого эксперимента.
    /// Отображаются прогнозы всех трёх методов на общей тестовой выборке.
    /// </summary>
    public static class AcademicModelExperimentChartRenderer
    {
        private static readonly string[] ModelNames =
        {
            "Экспертная формула",
            "SDCA",
            "FastForest"
        };

        private static readonly Color[] ModelColors =
        {
            Color.FromArgb(45, 130, 235),
            Color.FromArgb(232, 145, 45),
            Color.FromArgb(35, 175, 125)
        };

        public static Image RenderActualVsPredicted(
            IList<AcademicPredictionComparison> comparisons,
            int width,
            int height,
            bool darkTheme)
        {
            Bitmap bitmap = new Bitmap(Math.Max(360, width), Math.Max(260, height));
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                Color background = darkTheme ? Color.FromArgb(13, 25, 55) : Color.White;
                Color text = darkTheme ? Color.FromArgb(230, 238, 250) : Color.FromArgb(35, 48, 65);
                Color muted = darkTheme ? Color.FromArgb(157, 174, 202) : Color.FromArgb(95, 108, 126);
                Color grid = darkTheme ? Color.FromArgb(42, 61, 93) : Color.FromArgb(224, 230, 238);
                Color axis = darkTheme ? Color.FromArgb(115, 137, 170) : Color.FromArgb(125, 137, 152);

                graphics.Clear(background);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                using (Font titleFont = new Font("Segoe UI", 13f, FontStyle.Bold))
                using (Font axisFont = new Font("Segoe UI", 9f, FontStyle.Regular))
                using (Font tickFont = new Font("Segoe UI", 8f, FontStyle.Regular))
                using (Font legendFont = new Font("Segoe UI", 8.3f, FontStyle.Regular))
                using (SolidBrush textBrush = new SolidBrush(text))
                using (SolidBrush mutedBrush = new SolidBrush(muted))
                using (Pen gridPen = new Pen(grid, 1f))
                using (Pen axisPen = new Pen(axis, 1.2f))
                using (Pen idealPen = new Pen(Color.FromArgb(220, 190, 90), 1.8f))
                using (StringFormat centered = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                using (StringFormat rightAligned = new StringFormat
                {
                    Alignment = StringAlignment.Far,
                    LineAlignment = StringAlignment.Center
                })
                {
                    graphics.DrawString("Фактическая оценка и прогноз", titleFont,
                        textBrush, new PointF(14f, 10f));

                    if (comparisons == null || comparisons.Count == 0)
                    {
                        graphics.DrawString("Нет результатов для построения графика.",
                            axisFont, mutedBrush, new PointF(20f, 52f));
                        return bitmap;
                    }

                    Rectangle plot = new Rectangle(70, 50, bitmap.Width - 100, bitmap.Height - 125);
                    for (int tick = 0; tick <= 10; tick += 2)
                    {
                        float x = plot.Left + plot.Width * tick / 10f;
                        float y = plot.Bottom - plot.Height * tick / 10f;
                        graphics.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
                        graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                        graphics.DrawString(tick.ToString(), tickFont, mutedBrush,
                            new RectangleF(x - 15f, plot.Bottom + 4f, 30f, 18f), centered);
                        graphics.DrawString(tick.ToString(), tickFont, mutedBrush,
                            new RectangleF(28f, y - 9f, 34f, 18f), rightAligned);
                    }

                    graphics.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
                    graphics.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
                    idealPen.DashStyle = DashStyle.Dash;
                    graphics.DrawLine(idealPen, plot.Left, plot.Bottom, plot.Right, plot.Top);

                    DrawPredictionSeries(graphics, plot, comparisons, 0);
                    DrawPredictionSeries(graphics, plot, comparisons, 1);
                    DrawPredictionSeries(graphics, plot, comparisons, 2);

                    graphics.DrawString("Фактическая оценка, баллы", axisFont, mutedBrush,
                        new RectangleF(plot.Left, bitmap.Height - 43f, plot.Width, 20f), centered);

                    GraphicsState state = graphics.Save();
                    graphics.TranslateTransform(17f, plot.Top + plot.Height / 2f);
                    graphics.RotateTransform(-90f);
                    graphics.DrawString("Прогноз, баллы", axisFont, mutedBrush,
                        new RectangleF(-plot.Height / 2f, -10f, plot.Height, 20f), centered);
                    graphics.Restore(state);

                    DrawLegend(graphics, bitmap.Width, bitmap.Height, text, legendFont);
                }
            }

            return bitmap;
        }

        public static Image RenderResiduals(
            IList<AcademicPredictionComparison> comparisons,
            int width,
            int height,
            bool darkTheme)
        {
            Bitmap bitmap = new Bitmap(Math.Max(360, width), Math.Max(260, height));
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                Color background = darkTheme ? Color.FromArgb(13, 25, 55) : Color.White;
                Color text = darkTheme ? Color.FromArgb(230, 238, 250) : Color.FromArgb(35, 48, 65);
                Color muted = darkTheme ? Color.FromArgb(157, 174, 202) : Color.FromArgb(95, 108, 126);
                Color grid = darkTheme ? Color.FromArgb(42, 61, 93) : Color.FromArgb(224, 230, 238);
                Color axis = darkTheme ? Color.FromArgb(115, 137, 170) : Color.FromArgb(125, 137, 152);

                graphics.Clear(background);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                using (Font titleFont = new Font("Segoe UI", 13f, FontStyle.Bold))
                using (Font axisFont = new Font("Segoe UI", 9f, FontStyle.Regular))
                using (Font tickFont = new Font("Segoe UI", 8f, FontStyle.Regular))
                using (Font legendFont = new Font("Segoe UI", 8.3f, FontStyle.Regular))
                using (SolidBrush textBrush = new SolidBrush(text))
                using (SolidBrush mutedBrush = new SolidBrush(muted))
                using (Pen gridPen = new Pen(grid, 1f))
                using (Pen axisPen = new Pen(axis, 1.2f))
                using (Pen zeroPen = new Pen(Color.FromArgb(225, 160, 70), 2f))
                using (StringFormat centered = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                using (StringFormat rightAligned = new StringFormat
                {
                    Alignment = StringAlignment.Far,
                    LineAlignment = StringAlignment.Center
                })
                {
                    graphics.DrawString("Остатки прогноза", titleFont,
                        textBrush, new PointF(14f, 10f));

                    if (comparisons == null || comparisons.Count == 0)
                    {
                        graphics.DrawString("Нет результатов для построения графика.",
                            axisFont, mutedBrush, new PointF(20f, 52f));
                        return bitmap;
                    }

                    double maxAbsResidual = 0.0;
                    foreach (AcademicPredictionComparison row in comparisons)
                    {
                        if (row == null) continue;
                        maxAbsResidual = Math.Max(maxAbsResidual,
                            Math.Abs(row.ActualFinalGrade - row.WeightedBaselinePrediction));
                        maxAbsResidual = Math.Max(maxAbsResidual,
                            Math.Abs(row.ActualFinalGrade - row.LinearRegressionPrediction));
                        maxAbsResidual = Math.Max(maxAbsResidual,
                            Math.Abs(row.ActualFinalGrade - row.FastForestPrediction));
                    }
                    maxAbsResidual = Math.Max(0.5, maxAbsResidual * 1.08);

                    Rectangle plot = new Rectangle(76, 50, bitmap.Width - 106, bitmap.Height - 125);
                    for (int tick = 0; tick <= 10; tick += 2)
                    {
                        float x = plot.Left + plot.Width * tick / 10f;
                        graphics.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
                        graphics.DrawString(tick.ToString(), tickFont, mutedBrush,
                            new RectangleF(x - 15f, plot.Bottom + 4f, 30f, 18f), centered);
                    }

                    for (int tick = -2; tick <= 2; tick++)
                    {
                        double value = maxAbsResidual * tick / 2.0;
                        float y = plot.Top + (float)((maxAbsResidual - value) /
                            (2.0 * maxAbsResidual) * plot.Height);
                        graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                        graphics.DrawString(value.ToString("F2"), tickFont, mutedBrush,
                            new RectangleF(22f, y - 9f, 44f, 18f), rightAligned);
                    }

                    graphics.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
                    graphics.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
                    float zeroY = plot.Top + plot.Height / 2f;
                    graphics.DrawLine(zeroPen, plot.Left, zeroY, plot.Right, zeroY);

                    DrawResidualSeries(graphics, plot, comparisons, maxAbsResidual, 0);
                    DrawResidualSeries(graphics, plot, comparisons, maxAbsResidual, 1);
                    DrawResidualSeries(graphics, plot, comparisons, maxAbsResidual, 2);

                    graphics.DrawString("Прогноз, баллы", axisFont, mutedBrush,
                        new RectangleF(plot.Left, bitmap.Height - 43f, plot.Width, 20f), centered);

                    GraphicsState state = graphics.Save();
                    graphics.TranslateTransform(17f, plot.Top + plot.Height / 2f);
                    graphics.RotateTransform(-90f);
                    graphics.DrawString("Остаток: факт − прогноз, баллы", axisFont, mutedBrush,
                        new RectangleF(-plot.Height / 2f, -10f, plot.Height, 20f), centered);
                    graphics.Restore(state);

                    DrawLegend(graphics, bitmap.Width, bitmap.Height, text, legendFont);
                }
            }

            return bitmap;
        }

        private static void DrawPredictionSeries(
            Graphics graphics,
            Rectangle plot,
            IList<AcademicPredictionComparison> comparisons,
            int seriesIndex)
        {
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(190, ModelColors[seriesIndex])))
            {
                foreach (AcademicPredictionComparison row in comparisons)
                {
                    if (row == null) continue;
                    float actual = row.ActualFinalGrade;
                    float prediction = GetPrediction(row, seriesIndex);
                    float x = plot.Left + plot.Width * actual / 10f;
                    float y = plot.Bottom - plot.Height * prediction / 10f;
                    graphics.FillEllipse(brush, x - 3.2f, y - 3.2f, 6.4f, 6.4f);
                }
            }
        }

        private static void DrawResidualSeries(
            Graphics graphics,
            Rectangle plot,
            IList<AcademicPredictionComparison> comparisons,
            double maxAbsResidual,
            int seriesIndex)
        {
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(190, ModelColors[seriesIndex])))
            {
                foreach (AcademicPredictionComparison row in comparisons)
                {
                    if (row == null) continue;
                    float prediction = GetPrediction(row, seriesIndex);
                    double residual = row.ActualFinalGrade - prediction;
                    float x = plot.Left + plot.Width * prediction / 10f;
                    float y = plot.Top + (float)((maxAbsResidual - residual) /
                        (2.0 * maxAbsResidual) * plot.Height);
                    graphics.FillEllipse(brush, x - 3.2f, y - 3.2f, 6.4f, 6.4f);
                }
            }
        }

        private static float GetPrediction(AcademicPredictionComparison row, int seriesIndex)
        {
            switch (seriesIndex)
            {
                case 0:
                    return row.WeightedBaselinePrediction;
                case 1:
                    return row.LinearRegressionPrediction;
                default:
                    return row.FastForestPrediction;
            }
        }

        private static void DrawLegend(
            Graphics graphics,
            int width,
            int height,
            Color textColor,
            Font legendFont)
        {
            int[] textWidths = new int[ModelNames.Length];
            int totalWidth = 0;
            for (int i = 0; i < ModelNames.Length; i++)
            {
                textWidths[i] = (int)Math.Ceiling(graphics.MeasureString(ModelNames[i], legendFont).Width);
                totalWidth += 14 + 7 + textWidths[i];
                if (i < ModelNames.Length - 1) totalWidth += 22;
            }

            int x = Math.Max(12, (width - totalWidth) / 2);
            int y = height - 19;
            using (SolidBrush textBrush = new SolidBrush(textColor))
            {
                for (int i = 0; i < ModelNames.Length; i++)
                {
                    using (SolidBrush markerBrush = new SolidBrush(ModelColors[i]))
                        graphics.FillEllipse(markerBrush, x, y + 4, 9, 9);
                    x += 15;
                    graphics.DrawString(ModelNames[i], legendFont, textBrush, new PointF(x, y));
                    x += textWidths[i] + 22;
                }
            }
        }
    }

}
