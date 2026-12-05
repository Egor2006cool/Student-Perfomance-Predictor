using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using Microsoft.ML.Trainers.FastTree;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    public sealed class AcademicCrossValidationOptions
    {
        public int RecordCount { get; set; }
        public int DataSeed { get; set; }
        public int FoldSeed { get; set; }
        public int NumberOfFolds { get; set; }
        public SyntheticAcademicScenario Scenario { get; set; }

        public AcademicCrossValidationOptions()
        {
            RecordCount = AcademicModelConfiguration.DefaultRecordCount;
            DataSeed = AcademicModelConfiguration.DefaultDataSeed;
            FoldSeed = AcademicModelConfiguration.DefaultSplitSeed;
            NumberOfFolds = 5;
            Scenario = AcademicModelConfiguration.ProductionScenario;
        }
    }

    public sealed class AcademicCrossValidationProgress
    {
        public int CompletedFolds { get; set; }
        public int TotalFolds { get; set; }
        public string Message { get; set; }
    }

    public sealed class AcademicCrossValidationFoldMetric
    {
        public int FoldNumber { get; set; }
        public string ModelName { get; set; }
        public int TrainingRecordCount { get; set; }
        public int TestRecordCount { get; set; }
        public double MAE { get; set; }
        public double RMSE { get; set; }
        public double R2 { get; set; }
    }

    public sealed class AcademicCrossValidationFoldResult
    {
        public int FoldNumber { get; set; }
        public int TrainingRecordCount { get; set; }
        public int TestRecordCount { get; set; }
        public IList<AcademicCrossValidationFoldMetric> Metrics { get; set; }
    }

    public sealed class AcademicCrossValidationModelSummary
    {
        public string ModelName { get; set; }
        public int FoldCount { get; set; }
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

    public sealed class AcademicCrossValidationResult
    {
        public SyntheticAcademicScenario Scenario { get; set; }
        public string ScenarioName { get; set; }
        public int TotalRecordCount { get; set; }
        public int DataSeed { get; set; }
        public int FoldSeed { get; set; }
        public int NumberOfFolds { get; set; }
        public IList<AcademicCrossValidationFoldResult> Folds { get; set; }
        public IList<AcademicCrossValidationModelSummary> Summaries { get; set; }
        public string MethodologyNotice { get; set; }
    }

    /// <summary>
    /// Выполняет k-fold cross-validation на одном фиксированном синтетическом наборе.
    /// В каждом цикле преобразования и модели обучаются только на k-1 блоках.
    /// Все три метода проверяются на одном и том же отложенном блоке.
    /// </summary>
    public sealed class AcademicCrossValidationService
    {
        private const string LabelColumnName = "Label";
        private const string FeatureColumnName = "Features";

        private static readonly string[] FeatureColumnNames =
            AcademicModelConfiguration.GetFeatureColumnNames();

        private readonly AcademicCrossValidationOptions _options;

        public AcademicCrossValidationService()
            : this(new AcademicCrossValidationOptions())
        {
        }

        public AcademicCrossValidationService(AcademicCrossValidationOptions options)
        {
            if (options == null)
                throw new ArgumentNullException("options");

            ValidateOptions(options);
            _options = CopyOptions(options);
        }

        public AcademicCrossValidationResult Run(
            IProgress<AcademicCrossValidationProgress> progress,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SyntheticAcademicDataOptions generatorOptions = new SyntheticAcademicDataOptions
            {
                RecordCount = _options.RecordCount,
                Seed = _options.DataSeed,
                MissingPreviousGradeProbability = AcademicModelConfiguration.MissingPreviousGradeProbability,
                NoiseStandardDeviation = AcademicModelConfiguration.NoiseStandardDeviation,
                Scenario = _options.Scenario
            };

            List<AcademicObservation> observations =
                new SyntheticAcademicDataGenerator(generatorOptions).Generate();

            if (observations.Count < _options.NumberOfFolds * 2)
                throw new InvalidOperationException("Недостаточно наблюдений для выбранного числа блоков.");

            List<List<AcademicObservation>> folds =
                CreateFolds(observations, _options.NumberOfFolds, _options.FoldSeed);

            List<AcademicCrossValidationFoldResult> foldResults =
                new List<AcademicCrossValidationFoldResult>();

            for (int foldIndex = 0; foldIndex < folds.Count; foldIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                List<AcademicObservation> testRows = folds[foldIndex];
                List<AcademicObservation> trainRows = new List<AcademicObservation>(
                    observations.Count - testRows.Count);

                for (int otherFold = 0; otherFold < folds.Count; otherFold++)
                {
                    if (otherFold != foldIndex)
                        trainRows.AddRange(folds[otherFold]);
                }

                if (trainRows.Count == 0 || testRows.Count == 0)
                    throw new InvalidOperationException("Один из блоков кросс-валидации оказался пустым.");

                int foldNumber = foldIndex + 1;
                int modelSeed = _options.FoldSeed + foldIndex;
                MLContext mlContext = new MLContext(seed: modelSeed);

                IDataView trainData = mlContext.Data.LoadFromEnumerable(trainRows);

                // Преобразования признаков обучаются отдельно внутри текущего цикла
                // и только на train-блоках. Статистики нормализации не используют test-блок.
                ITransformer linearFeatureTransformer = mlContext.Transforms
                    .Concatenate(FeatureColumnName, FeatureColumnNames)
                    .Append(mlContext.Transforms.NormalizeMeanVariance(FeatureColumnName))
                    .Fit(trainData);

                IDataView linearTrainFeatures = linearFeatureTransformer.Transform(trainData);

                SdcaRegressionTrainer.Options sdcaOptions = new SdcaRegressionTrainer.Options
                {
                    LabelColumnName = LabelColumnName,
                    FeatureColumnName = FeatureColumnName,
                    L2Regularization = AcademicModelConfiguration.SdcaL2Regularization,
                    MaximumNumberOfIterations = AcademicModelConfiguration.SdcaMaximumNumberOfIterations,
                    Shuffle = AcademicModelConfiguration.SdcaShuffle,
                    NumberOfThreads = AcademicModelConfiguration.SdcaNumberOfThreads
                };

                RegressionPredictionTransformer<LinearRegressionModelParameters> linearPredictor =
                    mlContext.Regression.Trainers.Sdca(sdcaOptions).Fit(linearTrainFeatures);

                ITransformer linearModel = linearFeatureTransformer.Append(linearPredictor);
                PredictionEngine<AcademicObservation, AcademicPrediction> linearEngine =
                    mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(linearModel);

                // FastForest не требует нормализации. Feature pipeline также
                // подгоняется исключительно на train-блоках текущего цикла.
                ITransformer forestFeatureTransformer = mlContext.Transforms
                    .Concatenate(FeatureColumnName, FeatureColumnNames)
                    .Fit(trainData);

                IDataView forestTrainFeatures = forestFeatureTransformer.Transform(trainData);

                RegressionPredictionTransformer<FastForestRegressionModelParameters> forestPredictor =
                    mlContext.Regression.Trainers.FastForest(
                        labelColumnName: LabelColumnName,
                        featureColumnName: FeatureColumnName,
                        numberOfTrees: AcademicModelConfiguration.FastForestNumberOfTrees,
                        numberOfLeaves: AcademicModelConfiguration.FastForestNumberOfLeaves,
                        minimumExampleCountPerLeaf: AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf)
                    .Fit(forestTrainFeatures);

                ITransformer forestModel = forestFeatureTransformer.Append(forestPredictor);
                PredictionEngine<AcademicObservation, AcademicPrediction> forestEngine =
                    mlContext.Model.CreatePredictionEngine<AcademicObservation, AcademicPrediction>(forestModel);

                List<double> actual = new List<double>(testRows.Count);
                List<double> baselinePredictions = new List<double>(testRows.Count);
                List<double> linearPredictions = new List<double>(testRows.Count);
                List<double> forestPredictions = new List<double>(testRows.Count);

                foreach (AcademicObservation row in testRows)
                {
                    actual.Add(row.FinalGrade);
                    baselinePredictions.Add(AcademicModelExperimentService.PredictWeightedBaseline(row));
                    linearPredictions.Add(ClampGrade(linearEngine.Predict(row).PredictedFinalGrade));
                    forestPredictions.Add(ClampGrade(forestEngine.Predict(row).PredictedFinalGrade));
                }

                List<AcademicCrossValidationFoldMetric> metrics =
                    new List<AcademicCrossValidationFoldMetric>
                    {
                        CalculateMetrics(
                            foldNumber,
                            "Взвешенная базовая модель",
                            trainRows.Count,
                            testRows.Count,
                            actual,
                            baselinePredictions),
                        CalculateMetrics(
                            foldNumber,
                            "Множественная линейная регрессия (SDCA)",
                            trainRows.Count,
                            testRows.Count,
                            actual,
                            linearPredictions),
                        CalculateMetrics(
                            foldNumber,
                            "FastForest",
                            trainRows.Count,
                            testRows.Count,
                            actual,
                            forestPredictions)
                    };

                foldResults.Add(new AcademicCrossValidationFoldResult
                {
                    FoldNumber = foldNumber,
                    TrainingRecordCount = trainRows.Count,
                    TestRecordCount = testRows.Count,
                    Metrics = metrics
                });

                if (progress != null)
                {
                    progress.Report(new AcademicCrossValidationProgress
                    {
                        CompletedFolds = foldNumber,
                        TotalFolds = _options.NumberOfFolds,
                        Message = "Завершён блок " + foldNumber + " из " +
                            _options.NumberOfFolds + ". Проверочная выборка: " +
                            testRows.Count + " наблюдений."
                    });
                }
            }

            return new AcademicCrossValidationResult
            {
                Scenario = _options.Scenario,
                ScenarioName = SyntheticAcademicDataGenerator.GetScenarioName(_options.Scenario),
                TotalRecordCount = observations.Count,
                DataSeed = _options.DataSeed,
                FoldSeed = _options.FoldSeed,
                NumberOfFolds = _options.NumberOfFolds,
                Folds = foldResults,
                Summaries = BuildSummaries(foldResults),
                MethodologyNotice =
                    "Использован один синтетический набор из " + observations.Count +
                    " наблюдений (DataSeed = " + _options.DataSeed + "). " +
                    "Порядок распределения по блокам фиксируется FoldSeed = " + _options.FoldSeed + ". " +
                    "В каждом из " + _options.NumberOfFolds + " циклов " +
                    (_options.NumberOfFolds - 1) + " блока используются для обучения, " +
                    "а один — для проверки. Каждая запись ровно один раз попадает в проверочную часть. " +
                    "Преобразования признаков и модели обучаются заново внутри каждого цикла; " +
                    "статистики нормализации SDCA рассчитываются только по обучающей части. " +
                    "В таблице показаны среднее и выборочное стандартное отклонение метрики по блокам. " +
                    "Это внутренняя проверка на синтетических данных, а не внешняя проверка на реальных студентах."
            };
        }

        private static List<List<AcademicObservation>> CreateFolds(
            IList<AcademicObservation> observations,
            int numberOfFolds,
            int seed)
        {
            List<AcademicObservation> shuffled = observations.ToList();
            Random random = new Random(seed);

            // Перемешивание Фишера — Йетса: каждая запись распределяется ровно один раз.
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                AcademicObservation temporary = shuffled[i];
                shuffled[i] = shuffled[j];
                shuffled[j] = temporary;
            }

            List<List<AcademicObservation>> folds = new List<List<AcademicObservation>>();
            for (int i = 0; i < numberOfFolds; i++)
                folds.Add(new List<AcademicObservation>());

            for (int i = 0; i < shuffled.Count; i++)
                folds[i % numberOfFolds].Add(shuffled[i]);

            return folds;
        }

        private static AcademicCrossValidationFoldMetric CalculateMetrics(
            int foldNumber,
            string modelName,
            int trainingCount,
            int testCount,
            IList<double> actual,
            IList<double> predicted)
        {
            if (actual == null || predicted == null || actual.Count == 0 ||
                actual.Count != predicted.Count)
            {
                throw new ArgumentException("Невозможно рассчитать метрики для пустых или несогласованных данных.");
            }

            double meanActual = actual.Average();
            double absoluteErrorSum = 0.0;
            double squaredErrorSum = 0.0;
            double totalSumSquares = 0.0;

            for (int i = 0; i < actual.Count; i++)
            {
                double error = actual[i] - predicted[i];
                double centered = actual[i] - meanActual;
                absoluteErrorSum += Math.Abs(error);
                squaredErrorSum += error * error;
                totalSumSquares += centered * centered;
            }

            return new AcademicCrossValidationFoldMetric
            {
                FoldNumber = foldNumber,
                ModelName = modelName,
                TrainingRecordCount = trainingCount,
                TestRecordCount = testCount,
                MAE = absoluteErrorSum / actual.Count,
                RMSE = Math.Sqrt(squaredErrorSum / actual.Count),
                R2 = totalSumSquares > 1e-12
                    ? 1.0 - squaredErrorSum / totalSumSquares
                    : 0.0
            };
        }

        private static IList<AcademicCrossValidationModelSummary> BuildSummaries(
            IList<AcademicCrossValidationFoldResult> folds)
        {
            string[] modelNames =
            {
                "Взвешенная базовая модель",
                "Множественная линейная регрессия (SDCA)",
                "FastForest"
            };

            List<AcademicCrossValidationModelSummary> summaries =
                new List<AcademicCrossValidationModelSummary>();

            foreach (string modelName in modelNames)
            {
                List<AcademicCrossValidationFoldMetric> metrics = folds
                    .SelectMany(fold => fold.Metrics)
                    .Where(metric => metric.ModelName == modelName)
                    .ToList();

                List<double> mae = metrics.Select(metric => metric.MAE).ToList();
                List<double> rmse = metrics.Select(metric => metric.RMSE).ToList();
                List<double> r2 = metrics.Select(metric => metric.R2).ToList();

                summaries.Add(new AcademicCrossValidationModelSummary
                {
                    ModelName = modelName,
                    FoldCount = metrics.Count,
                    MeanMAE = mae.Average(),
                    StandardDeviationMAE = SampleStandardDeviation(mae),
                    MinimumMAE = mae.Min(),
                    MaximumMAE = mae.Max(),
                    MeanRMSE = rmse.Average(),
                    StandardDeviationRMSE = SampleStandardDeviation(rmse),
                    MinimumRMSE = rmse.Min(),
                    MaximumRMSE = rmse.Max(),
                    MeanR2 = r2.Average(),
                    StandardDeviationR2 = SampleStandardDeviation(r2),
                    MinimumR2 = r2.Min(),
                    MaximumR2 = r2.Max()
                });
            }

            return summaries;
        }

        private static double SampleStandardDeviation(IList<double> values)
        {
            if (values == null || values.Count < 2)
                return 0.0;

            double mean = values.Average();
            double sum = 0.0;
            for (int i = 0; i < values.Count; i++)
            {
                double difference = values[i] - mean;
                sum += difference * difference;
            }

            return Math.Sqrt(sum / (values.Count - 1));
        }

        private static float ClampGrade(float grade)
        {
            if (float.IsNaN(grade) || float.IsInfinity(grade))
                return 0.0f;

            return Math.Max(0.0f, Math.Min(10.0f, grade));
        }

        private static AcademicCrossValidationOptions CopyOptions(AcademicCrossValidationOptions source)
        {
            return new AcademicCrossValidationOptions
            {
                RecordCount = source.RecordCount,
                DataSeed = source.DataSeed,
                FoldSeed = source.FoldSeed,
                NumberOfFolds = source.NumberOfFolds,
                Scenario = source.Scenario
            };
        }

        private static void ValidateOptions(AcademicCrossValidationOptions options)
        {
            if (options.RecordCount < 100)
                throw new ArgumentOutOfRangeException("options.RecordCount");

            if (options.DataSeed < 0)
                throw new ArgumentOutOfRangeException("options.DataSeed");

            if (options.NumberOfFolds < 2 || options.NumberOfFolds > 10)
                throw new ArgumentOutOfRangeException("options.NumberOfFolds");

            if (options.FoldSeed < 0 ||
                options.FoldSeed > int.MaxValue - options.NumberOfFolds)
                throw new ArgumentOutOfRangeException("options.FoldSeed");

            if (!Enum.IsDefined(typeof(SyntheticAcademicScenario), options.Scenario))
                throw new ArgumentOutOfRangeException("options.Scenario");
        }
    }
}