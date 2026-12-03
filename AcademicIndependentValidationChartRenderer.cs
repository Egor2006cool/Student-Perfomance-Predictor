using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Строит диаграммы для независимой проверки трёх моделей в одном сценарии.
    /// Усики показывают среднее ± одно выборочное стандартное отклонение.
    /// </summary>
    public static class AcademicIndependentValidationChartRenderer
    {
        private static readonly Color[] ModelColors =
        {
            Color.FromArgb(230, 153, 55),
            Color.FromArgb(65, 130, 220),
            Color.FromArgb(54, 166, 120)
        };

        public static Bitmap RenderMae(IList<AcademicRobustnessSummary> summaries, int width, int height)
        {
            return Render(summaries, "Средняя абсолютная ошибка (MAE)", "MAE, балла",
                x => x.MeanMAE, x => x.StandardDeviationMAE, true, width, height);
        }

        public static Bitmap RenderRmse(IList<AcademicRobustnessSummary> summaries, int width, int height)
        {
            return Render(summaries, "Среднеквадратичная ошибка (RMSE)", "RMSE, балла",
                x => x.MeanRMSE, x => x.StandardDeviationRMSE, true, width, height);
        }

        public static Bitmap RenderR2(IList<AcademicRobustnessSummary> summaries, int width, int height)
        {
            return Render(summaries, "Коэффициент детерминации (R²)", "R²",
                x => x.MeanR2, x => x.StandardDeviationR2, false, width, height);
        }

        private static Bitmap Render(
            IList<AcademicRobustnessSummary> summaries,
            string title,
            string axisLabel,
            Func<AcademicMetricStatistics, double> meanSelector,
            Func<AcademicMetricStatistics, double> deviationSelector,
            bool startsAtZero,
            int width,
            int height)
        {
            width = Math.Max(500, width);
            height = Math.Max(190, height);

            Bitmap bitmap = new Bitmap(width, height);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Font titleFont = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (Font axisFont = new Font("Segoe UI", 8f, FontStyle.Regular))
            using (Font valueFont = new Font("Segoe UI", 8f, FontStyle.Regular))
            using (Font labelFont = new Font("Segoe UI", 9f, FontStyle.Bold))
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
                    graphics.DrawString(title, titleFont, textBrush,
                        new RectangleF(10, 4, width - 20, 24), centered);
                }

                List<AcademicRobustnessSummary> ordered = (summaries ?? new List<AcademicRobustnessSummary>())
                    .OrderBy(x => x.ModelShortName == "Экспертная" ? 0 :
                                  x.ModelShortName == "SDCA" ? 1 : 2)
                    .ToList();

                if (ordered.Count == 0)
                {
                    graphics.DrawString("Нет результатов для построения графика.", axisFont,
                        mutedBrush, new PointF(20, 45));
                    return bitmap;
                }

                int left = 64;
                int right = 28;
                int top = 38;
                int bottom = 58;
                float plotWidth = width - left - right;
                float plotHeight = height - top - bottom;

                double minimum = startsAtZero
                    ? 0.0
                    : ordered.Min(x => meanSelector(x.Statistics) - deviationSelector(x.Statistics));
                double maximum = ordered.Max(x => meanSelector(x.Statistics) + deviationSelector(x.Statistics));

                if (startsAtZero)
                {
                    maximum = Math.Max(0.1, maximum * 1.18);
                }
                else
                {
                    double range = Math.Max(0.1, maximum - minimum);
                    minimum -= range * 0.12;
                    maximum += range * 0.16;
                }

                if (maximum <= minimum)
                    maximum = minimum + 1.0;

                Func<double, float> toY = value =>
                    top + (float)((maximum - value) / (maximum - minimum) * plotHeight);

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
                graphics.DrawString(axisLabel, axisFont, mutedBrush, new PointF(5, top - 15));

                float groupWidth = plotWidth / ordered.Count;
                float barWidth = Math.Min(90f, groupWidth * 0.42f);
                float baselineY = toY(startsAtZero ? 0.0 : minimum);

                for (int i = 0; i < ordered.Count; i++)
                {
                    AcademicRobustnessSummary summary = ordered[i];
                    double mean = meanSelector(summary.Statistics);
                    double deviation = deviationSelector(summary.Statistics);
                    float centerX = left + groupWidth * (i + 0.5f);
                    float barX = centerX - barWidth / 2f;
                    float meanY = toY(mean);
                    float barTop = Math.Min(meanY, baselineY);
                    float barHeight = Math.Max(1f, Math.Abs(baselineY - meanY));

                    using (SolidBrush barBrush = new SolidBrush(ModelColors[Math.Min(i, ModelColors.Length - 1)]))
                        graphics.FillRectangle(barBrush, barX, barTop, barWidth, barHeight);

                    float whiskerTop = toY(mean + deviation);
                    float whiskerBottom = toY(mean - deviation);
                    using (Pen whiskerPen = new Pen(Color.FromArgb(65, 65, 75), 1.4f))
                    {
                        graphics.DrawLine(whiskerPen, centerX, whiskerTop, centerX, whiskerBottom);
                        graphics.DrawLine(whiskerPen, centerX - 6, whiskerTop, centerX + 6, whiskerTop);
                        graphics.DrawLine(whiskerPen, centerX - 6, whiskerBottom, centerX + 6, whiskerBottom);
                    }

                    string valueLabel = mean.ToString("F4");
                    SizeF valueSize = graphics.MeasureString(valueLabel, valueFont);
                    float valueY = Math.Max(top - 1, Math.Min(barTop, whiskerTop) - valueSize.Height - 2);
                    graphics.DrawString(valueLabel, valueFont, textBrush,
                        new PointF(centerX - valueSize.Width / 2f, valueY));

                    string modelLabel = summary.ModelShortName;
                    SizeF labelSize = graphics.MeasureString(modelLabel, labelFont);
                    graphics.DrawString(modelLabel, labelFont, textBrush,
                        new PointF(centerX - labelSize.Width / 2f, top + plotHeight + 10));
                }
            }

            return bitmap;
        }
    }
}
