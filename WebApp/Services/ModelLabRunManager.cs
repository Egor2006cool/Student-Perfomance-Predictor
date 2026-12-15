using System;
using System.Threading;
using System.Threading.Tasks;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Services;

public sealed class ModelLabRunSnapshot
{
    public Guid Id { get; set; }
    public string Owner { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "Running";
    public int ProgressPercent { get; set; }
    public string Message { get; set; } = "";
    public string? Error { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public object? Result { get; set; }
}

public sealed class ModelLabRunManager
{
    private readonly object _sync = new();
    private readonly ILogger<ModelLabRunManager> _logger;
    private ModelLabRunSnapshot? _latest;
    private CancellationTokenSource? _activeCancellation;

    public ModelLabRunManager(ILogger<ModelLabRunManager> logger)
    {
        _logger = logger;
    }

    private sealed class CallbackProgress<T> : IProgress<T>
    {
        private readonly Action<T> _callback;

        public CallbackProgress(Action<T> callback) => _callback = callback;

        public void Report(T value) => _callback(value);
    }

    public ModelLabRunSnapshot? Get(Guid? id, string owner)
    {
        lock (_sync)
        {
            if (_latest is null
                || (_latest.Status != "Running" && _latest.Id != id && id.HasValue)
                || (!string.IsNullOrWhiteSpace(owner)
                    && !string.Equals(_latest.Owner, owner, StringComparison.Ordinal)))
            {
                return null;
            }

            if (id.HasValue && _latest.Id != id.Value)
                return null;

            return new ModelLabRunSnapshot
            {
                Id = _latest.Id,
                Owner = _latest.Owner,
                Kind = _latest.Kind,
                Status = _latest.Status,
                ProgressPercent = _latest.ProgressPercent,
                Message = _latest.Message,
                Error = _latest.Error,
                StartedAt = _latest.StartedAt,
                FinishedAt = _latest.FinishedAt,
                Result = _latest.Result
            };
        }
    }

    public Guid StartExperiment(string owner, SyntheticAcademicScenario scenario)
    {
        if (!Enum.IsDefined(typeof(SyntheticAcademicScenario), scenario))
            throw new ArgumentOutOfRangeException(nameof(scenario));

        return Start(owner, "experiment", "Сравнение трёх моделей", (id, token) =>
        {
            Update(id, 5, "Формирование синтетической выборки и обучение трёх моделей...");
            token.ThrowIfCancellationRequested();
            var result = new AcademicModelExperimentService().Run(scenario);
            token.ThrowIfCancellationRequested();
            Update(id, 95, "Расчёт важности признаков и подготовка результатов...");
            return result;
        });
    }

    public Guid StartRobustness(string owner)
    {
        return Start(owner, "robustness", "Проверка устойчивости", (id, token) =>
        {
            var progress = new CallbackProgress<AcademicRobustnessProgress>(value =>
            {
                int percent = value.TotalRuns <= 0
                    ? 0
                    : (int)Math.Round(value.CompletedRuns * 100.0 / value.TotalRuns);
                Update(id, percent, value.Message ?? "Выполняется повторный эксперимент...");
            });

            return new AcademicRobustnessService().Run(progress, token);
        });
    }

    public Guid StartCrossValidation(string owner, SyntheticAcademicScenario scenario)
    {
        if (!Enum.IsDefined(typeof(SyntheticAcademicScenario), scenario))
            throw new ArgumentOutOfRangeException(nameof(scenario));

        var options = new AcademicCrossValidationOptions
        {
            Scenario = scenario,
            NumberOfFolds = 5
        };

        return Start(owner, "cross-validation", "5-кратная кросс-валидация", (id, token) =>
        {
            var progress = new CallbackProgress<AcademicCrossValidationProgress>(value =>
            {
                int percent = value.TotalFolds <= 0
                    ? 0
                    : (int)Math.Round(value.CompletedFolds * 100.0 / value.TotalFolds);
                Update(id, percent, value.Message ?? "Выполняется очередной блок...");
            });

            return new AcademicCrossValidationService(options).Run(progress, token);
        });
    }

    public Guid StartIndependentValidation(string owner)
    {
        return Start(owner, "independent-validation", "Независимая проверка", (id, token) =>
        {
            var progress = new CallbackProgress<AcademicRobustnessProgress>(value =>
            {
                int percent = value.TotalRuns <= 0
                    ? 0
                    : (int)Math.Round(value.CompletedRuns * 100.0 / value.TotalRuns);
                Update(id, percent, value.Message ?? "Проверяется новая синтетическая выборка...");
            });

            return new AcademicIndependentValidationService().Run(progress, token);
        });
    }

    public bool Cancel(Guid id, string owner)
    {
        lock (_sync)
        {
            if (_latest is null
                || _latest.Id != id
                || _latest.Status != "Running"
                || !string.Equals(_latest.Owner, owner, StringComparison.Ordinal)
                || _activeCancellation is null)
            {
                return false;
            }

            _activeCancellation.Cancel();
            _latest.Message = "Отправлен запрос на остановку. Текущий вычислительный шаг завершится с отменой.";
            return true;
        }
    }

    private Guid Start(
        string owner,
        string kind,
        string title,
        Func<Guid, CancellationToken, object> work)
    {
        if (string.IsNullOrWhiteSpace(owner))
            throw new InvalidOperationException("Не удалось определить пользователя для запуска проверки.");

        Guid id = Guid.NewGuid();
        CancellationTokenSource cancellation = new();

        lock (_sync)
        {
            if (_latest?.Status == "Running")
                throw new InvalidOperationException("Другая проверка уже выполняется. Дождитесь её завершения или остановите её.");

            _activeCancellation?.Dispose();
            _activeCancellation = cancellation;
            _latest = new ModelLabRunSnapshot
            {
                Id = id,
                Owner = owner,
                Kind = kind,
                Status = "Running",
                ProgressPercent = 0,
                Message = title + ": подготовка к запуску.",
                StartedAt = DateTime.Now
            };
        }

        _ = Task.Run(() =>
        {
            try
            {
                object result = work(id, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();

                lock (_sync)
                {
                    if (_latest?.Id != id)
                        return;

                    _latest.Result = result;
                    _latest.Status = "Completed";
                    _latest.ProgressPercent = 100;
                    _latest.Message = "Проверка завершена.";
                    _latest.FinishedAt = DateTime.Now;
                }
            }
            catch (OperationCanceledException)
            {
                lock (_sync)
                {
                    if (_latest?.Id != id)
                        return;

                    _latest.Status = "Canceled";
                    _latest.Message = "Проверка остановлена пользователем.";
                    _latest.FinishedAt = DateTime.Now;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Model laboratory run {RunId} failed ({RunKind}).", id, kind);
                lock (_sync)
                {
                    if (_latest?.Id != id)
                        return;

                    _latest.Status = "Failed";
                    _latest.Error = "Проверка не завершилась. Подробности записаны в журнал приложения.";
                    _latest.Message = "Во время проверки произошла ошибка.";
                    _latest.FinishedAt = DateTime.Now;
                }
            }
            finally
            {
                lock (_sync)
                {
                    if (_latest?.Id == id)
                    {
                        _activeCancellation?.Dispose();
                        _activeCancellation = null;
                    }
                }
            }
        });

        return id;
    }

    private void Update(Guid id, int percent, string message)
    {
        lock (_sync)
        {
            if (_latest?.Id != id || _latest.Status != "Running")
                return;

            _latest.ProgressPercent = Math.Max(0, Math.Min(99, percent));
            _latest.Message = message;
        }
    }
}