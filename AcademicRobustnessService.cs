using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Настройки повторной проверки устойчивости моделей.
    /// Все значения являются параметрами вычислительного эксперимента.
    /// </summary>
    public sealed class AcademicRobustnessOptions
    {
        public int RecordCount { get; set; }
        public int DataSeed { get; set; }
        public double TestFraction { get; set; }
        public int[] Seeds { get; set; }
        public int[] FastForestTreeCounts { get; set; }
        public int[] FastForestLeafCounts { get; set; }
        public int FastForestMinimumExampleCountPerLeaf { get; set; }
        public float LinearL2Regularization { get; set; }
        public int LinearMaximumNumberOfIterations { get; set; }

        public AcademicRobustnessOptions()
        {
            RecordCount = AcademicModelConfiguration.DefaultRecordCount;
            DataSeed = AcademicModelConfiguration.DefaultDataSeed;
            TestFraction = AcademicModelConfiguration.DefaultTestFraction;
            Seeds = new[] { AcademicModelConfiguration.DefaultSplitSeed, 123, 456, 789, 2026 };
            FastForestTreeCounts = new[] { 100, 200, 400 };
            FastForestLeafCounts = new[] { 10, 25, 50 };
            FastForestMinimumExampleCountPerLeaf = AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf;
            LinearL2Regularization = AcademicModelConfiguration.SdcaL2Regularization;
            LinearMaximumNumberOfIterations = AcademicModelConfiguration.SdcaMaximumNumberOfIterations;
        }
    }

    public sealed class AcademicMetricStatistics
    {
        public int RunCount { get; set; }
        public double MeanMAE { get; set; }
        public double StandardDeviationMAE { get; set; }
        public double MeanRMSE { get; set; }
        public double StandardDeviationRMSE { get; set; }
        public double MeanR2 { get; set; }
        public double StandardDeviationR2 { get; set; }
    }

    public sealed class AcademicRobustnessSummary
    {
        public SyntheticAcademicScenario Scenario { get; set; }
        public string ScenarioName { get; set; }
        public string ScenarioShortName { get; set; }
        public string ModelName { get; set; }
        public string ModelShortName { get; set; }
        public AcademicMetricStatistics Statistics { get; set; }
    }

    public sealed class AcademicRobustnessRunDetail
    {
        public SyntheticAcademicScenario Scenario { get; set; }
        public string ScenarioName { get; set; }
        public int Seed { get; set; }
        public string ModelName { get; set; }
        public int TrainingRecordCount { get; set; }
        public int TestRecordCount { get; set; }
        public double MAE { get; set; }
        public double RMSE { get; set; }
        public double R2 { get; set; }
    }

    public sealed class FastForestSensitivitySummary
    {
        public int NumberOfTrees { get; set; }
        public int NumberOfLeaves { get; set; }
        public int MinimumExampleCountPerLeaf { get; set; }
        public AcademicMetricStatistics Statistics { get; set; }
    }

    public sealed class AcademicRobustnessResult
    {
        public DateTime GeneratedAt { get; set; }
        public int RecordCount { get; set; }
        public int DataSeed { get; set; }
        public double TestFraction { get; set; }
        public IList<int> Seeds { get; set; }
        public int CompletedExperimentCount { get; set; }
        public IList<AcademicRobustnessSummary> Summaries { get; set; }
        public IList<AcademicRobustnessRunDetail> RunDetails { get; set; }
        public IList<FastForestSensitivitySummary> FastForestSensitivity { get; set; }
        public string MethodologyNotice { get; set; }
    }

    public sealed class AcademicRobustnessProgress
    {
        public int CompletedRuns { get; set; }
        public int TotalRuns { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// Проводит повторные эксперименты на нескольких Seed и оценивает разброс метрик.
    /// Базовое сравнение: 3 сценария × 5 разбиений.
    /// Анализ чувствительности FastForest: 5 комбинаций параметров × 5 разбиений
    /// в нелинейном сценарии.
    /// DataSeed фиксирует исходные синтетические данные, а Seeds управляют
    /// разбиением и случайностью обучения ML.NET.
    /// </summary>
    public sealed class AcademicRobustnessService
    {
        private readonly AcademicRobustnessOptions _options;

        private static readonly SyntheticAcademicScenario[] Scenarios =
        {
            SyntheticAcademicScenario.WeightedControl,
            SyntheticAcademicScenario.IndependentLinear,
            SyntheticAcademicScenario.Nonlinear
        };

        private sealed class MetricRun
        {
            public SyntheticAcademicScenario Scenario { get; set; }
            public int Seed { get; set; }
            public string ModelName { get; set; }
            public string ModelShortName { get; set; }
            public int TrainingRecordCount { get; set; }
            public int TestRecordCount { get; set; }
            public double MAE { get; set; }
            public double RMSE { get; set; }
            public double R2 { get; set; }
        }

        private sealed class SensitivityRun
        {
            public int Trees { get; set; }
            public int Leaves { get; set; }
            public int MinimumExamplesPerLeaf { get; set; }
            public int Seed { get; set; }
            public double MAE { get; set; }
            public double RMSE { get; set; }
            public double R2 { get; set; }
        }

        public AcademicRobustnessService()
            : this(new AcademicRobustnessOptions())
        {
        }

        public AcademicRobustnessService(AcademicRobustnessOptions options)
        {
            if (options == null)
                throw new ArgumentNullException("options");

            ValidateOptions(options);
            _options = CopyOptions(options);
        }

        public AcademicRobustnessResult Run(
            IProgress<AcademicRobustnessProgress> progress,
            CancellationToken cancellationToken)
        {
            List<MetricRun> metricRuns = new List<MetricRun>();
            List<AcademicRobustnessRunDetail> details = new List<AcademicRobustnessRunDetail>();
            List<SensitivityRun> sensitivityRuns = new List<SensitivityRun>();

            List<Tuple<int, int>> forestConfigurations = BuildForestConfigurations();
            int totalRuns = Scenarios.Length * _options.Seeds.Length +
                forestConfigurations.Count * _options.Seeds.Length;
            int completedRuns = 0;

            foreach (SyntheticAcademicScenario scenario in Scenarios)
            {
                foreach (int splitSeed in _options.Seeds)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    AcademicModelExperimentResult experiment = RunSingleExperiment(
                        scenario,
                        splitSeed,
                        AcademicModelConfiguration.FastForestNumberOfTrees,
                        AcademicModelConfiguration.FastForestNumberOfLeaves);

                    foreach (AcademicModelEvaluation evaluation in experiment.Evaluations)
                    {
                        MetricRun run = new MetricRun
                        {
                            Scenario = scenario,
                            Seed = splitSeed,
                            ModelName = evaluation.ModelName,
                            ModelShortName = GetModelShortName(evaluation.ModelName),
                            TrainingRecordCount = evaluation.TrainingRecordCount,
                            TestRecordCount = evaluation.TestRecordCount,
                            MAE = evaluation.MAE,
                            RMSE = evaluation.RMSE,
                            R2 = evaluation.R2
                        };
                        metricRuns.Add(run);

                        details.Add(new AcademicRobustnessRunDetail
                        {
                            Scenario = scenario,
                            ScenarioName = experiment.ScenarioName,
                            Seed = splitSeed,
                            ModelName = evaluation.ModelName,
                            TrainingRecordCount = evaluation.TrainingRecordCount,
                            TestRecordCount = evaluation.TestRecordCount,
                            MAE = evaluation.MAE,
                            RMSE = evaluation.RMSE,
                            R2 = evaluation.R2
                        });
                    }

                    completedRuns++;
                    ReportProgress(progress, completedRuns, totalRuns,
                        "Сравнение моделей: " + experiment.ScenarioName + ", SplitSeed=" + splitSeed);
                }
            }

            // Анализ параметров выполняется в нелинейном сценарии.
            // Для каждой конфигурации используются один DataSeed и те же SplitSeeds.
            foreach (Tuple<int, int> configuration in forestConfigurations)
            {
                foreach (int splitSeed in _options.Seeds)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    AcademicModelExperimentResult experiment = RunSingleExperiment(
                        SyntheticAcademicScenario.Nonlinear,
                        splitSeed,
                        configuration.Item1,
                        configuration.Item2);

                    AcademicModelEvaluation forestEvaluation = experiment.Evaluations
                        .First(x => x.ModelName == "FastForest");

                    sensitivityRuns.Add(new SensitivityRun
                    {
                        Trees = configuration.Item1,
                        Leaves = configuration.Item2,
                        MinimumExamplesPerLeaf = _options.FastForestMinimumExampleCountPerLeaf,
                        Seed = splitSeed,
                        MAE = forestEvaluation.MAE,
                        RMSE = forestEvaluation.RMSE,
                        R2 = forestEvaluation.R2
                    });

                    completedRuns++;
                    ReportProgress(progress, completedRuns, totalRuns,
                        "Проверка FastForest: деревья=" + configuration.Item1 +
                        ", листья=" + configuration.Item2 + ", SplitSeed=" + splitSeed);
                }
            }

            List<AcademicRobustnessSummary> summaries = metricRuns
                .GroupBy(x => new { x.Scenario, x.ModelName, x.ModelShortName })
                .Select(group => new AcademicRobustnessSummary
                {
                    Scenario = group.Key.Scenario,
                    ScenarioName = SyntheticAcademicDataGenerator.GetScenarioName(group.Key.Scenario),
                    ScenarioShortName = GetScenarioShortName(group.Key.Scenario),
                    ModelName = group.Key.ModelName,
                    ModelShortName = group.Key.ModelShortName,
                    Statistics = CalculateStatistics(group.Select(x => x.MAE),
                        group.Select(x => x.RMSE), group.Select(x => x.R2))
                })
                .OrderBy(x => (int)x.Scenario)
                .ThenBy(x => GetModelOrder(x.ModelName))
                .ToList();

            List<FastForestSensitivitySummary> sensitivity = sensitivityRuns
                .GroupBy(x => new { x.Trees, x.Leaves, x.MinimumExamplesPerLeaf })
                .Select(group => new FastForestSensitivitySummary
                {
                    NumberOfTrees = group.Key.Trees,
                    NumberOfLeaves = group.Key.Leaves,
                    MinimumExampleCountPerLeaf = group.Key.MinimumExamplesPerLeaf,
                    Statistics = CalculateStatistics(group.Select(x => x.MAE),
                        group.Select(x => x.RMSE), group.Select(x => x.R2))
                })
                .OrderBy(x => x.NumberOfTrees)
                .ThenBy(x => x.NumberOfLeaves)
                .ToList();

            return new AcademicRobustnessResult
            {
                GeneratedAt = DateTime.Now,
                RecordCount = _options.RecordCount,
                DataSeed = _options.DataSeed,
                TestFraction = _options.TestFraction,
                Seeds = _options.Seeds.ToList(),
                CompletedExperimentCount = completedRuns,
                Summaries = summaries,
                RunDetails = details.OrderBy(x => (int)x.Scenario)
                    .ThenBy(x => x.Seed)
                    .ThenBy(x => GetModelOrder(x.ModelName))
                    .ToList(),
                FastForestSensitivity = sensitivity,
                MethodologyNotice = BuildMethodologyNotice()
            };
        }

        private AcademicModelExperimentResult RunSingleExperiment(
            SyntheticAcademicScenario scenario,
            int splitSeed,
            int numberOfTrees,
            int numberOfLeaves)
        {
            AcademicModelExperimentOptions experimentOptions = new AcademicModelExperimentOptions
            {
                RecordCount = _options.RecordCount,
                Seed = splitSeed,
                TestFraction = _options.TestFraction,
                LinearL2Regularization = _options.LinearL2Regularization,
                LinearMaximumNumberOfIterations = _options.LinearMaximumNumberOfIterations,
                FastForestNumberOfTrees = numberOfTrees,
                FastForestNumberOfLeaves = numberOfLeaves,
                FastForestMinimumExampleCountPerLeaf = _options.FastForestMinimumExampleCountPerLeaf,
                Scenario = scenario
            };

            AcademicModelExperimentService experimentService =
                new AcademicModelExperimentService(experimentOptions);

            // DataSeed остаётся неизменным во всех повторах.
            // SplitSeed меняет разбиение и случайность обучения.
            return experimentService.Run(scenario, _options.DataSeed, splitSeed);
        }

        private List<Tuple<int, int>> BuildForestConfigurations()
        {
            List<Tuple<int, int>> configurations = new List<Tuple<int, int>>();

            // Варьируем число деревьев при фиксированном числе листьев.
            foreach (int trees in _options.FastForestTreeCounts)
                AddUniqueConfiguration(configurations, trees, 25);

            // Варьируем число листьев при фиксированном числе деревьев.
            foreach (int leaves in _options.FastForestLeafCounts)
                AddUniqueConfiguration(configurations,\n                    AcademicModelConfiguration.FastForestNumberOfTrees, leaves);

            return configurations;
        }

        private static void AddUniqueConfiguration(
            IList<Tuple<int, int>> configurations, int trees, int leaves)
        {
            if (!configurations.Any(x => x.Item1 == trees && x.Item2 == leaves))
                configurations.Add(Tuple.Create(trees, leaves));
        }

        private static AcademicMetricStatistics CalculateStatistics(
            IEnumerable<double> maeValues,
            IEnumerable<double> rmseValues,
            IEnumerable<double> r2Values)
        {
            List<double> mae = maeValues.ToList();
            List<double> rmse = rmseValues.ToList();
            List<double> r2 = r2Values.ToList();

            if (mae.Count == 0 || rmse.Count != mae.Count || r2.Count != mae.Count)
                throw new ArgumentException("Для расчёта статистики нужны непустые наборы метрик одинаковой длины.");

            return new AcademicMetricStatistics
            {
                RunCount = mae.Count,
                MeanMAE = Mean(mae),
                StandardDeviationMAE = SampleStandardDeviation(mae),
                MeanRMSE = Mean(rmse),
                StandardDeviationRMSE = SampleStandardDeviation(rmse),
                MeanR2 = Mean(r2),
                StandardDeviationR2 = SampleStandardDeviation(r2)
            };
        }

        private static double Mean(IList<double> values)
        {
            return values.Count == 0 ? 0.0 : values.Average();
        }

        /// <summary>
        /// Выборочное стандартное отклонение: знаменатель n - 1.
        /// При одном измерении оценить разброс невозможно.
        /// </summary>
        private static double SampleStandardDeviation(IList<double> values)
        {
            if (values == null || values.Count < 2)
                throw new ArgumentException("Для расчёта стандартного отклонения нужны минимум два значения.", "values");

            double mean = Mean(values);
            double sum = values.Sum(x => (x - mean) * (x - mean));
            return Math.Sqrt(sum / (values.Count - 1));
        }

        private static void ReportProgress(
            IProgress<AcademicRobustnessProgress> progress,
            int completed,
            int total,
            string message)
        {
            if (progress != null)
            {
                progress.Report(new AcademicRobustnessProgress
                {
                    CompletedRuns = completed,
                    TotalRuns = total,
                    Message = message
                });
            }
        }

        private static string GetScenarioShortName(SyntheticAcademicScenario scenario)
        {
            switch (scenario)
            {
                case SyntheticAcademicScenario.WeightedControl: return "Контроль";
                case SyntheticAcademicScenario.IndependentLinear: return "Линейный";
                case SyntheticAcademicScenario.Nonlinear: return "Нелинейный";
                default: return scenario.ToString();
            }
        }

        private static string GetModelShortName(string modelName)
        {
            if (modelName == "Взвешенная базовая модель") return "Экспертная";
            if (modelName == "Множественная линейная регрессия (SDCA)") return "SDCA";
            if (modelName == "FastForest") return "FastForest";
            return modelName;
        }

        private static int GetModelOrder(string modelName)
        {
            if (modelName == "Взвешенная базовая модель") return 0;
            if (modelName == "Множественная линейная регрессия (SDCA)") return 1;
            return 2;
        }

        private string BuildMethodologyNotice()
        {
            return "Проверка включает три сценария и " + _options.Seeds.Length + " SplitSeed: " +
                string.Join(", ", _options.Seeds) + ". DataSeed генератора фиксирован: " + _options.DataSeed +
                ". В каждом сценарии и во всех повторных запусках используется один и тот же синтетический набор " +
                "из " + _options.RecordCount + " наблюдений; меняются разбиение на обучение/тест и случайность обучения ML.NET. " +
                "Заданное разбиение обучение/тест — " +
                ((1.0 - _options.TestFraction) * 100.0).ToString("F0") + "/" +
                (_options.TestFraction * 100.0).ToString("F0") + ". В таблицах показаны средние метрики и " +
                "выборочное стандартное отклонение (n - 1). Тестовые части разных повторов могут пересекаться, " +
                "поэтому SD описывает разброс результатов между повторными разбиениями, а не доверительный интервал. " +
                "Чувствительность FastForest проверяется на нелинейном сценарии: число деревьев меняется при 25 листьях, " +
                "число листьев — при 200 деревьях. Это анализ влияния параметров, а не независимый подбор оптимальной модели. " +
                "R² сравнивайте между моделями только внутри одного сценария. Данные синтетические и не заменяют " +
                "проверку на реальных данных студентов.";
        }

        private static AcademicRobustnessOptions CopyOptions(AcademicRobustnessOptions source)
        {
            return new AcademicRobustnessOptions
            {
                RecordCount = source.RecordCount,
                DataSeed = source.DataSeed,
                TestFraction = source.TestFraction,
                Seeds = source.Seeds == null ? null : source.Seeds.ToArray(),
                FastForestTreeCounts = source.FastForestTreeCounts == null ? null : source.FastForestTreeCounts.ToArray(),
                FastForestLeafCounts = source.FastForestLeafCounts == null ? null : source.FastForestLeafCounts.ToArray(),
                FastForestMinimumExampleCountPerLeaf = source.FastForestMinimumExampleCountPerLeaf,
                LinearL2Regularization = source.LinearL2Regularization,
                LinearMaximumNumberOfIterations = source.LinearMaximumNumberOfIterations
            };
        }

        private static void ValidateOptions(AcademicRobustnessOptions options)
        {
            if (options.RecordCount < 100)
                throw new ArgumentOutOfRangeException("options.RecordCount", "Для эксперимента требуется не менее 100 наблюдений.");
            if (options.DataSeed < 0)
                throw new ArgumentOutOfRangeException("options.DataSeed", "DataSeed должен быть неотрицательным.");
            if (options.TestFraction <= 0.0 || options.TestFraction >= 0.5 ||
                double.IsNaN(options.TestFraction) || double.IsInfinity(options.TestFraction))
                throw new ArgumentOutOfRangeException("options.TestFraction", "Доля тестовой выборки должна быть больше 0 и меньше 0,5.");
            if (options.Seeds == null || options.Seeds.Length < 2 || options.Seeds.Any(x => x < 0) ||
                options.Seeds.Distinct().Count() != options.Seeds.Length)
                throw new ArgumentException("Укажите не менее двух различных неотрицательных SplitSeed.", "options.Seeds");
            if (options.FastForestTreeCounts == null || options.FastForestTreeCounts.Length == 0 ||
                options.FastForestTreeCounts.Any(x => x <= 0))
                throw new ArgumentException("Количество деревьев должно быть положительным.", "options.FastForestTreeCounts");
            if (options.FastForestLeafCounts == null || options.FastForestLeafCounts.Length == 0 ||
                options.FastForestLeafCounts.Any(x => x < 2))
                throw new ArgumentException("Число листьев должно быть не менее двух.", "options.FastForestLeafCounts");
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
