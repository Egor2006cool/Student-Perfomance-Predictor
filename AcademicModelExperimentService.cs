using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.ML;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Параметры контролируемого эксперимента по сравнению методов прогнозирования.
    /// Значения являются настройками эксперимента, а не эмпирически установленными фактами.
    /// </summary>
    public sealed class AcademicModelExperimentOptions
    {
        public int RecordCount { get; set; }
        public int Seed { get; set; }
        public double TestFraction { get; set; }
        public float LinearL2Regularization { get; set; }
        public int LinearMaximumNumberOfIterations { get; set; }
        public int FastForestNumberOfTrees { get; set; }
        public int FastForestNumberOfLeaves { get; set; }
        public int FastForestMinimumExampleCountPerLeaf { get; set; }
        public SyntheticAcademicScenario Scenario { get; set; }

        public AcademicModelExperimentOptions()
        {
            RecordCount = 2500;
            Seed = 42;
            TestFraction = 0.20;
            LinearL2Regularization = 0.01f;
            LinearMaximumNumberOfIterations = 100;
            FastForestNumberOfTrees = 200;
            FastForestNumberOfLeaves = 25;
            FastForestMinimumExampleCountPerLeaf = 5;
            Scenario = SyntheticAcademicScenario.WeightedControl;
        }
    }

    /// <summary>
    /// Метрики одной модели на общей тестовой выборке.
    /// </summary>
    public sealed class AcademicModelEvaluation
    {
        public string ModelName { get; set; }
        public string ModelType { get; set; }
        public int TrainingRecordCount { get; set; }
        public int TestRecordCount { get; set; }
        public double MAE { get; set; }
        public double RMSE { get; set; }
        public double R2 { get; set; }
        public string Notes { get; set; }
    }

    /// <summary>
    /// Одна строка сопоставления фактического значения с результатами трёх методов.
    /// Данные пригодятся для последующей визуализации ошибок и прогнозов.
    /// </summary>
    public sealed class AcademicPredictionComparison
    {
        public float ActualFinalGrade { get; set; }
        public float WeightedBaselinePrediction { get; set; }
        public float LinearRegressionPrediction { get; set; }
        public float FastForestPrediction { get; set; }
    }

    /// <summary>
    /// Полный результат одного эксперимента с одним разбиением данных.
    /// Seed — seed разбиения и MLContext; DataSeed — seed генератора исходного набора.
    /// </summary>
    public sealed class AcademicModelExperimentResult
    {
        public SyntheticAcademicScenario Scenario { get; set; }
        public string ScenarioName { get; set; }
        public string ScenarioDescription { get; set; }
        public string TargetFormulaDescription { get; set; }
        public string DataSourceDescription { get; set; }
        public int TotalRecordCount { get; set; }
        public int TrainingRecordCount { get; set; }
        public int TestRecordCount { get; set; }
        public int Seed { get; set; }
        public int DataSeed { get; set; }
        public IList<AcademicModelEvaluation> Evaluations { get; set; }
        public IList<AcademicPredictionComparison> PredictionComparisons { get; set; }
        public string MethodologyNotice { get; set; }
    }

    /// <summary>
    /// Сводные показатели одной модели по нескольким повторным разбиениям.
    /// Стандартное отклонение рассчитывается по выборочной формуле (делитель n - 1).
    /// </summary>
    public sealed class AcademicModelMetricSummary
    {
        public string ModelName { get; set; }
        public string ModelType { get; set; }
        public int RunCount { get; set; }
        public double MeanMAE { get; set; }
        public double StandardDeviationMAE { get; set; }
        public double MinimumMAE { get; set; }
        public double MaximumMAE { get; set; }
        public double MeanRMSE { get; set; }
        public double StandardDeviationRMSE { get; set; }
        public double MinimumRMSE { get; set; }
        public double MaximumRMSE { get; set; }
        public double MeanR2 { get; set; }
        public double StandardDeviationR2 { get; set; }
        public double MinimumR2 { get; set; }
        public double MaximumR2 { get; set; }
    }

    /// <summary>
    /// Результаты серии повторных разбиений для одного сценария.
    /// </summary>
    public sealed class AcademicModelScenarioRobustnessResult
    {
        public SyntheticAcademicScenario Scenario { get; set; }
        public string ScenarioName { get; set; }
        public string ScenarioDescription { get; set; }
        public int DataSeed { get; set; }
        public IList<int> SplitSeeds { get; set; }
        public IList<AcademicModelExperimentResult> Runs { get; set; }
        public IList<AcademicModelMetricSummary> ModelSummaries { get; set; }
    }

    /// <summary>
    /// Сводный результат проверки устойчивости по нескольким сценариям.
    /// </summary>
    public sealed class AcademicModelRobustnessResult
    {
        public int DataSeed { get; set; }
        public IList<int> SplitSeeds { get; set; }
        public IList<AcademicModelScenarioRobustnessResult> ScenarioResults { get; set; }
        public int TotalExperimentCount { get; set; }
        public string MethodologyNotice { get; set; }
    }

    /// <summary>
    /// Выполняет контролируемое сравнение:
    /// 1) взвешенного базового метода;
    /// 2) множественной линейной регрессии (SDCA);
    /// 3) регрессии FastForest.
    /// Все методы оцениваются на одной тестовой выборке.
    /// </summary>
    public sealed class AcademicModelExperimentService
    {
        private const string LabelColumnName = "Label";
        private const string FeatureColumnName = "Features";

        private readonly AcademicModelExperimentOptions _options;
        private MLContext _mlContext;
        private PredictionEngine<AcademicObservation, AcademicPrediction> _linearPredictionEngine;
        private PredictionEngine<AcademicObservation, AcademicPrediction> _fastForestPredictionEngine;

        private static readonly string[] FeatureColumnNames =
        {
            nameof(AcademicObservation.AttendanceRate),
            nameof(AcademicObservation.CurrentAverageGrade),
            nameof(AcademicObservation.AssignmentCompletionRate),
            nameof(AcademicObservation.OnTimeCompletionRate),
            nameof(AcademicObservation.PreviousFinalGrade),
            nameof(AcademicObservation.HasPreviousFinalGrade)
        };

        private static readonly SyntheticAcademicScenario[] AllScenarios =
        {
            SyntheticAcademicScenario.WeightedControl,
            SyntheticAcademicScenario.IndependentLinear,
            SyntheticAcademicScenario.Nonlinear
        };

        public AcademicModelExperimentService()
            : this(new AcademicModelExperimentOptions())
        {
        }

        public AcademicModelExperimentService(AcademicModelExperimentOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException("options");
            }

            ValidateOptions(options);
            _options = CopyOptions(options);
        }

        /// <summary>
        /// Запускает сценарий, заданный в AcademicModelExperimentOptions.
        /// По умолчанию сохраняется прежний контрольный экспертный сценарий.
        /// </summary>
        public AcademicModelExperimentResult Run()
        {
            return Run(_options.Scenario);
        }

        /// <summary>
        /// Запускает один эксперимент. Для совместимости с прежней версией
        /// один и тот же Seed используется генератором, разбиением и MLContext.
        /// </summary>
        public AcademicModelExperimentResult Run(SyntheticAcademicScenario scenario)
        {
            return RunCore(scenario, _options.Seed, _options.Seed);
        }

        /// <summary>
        /// Запускает один эксперимент с раздельными начальными значениями:
        /// dataSeed фиксирует синтетический набор, splitSeed управляет разбиением
        /// выборки и случайностью ML.NET. Используется серией экспериментов
        /// для отделения влияния данных от влияния разбиения и обучения.
        /// </summary>
        public AcademicModelExperimentResult Run(
            SyntheticAcademicScenario scenario,
            int dataSeed,
            int splitSeed)
        {
            if (dataSeed < 0)
            {
                throw new ArgumentOutOfRangeException(
                    "dataSeed", "Seed генератора данных должен быть неотрицательным.");
            }

            if (splitSeed < 0)
            {
                throw new ArgumentOutOfRangeException(
                    "splitSeed", "Seed разбиения должен быть неотрицательным.");
            }

            ValidateScenario(scenario);
            return RunCore(scenario, dataSeed, splitSeed);
        }

        /// <summary>
        /// Выполняет серию повторных разбиений для всех трёх сценариев.
        /// Исходный синтетический набор внутри каждого сценария фиксирован (DataSeed),
        /// а SplitSeeds меняют разбиение и случайность MLContext.
        /// </summary>
        public AcademicModelRobustnessResult RunRobustnessStudy(IEnumerable<int> splitSeeds)
        {
            return RunRobustnessStudy(splitSeeds, AllScenarios);
        }

        /// <summary>
        /// Выполняет серию повторных разбиений для выбранных сценариев.
        /// Для корректного расчёта стандартного отклонения требуется не менее двух seed.
        /// </summary>
        public AcademicModelRobustnessResult RunRobustnessStudy(
            IEnumerable<int> splitSeeds,
            IEnumerable<SyntheticAcademicScenario> scenarios)
        {
            List<int> validatedSeeds = ValidateSplitSeeds(splitSeeds);
            List<SyntheticAcademicScenario> validatedScenarios = ValidateScenarios(scenarios);
            List<AcademicModelScenarioRobustnessResult> scenarioResults =
                new List<AcademicModelScenarioRobustnessResult>();

            foreach (SyntheticAcademicScenario scenario in validatedScenarios)
            {
                List<AcademicModelExperimentResult> runs =
                    new List<AcademicModelExperimentResult>();

                foreach (int splitSeed in validatedSeeds)
                {
                    // Для каждого запуска создаётся отдельный экземпляр сервиса.
                    // Фиксированный DataSeed сохраняет один и тот же набор исходных данных,
                    // а splitSeed управляет разделением и случайностью алгоритмов ML.NET.
                    AcademicModelExperimentService runService =
                        new AcademicModelExperimentService(CopyOptions(_options));

                    runs.Add(runService.RunCore(scenario, _options.Seed, splitSeed));
                }

                scenarioResults.Add(BuildScenarioRobustnessResult(
                    scenario,
                    _options.Seed,
                    validatedSeeds,
                    runs));
            }

            return new AcademicModelRobustnessResult
            {
                DataSeed = _options.Seed,
                SplitSeeds = validatedSeeds,
                ScenarioResults = scenarioResults,
                TotalExperimentCount = validatedSeeds.Count * validatedScenarios.Count,
                MethodologyNotice =
                    "В каждом сценарии исходный синтетический набор фиксируется одним DataSeed. " +
                    "Для каждого SplitSeed заново выполняются разбиение на обучающую и тестовую части " +
                    "и обучение моделей. Средние значения и выборочные стандартные отклонения " +
                    "характеризуют чувствительность результатов к разбиению и случайности обучения. " +
                    "Тестовые части разных запусков могут пересекаться, поэтому эти отклонения не являются " +
                    "доверительными интервалами и не заменяют внешнюю проверку на реальных данных."
            };
        }

        /// <summary>
        /// Генерирует данные выбранного сценария, выполняет единое разделение на обучение и тест,
        /// обучает линейную регрессию и FastForest, после чего сравнивает три метода.
        /// </summary>
        private AcademicModelExperimentResult RunCore(
            SyntheticAcademicScenario scenario,
            int dataSeed,
            int splitSeed)
        {
            ValidateScenario(scenario);

            _mlContext = new MLContext(seed: splitSeed);
            _linearPredictionEngine = null;
            _fastForestPredictionEngine = null;

            SyntheticAcademicDataOptions generatorOptions = new SyntheticAcademicDataOptions
            {
                RecordCount = _options.RecordCount,
                Seed = dataSeed,
                Scenario = scenario
            };

            List<AcademicObservation> observations =
                new SyntheticAcademicDataGenerator(generatorOptions).Generate();

            IDataView allData = _mlContext.Data.LoadFromEnumerable(observations);
            DataOperationsCatalog.TrainTestData split = _mlContext.Data.TrainTestSplit(
                allData,
                testFraction: _options.TestFraction,
                seed: splitSeed);

            List<AcademicObservation> testRows = _mlContext.Data
                .CreateEnumerable<AcademicObservation>(split.TestSet, reuseRowObject: false)
                .ToList();

            if (testRows.Count == 0)
            {
                throw new InvalidOperationException("Тестовая выборка оказалась пустой.");
            }

            int trainingCount = observations.Count - testRows.Count;

            // Линейная регрессия. Преобразования обучаются только на обучающей выборке.
            IEstimator<ITransformer> linearPipeline = _mlContext.Transforms
                .Concatenate(FeatureColumnName, FeatureColumnNames)
                .Append(_mlContext.Transforms.NormalizeMeanVariance(FeatureColumnName))
                .Append(_mlContext.Regression.Trainers.Sdca(
                    labelColumnName: LabelColumnName,
                    featureColumnName: FeatureColumnName,
                    l2Regularization: _options.LinearL2Regularization,
                    maximumNumberOfIterations: _options.LinearMaximumNumberOfIterations));

            ITransformer linearModel = linearPipeline.Fit(split.TrainSet);
            _linearPredictionEngine = _mlContext.Model
                .CreatePredictionEngine<AcademicObservation, AcademicPrediction>(linearModel);

            // FastForest обучается на той же обучающей выборке и с тем же набором признаков.
            IEstimator<ITransformer> fastForestPipeline = _mlContext.Transforms
                .Concatenate(FeatureColumnName, FeatureColumnNames)
                .Append(_mlContext.Regression.Trainers.FastForest(
                    labelColumnName: LabelColumnName,
                    featureColumnName: FeatureColumnName,
                    numberOfTrees: _options.FastForestNumberOfTrees,
                    numberOfLeaves: _options.FastForestNumberOfLeaves,
                    minimumExampleCountPerLeaf: _options.FastForestMinimumExampleCountPerLeaf));

            ITransformer fastForestModel = fastForestPipeline.Fit(split.TrainSet);
            _fastForestPredictionEngine = _mlContext.Model
                .CreatePredictionEngine<AcademicObservation, AcademicPrediction>(fastForestModel);

            List<AcademicPredictionComparison> comparisons =
                new List<AcademicPredictionComparison>(testRows.Count);

            foreach (AcademicObservation row in testRows)
            {
                float linearPrediction = ClampGrade(
                    _linearPredictionEngine.Predict(row).PredictedFinalGrade);
                float fastForestPrediction = ClampGrade(
                    _fastForestPredictionEngine.Predict(row).PredictedFinalGrade);

                comparisons.Add(new AcademicPredictionComparison
                {
                    ActualFinalGrade = row.FinalGrade,
                    WeightedBaselinePrediction = PredictWeightedBaseline(row),
                    LinearRegressionPrediction = linearPrediction,
                    FastForestPrediction = fastForestPrediction
                });
            }

            int testCount = comparisons.Count;
            List<double> actualValues = comparisons
                .Select(x => (double)x.ActualFinalGrade)
                .ToList();

            List<AcademicModelEvaluation> evaluations = new List<AcademicModelEvaluation>
            {
                CalculateMetrics(
                    "Взвешенная базовая модель",
                    "Экспертная формула",
                    actualValues,
                    comparisons.Select(x => (double)x.WeightedBaselinePrediction).ToList(),
                    trainingCount,
                    testCount,
                    GetBaselineNote(scenario)),
                CalculateMetrics(
                    "Множественная линейная регрессия (SDCA)",
                    "Машинное обучение — линейная регрессия",
                    actualValues,
                    comparisons.Select(x => (double)x.LinearRegressionPrediction).ToList(),
                    trainingCount,
                    testCount,
                    "Коэффициенты оцениваются по обучающей выборке; нормализация признаков обучается только на ней."),
                CalculateMetrics(
                    "FastForest",
                    "Машинное обучение — ансамбль деревьев решений",
                    actualValues,
                    comparisons.Select(x => (double)x.FastForestPrediction).ToList(),
                    trainingCount,
                    testCount,
                    "Ансамбль деревьев обучается на той же обучающей выборке. Результат зависит от параметров деревьев и структуры данных.")
            };

            return new AcademicModelExperimentResult
            {
                Scenario = scenario,
                ScenarioName = SyntheticAcademicDataGenerator.GetScenarioName(scenario),
                ScenarioDescription = SyntheticAcademicDataGenerator.GetScenarioDescription(scenario),
                TargetFormulaDescription = SyntheticAcademicDataGenerator.GetTargetFormulaDescription(scenario),
                DataSourceDescription = "Синтетические академические данные, созданные генератором; не реальные сведения об успеваемости студентов.",
                TotalRecordCount = observations.Count,
                TrainingRecordCount = trainingCount,
                TestRecordCount = testCount,
                Seed = splitSeed,
                DataSeed = dataSeed,
                Evaluations = evaluations,
                PredictionComparisons = comparisons,
                MethodologyNotice = BuildMethodologyNotice(scenario)
            };
        }

        /// <summary>
        /// Прогноз по линейной регрессии после успешного вызова Run().
        /// После RunRobustnessStudy состояние данного экземпляра не меняется.
        /// </summary>
        public float PredictWithLinearRegression(AcademicObservation observation)
        {
            ValidateInputObservation(observation);
            EnsureModelsAreTrained();
            return ClampGrade(_linearPredictionEngine.Predict(observation).PredictedFinalGrade);
        }

        /// <summary>
        /// Прогноз по FastForest после успешного вызова Run().
        /// После RunRobustnessStudy состояние данного экземпляра не меняется.
        /// </summary>
        public float PredictWithFastForest(AcademicObservation observation)
        {
            ValidateInputObservation(observation);
            EnsureModelsAreTrained();
            return ClampGrade(_fastForestPredictionEngine.Predict(observation).PredictedFinalGrade);
        }

        /// <summary>
        /// Базовый взвешенный расчёт. Он остаётся неизменным во всех трёх сценариях,
        /// чтобы сравнение показывало, как один и тот же базовый метод работает
        /// при разных правилах формирования целевой оценки.
        /// </summary>
        public static float PredictWeightedBaseline(AcademicObservation observation)
        {
            ValidateInputObservation(observation);

            const double currentGradeWeight = 0.45;
            const double attendanceWeight = 0.15;
            const double assignmentWeight = 0.15;
            const double onTimeWeight = 0.10;
            const double previousGradeWeight = 0.15;

            double weightedSum =
                currentGradeWeight * observation.CurrentAverageGrade +
                attendanceWeight * (observation.AttendanceRate / 10.0) +
                assignmentWeight * (observation.AssignmentCompletionRate / 10.0) +
                onTimeWeight * (observation.OnTimeCompletionRate / 10.0);

            double activeWeight = currentGradeWeight + attendanceWeight + assignmentWeight + onTimeWeight;

            if (observation.HasPreviousFinalGrade >= 0.5f)
            {
                weightedSum += previousGradeWeight * observation.PreviousFinalGrade;
                activeWeight += previousGradeWeight;
            }

            if (activeWeight <= 0.0)
            {
                return 0.0f;
            }

            return ClampGrade((float)(weightedSum / activeWeight));
        }

        private AcademicModelScenarioRobustnessResult BuildScenarioRobustnessResult(
            SyntheticAcademicScenario scenario,
            int dataSeed,
            IList<int> splitSeeds,
            IList<AcademicModelExperimentResult> runs)
        {
            List<AcademicModelMetricSummary> summaries =
                new List<AcademicModelMetricSummary>();

            if (runs == null || runs.Count < 2)
            {
                throw new ArgumentException("Для сводной оценки необходимо не менее двух запусков.", "runs");
            }

            int modelCount = runs[0].Evaluations.Count;
            for (int modelIndex = 0; modelIndex < modelCount; modelIndex++)
            {
                List<AcademicModelEvaluation> modelRuns = runs
                    .Select(x => x.Evaluations[modelIndex])
                    .ToList();

                List<double> maeValues = modelRuns.Select(x => x.MAE).ToList();
                List<double> rmseValues = modelRuns.Select(x => x.RMSE).ToList();
                List<double> r2Values = modelRuns.Select(x => x.R2).ToList();

                summaries.Add(new AcademicModelMetricSummary
                {
                    ModelName = modelRuns[0].ModelName,
                    ModelType = modelRuns[0].ModelType,
                    RunCount = modelRuns.Count,
                    MeanMAE = maeValues.Average(),
                    StandardDeviationMAE = SampleStandardDeviation(maeValues),
                    MinimumMAE = maeValues.Min(),
                    MaximumMAE = maeValues.Max(),
                    MeanRMSE = rmseValues.Average(),
                    StandardDeviationRMSE = SampleStandardDeviation(rmseValues),
                    MinimumRMSE = rmseValues.Min(),
                    MaximumRMSE = rmseValues.Max(),
                    MeanR2 = r2Values.Average(),
                    StandardDeviationR2 = SampleStandardDeviation(r2Values),
                    MinimumR2 = r2Values.Min(),
                    MaximumR2 = r2Values.Max()
                });
            }

            return new AcademicModelScenarioRobustnessResult
            {
                Scenario = scenario,
                ScenarioName = SyntheticAcademicDataGenerator.GetScenarioName(scenario),
                ScenarioDescription = SyntheticAcademicDataGenerator.GetScenarioDescription(scenario),
                DataSeed = dataSeed,
                SplitSeeds = splitSeeds.ToList(),
                Runs = runs.ToList(),
                ModelSummaries = summaries
            };
        }

        private static double SampleStandardDeviation(IList<double> values)
        {
            if (values == null || values.Count < 2)
            {
                throw new ArgumentException("Для расчёта стандартного отклонения нужны минимум два значения.", "values");
            }

            double mean = values.Average();
            double squaredDifferenceSum = 0.0;

            for (int i = 0; i < values.Count; i++)
            {
                double difference = values[i] - mean;
                squaredDifferenceSum += difference * difference;
            }

            return Math.Sqrt(squaredDifferenceSum / (values.Count - 1));
        }

        private static List<int> ValidateSplitSeeds(IEnumerable<int> splitSeeds)
        {
            if (splitSeeds == null)
            {
                throw new ArgumentNullException("splitSeeds");
            }

            List<int> seeds = splitSeeds.ToList();
            if (seeds.Count < 2)
            {
                throw new ArgumentException("Укажите минимум два разных seed для оценки устойчивости.", "splitSeeds");
            }

            if (seeds.Distinct().Count() != seeds.Count)
            {
                throw new ArgumentException("Seed не должны повторяться.", "splitSeeds");
            }

            return seeds;
        }

        private static List<SyntheticAcademicScenario> ValidateScenarios(
            IEnumerable<SyntheticAcademicScenario> scenarios)
        {
            if (scenarios == null)
            {
                throw new ArgumentNullException("scenarios");
            }

            List<SyntheticAcademicScenario> scenarioList = scenarios.ToList();
            if (scenarioList.Count == 0)
            {
                throw new ArgumentException("Выберите хотя бы один сценарий эксперимента.", "scenarios");
            }

            foreach (SyntheticAcademicScenario scenario in scenarioList)
            {
                ValidateScenario(scenario);
            }

            if (scenarioList.Distinct().Count() != scenarioList.Count)
            {
                throw new ArgumentException("Сценарии не должны повторяться.", "scenarios");
            }

            return scenarioList;
        }

        private static AcademicModelExperimentOptions CopyOptions(AcademicModelExperimentOptions source)
        {
            return new AcademicModelExperimentOptions
            {
                RecordCount = source.RecordCount,
                Seed = source.Seed,
                TestFraction = source.TestFraction,
                LinearL2Regularization = source.LinearL2Regularization,
                LinearMaximumNumberOfIterations = source.LinearMaximumNumberOfIterations,
                FastForestNumberOfTrees = source.FastForestNumberOfTrees,
                FastForestNumberOfLeaves = source.FastForestNumberOfLeaves,
                FastForestMinimumExampleCountPerLeaf = source.FastForestMinimumExampleCountPerLeaf,
                Scenario = source.Scenario
            };
        }

        private static string GetBaselineNote(SyntheticAcademicScenario scenario)
        {
            switch (scenario)
            {
                case SyntheticAcademicScenario.WeightedControl:
                    return "Коэффициенты базового метода совпадают с коэффициентами, по которым генератор формирует целевую оценку. Поэтому базовая модель имеет заранее заданное преимущество.";
                case SyntheticAcademicScenario.IndependentLinear:
                    return "Базовая формула не совпадает с формулой генератора: её коэффициенты намеренно отличаются. Это позволяет оценить переносимость экспертной формулы на другую линейную зависимость.";
                case SyntheticAcademicScenario.Nonlinear:
                    return "Базовая формула остаётся линейной и не учитывает пороговые эффекты и взаимодействие факторов, заложенные в генератор.";
                default:
                    throw new ArgumentOutOfRangeException("scenario");
            }
        }

        private static string BuildMethodologyNotice(SyntheticAcademicScenario scenario)
        {
            string common =
                "Во всех сценариях входные характеристики генерируются одним алгоритмом. При одинаковом DataSeed набор исходных показателей фиксирован; меняется только правило формирования целевой оценки. Все три метода проверяются на одной и той же тестовой части конкретного запуска. Это синтетический эксперимент для проверки и сопоставления алгоритмов, а не подтверждение точности на реальных студентах.";

            switch (scenario)
            {
                case SyntheticAcademicScenario.WeightedControl:
                    return common + " Контрольное правило генерации совпадает с экспертной формулой базового метода. Поэтому ожидаемо, что базовый метод будет иметь преимущество; такой результат нельзя трактовать как независимое доказательство качества экспертных весов.";
                case SyntheticAcademicScenario.IndependentLinear:
                    return common + " Целевая оценка формируется другой линейной формулой. Линейная регрессия имеет возможность оценить коэффициенты по обучающей выборке, однако из-за корреляций между входными признаками и случайного шума её результаты не обязаны точно совпасть с истинными коэффициентами.";
                case SyntheticAcademicScenario.Nonlinear:
                    return common + " Целевая оценка содержит пороговые эффекты и взаимодействие показателей. FastForest может моделировать такие зависимости, но её победа не гарантируется: результат зависит от размера выборки, шума, корреляций признаков и параметров модели.";
                default:
                    throw new ArgumentOutOfRangeException("scenario");
            }
        }

        private static AcademicModelEvaluation CalculateMetrics(
            string modelName,
            string modelType,
            IList<double> actualValues,
            IList<double> predictedValues,
            int trainingCount,
            int testCount,
            string notes)
        {
            if (actualValues == null || predictedValues == null || actualValues.Count == 0 ||
                actualValues.Count != predictedValues.Count)
            {
                throw new ArgumentException("Для расчёта метрик нужны непустые массивы одинаковой длины.");
            }

            double meanActual = actualValues.Average();
            double absoluteErrorSum = 0.0;
            double squaredErrorSum = 0.0;
            double totalSumSquares = 0.0;

            for (int i = 0; i < actualValues.Count; i++)
            {
                double error = actualValues[i] - predictedValues[i];
                absoluteErrorSum += Math.Abs(error);
                squaredErrorSum += error * error;

                double centered = actualValues[i] - meanActual;
                totalSumSquares += centered * centered;
            }

            double count = actualValues.Count;
            double mae = absoluteErrorSum / count;
            double rmse = Math.Sqrt(squaredErrorSum / count);
            double r2 = totalSumSquares > 0.0
                ? 1.0 - (squaredErrorSum / totalSumSquares)
                : 0.0;

            return new AcademicModelEvaluation
            {
                ModelName = modelName,
                ModelType = modelType,
                TrainingRecordCount = trainingCount,
                TestRecordCount = testCount,
                MAE = mae,
                RMSE = rmse,
                R2 = r2,
                Notes = notes
            };
        }

        private void EnsureModelsAreTrained()
        {
            if (_linearPredictionEngine == null || _fastForestPredictionEngine == null)
            {
                throw new InvalidOperationException("Сначала запустите эксперимент методом Run().");
            }
        }

        private static void ValidateScenario(SyntheticAcademicScenario scenario)
        {
            if (!Enum.IsDefined(typeof(SyntheticAcademicScenario), scenario))
            {
                throw new ArgumentOutOfRangeException("scenario", "Выбран неизвестный сценарий эксперимента.");
            }
        }

        private static void ValidateInputObservation(AcademicObservation observation)
        {
            if (observation == null)
            {
                throw new ArgumentNullException("observation");
            }

            EnsureRange(observation.AttendanceRate, 0.0f, 100.0f, "Посещаемость");
            EnsureRange(observation.CurrentAverageGrade, 0.0f, 10.0f, "Текущий средний балл");
            EnsureRange(observation.AssignmentCompletionRate, 0.0f, 100.0f, "Выполнение заданий");
            EnsureRange(observation.OnTimeCompletionRate, 0.0f, 100.0f, "Своевременность выполнения");
            EnsureRange(observation.PreviousFinalGrade, 0.0f, 10.0f, "Предыдущий итоговый балл");
            EnsureRange(observation.HasPreviousFinalGrade, 0.0f, 1.0f, "Признак наличия предыдущей оценки");
        }

        private static void EnsureRange(float value, float minimum, float maximum, string fieldName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < minimum || value > maximum)
            {
                throw new ArgumentOutOfRangeException(fieldName, "Значение должно находиться в диапазоне от " +
                    minimum + " до " + maximum + ".");
            }
        }

        private static float ClampGrade(float grade)
        {
            if (float.IsNaN(grade) || float.IsInfinity(grade))
            {
                return 0.0f;
            }

            if (grade < 0.0f)
            {
                return 0.0f;
            }

            if (grade > 10.0f)
            {
                return 10.0f;
            }

            return grade;
        }

        private static void ValidateOptions(AcademicModelExperimentOptions options)
        {
            if (options.RecordCount < 100)
            {
                throw new ArgumentOutOfRangeException("options.RecordCount", "Для эксперимента требуется не менее 100 наблюдений.");
            }

            if (options.TestFraction <= 0.0 || options.TestFraction >= 0.5 ||
                double.IsNaN(options.TestFraction) || double.IsInfinity(options.TestFraction))
            {
                throw new ArgumentOutOfRangeException("options.TestFraction", "Доля тестовой выборки должна быть больше 0 и меньше 0,5.");
            }

            if (options.LinearL2Regularization < 0.0f || float.IsNaN(options.LinearL2Regularization) ||
                float.IsInfinity(options.LinearL2Regularization))
            {
                throw new ArgumentOutOfRangeException("options.LinearL2Regularization");
            }

            if (options.LinearMaximumNumberOfIterations <= 0)
            {
                throw new ArgumentOutOfRangeException("options.LinearMaximumNumberOfIterations");
            }

            if (options.FastForestNumberOfTrees <= 0 || options.FastForestNumberOfLeaves < 2 ||
                options.FastForestMinimumExampleCountPerLeaf <= 0)
            {
                throw new ArgumentOutOfRangeException("options", "Параметры FastForest должны быть положительными; число листьев — не менее двух.");
            }

            ValidateScenario(options.Scenario);
        }
    }
}
