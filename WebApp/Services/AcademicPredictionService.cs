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
    private PredictionEngine<AcademicObservation, AcademicPrediction> _sdcaEngine = null!;
    private PredictionEngine<AcademicObservation, AcademicPrediction> _fastForestEngine = null!;
    private ITransformer? _sdcaModel;
    private ITransformer? _fastForestModel;
    private readonly object _predictionSync = new();
    private readonly Dictionary<string, (float Min, float Max)> _trainingRanges = new(StringComparer.Ordinal);
    private readonly AcademicPredictionModelCache _modelCache;
    private readonly ILogger<AcademicPredictionService> _logger;

    public AcademicPredictionMetrics Metrics { get; }
    public bool ModelsLoadedFromCache { get; private set; }
    public string? ModelCacheIssue { get; private set; }

    public AcademicPredictionService(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<AcademicPredictionService> logger)
    {
        _logger = logger;
        _modelCache = new AcademicPredictionModelCache(configuration, environment);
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
        CaptureTrainingRanges(observations);
        IDataView dataView = _mlContext.Data.LoadFromEnumerable(observations);
        var split = _mlContext.Data.TrainTestSplit(
            dataView,
            testFraction: AcademicModelConfiguration.DefaultTestFraction,
            seed: AcademicModelConfiguration.DefaultSplitSeed);

        if (_modelCache.TryLoad(_mlContext, out var cachedSdca, out var cachedForest, out var cacheIssue))
        {
            _sdcaModel = cachedSdca;
            _fastForestModel = cachedForest;
            _sdcaEngine = _mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(_sdcaModel!);
            _fastForestEngine = _mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(_fastForestModel!);
            ModelsLoadedFromCache = true;
        }
        else
        {
            ModelCacheIssue = cacheIssue;
            if (!string.IsNullOrWhiteSpace(cacheIssue))
                _logger.LogInformation("Web model cache: {CacheIssue}", cacheIssue);
            TrainModels(split.TrainSet);
            try
            {
                _modelCache.Save(_mlContext, _sdcaModel!, _fastForestModel!, split.TrainSet.Schema);
            }
            catch (Exception ex)
            {
                ModelCacheIssue = "Не удалось сохранить кэш веб-моделей.";
                _logger.LogWarning(ex, "Unable to persist the web prediction model cache.");
            }
        }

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
            float expert = SafePrediction(CalculateExpertFormula(observation));
            float sdca = SafePrediction(_sdcaEngine.Predict(observation).PredictedFinalGrade);
            float forest = SafePrediction(_fastForestEngine.Predict(observation).PredictedFinalGrade);
            string rangeWarning = GetFeatureRangeWarning(observation);

            return new AcademicPredictionRow
            {
                StudentId = input.StudentId,
                IsPreliminary = input.IsPreliminary,
                FeatureRangeWarning = rangeWarning,
                ExpertFormulaPrediction = expert,
                SdcaPrediction = sdca,
                FastForestPrediction = forest,
                ExpertFormulaLowerBound = Math.Max(0f, expert - (float)Metrics.ExpertFormula.RMSE),
                ExpertFormulaUpperBound = Math.Min(10f, expert + (float)Metrics.ExpertFormula.RMSE),
                SdcaLowerBound = Math.Max(0f, sdca - (float)Metrics.Sdca.RMSE),
                SdcaUpperBound = Math.Min(10f, sdca + (float)Metrics.Sdca.RMSE),
                FastForestLowerBound = Math.Max(0f, forest - (float)Metrics.FastForest.RMSE),
                FastForestUpperBound = Math.Min(10f, forest + (float)Metrics.FastForest.RMSE)
            };
        }
    }

    public string GetFeatureRangeWarning(JournalPredictionInputRow input)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var observation = new AcademicObservation
        {
            AttendanceRate = input.AttendanceRate,
            CurrentAverageGrade = (float)(input.CurrentAverageValue ?? 0m),
            AssignmentCompletionRate = input.AssignmentCompletionRate,
            OnTimeCompletionRate = input.OnTimeCompletionRate,
            PreviousFinalGrade = input.PreviousFinalGrade.HasValue ? (float)input.PreviousFinalGrade.Value : 0f,
            HasPreviousFinalGrade = input.PreviousFinalGrade.HasValue ? 1f : 0f
        };
        return GetFeatureRangeWarning(observation);
    }

    private void CaptureTrainingRanges(IReadOnlyCollection<AcademicObservation> rows)
    {
        _trainingRanges.Clear();
        AddRange(nameof(AcademicObservation.AttendanceRate), rows.Select(x => x.AttendanceRate));
        AddRange(nameof(AcademicObservation.CurrentAverageGrade), rows.Select(x => x.CurrentAverageGrade));
        AddRange(nameof(AcademicObservation.AssignmentCompletionRate), rows.Select(x => x.AssignmentCompletionRate));
        AddRange(nameof(AcademicObservation.OnTimeCompletionRate), rows.Select(x => x.OnTimeCompletionRate));
        AddRange(nameof(AcademicObservation.PreviousFinalGrade),
            rows.Where(x => x.HasPreviousFinalGrade >= 0.5f).Select(x => x.PreviousFinalGrade));
    }

    private void AddRange(string feature, IEnumerable<float> values)
    {
        var finite = values.Where(x => !float.IsNaN(x) && !float.IsInfinity(x)).ToList();
        if (finite.Count > 0) _trainingRanges[feature] = (finite.Min(), finite.Max());
    }

    private string GetFeatureRangeWarning(AcademicObservation row)
    {
        var outside = new List<string>();
        CheckRange(nameof(row.AttendanceRate), row.AttendanceRate, "посещаемость", outside);
        CheckRange(nameof(row.CurrentAverageGrade), row.CurrentAverageGrade, "текущий средний балл", outside);
        CheckRange(nameof(row.AssignmentCompletionRate), row.AssignmentCompletionRate, "выполнение заданий", outside);
        CheckRange(nameof(row.OnTimeCompletionRate), row.OnTimeCompletionRate, "своевременность", outside);
        if (row.HasPreviousFinalGrade >= 0.5f)
            CheckRange(nameof(row.PreviousFinalGrade), row.PreviousFinalGrade, "предыдущая итоговая оценка", outside);
        return outside.Count == 0 ? "" :
            "Внимание: признаки выходят за фактически наблюдавшийся диапазон синтетических обучающих данных: "
            + string.Join(", ", outside) + ". Прогноз в такой ситуации менее надёжен.";
    }

    private void CheckRange(string key, float value, string label, List<string> outside)
    {
        if (_trainingRanges.TryGetValue(key, out var range) && (value < range.Min || value > range.Max))
            outside.Add($"{label} ({value:0.##}; диапазон {range.Min:0.##}–{range.Max:0.##})");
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
        _sdcaModel = sdcaFeatureTransformer.Append(sdcaPredictor);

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
        _fastForestModel = forestFeatureTransformer.Append(forestPredictor);

        _sdcaEngine = _mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(_sdcaModel);
        _fastForestEngine = _mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(_fastForestModel);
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
    public bool IsPreliminary { get; set; }
    public string FeatureRangeWarning { get; set; } = "";
    public float ExpertFormulaPrediction { get; set; }
    public float ExpertFormulaLowerBound { get; set; }
    public float ExpertFormulaUpperBound { get; set; }
    public float SdcaPrediction { get; set; }
    public float SdcaLowerBound { get; set; }
    public float SdcaUpperBound { get; set; }
    public float FastForestPrediction { get; set; }
    public float FastForestLowerBound { get; set; }
    public float FastForestUpperBound { get; set; }
}
