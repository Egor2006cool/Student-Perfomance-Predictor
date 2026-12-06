using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    public class MLService
    {
        private const int TrainingRecordCount = AcademicModelConfiguration.DefaultRecordCount;
        private const int DataSeed = AcademicModelConfiguration.DefaultDataSeed;
        private const int SplitSeed = AcademicModelConfiguration.DefaultSplitSeed;

        private readonly MLContext _mlContext;
        private readonly MLModelCacheService _modelCacheService;
        private readonly object _predictionSync = new object();

        private ITransformer _sdcaModel;
        private ITransformer _fastForestModel;

        private PredictionEngine<AcademicObservation, AcademicPrediction> _sdcaPredictionEngine;
        private PredictionEngine<AcademicObservation, AcademicPrediction> _fastForestPredictionEngine;

        private ModelMetrics _expertFormulaMetrics;
        private ModelMetrics _sdcaMetrics;
        private ModelMetrics _fastForestMetrics;

        /// <summary>
        /// Метрики последнего выбранного алгоритма.
        /// Они относятся к тестовой выборке, а не являются оценкой точности
        /// прогноза для конкретного студента.
        /// </summary>
        public float R2 { get; private set; }
        public float MAE { get; private set; }
        public float RMSE { get; private set; }

        public PredictionAlgorithm LastUsedAlgorithm { get; private set; }

        public bool ModelsLoadedFromCache { get; private set; }
        public bool ModelCacheSaved { get; private set; }
        public string ModelCacheDirectoryPath { get { return _modelCacheService.CacheDirectoryPath; } }
        public string InitializationStatus { get; private set; }
        public string InitializationDetails { get; private set; }

        public MLService() : this(false)
        {
        }

        // forceRetrain=true вызывается только по явной команде пользователя.
        public MLService(bool forceRetrain)
        {
            _mlContext = new MLContext(seed: SplitSeed);
            _modelCacheService = new MLModelCacheService();
            TrainModels(forceRetrain);
        }

        /// <summary>
        /// Вычисляет прогноз с использованием алгоритма, выбранного пользователем.
        /// </summary>
        public float PredictGPA(StudentInput input)
        {
            lock (_predictionSync)
            {
            if (input == null)
                throw new ArgumentNullException(nameof(input));
    
                ValidateInput(input);
    
                float prediction;
    
                switch (input.SelectedAlgorithm)
                {
                    case PredictionAlgorithm.ExpertFormula:
                        prediction = CalculateExpertFormula(input);
                        ApplyMetrics(_expertFormulaMetrics);
                        break;
    
                    case PredictionAlgorithm.SDCA:
                        prediction = _sdcaPredictionEngine.Predict(CreateModelInput(input)).PredictedFinalGrade;
                        ApplyMetrics(_sdcaMetrics);
                        break;
    
                    case PredictionAlgorithm.FastForest:
                        prediction = _fastForestPredictionEngine.Predict(CreateModelInput(input)).PredictedFinalGrade;
                        ApplyMetrics(_fastForestMetrics);
                        break;
    
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(input.SelectedAlgorithm),
                            "Выбран неизвестный алгоритм прогнозирования.");
                }
    
                LastUsedAlgorithm = input.SelectedAlgorithm;
                return Clamp(prediction, 0f, 10f);
            }
        }
        /// <summary>
        /// Возвращает прогноз и метрики одним объектом.
        /// Существующий вызов PredictGPA(StudentInput) также сохранён
        /// для совместимости с текущей MainForm.cs.
        /// </summary>
        public PredictionResult Predict(StudentInput input)
        {
            lock (_predictionSync)
            {
                float prediction = PredictGPA(input);

                return new PredictionResult
                {
                    PredictedGPA = prediction,
                    ModelR2 = R2,
                    ModelMAE = MAE,
                    ModelRMSE = RMSE,
                    Algorithm = LastUsedAlgorithm
                };
            }
        }

        /// <summary>
        /// Рассчитывает прогнозы всех трёх алгоритмов для одного и того же
        /// набора входных данных. Метод не меняет выбранный в обычном режиме
        /// алгоритм и текущие свойства R2, MAE, RMSE.
        /// </summary>
        public PairedPredictionSet PredictAllAlgorithms(StudentInput input)
        {
            lock (_predictionSync)
            {
            if (input == null)
                throw new ArgumentNullException(nameof(input));
    
                ValidateInput(input);
    
                AcademicObservation modelInput = CreateModelInput(input);
    
                float expertPrediction = Clamp(
                    CalculateExpertFormula(input), 0f, 10f);
    
                float sdcaPrediction = Clamp(
                    _sdcaPredictionEngine.Predict(modelInput).PredictedFinalGrade,
                    0f, 10f);
    
                float fastForestPrediction = Clamp(
                    _fastForestPredictionEngine.Predict(modelInput).PredictedFinalGrade,
                    0f, 10f);
    
                return new PairedPredictionSet
                {
                    ExpertFormula = CreatePredictionResult(
                        expertPrediction,
                        _expertFormulaMetrics,
                        PredictionAlgorithm.ExpertFormula),
    
                    Sdca = CreatePredictionResult(
                        sdcaPrediction,
                        _sdcaMetrics,
                        PredictionAlgorithm.SDCA),
    
                    FastForest = CreatePredictionResult(
                        fastForestPrediction,
                        _fastForestMetrics,
                        PredictionAlgorithm.FastForest)
                };
            }
        }
        private static PredictionResult CreatePredictionResult(
            float prediction,
            ModelMetrics metrics,
            PredictionAlgorithm algorithm)
        {
            if (metrics == null)
                metrics = new ModelMetrics();

            return new PredictionResult
            {
                PredictedGPA = prediction,
                ModelR2 = metrics.R2,
                ModelMAE = metrics.MAE,
                ModelRMSE = metrics.RMSE,
                Algorithm = algorithm
            };
        }

        private void TrainModels(bool forceRetrain)
        {
            // Рабочие модели обучаются только на воспроизводимой синтетической выборке.
            // Данные студентов из SQLite в обучение не передаются.
            SyntheticAcademicDataOptions generatorOptions = new SyntheticAcademicDataOptions
            {
                RecordCount = TrainingRecordCount,
                Seed = DataSeed,
                MissingPreviousGradeProbability = AcademicModelConfiguration.MissingPreviousGradeProbability,
                NoiseStandardDeviation = AcademicModelConfiguration.NoiseStandardDeviation,
                Scenario = AcademicModelConfiguration.ProductionScenario
            };

            List<AcademicObservation> observations =
                new SyntheticAcademicDataGenerator(generatorOptions).Generate();

            IDataView dataView = _mlContext.Data.LoadFromEnumerable(observations);
            var split = _mlContext.Data.TrainTestSplit(
                dataView,
                testFraction: AcademicModelConfiguration.DefaultTestFraction,
                seed: SplitSeed);

            _expertFormulaMetrics = EvaluateExpertFormula(split.TestSet);

            bool loaded = false;
            string loadIssue = null;
            string saveIssue = null;

            if (!forceRetrain)
            {
                if (_modelCacheService.TryLoad(
                    _mlContext, out _sdcaModel, out _fastForestModel))
                {
                    try
                    {
                        InitializePredictionEngines();
                        ValidateLoadedModels(observations[0]);
                        loaded = true;
                        ModelsLoadedFromCache = true;
                    }
                    catch (Exception ex)
                    {
                        loadIssue = "Сохранённые модели не прошли контрольную проверку (" +
                            ex.GetType().Name + ").";
                        ClearModelReferences();
                    }
                }
                else
                {
                    loadIssue = _modelCacheService.LastLoadIssue;
                }
            }

            if (!loaded)
            {
                TrainModelsFromTrainingSet(split.TrainSet);
                InitializePredictionEngines();

                try
                {
                    _modelCacheService.Save(
                        _mlContext, _sdcaModel, _fastForestModel, dataView.Schema);
                    ModelCacheSaved = true;
                }
                catch (Exception ex)
                {
                    saveIssue = ex.GetType().Name + ": " + ex.Message;
                    ModelCacheSaved = false;
                }
            }

            // При загрузке из кэша метрики пересчитываются на той же фиксированной
            // синтетической тестовой выборке, поэтому они сопоставимы с прежними.
            _sdcaMetrics = EvaluateRegressionModel(_sdcaPredictionEngine, split.TestSet);
            _fastForestMetrics = EvaluateRegressionModel(_fastForestPredictionEngine, split.TestSet);

            ApplyMetrics(_sdcaMetrics);
            LastUsedAlgorithm = PredictionAlgorithm.SDCA;

            if (loaded)
            {
                InitializationStatus = "✅ Модели загружены из кэша";
                InitializationDetails =
                    "Обе ML.NET-модели загружены из локального кэша. Контрольные метрики " +
                    "заново рассчитаны на стандартной тестовой части синтетической выборки.";
            }
            else if (ModelCacheSaved)
            {
                InitializationStatus = forceRetrain
                    ? "✅ Модели переобучены и сохранены"
                    : "✅ Модели обучены и сохранены";
                InitializationDetails =
                    "SDCA и FastForest обучены на стандартной синтетической выборке и сохранены " +
                    "в локальный кэш. Записи студентов из базы данных не использовались.";
            }
            else
            {
                InitializationStatus = "⚠️ Модели обучены, кэш не сохранён";
                InitializationDetails =
                    "Прогнозирование доступно в текущем сеансе, но при следующем запуске " +
                    "модели придётся обучить заново. Причина: " +
                    (saveIssue ?? "не удалось записать файлы кэша.");
            }

            if (!string.IsNullOrWhiteSpace(loadIssue) && !forceRetrain)
                InitializationDetails += Environment.NewLine +
                    "Причина повторного обучения: " + loadIssue;
        }

        private void TrainModelsFromTrainingSet(IDataView trainingSet)
        {
            // Нормализация SDCA обучается только на тренировочной части.
            var sdcaFeaturePipeline = _mlContext.Transforms
                .Concatenate("Features", AcademicModelConfiguration.GetFeatureColumnNames())
                .Append(_mlContext.Transforms.NormalizeMeanVariance("Features"));

            ITransformer sdcaFeatureTransformer = sdcaFeaturePipeline.Fit(trainingSet);
            IDataView sdcaTrainFeatures = sdcaFeatureTransformer.Transform(trainingSet);

            SdcaRegressionTrainer.Options sdcaOptions = new SdcaRegressionTrainer.Options
            {
                LabelColumnName = "Label",
                FeatureColumnName = "Features",
                L2Regularization = AcademicModelConfiguration.SdcaL2Regularization,
                MaximumNumberOfIterations = AcademicModelConfiguration.SdcaMaximumNumberOfIterations,
                Shuffle = AcademicModelConfiguration.SdcaShuffle,
                NumberOfThreads = AcademicModelConfiguration.SdcaNumberOfThreads
            };

            var sdcaTrainer = _mlContext.Regression.Trainers.Sdca(sdcaOptions);
            RegressionPredictionTransformer<LinearRegressionModelParameters> sdcaPredictor =
                sdcaTrainer.Fit(sdcaTrainFeatures);
            _sdcaModel = sdcaFeatureTransformer.Append(sdcaPredictor);

            // FastForest использует исходные признаки без нормализации.
            var fastForestFeaturePipeline = _mlContext.Transforms.Concatenate(
                "Features", AcademicModelConfiguration.GetFeatureColumnNames());
            ITransformer fastForestFeatureTransformer =
                fastForestFeaturePipeline.Fit(trainingSet);
            IDataView forestTrainFeatures =
                fastForestFeatureTransformer.Transform(trainingSet);

            var fastForestTrainer = _mlContext.Regression.Trainers.FastForest(
                labelColumnName: "Label",
                featureColumnName: "Features",
                numberOfTrees: AcademicModelConfiguration.FastForestNumberOfTrees,
                numberOfLeaves: AcademicModelConfiguration.FastForestNumberOfLeaves,
                minimumExampleCountPerLeaf: AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf);

            RegressionPredictionTransformer<FastForestRegressionModelParameters> forestPredictor =
                fastForestTrainer.Fit(forestTrainFeatures);
            _fastForestModel = fastForestFeatureTransformer.Append(forestPredictor);
        }

        private void InitializePredictionEngines()
        {
            if (_sdcaModel == null || _fastForestModel == null)
                throw new InvalidDataException("Не найдены обе рабочие ML.NET-модели.");

            _sdcaPredictionEngine = _mlContext.Model.CreatePredictionEngine<
                AcademicObservation, AcademicPrediction>(_sdcaModel);
            _fastForestPredictionEngine = _mlContext.Model.CreatePredictionEngine<
                AcademicObservation, AcademicPrediction>(_fastForestModel);
        }

        private void ValidateLoadedModels(AcademicObservation probe)
        {
            if (probe == null)
                throw new InvalidDataException("Нет контрольной записи для проверки моделей.");

            float sdca = _sdcaPredictionEngine.Predict(probe).PredictedFinalGrade;
            float forest = _fastForestPredictionEngine.Predict(probe).PredictedFinalGrade;

            if (float.IsNaN(sdca) || float.IsInfinity(sdca) ||
                float.IsNaN(forest) || float.IsInfinity(forest))
            {
                throw new InvalidDataException("Контрольный прогноз модели не является конечным числом.");
            }
        }

        private void ClearModelReferences()
        {
            _sdcaModel = null;
            _fastForestModel = null;
            _sdcaPredictionEngine = null;
            _fastForestPredictionEngine = null;
        }

        private ModelMetrics EvaluateRegressionModel(
            PredictionEngine<AcademicObservation, AcademicPrediction> predictionEngine,
            IDataView testSet)
        {
            IEnumerable<AcademicObservation> testRows = _mlContext.Data.CreateEnumerable<AcademicObservation>(
                testSet,
                reuseRowObject: false);

            var actualValues = new List<float>();
            var predictedValues = new List<float>();

            foreach (AcademicObservation row in testRows)
            {
                actualValues.Add(row.FinalGrade);
                float prediction = predictionEngine.Predict(row).PredictedFinalGrade;
                predictedValues.Add(Clamp(prediction, 0f, 10f));
            }

            return CalculateMetrics(actualValues, predictedValues);
        }

        private ModelMetrics EvaluateExpertFormula(IDataView testSet)
        {
            IEnumerable<AcademicObservation> testRows = _mlContext.Data.CreateEnumerable<AcademicObservation>(
                testSet,
                reuseRowObject: false);

            var actualValues = new List<float>();
            var predictedValues = new List<float>();

            foreach (AcademicObservation row in testRows)
            {
                actualValues.Add(row.FinalGrade);
                predictedValues.Add(CalculateExpertFormula(row));
            }

            return CalculateMetrics(actualValues, predictedValues);
        }

        private static ModelMetrics CalculateMetrics(
            IList<float> actualValues,
            IList<float> predictedValues)
        {
            if (actualValues == null || predictedValues == null ||
                actualValues.Count == 0 || actualValues.Count != predictedValues.Count)
            {
                return new ModelMetrics();
            }

            double mean = 0.0;
            for (int i = 0; i < actualValues.Count; i++)
                mean += actualValues[i];
            mean /= actualValues.Count;

            double absoluteErrorSum = 0.0;
            double squaredErrorSum = 0.0;
            double totalSquaredSum = 0.0;

            for (int i = 0; i < actualValues.Count; i++)
            {
                double error = actualValues[i] - predictedValues[i];
                absoluteErrorSum += Math.Abs(error);
                squaredErrorSum += error * error;

                double deviation = actualValues[i] - mean;
                totalSquaredSum += deviation * deviation;
            }

            double r2 = totalSquaredSum > 0.0
                ? 1.0 - squaredErrorSum / totalSquaredSum
                : 0.0;

            return new ModelMetrics
            {
                R2 = ToFiniteFloat(r2),
                MAE = ToFiniteFloat(absoluteErrorSum / actualValues.Count),
                RMSE = ToFiniteFloat(Math.Sqrt(squaredErrorSum / actualValues.Count))
            };
        }

        /// <summary>
        /// Экспертная формула. Используются только академические признаки.
        /// Если предыдущая оценка отсутствует, её вес исключается,
        /// а остальные веса автоматически перенормируются.
        /// </summary>
        private static float CalculateExpertFormula(StudentInput input)
        {
            float attendanceRate = GetAttendanceRate(input);

            float weightedSum =
                0.45f * (input.CurrentAverageGrade / 10f) +
                0.15f * (attendanceRate / 100f) +
                0.15f * (input.AssignmentCompletion / 100f) +
                0.10f * (input.OnTimeCompletion / 100f);

            float totalWeight = 0.85f;

            if (input.HasPreviousFinalGrade)
            {
                weightedSum += 0.15f * (input.PreviousGrade / 10f);
                totalWeight += 0.15f;
            }

            return totalWeight > 0f
                ? Clamp((weightedSum / totalWeight) * 10f, 0f, 10f)
                : 0f;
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

        private static AcademicObservation CreateModelInput(StudentInput input)
        {
            bool hasPreviousGrade = input.HasPreviousFinalGrade;

            return new AcademicObservation
            {
                AttendanceRate = GetAttendanceRate(input),
                CurrentAverageGrade = input.CurrentAverageGrade,
                AssignmentCompletionRate = input.AssignmentCompletion,
                OnTimeCompletionRate = input.OnTimeCompletion,
                PreviousFinalGrade = hasPreviousGrade ? input.PreviousGrade : 0f,
                HasPreviousFinalGrade = hasPreviousGrade ? 1f : 0f,
                FinalGrade = 0f
            };
        }

        private static float GetAttendanceRate(StudentInput input)
        {
            // При TotalClasses == 0 возвращаем 0 временно, чтобы старый интерфейс
            // не завершался исключением до его обновления. В новой форме общее
            // количество занятий будет обязательным и проверяемым полем.
            if (input.TotalClasses <= 0)
                return 0f;

            return Clamp(input.AttendanceRate, 0f, 100f);
        }

        private static void ValidateInput(StudentInput input)
        {
            if (input.TotalClasses < 0)
                throw new ArgumentOutOfRangeException(nameof(input.TotalClasses),
                    "Общее количество занятий не может быть отрицательным.");

            if (input.Absences < 0f)
                throw new ArgumentOutOfRangeException(nameof(input.Absences),
                    "Количество пропусков не может быть отрицательным.");

            if (input.TotalClasses > 0 && input.Absences > input.TotalClasses)
                throw new ArgumentException(
                    "Количество пропусков не может превышать общее количество занятий.",
                    nameof(input));

            ValidateRange(input.CurrentAverageGrade, 0f, 10f, nameof(input.CurrentAverageGrade));
            ValidateRange(input.AssignmentCompletion, 0f, 100f, nameof(input.AssignmentCompletion));
            ValidateRange(input.OnTimeCompletion, 0f, 100f, nameof(input.OnTimeCompletion));

            if (input.HasPreviousFinalGrade)
                ValidateRange(input.PreviousGrade, 0f, 10f, nameof(input.PreviousGrade));
        }

        private static void ValidateRange(float value, float minimum, float maximum, string propertyName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < minimum || value > maximum)
            {
                throw new ArgumentOutOfRangeException(
                    propertyName,
                    "Значение должно находиться в диапазоне от " + minimum + " до " + maximum + ".");
            }
        }

        private void ApplyMetrics(ModelMetrics metrics)
        {
            if (metrics == null)
                metrics = new ModelMetrics();

            R2 = metrics.R2;
            MAE = metrics.MAE;
            RMSE = metrics.RMSE;
        }

        private static float ToFiniteFloat(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return 0f;

            if (value > float.MaxValue)
                return float.MaxValue;
            if (value < -float.MaxValue)
                return -float.MaxValue;

            return (float)value;
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return minimum;

            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private sealed class ModelMetrics
        {
            public float R2 { get; set; }
            public float MAE { get; set; }
            public float RMSE { get; set; }
        }
    }
}
