using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.ML;
using Microsoft.ML.Data;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Локальное версионное хранилище двух рабочих ML.NET-моделей.
    /// Манифест проверяет конфигурацию и SHA-256 каждого бинарного файла.
    /// </summary>
    public sealed class MLModelCacheService
    {
        private const string CacheFormatVersion = "1";
        private const string SdcaFileName = "sdca-model.zip";
        private const string FastForestFileName = "fastforest-model.zip";
        private const string ManifestFileName = "manifest.txt";

        public string CacheDirectoryPath { get; private set; }
        public string LastLoadIssue { get; private set; }

        public MLModelCacheService()
        {
            CacheDirectoryPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StudentPerformancePredictor",
                "ModelCache");
        }

        public bool TryLoad(
            MLContext mlContext,
            out ITransformer sdcaModel,
            out ITransformer fastForestModel)
        {
            if (mlContext == null)
                throw new ArgumentNullException("mlContext");

            sdcaModel = null;
            fastForestModel = null;
            LastLoadIssue = null;

            try
            {
                string manifestPath = Path.Combine(CacheDirectoryPath, ManifestFileName);
                string sdcaPath = Path.Combine(CacheDirectoryPath, SdcaFileName);
                string forestPath = Path.Combine(CacheDirectoryPath, FastForestFileName);

                if (!File.Exists(manifestPath) ||
                    !File.Exists(sdcaPath) ||
                    !File.Exists(forestPath))
                {
                    LastLoadIssue = "Полный кэш рабочих моделей отсутствует.";
                    return false;
                }

                Dictionary<string, string> manifest = ReadManifest(manifestPath);
                string expectedSignature = ComputeConfigurationSignature();

                if (!manifest.ContainsKey("format") ||
                    manifest["format"] != CacheFormatVersion ||
                    !manifest.ContainsKey("signature") ||
                    !string.Equals(
                        manifest["signature"], expectedSignature,
                        StringComparison.OrdinalIgnoreCase))
                {
                    LastLoadIssue = "Версия кэша или параметры моделей изменились.";
                    return false;
                }

                if (!manifest.ContainsKey("sdcaSha256") ||
                    !manifest.ContainsKey("fastForestSha256") ||
                    !string.Equals(
                        manifest["sdcaSha256"], ComputeFileHash(sdcaPath),
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(
                        manifest["fastForestSha256"], ComputeFileHash(forestPath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    LastLoadIssue = "Контрольная сумма файла модели не совпадает.";
                    return false;
                }

                DataViewSchema sdcaSchema;
                DataViewSchema forestSchema;
                sdcaModel = mlContext.Model.Load(sdcaPath, out sdcaSchema);
                fastForestModel = mlContext.Model.Load(forestPath, out forestSchema);

                if (sdcaModel == null || fastForestModel == null)
                {
                    sdcaModel = null;
                    fastForestModel = null;
                    LastLoadIssue = "Один из файлов кэша не содержит рабочую модель.";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                sdcaModel = null;
                fastForestModel = null;
                LastLoadIssue = "Кэш повреждён или несовместим (" +
                    ex.GetType().Name + ").";
                return false;
            }
        }

        public void Save(
            MLContext mlContext,
            ITransformer sdcaModel,
            ITransformer fastForestModel,
            DataViewSchema inputSchema)
        {
            if (mlContext == null)
                throw new ArgumentNullException("mlContext");
            if (sdcaModel == null || fastForestModel == null)
                throw new ArgumentException("Для сохранения нужны обе обученные модели.");
            if (inputSchema == null)
                throw new ArgumentNullException("inputSchema");

            Directory.CreateDirectory(CacheDirectoryPath);

            string sdcaPath = Path.Combine(CacheDirectoryPath, SdcaFileName);
            string forestPath = Path.Combine(CacheDirectoryPath, FastForestFileName);
            string manifestPath = Path.Combine(CacheDirectoryPath, ManifestFileName);

            string sdcaTemp = sdcaPath + ".tmp";
            string forestTemp = forestPath + ".tmp";
            string manifestTemp = manifestPath + ".tmp";

            try
            {
                using (var stream = new FileStream(
                    sdcaTemp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    mlContext.Model.Save(sdcaModel, inputSchema, stream);
                }

                using (var stream = new FileStream(
                    forestTemp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    mlContext.Model.Save(fastForestModel, inputSchema, stream);
                }

                string manifestText =
                    "format=" + CacheFormatVersion + Environment.NewLine +
                    "signature=" + ComputeConfigurationSignature() + Environment.NewLine +
                    "sdcaSha256=" + ComputeFileHash(sdcaTemp) + Environment.NewLine +
                    "fastForestSha256=" + ComputeFileHash(forestTemp) + Environment.NewLine;

                File.WriteAllText(manifestTemp, manifestText, new UTF8Encoding(false));

                // Манифест заменяется последним: неполный набор файлов не пройдёт проверку.
                ReplaceFile(sdcaTemp, sdcaPath);
                ReplaceFile(forestTemp, forestPath);
                ReplaceFile(manifestTemp, manifestPath);
            }
            finally
            {
                DeleteTemporaryFile(sdcaTemp);
                DeleteTemporaryFile(forestTemp);
                DeleteTemporaryFile(manifestTemp);
            }
        }

        private static void ReplaceFile(string temporaryPath, string destinationPath)
        {
            if (File.Exists(destinationPath))
                File.Delete(destinationPath);

            File.Move(temporaryPath, destinationPath);
        }

        private static void DeleteTemporaryFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Остаточный временный файл не должен скрывать основную ошибку сохранения.
            }
        }

        private static Dictionary<string, string> ReadManifest(string path)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                int separator = line.IndexOf('=');
                if (separator <= 0 || separator == line.Length - 1)
                    continue;

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                values[key] = value;
            }

            return values;
        }

        private static string ComputeConfigurationSignature()
        {
            string[] features = AcademicModelConfiguration.GetFeatureColumnNames();
            string token = string.Join("|", new[]
            {
                "CacheFormat=" + CacheFormatVersion,
                "PipelineSchema=AcademicObservation-v1",
                "ML.NET=" + typeof(MLContext).Assembly.GetName().Version,
                "RecordCount=" + AcademicModelConfiguration.DefaultRecordCount.ToString(CultureInfo.InvariantCulture),
                "DataSeed=" + AcademicModelConfiguration.DefaultDataSeed.ToString(CultureInfo.InvariantCulture),
                "SplitSeed=" + AcademicModelConfiguration.DefaultSplitSeed.ToString(CultureInfo.InvariantCulture),
                "TestFraction=" + AcademicModelConfiguration.DefaultTestFraction.ToString("R", CultureInfo.InvariantCulture),
                "MissingPreviousGradeProbability=" + AcademicModelConfiguration.MissingPreviousGradeProbability.ToString("R", CultureInfo.InvariantCulture),
                "NoiseStandardDeviation=" + AcademicModelConfiguration.NoiseStandardDeviation.ToString("R", CultureInfo.InvariantCulture),
                "Scenario=" + AcademicModelConfiguration.ProductionScenario.ToString(),
                "SdcaL2=" + AcademicModelConfiguration.SdcaL2Regularization.ToString("R", CultureInfo.InvariantCulture),
                "SdcaIterations=" + AcademicModelConfiguration.SdcaMaximumNumberOfIterations.ToString(CultureInfo.InvariantCulture),
                "SdcaShuffle=" + AcademicModelConfiguration.SdcaShuffle.ToString(),
                "SdcaThreads=" + AcademicModelConfiguration.SdcaNumberOfThreads.ToString(CultureInfo.InvariantCulture),
                "ForestTrees=" + AcademicModelConfiguration.FastForestNumberOfTrees.ToString(CultureInfo.InvariantCulture),
                "ForestLeaves=" + AcademicModelConfiguration.FastForestNumberOfLeaves.ToString(CultureInfo.InvariantCulture),
                "ForestMinLeaf=" + AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf.ToString(CultureInfo.InvariantCulture),
                "Features=" + string.Join(",", features)
            });

            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(token));
                return ToHex(hash);
            }
        }

        private static string ComputeFileHash(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                return ToHex(sha.ComputeHash(stream));
            }
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes)
                builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }
}
