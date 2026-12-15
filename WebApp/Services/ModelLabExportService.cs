using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Services;

public sealed class ModelLabExportService
{
    private const string NumberFormat = "0.0000";

    public byte[] Export(object result)
    {
        ArgumentNullException.ThrowIfNull(result);

        using var workbook = new XLWorkbook();

        switch (result)
        {
            case AcademicModelExperimentResult experiment:
                AddExperiment(workbook, experiment);
                break;
            case AcademicRobustnessResult robustness:
                AddRobustness(workbook, robustness);
                break;
            case AcademicCrossValidationResult crossValidation:
                AddCrossValidation(workbook, crossValidation);
                break;
            case AcademicIndependentValidationResult independent:
                AddIndependentValidation(workbook, independent);
                break;
            default:
                throw new InvalidOperationException("Для этого типа результата экспорт в Excel не поддерживается.");
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void AddExperiment(XLWorkbook workbook, AcademicModelExperimentResult result)
    {
        var metrics = workbook.Worksheets.Add("Сравнение моделей");
        WriteRow(metrics, 1, "Модель", "Метод", "Train n", "Test n",
            "Train MAE", "Test MAE", "Train RMSE", "Test RMSE", "Train R²", "Test R²");
        int row = 2;
        foreach (var item in result.Evaluations)
        {
            WriteRow(metrics, row++, item.ModelName, item.ModelType,
                item.TrainingRecordCount, item.TestRecordCount,
                item.TrainMAE, item.MAE, item.TrainRMSE, item.RMSE, item.TrainR2, item.R2);
        }
        FormatSheet(metrics, 10);

        var pfi = workbook.Worksheets.Add("PFI");
        WriteRow(pfi, 1, "Признак", "Модель", "ΔR² после перестановки", "ΔMAE после перестановки", "Нормированная доля, %");
        row = 2;
        foreach (var item in result.LinearFeatureImportance)
            WriteRow(pfi, row++, item.DisplayName, "SDCA", item.DeltaR2, item.DeltaMAE, item.NormalizedSharePercent);
        foreach (var item in result.FastForestFeatureImportance)
            WriteRow(pfi, row++, item.DisplayName, "FastForest", item.DeltaR2, item.DeltaMAE, item.NormalizedSharePercent);
        FormatSheet(pfi, 5);

        var gain = workbook.Worksheets.Add("FastForest gain");
        WriteRow(gain, 1, "Признак", "Накопленный gain", "Доля, %");
        row = 2;
        foreach (var item in result.FastForestSplitGainImportance)
            WriteRow(gain, row++, item.DisplayName, item.SplitGain, item.SharePercent);
        FormatSheet(gain, 3);

        var shap = workbook.Worksheets.Add("SHAP");
        WriteRow(shap, 1, "Модель", "Признак / группа", "Среднее |SHAP|", "Среднее SHAP", "Объяснено наблюдений", "Фоновая выборка");
        row = 2;
        foreach (var item in result.ShapFeatureImportance)
            WriteRow(shap, row++, item.ModelName, item.DisplayName, item.MeanAbsoluteShapValue,
                item.MeanShapValue, item.ExplainedObservationCount, item.BackgroundObservationCount);
        FormatSheet(shap, 6);

        var weights = workbook.Worksheets.Add("Коэффициенты SDCA");
        WriteRow(weights, 1, "Признак", "Вес на 1 стандартное отклонение");
        row = 2;
        foreach (var item in result.LinearModelWeights)
            WriteRow(weights, row++, item.DisplayName, item.Weight);
        WriteRow(weights, row + 1, "Свободный член", result.LinearModelBias);
        FormatSheet(weights, 2);

        var notes = workbook.Worksheets.Add("Методика");
        WriteRow(notes, 1, "Параметр", "Значение");
        WriteRow(notes, 2, "Сценарий", result.ScenarioName);
        WriteRow(notes, 3, "Описание", result.ScenarioDescription);
        WriteRow(notes, 4, "Целевая зависимость", result.TargetFormulaDescription);
        WriteRow(notes, 5, "Источник данных", result.DataSourceDescription);
        WriteRow(notes, 6, "Всего наблюдений", result.TotalRecordCount);
        WriteRow(notes, 7, "DataSeed", result.DataSeed);
        WriteRow(notes, 8, "SplitSeed", result.Seed);
        WriteRow(notes, 9, "Методические ограничения", result.MethodologyNotice);
        FormatSheet(notes, 2);
    }

    private static void AddRobustness(XLWorkbook workbook, AcademicRobustnessResult result)
    {
        var summary = workbook.Worksheets.Add("Сводка");
        WriteRow(summary, 1, "Сценарий", "Модель", "Число запусков",
            "MAE среднее", "MAE SD", "RMSE среднее", "RMSE SD", "R² среднее", "R² SD");
        int row = 2;
        foreach (var item in result.Summaries)
        {
            var stats = item.Statistics;
            WriteRow(summary, row++, item.ScenarioName, item.ModelName, stats.RunCount,
                stats.MeanMAE, stats.StandardDeviationMAE,
                stats.MeanRMSE, stats.StandardDeviationRMSE,
                stats.MeanR2, stats.StandardDeviationR2);
        }
        FormatSheet(summary, 9);

        var details = workbook.Worksheets.Add("Повторные запуски");
        WriteRow(details, 1, "Сценарий", "SplitSeed", "Модель", "Train n", "Test n", "MAE", "RMSE", "R²");
        row = 2;
        foreach (var item in result.RunDetails)
            WriteRow(details, row++, item.ScenarioName, item.Seed, item.ModelName,
                item.TrainingRecordCount, item.TestRecordCount, item.MAE, item.RMSE, item.R2);
        FormatSheet(details, 9);

        var sensitivity = workbook.Worksheets.Add("Чувствительность FF");
        WriteRow(sensitivity, 1, "Число деревьев", "Число листьев", "Мин. примеров в листе",
            "MAE среднее", "MAE SD", "RMSE среднее", "RMSE SD", "R² среднее", "R² SD");
        row = 2;
        foreach (var item in result.FastForestSensitivity)
        {
            var stats = item.Statistics;
            WriteRow(sensitivity, row++, item.NumberOfTrees, item.NumberOfLeaves,
                item.MinimumExampleCountPerLeaf, stats.MeanMAE, stats.StandardDeviationMAE,
                stats.MeanRMSE, stats.StandardDeviationRMSE, stats.MeanR2, stats.StandardDeviationR2);
        }
        FormatSheet(sensitivity, 9);

        var method = workbook.Worksheets.Add("Методика");
        WriteRow(method, 1, "Параметр", "Значение");
        WriteRow(method, 2, "Наблюдений в наборе", result.RecordCount);
        WriteRow(method, 3, "DataSeed", result.DataSeed);
        WriteRow(method, 4, "SplitSeed", string.Join(", ", result.Seeds));
        WriteRow(method, 5, "Доля теста", result.TestFraction);
        WriteRow(method, 6, "Выполнено запусков", result.CompletedExperimentCount);
        WriteRow(method, 7, "Методические ограничения", result.MethodologyNotice);
        FormatSheet(method, 2);
    }

    private static void AddCrossValidation(XLWorkbook workbook, AcademicCrossValidationResult result)
    {
        var summary = workbook.Worksheets.Add("Сводка");
        WriteRow(summary, 1, "Модель", "Fold n", "MAE среднее", "MAE SD", "MAE min", "MAE max",
            "RMSE среднее", "RMSE SD", "R² среднее", "R² SD");
        int row = 2;
        foreach (var item in result.Summaries)
            WriteRow(summary, row++, item.ModelName, item.FoldCount, item.MeanMAE,
                item.StandardDeviationMAE, item.MinimumMAE, item.MaximumMAE,
                item.MeanRMSE, item.StandardDeviationRMSE, item.MeanR2, item.StandardDeviationR2);
        FormatSheet(summary, 10);

        var folds = workbook.Worksheets.Add("Метрики по блокам");
        WriteRow(folds, 1, "Блок", "Модель", "Train n", "Test n", "MAE", "RMSE", "R²");
        row = 2;
        foreach (var fold in result.Folds)
        foreach (var item in fold.Metrics)
            WriteRow(folds, row++, fold.FoldNumber, item.ModelName, item.TrainingRecordCount,
                item.TestRecordCount, item.MAE, item.RMSE, item.R2);
        FormatSheet(folds, 7);

        var method = workbook.Worksheets.Add("Методика");
        WriteRow(method, 1, "Параметр", "Значение");
        WriteRow(method, 2, "Сценарий", result.ScenarioName);
        WriteRow(method, 3, "Наблюдений", result.TotalRecordCount);
        WriteRow(method, 4, "Число блоков", result.NumberOfFolds);
        WriteRow(method, 5, "DataSeed", result.DataSeed);
        WriteRow(method, 6, "FoldSeed", result.FoldSeed);
        WriteRow(method, 7, "Методические ограничения", result.MethodologyNotice);
        FormatSheet(method, 2);
    }

    private static void AddIndependentValidation(XLWorkbook workbook, AcademicIndependentValidationResult result)
    {
        var summary = workbook.Worksheets.Add("Сводка");
        WriteRow(summary, 1, "Модель", "Число наборов", "MAE среднее", "MAE SD",
            "RMSE среднее", "RMSE SD", "R² среднее", "R² SD");
        int row = 2;
        foreach (var item in result.Summaries)
        {
            var stats = item.Statistics;
            WriteRow(summary, row++, item.ModelName, stats.RunCount,
                stats.MeanMAE, stats.StandardDeviationMAE,
                stats.MeanRMSE, stats.StandardDeviationRMSE,
                stats.MeanR2, stats.StandardDeviationR2);
        }
        FormatSheet(summary, 8);

        var details = workbook.Worksheets.Add("По наборам данных");
        WriteRow(details, 1, "DataSeed", "Модель", "Train n", "Test n", "MAE", "RMSE", "R²");
        row = 2;
        foreach (var item in result.RunDetails)
            WriteRow(details, row++, item.Seed, item.ModelName, item.TrainingRecordCount,
                item.TestRecordCount, item.MAE, item.RMSE, item.R2);
        FormatSheet(details, 7);

        var method = workbook.Worksheets.Add("Методика");
        WriteRow(method, 1, "Параметр", "Значение");
        WriteRow(method, 2, "Размер выборки", result.RecordCount);
        WriteRow(method, 3, "DataSeed", string.Join(", ", result.Seeds));
        WriteRow(method, 4, "SplitSeed", result.SplitSeed);
        WriteRow(method, 5, "Тестовая доля", result.TestFraction);
        WriteRow(method, 6, "FastForest trees/leaves", $"{result.FastForestNumberOfTrees}/{result.FastForestNumberOfLeaves}");
        WriteRow(method, 7, "Методические ограничения", result.MethodologyNotice);
        FormatSheet(method, 2);
    }

    private static void WriteRow(IXLWorksheet sheet, int row, params object?[] values)
    {
        for (int column = 0; column < values.Length; column++)
        {
            object? value = values[column];
            var cell = sheet.Cell(row, column + 1);
            if (value is null)
                cell.SetValue("");
            else if (value is int intValue)
                cell.Value = intValue;
            else if (value is double doubleValue)
                cell.Value = doubleValue;
            else if (value is float floatValue)
                cell.Value = floatValue;
            else if (value is decimal decimalValue)
                cell.Value = decimalValue;
            else
                cell.SetValue(Convert.ToString(value) ?? "");
        }
    }

    private static void FormatSheet(IXLWorksheet sheet, int columnCount)
    {
        var header = sheet.Range(1, 1, 1, columnCount);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#24446C");
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(1).Height = 24;
        sheet.SheetView.FreezeRows(1);
        sheet.RangeUsed()?.SetAutoFilter();
        sheet.Columns(1, columnCount).AdjustToContents(10, 55);
        foreach (var cell in sheet.CellsUsed())
        {
            if (cell.DataType == XLDataType.Number)
                cell.Style.NumberFormat.Format = NumberFormat;
            if (cell.DataType == XLDataType.Text && cell.GetString().Length > 120)
            {
                cell.Style.Alignment.WrapText = true;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            }
        }
    }
}
