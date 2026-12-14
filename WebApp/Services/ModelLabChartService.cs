using System.Globalization;
using System.Text;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Services;

public sealed class ModelLabChartService
{
    private const int MaximumPlottedRows = 350;
    private const string ExpertColor = "#4F91FF";
    private const string SdcaColor = "#E99B38";
    private const string ForestColor = "#34BD8A";
    private const string Background = "#101B30";
    private const string Grid = "#293B56";
    private const string Text = "#C4D1E5";
    private const string Muted = "#91A2BD";

    public string RenderActualVsPredicted(IList<AcademicPredictionComparison>? comparisons)
    {
        var rows = Sample(comparisons);
        var svg = StartSvg("Фактические оценки и прогнозы");

        const double left = 72;
        const double top = 36;
        const double width = 760;
        const double height = 270;
        double bottom = top + height;

        for (int tick = 0; tick <= 10; tick += 2)
        {
            double x = left + width * tick / 10d;
            double y = top + height * (10 - tick) / 10d;
            svg.Append(GridLine(x, top, x, bottom));
            svg.Append(GridLine(left, y, left + width, y));
            svg.Append(TextAt(x, bottom + 21, tick.ToString(CultureInfo.InvariantCulture), "middle", Muted, 11));
            svg.Append(TextAt(left - 13, y + 4, tick.ToString(CultureInfo.InvariantCulture), "end", Muted, 11));
        }

        svg.Append($"<path d=\"M {N(left)} {N(bottom)} L {N(left + width)} {N(top)}\" fill=\"none\" stroke=\"#EAB45F\" stroke-width=\"2\" stroke-dasharray=\"7 6\"/>");
        svg.Append($"<path d=\"M {N(left)} {N(top)} V {N(bottom)} H {N(left + width)}\" fill=\"none\" stroke=\"#7187A6\" stroke-width=\"1.5\"/>");

        AddPredictionPoints(svg, rows, left, top, width, height, 0, ExpertColor);
        AddPredictionPoints(svg, rows, left, top, width, height, 1, SdcaColor);
        AddPredictionPoints(svg, rows, left, top, width, height, 2, ForestColor);

        svg.Append(TextAt(left + width / 2, 350, "Фактическая оценка, баллы", "middle", Muted, 12));
        svg.Append($"<text x=\"18\" y=\"{N(top + height / 2)}\" fill=\"{Muted}\" font-size=\"12\" text-anchor=\"middle\" transform=\"rotate(-90 18 {N(top + height / 2)})\">Прогноз, баллы</text>");
        AddLegend(svg);
        svg.Append("</svg>");
        return svg.ToString();
    }

    public string RenderResiduals(IList<AcademicPredictionComparison>? comparisons)
    {
        var rows = Sample(comparisons);
        var maxAbsResidual = 0.5d;
        foreach (var row in rows)
        {
            maxAbsResidual = Math.Max(maxAbsResidual, Math.Abs(row.ActualFinalGrade - row.WeightedBaselinePrediction));
            maxAbsResidual = Math.Max(maxAbsResidual, Math.Abs(row.ActualFinalGrade - row.LinearRegressionPrediction));
            maxAbsResidual = Math.Max(maxAbsResidual, Math.Abs(row.ActualFinalGrade - row.FastForestPrediction));
        }
        maxAbsResidual *= 1.08d;

        var svg = StartSvg("Остатки прогноза");
        const double left = 82;
        const double top = 36;
        const double width = 750;
        const double height = 270;
        double bottom = top + height;

        for (int tick = 0; tick <= 10; tick += 2)
        {
            double x = left + width * tick / 10d;
            svg.Append(GridLine(x, top, x, bottom));
            svg.Append(TextAt(x, bottom + 21, tick.ToString(CultureInfo.InvariantCulture), "middle", Muted, 11));
        }

        for (int tick = -2; tick <= 2; tick++)
        {
            double value = maxAbsResidual * tick / 2d;
            double y = top + (maxAbsResidual - value) / (2d * maxAbsResidual) * height;
            svg.Append(GridLine(left, y, left + width, y));
            svg.Append(TextAt(left - 13, y + 4, value.ToString("F2", CultureInfo.InvariantCulture), "end", Muted, 11));
        }

        double zeroY = top + height / 2d;
        svg.Append($"<path d=\"M {N(left)} {N(top)} V {N(bottom)} H {N(left + width)}\" fill=\"none\" stroke=\"#7187A6\" stroke-width=\"1.5\"/>");
        svg.Append($"<path d=\"M {N(left)} {N(zeroY)} H {N(left + width)}\" fill=\"none\" stroke=\"#EAB45F\" stroke-width=\"2\"/>");

        AddResidualPoints(svg, rows, left, top, width, height, maxAbsResidual, 0, ExpertColor);
        AddResidualPoints(svg, rows, left, top, width, height, maxAbsResidual, 1, SdcaColor);
        AddResidualPoints(svg, rows, left, top, width, height, maxAbsResidual, 2, ForestColor);

        svg.Append(TextAt(left + width / 2, 350, "Прогноз, баллы", "middle", Muted, 12));
        svg.Append($"<text x=\"18\" y=\"{N(top + height / 2)}\" fill=\"{Muted}\" font-size=\"12\" text-anchor=\"middle\" transform=\"rotate(-90 18 {N(top + height / 2)})\">Остаток: факт − прогноз, баллы</text>");
        AddLegend(svg);
        svg.Append("</svg>");
        return svg.ToString();
    }

    private static List<AcademicPredictionComparison> Sample(
        IList<AcademicPredictionComparison>? comparisons)
    {
        if (comparisons is null || comparisons.Count == 0)
            return new List<AcademicPredictionComparison>();

        int step = Math.Max(1, (int)Math.Ceiling(comparisons.Count / (double)MaximumPlottedRows));
        var rows = new List<AcademicPredictionComparison>(Math.Min(comparisons.Count, MaximumPlottedRows));
        for (int i = 0; i < comparisons.Count; i += step)
        {
            var row = comparisons[i];
            if (row is not null)
                rows.Add(row);
        }
        return rows;
    }

    private static StringBuilder StartSvg(string title)
    {
        var svg = new StringBuilder(24000);
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 880 380\" role=\"img\" aria-label=\"");
        svg.Append(title);
        svg.Append("\" class=\"model-lab-chart\">");
        svg.Append($"<rect x=\"0\" y=\"0\" width=\"880\" height=\"380\" rx=\"12\" fill=\"{Background}\"/>");
        svg.Append(TextAt(18, 22, title, "start", Text, 14, true));
        return svg;
    }

    private static void AddPredictionPoints(
        StringBuilder svg,
        IReadOnlyList<AcademicPredictionComparison> rows,
        double left, double top, double width, double height,
        int series, string color)
    {
        foreach (var row in rows)
        {
            double actual = Clamp(row.ActualFinalGrade, 0, 10);
            double prediction = Clamp(GetPrediction(row, series), 0, 10);
            double x = left + width * actual / 10d;
            double y = top + height * (10d - prediction) / 10d;
            svg.Append($"<circle cx=\"{N(x)}\" cy=\"{N(y)}\" r=\"3.2\" fill=\"{color}\" fill-opacity=\"0.68\"/>");
        }
    }

    private static void AddResidualPoints(
        StringBuilder svg,
        IReadOnlyList<AcademicPredictionComparison> rows,
        double left, double top, double width, double height,
        double maxAbsResidual, int series, string color)
    {
        foreach (var row in rows)
        {
            double prediction = Clamp(GetPrediction(row, series), 0, 10);
            double residual = row.ActualFinalGrade - GetPrediction(row, series);
            double x = left + width * prediction / 10d;
            double y = top + (maxAbsResidual - residual) / (2d * maxAbsResidual) * height;
            svg.Append($"<circle cx=\"{N(x)}\" cy=\"{N(y)}\" r=\"3.2\" fill=\"{color}\" fill-opacity=\"0.68\"/>");
        }
    }

    private static void AddLegend(StringBuilder svg)
    {
        AddLegendItem(svg, 245, 372, ExpertColor, "Экспертная формула");
        AddLegendItem(svg, 430, 372, SdcaColor, "SDCA");
        AddLegendItem(svg, 555, 372, ForestColor, "FastForest");
    }

    private static void AddLegendItem(StringBuilder svg, double x, double y, string color, string label)
    {
        svg.Append($"<circle cx=\"{N(x)}\" cy=\"{N(y - 4)}\" r=\"4.5\" fill=\"{color}\"/>");
        svg.Append(TextAt(x + 10, y, label, "start", Text, 10));
    }

    private static string GridLine(double x1, double y1, double x2, double y2)
        => $"<line x1=\"{N(x1)}\" y1=\"{N(y1)}\" x2=\"{N(x2)}\" y2=\"{N(y2)}\" stroke=\"{Grid}\" stroke-width=\"1\"/>";

    private static string TextAt(
        double x, double y, string value, string anchor,
        string color, int size, bool bold = false)
        => $"<text x=\"{N(x)}\" y=\"{N(y)}\" fill=\"{color}\" font-size=\"{size}\" text-anchor=\"{anchor}\" font-family=\"Segoe UI, Arial\"{(bold ? " font-weight=\"700\"" : "")}>{value}</text>";

    private static string N(double value)
        => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static double Clamp(double value, double minimum, double maximum)
        => Math.Max(minimum, Math.Min(maximum, value));

    private static double GetPrediction(AcademicPredictionComparison row, int series)
        => series switch
        {
            0 => row.WeightedBaselinePrediction,
            1 => row.LinearRegressionPrediction,
            _ => row.FastForestPrediction
        };
}
