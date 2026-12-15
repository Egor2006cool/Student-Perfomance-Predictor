using System.Security.Cryptography;
using System.Text;
using Microsoft.ML;
using Microsoft.ML.Data;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Services;

/// <summary>
/// Persistent, integrity-checked cache for the web application's synthetic-trained models.
/// The cache contains model artifacts only; it never stores student records.
/// </summary>
public sealed class AcademicPredictionModelCache
{
    private const string FormatVersion = "2";
    private readonly string _directory;
    private readonly string _signature;
    private readonly ILogger<AcademicPredictionModelCache> _logger;

    public AcademicPredictionModelCache(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<AcademicPredictionModelCache> logger)
    {
        _logger = logger;
        var configuredPath = configuration["SPP_MODEL_CACHE_PATH"];
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            _directory = Path.GetFullPath(configuredPath);
        }
        else if (string.Equals(configuration["SPP_HOSTED"], "true", StringComparison.OrdinalIgnoreCase))
        {
            var privateRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "private"));
            _directory = Path.Combine(privateRoot, "model-cache");
        }
        else
        {
            _directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StudentPerformancePredictor", "ModelCache-Web");
        }

        _signature = ComputeSignature();
    }

    public string DirectoryPath => _directory;

    public bool TryLoad(MLContext context, out ITransformer? sdca, out ITransformer? forest, out string? issue)
    {
        sdca = null;
        forest = null;
        issue = null;

        var sdcaPath = Path.Combine(_directory, "sdca.zip");
        var forestPath = Path.Combine(_directory, "fastforest.zip");
        var manifestPath = Path.Combine(_directory, "manifest.txt");
        try
        {
            if (!File.Exists(sdcaPath) || !File.Exists(forestPath) || !File.Exists(manifestPath))
            {
                issue = "Кэш веб-моделей отсутствует; будет выполнено обучение.";
                return false;
            }

            var manifest = File.ReadAllLines(manifestPath)
                .Select(line => line.Split('=', 2))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase);

            if (!manifest.TryGetValue("format", out var format) || format != FormatVersion
                || !manifest.TryGetValue("signature", out var signature)
                || !string.Equals(signature, _signature, StringComparison.OrdinalIgnoreCase))
            {
                issue = "Параметры модели изменились; кэш будет перестроен.";
                return false;
            }

            if (!manifest.TryGetValue("sdcaSha256", out var sdcaHash)
                || !manifest.TryGetValue("forestSha256", out var forestHash)
                || !FixedEquals(sdcaHash, ComputeHash(sdcaPath))
                || !FixedEquals(forestHash, ComputeHash(forestPath)))
            {
                issue = "Контрольные суммы кэша не совпадают; кэш будет перестроен.";
                return false;
            }

            sdca = context.Model.Load(sdcaPath, out _);
            forest = context.Model.Load(forestPath, out _);
            return true;
        }
        catch (Exception ex)
        {
            sdca = null;
            forest = null;
            issue = "Не удалось прочитать кэш моделей; будет выполнено обучение.";
            _logger.LogWarning(ex, "The web prediction-model cache is invalid; models will be retrained.");
            return false;
        }
    }

    public void Save(MLContext context, ITransformer sdca, ITransformer forest, DataViewSchema inputSchema)
    {
        Directory.CreateDirectory(_directory);
        var sdcaPath = Path.Combine(_directory, "sdca.zip");
        var forestPath = Path.Combine(_directory, "fastforest.zip");
        var manifestPath = Path.Combine(_directory, "manifest.txt");
        var suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
        var sdcaTemp = sdcaPath + suffix;
        var forestTemp = forestPath + suffix;
        var manifestTemp = manifestPath + suffix;

        try
        {
            using (var stream = File.Create(sdcaTemp)) context.Model.Save(sdca, inputSchema, stream);
            using (var stream = File.Create(forestTemp)) context.Model.Save(forest, inputSchema, stream);

            var manifest = string.Join(Environment.NewLine, new[]
            {
                "format=" + FormatVersion,
                "signature=" + _signature,
                "sdcaSha256=" + ComputeHash(sdcaTemp),
                "forestSha256=" + ComputeHash(forestTemp),
                ""
            });
            File.WriteAllText(manifestTemp, manifest, new UTF8Encoding(false));

            Replace(sdcaTemp, sdcaPath);
            Replace(forestTemp, forestPath);
            Replace(manifestTemp, manifestPath);
        }
        finally
        {
            DeleteQuietly(sdcaTemp);
            DeleteQuietly(forestTemp);
            DeleteQuietly(manifestTemp);
        }
    }

    private static void Replace(string source, string destination)
    {
        if (File.Exists(destination)) File.Delete(destination);
        File.Move(source, destination);
    }

    private void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException ex)
        {
            _logger.LogDebug(ex, "Could not remove temporary model-cache file {Path}.", path);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Access denied while removing temporary model-cache file {Path}.", path);
        }
    }

    private static string ComputeHash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    private static bool FixedEquals(string left, string right)
    {
        var a = Encoding.ASCII.GetBytes(left.ToUpperInvariant());
        var b = Encoding.ASCII.GetBytes(right.ToUpperInvariant());
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static string ComputeSignature()
    {
        var token = string.Join("|", new[]
        {
            "WebPredictionCache=" + FormatVersion,
            "ML.NET=" + typeof(MLContext).Assembly.GetName().Version,
            "Records=" + AcademicModelConfiguration.DefaultRecordCount,
            "DataSeed=" + AcademicModelConfiguration.DefaultDataSeed,
            "SplitSeed=" + AcademicModelConfiguration.DefaultSplitSeed,
            "TestFraction=" + AcademicModelConfiguration.DefaultTestFraction.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            "MissingPreviousGradeProbability=" + AcademicModelConfiguration.MissingPreviousGradeProbability.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            "NoiseStandardDeviation=" + AcademicModelConfiguration.NoiseStandardDeviation.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            "Scenario=" + AcademicModelConfiguration.ProductionScenario,
            "TrainingPipelineVersion=1",
            "Features=" + string.Join(",", AcademicModelConfiguration.GetFeatureColumnNames()),
            "SDCA=" + AcademicModelConfiguration.SdcaL2Regularization + ":" + AcademicModelConfiguration.SdcaMaximumNumberOfIterations + ":" + AcademicModelConfiguration.SdcaShuffle + ":" + AcademicModelConfiguration.SdcaNumberOfThreads,
            "FastForest=" + AcademicModelConfiguration.FastForestNumberOfTrees + ":" + AcademicModelConfiguration.FastForestNumberOfLeaves + ":" + AcademicModelConfiguration.FastForestMinimumExampleCountPerLeaf
        });
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(token)));
    }
}
