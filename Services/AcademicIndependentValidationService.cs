using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Настройки независимой проверки выбранной конфигурации FastForest.
    /// Seed не пересекаются с набором, использованным при первичном подборе параметров.
    /// </summary>
    public sealed class AcademicIndependentValidationOptions
    {
        public int RecordCount { get; set; }
        public double TestFraction { get; set; }
        // Seeds — независимые DataSeed генератора; SplitSeed фиксируется,
        // чтобы не смешивать изменение данных с изменением разбиения и MLContext.
        public int[] Seeds { get; set; }
        public int SplitSeed { get; set; }
        public int FastForestNumberOfTrees { get; set; }
        public int FastForestNumberOfLeaves { get; set; }
        public int FastForestMinimumExampleCountPerLeaf { get; set; }
        public float LinearL2Regularization { get; set; }
        public int LinearMaximumNumberOfIterations { get; set; }

        public AcademicIndependentValidationOptions()
        {
            RecordCount = AcademicModelConfiguration.DefaultRecordCount;
            TestFraction = AcademicModelConfiguration.DefaultTestFraction;
            Seeds = new[] { 31415, 27182, 65537, 1000003, 2027 };
            SplitSeed = AcademicModelConfiguration.DefaultSplitSeed;
            FastForestNumberOfTrees = AcademicModelConfiguration.FastForestNumberOfTrees;
            FastForestNumberOfLeaves = AcademicModelConfiguration.FastForestNumberOfLeaves;
            FastForestMinimumExampleCountPerLeaf = AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf;
            LinearL2Regularization = AcademicModelConfiguration.SdcaL2Regularization;
            LinearMaximumNumberOfIterations = AcademicModelConfiguration.SdcaMaximumNumberOfIterations;
        }
    }

    /// <summary>
    /// Результат независимой проверки на новых синтетических выборках.
    /// </summary>
    public sealed class AcademicIndependentValidationResult
    {
        public DateTime GeneratedAt { get; set; }
        public int RecordCount { get; set; }
        public double TestFraction { get; set; }
        public IList<int> Seeds { get; set; }
        public int SplitSeed { get; set; }
        public int FastForestNumberOfTrees { get; set; }
        public int FastForestNumberOfLeaves { get; set; }
        public int FastForestMinimumExampleCountPerLeaf { get; set; }
        public IList<AcademicRobustnessSummary> Summaries { get; set; }
        public IList<AcademicRobustnessRunDetail> RunDetails { get; set; }
        public string MethodologyNotice { get; set; }
    }

    /// <summary>
    /// Повторно оценивает экспертную формулу, SDCA и зафиксированную FastForest 200/50
    /// на пяти новых Seed в нелинейном сценарии. В каждом повторе все три модели
    /// проверяются на одной и той же тестовой выборке.
    /// </summary>
    public sealed class AcademicIndependentValidationService
    {
        private const string BaselineModelName = "Взвешенная базовая модель";
        private const string LinearModelName = "Множественная линейная регрессия (SDCA)";
        private const string ForestModelName = "FastForest";

        private readonly AcademicIndependentValidationOptions _options;

        public AcademicIndependentValidationService()
            : this(new AcademicIndependentValidationOptions())
        {
        }

        public AcademicIndependentValidationService(AcademicIndependentValidationOptions options)
        {
            if (options == null)
                throw new ArgumentNullException("options");

            ValidateOptions(options);
            _options = options;
        }

        public AcademicIndependentValidationResult Run(
            IProgress<AcademicRobustnessProgress> progress,
            CancellationToken cancellationToken)
        {
            List<AcademicRobustnessRunDetail> details = new List<AcademicRobustnessRunDetail>();
            string scenarioName = SyntheticAcademicDataGenerator.GetScenarioName(
                AcademicModelConfiguration.ProductionScenario);

            for (int i = 0; i < _options.Seeds.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int seed = _options.Seeds[i];

                AcademicModelExperimentOptions experimentOptions = new AcademicModelExperimentOptions
                {
                    RecordCount = _options.RecordCount,
                    Seed = _options.SplitSeed,
                    TestFraction = _options.TestFraction,
                    LinearL2Regularization = _options.LinearL2Regularization,
                    LinearMaximumNumberOfIterations = _options.LinearMaximumNumberOfIterations,
                    FastForestNumberOfTrees = _options.FastForestNumberOfTrees,
                    FastForestNumberOfLeaves = _options.FastForestNumberOfLeaves,
                    FastForestMinimumExampleCountPerLeaf = _options.FastForestMinimumExampleCountPerLeaf,
                    Scenario = AcademicModelConfiguration.ProductionScenario
                };

                AcademicModelExperimentResult experiment =
                    new AcademicModelExperimentService(experimentOptions)
                        .Run(AcademicModelConfiguration.ProductionScenario, seed, _options.SplitSeed);

                foreach (AcademicModelEvaluation evaluation in experiment.Evaluations)
                {
                    details.Add(new AcademicRobustnessRunDetail
                    {
                        Scenario = AcademicModelConfiguration.ProductionScenario,
                        ScenarioName = scenarioName,
                        Seed = seed,
                        ModelName = evaluation.ModelName,
                        TrainingRecordCount = evaluation.TrainingRecordCount,
                        TestRecordCount = evaluation.TestRecordCount,
                        MAE = evaluation.MAE,
                        RMSE = evaluation.RMSE,
                        R2 = evaluation.R2
                    });
                }

                if (progress != null)
                {
                    progress.Report(new AcademicRobustnessProgress
                    {
                        CompletedRuns = i + 1,
                        TotalRuns = _options.Seeds.Length,
                        Message = "Независимая проверка: Seed=" + seed
                    });
                }
            }

            List<AcademicRobustnessSummary> summaries = details
                .GroupBy(x => x.ModelName)
                .Select(group => new AcademicRobustnessSummary
                {
                    Scenario = AcademicModelConfiguration.ProductionScenario,
                    ScenarioName = scenarioName,
                    ScenarioShortName = "Нелинейный",
                    ModelName = group.Key,
                    ModelShortName = GetModelShortName(group.Key),
                    Statistics = CalculateStatistics(group.ToList())
                })
                .OrderBy(x => GetModelOrder(x.ModelName))
                .ToList();

            return new AcademicIndependentValidationResult
            {
                GeneratedAt = DateTime.Now,
                RecordCount = _options.RecordCount,
                TestFraction = _options.TestFraction,
                Seeds = _options.Seeds.ToList(),
                SplitSeed = _options.SplitSeed,
                FastForestNumberOfTrees = _options.FastForestNumberOfTrees,
                FastForestNumberOfLeaves = _options.FastForestNumberOfLeaves,
                FastForestMinimumExampleCountPerLeaf = _options.FastForestMinimumExampleCountPerLeaf,
                Summaries = summaries,
                RunDetails = details
                    .OrderBy(x => x.Seed)
                    .ThenBy(x => GetModelOrder(x.ModelName))
                    .ToList(),
                MethodologyNotice = BuildMethodologyNotice()
            };
        }

        private static AcademicMetricStatistics CalculateStatistics(
            IList<AcademicRobustnessRunDetail> rows)
        {
            return new AcademicMetricStatistics
            {
                RunCount = rows.Count,
                MeanMAE = rows.Average(x => x.MAE),
                StandardDeviationMAE = SampleStandardDeviation(rows.Select(x => x.MAE).ToList()),
                MeanRMSE = rows.Average(x => x.RMSE),
                StandardDeviationRMSE = SampleStandardDeviation(rows.Select(x => x.RMSE).ToList()),
                MeanR2 = rows.Average(x => x.R2),
                StandardDeviationR2 = SampleStandardDeviation(rows.Select(x => x.R2).ToList())
            };
        }

        private static double SampleStandardDeviation(IList<double> values)
        {
            if (values.Count < 2)
                return 0.0;

            double mean = values.Average();
            double sum = values.Sum(x => (x - mean) * (x - mean));
            return Math.Sqrt(sum / (values.Count - 1));
        }

        private static string GetModelShortName(string modelName)
        {
            if (modelName == BaselineModelName) return "Экспертная";
            if (modelName == LinearModelName) return "SDCA";
            if (modelName == ForestModelName) return "FastForest";
            return modelName;
        }

        private static int GetModelOrder(string modelName)
        {
            if (modelName == BaselineModelName) return 0;
            if (modelName == LinearModelName) return 1;
            return 2;
        }

        private string BuildMethodologyNotice()
        {
            return "Проведена независимая проверка на новых синтетических наборах нелинейного сценария. " +
                "Для генерации использованы DataSeed: " + string.Join(", ", _options.Seeds) + ". " +
                "SplitSeed фиксирован и равен " + _options.SplitSeed +
                " во всех повторах: это позволяет отделить изменение сгенерированных данных от изменения разбиения " +
                "и случайности ML.NET. Для каждого DataSeed создано " + _options.RecordCount +
                " синтетических наблюдений; доля тестовой выборки составляет " +
                (_options.TestFraction * 100.0).ToString("F0") + "%. " +
                "Сравнивались экспертная формула, SDCA и FastForest с фиксированными параметрами: " +
                _options.FastForestNumberOfTrees + " деревьев, " + _options.FastForestNumberOfLeaves +
                " листьев, минимум " + _options.FastForestMinimumExampleCountPerLeaf +
                " примеров в листе. В каждом повторе все модели оценивались на одной тестовой выборке. " +
                "Показаны среднее и выборочное стандартное отклонение (знаменатель n - 1). " +
                "Проверка независима от ранее использованных Seed подбора параметров, но использует тот же " +
                "синтетический генератор и не заменяет оценку на реальных данных студентов.";
        }

        private static void ValidateOptions(AcademicIndependentValidationOptions options)
        {
            if (options.RecordCount < 100)
                throw new ArgumentOutOfRangeException("options.RecordCount");
            if (options.TestFraction <= 0.0 || options.TestFraction >= 0.5 ||
                double.IsNaN(options.TestFraction) || double.IsInfinity(options.TestFraction))
                throw new ArgumentOutOfRangeException("options.TestFraction");
            if (options.SplitSeed < 0)
                throw new ArgumentOutOfRangeException("options.SplitSeed");
            if (options.Seeds == null || options.Seeds.Length < 2 || options.Seeds.Any(x => x < 0) ||
                options.Seeds.Distinct().Count() != options.Seeds.Length)
                throw new ArgumentException("Укажите не менее двух различных неотрицательных Seed.", "options.Seeds");
            if (options.FastForestNumberOfTrees <= 0)
                throw new ArgumentOutOfRangeException("options.FastForestNumberOfTrees");
            if (options.FastForestNumberOfLeaves < 2)
                throw new ArgumentOutOfRangeException("options.FastForestNumberOfLeaves");
            if (options.FastForestMinimumExampleCountPerLeaf <= 0)
                throw new ArgumentOutOfRangeException("options.FastForestMinimumExampleCountPerLeaf");
            if (options.LinearL2Regularization < 0.0f || float.IsNaN(options.LinearL2Regularization) ||
                float.IsInfinity(options.LinearL2Regularization))
                throw new ArgumentOutOfRangeException("options.LinearL2Regularization");
            if (options.LinearMaximumNumberOfIterations <= 0)
                throw new ArgumentOutOfRangeException("options.LinearMaximumNumberOfIterations");
        }
    }
}
