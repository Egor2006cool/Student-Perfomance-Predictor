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
}
