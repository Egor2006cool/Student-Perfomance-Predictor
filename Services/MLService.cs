using System;
using System.Collections.Generic;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Строка данных, используемая ML.NET для обучения академических моделей.
    /// Все признаки числовые: это позволяет явно представить отсутствие
    /// предыдущей оценки отдельным признаком HasPreviousFinalGrade.
    /// </summary>
    public class AcademicMLInput
    {
        public float AttendanceRate { get; set; }
        public float CurrentAverageGrade { get; set; }
        public float AssignmentCompletionRate { get; set; }
        public float OnTimeCompletionRate { get; set; }
        public float PreviousFinalGrade { get; set; }
        public float HasPreviousFinalGrade { get; set; }

        [ColumnName("Label")]
        public float FinalGrade { get; set; }
    }

    /// <summary>
    /// Результат прогноза ML.NET.
    /// </summary>
    public class AcademicMLPrediction
    {
        [ColumnName("Score")]
        public float PredictedFinalGrade { get; set; }
    }

    public class MLService
    {
        private const int TrainingRecordCount = 2500;
        private const int DataSeed = 42;

        private readonly MLContext _mlContext;

        private ITransformer _sdcaModel;
        private ITransformer _fastForestModel;

        private PredictionEngine<AcademicMLInput, AcademicMLPrediction> _sdcaPredictionEngine;
        private PredictionEngine<AcademicMLInput, AcademicMLPrediction> _fastForestPredictionEngine;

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

        public MLService()
        {
            _mlContext = new MLContext(seed: DataSeed);
            TrainModels();
        }

        /// <summary>
        /// Вычисляет прогноз с использованием алгоритма, выбранного пользователем.
        /// </summary>
        public float PredictGPA(StudentInput input)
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

        /// <summary>
        /// Возвращает прогноз и метрики одним объектом.
        /// Существующий вызов PredictGPA(StudentInput) также сохранён
        /// для совместимости с текущей MainForm.cs.
        /// </summary>
        public PredictionResult Predict(StudentInput input)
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

        /// <summary>
        /// Рассчитывает прогнозы всех трёх алгоритмов для одного и того же
        /// набора входных данных. Метод не меняет выбранный в обычном режиме
        /// алгоритм и текущие свойства R2, MAE, RMSE.
        /// </summary>
        public PairedPredictionSet PredictAllAlgorithms(StudentInput input)
        {
            if (input == null)
                throw new ArgumentNullException(nameof(input));

            ValidateInput(input);

            AcademicMLInput modelInput = CreateModelInput(input);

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

        private void TrainModels()
        {
            // Рабочая модель использует тот же генератор и нелинейный сценарий,
            // которые применяются в исследовательских экспериментах.
            SyntheticAcademicDataOptions generatorOptions = new SyntheticAcademicDataOptions
            {
                RecordCount = TrainingRecordCount,
                Seed = DataSeed,
                MissingPreviousGradeProbability = 0.08,
                NoiseStandardDeviation = 0.45,
                Scenario = SyntheticAcademicScenario.Nonlinear
            };

            List<AcademicObservation> observations =
                new SyntheticAcademicDataGenerator(generatorOptions).Generate();

            var generatedData = new List<AcademicMLInput>(observations.Count);
            foreach (AcademicObservation observation in observations)
            {
                generatedData.Add(new AcademicMLInput
                {
                    AttendanceRate = observation.AttendanceRate,
                    CurrentAverageGrade = observation.CurrentAverageGrade,
                    AssignmentCompletionRate = observation.AssignmentCompletionRate,
                    OnTimeCompletionRate = observation.OnTimeCompletionRate,
                    PreviousFinalGrade = observation.PreviousFinalGrade,
                    HasPreviousFinalGrade = observation.HasPreviousFinalGrade,
                    FinalGrade = observation.FinalGrade
                });
            }

            IDataView dataView = _mlContext.Data.LoadFromEnumerable(generatedData);
            var split = _mlContext.Data.TrainTestSplit(
                dataView,
                testFraction: 0.20,
                seed: DataSeed);

            // SDCA использует нормализацию Mean-Variance.
            // Параметры преобразования обучаются только на тренировочной части.
            var sdcaFeaturePipeline = _mlContext.Transforms
                .Concatenate(
                    "Features",
                    nameof(AcademicMLInput.AttendanceRate),
                    nameof(AcademicMLInput.CurrentAverageGrade),
                    nameof(AcademicMLInput.AssignmentCompletionRate),
                    nameof(AcademicMLInput.OnTimeCompletionRate),
                    nameof(AcademicMLInput.PreviousFinalGrade),
                    nameof(AcademicMLInput.HasPreviousFinalGrade))
                .Append(_mlContext.Transforms.NormalizeMeanVariance("Features"));

            ITransformer sdcaFeatureTransformer = sdcaFeaturePipeline.Fit(split.TrainSet);
            IDataView sdcaTrainFeatures = sdcaFeatureTransformer.Transform(split.TrainSet);

            // Те же настройки воспроизводимости, что и в экспериментальной проверке.
            SdcaRegressionTrainer.Options sdcaOptions = new SdcaRegressionTrainer.Options
            {
                LabelColumnName = "Label",
                FeatureColumnName = "Features",
                L2Regularization = 0.01f,
                MaximumNumberOfIterations = 100,
                Shuffle = false,
                NumberOfThreads = 1
            };

            var sdcaTrainer = _mlContext.Regression.Trainers.Sdca(sdcaOptions);

            RegressionPredictionTransformer<LinearRegressionModelParameters> sdcaPredictor =
                sdcaTrainer.Fit(sdcaTrainFeatures);
            _sdcaModel = sdcaFeatureTransformer.Append(sdcaPredictor);

            // FastForest обучается на исходных числовых признаках без нормализации.
            var fastForestFeaturePipeline = _mlContext.Transforms.Concatenate(
                "Features",
                nameof(AcademicMLInput.AttendanceRate),
                nameof(AcademicMLInput.CurrentAverageGrade),
                nameof(AcademicMLInput.AssignmentCompletionRate),
                nameof(AcademicMLInput.OnTimeCompletionRate),
                nameof(AcademicMLInput.PreviousFinalGrade),
                nameof(AcademicMLInput.HasPreviousFinalGrade));

            ITransformer fastForestFeatureTransformer =
                fastForestFeaturePipeline.Fit(split.TrainSet);
            IDataView fastForestTrainFeatures =
                fastForestFeatureTransformer.Transform(split.TrainSet);

            var fastForestTrainer = _mlContext.Regression.Trainers.FastForest(
                labelColumnName: "Label",
                featureColumnName: "Features",
                numberOfTrees: 200,
                numberOfLeaves: 50,
                minimumExampleCountPerLeaf: 5);

            RegressionPredictionTransformer<FastForestRegressionModelParameters> fastForestPredictor =
                fastForestTrainer.Fit(fastForestTrainFeatures);
            _fastForestModel = fastForestFeatureTransformer.Append(fastForestPredictor);

            _sdcaPredictionEngine = _mlContext.Model.CreatePredictionEngine<
                AcademicMLInput,
                AcademicMLPrediction>(_sdcaModel);

            _fastForestPredictionEngine = _mlContext.Model.CreatePredictionEngine<
                AcademicMLInput,
                AcademicMLPrediction>(_fastForestModel);

            // Все три метода оцениваются на одной тестовой выборке.
            // Метрики ML-моделей рассчитываются после ограничения прогноза диапазоном 0..10,
            // как и прогноз, возвращаемый пользователю.
            _sdcaMetrics = EvaluateRegressionModel(_sdcaPredictionEngine, split.TestSet);
            _fastForestMetrics = EvaluateRegressionModel(_fastForestPredictionEngine, split.TestSet);
            _expertFormulaMetrics = EvaluateExpertFormula(split.TestSet);

            ApplyMetrics(_sdcaMetrics);
            LastUsedAlgorithm = PredictionAlgorithm.SDCA;
        }

        private ModelMetrics EvaluateRegressionModel(
            PredictionEngine<AcademicMLInput, AcademicMLPrediction> predictionEngine,
            IDataView testSet)
        {
            IEnumerable<AcademicMLInput> testRows = _mlContext.Data.CreateEnumerable<AcademicMLInput>(
                testSet,
                reuseRowObject: false);

            var actualValues = new List<float>();
            var predictedValues = new List<float>();

            foreach (AcademicMLInput row in testRows)
            {
                actualValues.Add(row.FinalGrade);
                float prediction = predictionEngine.Predict(row).PredictedFinalGrade;
                predictedValues.Add(Clamp(prediction, 0f, 10f));
            }

            return CalculateMetrics(actualValues, predictedValues);
        }

        private ModelMetrics EvaluateExpertFormula(IDataView testSet)
        {
            IEnumerable<AcademicMLInput> testRows = _mlContext.Data.CreateEnumerable<AcademicMLInput>(
                testSet,
                reuseRowObject: false);

            var actualValues = new List<float>();
            var predictedValues = new List<float>();

            foreach (AcademicMLInput row in testRows)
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

        private static float CalculateExpertFormula(AcademicMLInput input)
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

        private static AcademicMLInput CreateModelInput(StudentInput input)
        {
            bool hasPreviousGrade = input.HasPreviousFinalGrade;

            return new AcademicMLInput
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
