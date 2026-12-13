using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using Microsoft.ML.Trainers.FastTree;
using StudentPerformance.Web.Data;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Services;

/// <summary>
/// Predicts the current-period final grade using the same six academic features
/// and deterministic synthetic training setup as the desktop ML laboratory.
/// Real student records are prediction inputs only; they are never used to train
/// or evaluate these models.
/// </summary>
public sealed class AcademicPredictionService
{
    private readonly MLContext _mlContext;
    private readonly PredictionEngine<AcademicObservation, AcademicPrediction> _sdcaEngine;
    private readonly PredictionEngine<AcademicObservation, AcademicPrediction> _fastForestEngine;
    private readonly object _predictionSync = new();

    public AcademicPredictionMetrics Metrics { get; }

    public AcademicPredictionService()
    {
        _mlContext = new MLContext(seed: AcademicModelConfiguration.DefaultSplitSeed);

        var options = new SyntheticAcademicDataOptions
        {
            RecordCount = AcademicModelConfiguration.DefaultRecordCount,
            Seed = AcademicModelConfiguration.DefaultDataSeed,
            MissingPreviousGradeProbability = AcademicModelConfiguration.MissingPreviousGradeProbability,
            NoiseStandardDeviation = AcademicModelConfiguration.NoiseStandardDeviation,
            Scenario = AcademicModelConfiguration.ProductionScenario
        };

        var observations = new SyntheticAcademicDataGenerator(options).Generate();
        IDataView dataView = _mlContext.Data.LoadFromEnumerable(observations);
        var split = _mlContext.Data.TrainTestSplit(
            dataView,
            testFraction: AcademicModelConfiguration.DefaultTestFraction,
            seed: AcademicModelConfiguration.DefaultSplitSeed);

        TrainModels(split.TrainSet);

        var testRows = _mlContext.Data.CreateEnumerable<AcademicObservation>(
            split.TestSet,
            reuseRowObject: false).ToList();

        Metrics = new AcademicPredictionMetrics
        {
            ExpertFormula = Evaluate(testRows, CalculateExpertFormula),
            Sdca = Evaluate(testRows, row => _sdcaEngine.Predict(row).PredictedFinalGrade),
            FastForest = Evaluate(testRows, row => _fastForestEngine.Predict(row).PredictedFinalGrade)
        };
    }

    public AcademicPredictionRow Predict(JournalPredictionInputRow input)
    {
        if (input is null)
            throw new ArgumentNullException(nameof(input));

        if (!input.CanPredict)
            throw new InvalidOperationException("Для прогноза пока недостаточно входных данных: " + input.PredictionBlockReason);

        var observation = new AcademicObservation
        {
            AttendanceRate = Clamp(input.AttendanceRate, 0f, 100f),
            CurrentAverageGrade = Clamp(input.CurrentAverageValue!.Value, 0f, 10f),
            AssignmentCompletionRate = Clamp(input.AssignmentCompletionRate, 0f, 100f),
            OnTimeCompletionRate = Clamp(input.OnTimeCompletionRate, 0f, 100f),
            PreviousFinalGrade = input.PreviousFinalGrade.HasValue
                ? Clamp((float)input.PreviousFinalGrade.Value, 0f, 10f)
                : 0f,
            HasPreviousFinalGrade = input.PreviousFinalGrade.HasValue ? 1f : 0f,
            FinalGrade = 0f
        };

        lock (_predictionSync)
        {
            return new AcademicPredictionRow
            {
                StudentId = input.StudentId,
                ExpertFormulaPrediction = SafePrediction(CalculateExpertFormula(observation)),
                SdcaPrediction = SafePrediction(_sdcaEngine.Predict(observation).PredictedFinalGrade),
                FastForestPrediction = SafePrediction(_fastForestEngine.Predict(observation).PredictedFinalGrade)
            };
        }
    }

    private void TrainModels(IDataView trainingSet)
    {
        var sdcaFeaturePipeline = _mlContext.Transforms
            .Concatenate("Features", AcademicModelConfiguration.GetFeatureColumnNames())
            .Append(_mlContext.Transforms.NormalizeMeanVariance("Features"));

        ITransformer sdcaFeatureTransformer = sdcaFeaturePipeline.Fit(trainingSet);
        IDataView sdcaTrainingFeatures = sdcaFeatureTransformer.Transform(trainingSet);

        var sdcaOptions = new SdcaRegressionTrainer.Options
        {
            LabelColumnName = "Label",
            FeatureColumnName = "Features",
            L2Regularization = AcademicModelConfiguration.SdcaL2Regularization,
            MaximumNumberOfIterations = AcademicModelConfiguration.SdcaMaximumNumberOfIterations,
            Shuffle = AcademicModelConfiguration.SdcaShuffle,
            NumberOfThreads = AcademicModelConfiguration.SdcaNumberOfThreads
        };

        var sdcaPredictor = _mlContext.Regression.Trainers.Sdca(sdcaOptions)
            .Fit(sdcaTrainingFeatures);
        ITransformer sdcaModel = sdcaFeatureTransformer.Append(sdcaPredictor);

        var forestFeaturePipeline = _mlContext.Transforms.Concatenate(
            "Features", AcademicModelConfiguration.GetFeatureColumnNames());
        ITransformer forestFeatureTransformer = forestFeaturePipeline.Fit(trainingSet);
        IDataView forestTrainingFeatures = forestFeatureTransformer.Transform(trainingSet);

        var forestPredictor = _mlContext.Regression.Trainers.FastForest(
            labelColumnName: "Label",
            featureColumnName: "Features",
            numberOfTrees: AcademicModelConfiguration.FastForestNumberOfTrees,
            numberOfLeaves: AcademicModelConfiguration.FastForestNumberOfLeaves,
            minimumExampleCountPerLeaf: AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf)
            .Fit(forestTrainingFeatures);
        ITransformer forestModel = forestFeatureTransformer.Append(forestPredictor);

        _sdcaEngine = _mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(sdcaModel);
        _fastForestEngine = _mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(forestModel);
    }

    private static AcademicPredictionMetric Evaluate(
        IReadOnlyList<AcademicObservation> rows,
        Func<AcademicObservation, float> predict)
    {
        if (rows.Count == 0)
            return new AcademicPredictionMetric();

        var actual = new double[rows.Count];
        var predicted = new double[rows.Count];
        double mean = 0d;

        for (int i = 0; i < rows.Count; i++)
        {
            actual[i] = rows[i].FinalGrade;
            predicted[i] = SafePrediction(predict(rows[i]));
            mean += actual[i];
        }

        mean /= rows.Count;

        double absoluteError = 0d;
        double squaredError = 0d;
        double totalSumSquares = 0d;

        for (int i = 0; i < rows.Count; i++)
        {
            double error = actual[i] - predicted[i];
            absoluteError += Math.Abs(error);
            squaredError += error * error;

            double deviation = actual[i] - mean;
            totalSumSquares += deviation * deviation;
        }

        return new AcademicPredictionMetric
        {
            MAE = absoluteError / rows.Count,
            RMSE = Math.Sqrt(squaredError / rows.Count),
            R2 = totalSumSquares > 0d ? 1d - squaredError / totalSumSquares : 0d
        };
    }

    private static float CalculateExpertFormula(AcademicObservation input)
    {
        float weightedSum =
            0.45f * (input.CurrentAverageGrade / 10f) +
            0.15f * (input.AttendanceRate / 100f) +
            0.15f * (input.AssignmentCompletionRate / 100f) +
            0.10f * (input.OnTimeCompletionRate / 100f);

        float totalWeight = 0.85f;

        if (input.HasPreviousFinalGrade >= 0.5f)
        {
            weightedSum += 0.15f * (input.PreviousFinalGrade / 10f);
            totalWeight += 0.15f;
        }

        return totalWeight > 0f
            ? Clamp((weightedSum / totalWeight) * 10f, 0f, 10f)
            : 0f;
    }

    private static float SafePrediction(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 0f;

        return Clamp(value, 0f, 10f);
    }

    private static float Clamp(float value, float minimum, float maximum)
        => Math.Max(minimum, Math.Min(maximum, value));

    private static float Clamp(decimal value, float minimum, float maximum)
        => Clamp((float)value, minimum, maximum);
}

public sealed class AcademicPredictionMetrics
{
    public AcademicPredictionMetric ExpertFormula { get; set; } = new();
    public AcademicPredictionMetric Sdca { get; set; } = new();
    public AcademicPredictionMetric FastForest { get; set; } = new();
}

public sealed class AcademicPredictionMetric
{
    public double R2 { get; set; }
    public double MAE { get; set; }
    public double RMSE { get; set; }
}

public sealed class AcademicPredictionRow
{
    public string StudentId { get; set; } = "";
    public float ExpertFormulaPrediction { get; set; }
    public float SdcaPrediction { get; set; }
    public float FastForestPrediction { get; set; }
}
