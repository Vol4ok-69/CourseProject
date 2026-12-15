using System.Diagnostics;
using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NetScope.Backend.Api.BackgroundServices;

/// <summary>
/// Фоновый сервис долговечной очереди анализа.
/// Периодически извлекает задачи из PostgreSQL со статусом Pending или Running с истёкшей арендой,
/// передаёт их сервису AnalysisService и фиксирует результаты.
/// </summary>
public sealed class AnalysisBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<AnalysisBackgroundService> logger,
    AnalysisQueueOptions? queueOptions = null) : BackgroundService
{
    private readonly AnalysisQueueOptions _queueOptions = queueOptions ?? new AnalysisQueueOptions();
    private TimeSpan DefaultLeaseDuration => TimeSpan.FromSeconds(_queueOptions.LeaseDurationSeconds);
    private TimeSpan PollingDelay => TimeSpan.FromSeconds(_queueOptions.PollingDelaySeconds);
    private TimeSpan ErrorRetryDelay => TimeSpan.FromSeconds(_queueOptions.ErrorRetryDelaySeconds);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Фоновый сервис обработки очереди анализов запущен.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var processedAnyTask = false;

            try
            {
                using (var scope = scopeFactory.CreateScope())
                {
                    var repository = scope.ServiceProvider.GetRequiredService<IAnalysisRepository>();
                    var analysisService = scope.ServiceProvider.GetRequiredService<AnalysisService>();

                    var acquired = await repository.TryAcquireNextPendingOrStaleAsync(
                        DefaultLeaseDuration,
                        stoppingToken);

                    if (acquired != null)
                    {
                        processedAnyTask = true;
                        var executionToken = acquired.ExecutionToken;

                        logger.LogInformation(
                            "Захвачена задача анализа {AnalysisId} для коммита {CommitId}. ExecutionToken: {ExecutionToken}, попытка {AttemptCount}/{MaxAttempts}.",
                            acquired.Id,
                            acquired.CommitId,
                            executionToken,
                            acquired.AttemptCount,
                            acquired.MaxAttempts);

                        if (acquired.AttemptCount >= acquired.MaxAttempts)
                        {
                            logger.LogWarning(
                                "Задача анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) выполняется на пределе лимита попыток ({AttemptCount}/{MaxAttempts}; при сбое возможен перевод в Poison Pill).",
                                acquired.Id,
                                executionToken,
                                acquired.AttemptCount,
                                acquired.MaxAttempts);
                        }

                        var stopwatch = Stopwatch.StartNew();

                        try
                        {
                            var success = await analysisService.ExecuteAnalysisAsync(
                                acquired.Id,
                                executionToken!.Value,
                                stoppingToken);

                            stopwatch.Stop();

                            if (success)
                            {
                                logger.LogInformation(
                                    "Задача анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) успешно выполнена за {ElapsedMs} мс.",
                                    acquired.Id,
                                    executionToken,
                                    stopwatch.ElapsedMilliseconds);
                            }
                            else
                            {
                                logger.LogWarning(
                                    "Задача анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) завершилась неудачей или аренда была утрачена за {ElapsedMs} мс.",
                                    acquired.Id,
                                    executionToken,
                                    stopwatch.ElapsedMilliseconds);
                            }
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            stopwatch.Stop();
                            logger.LogInformation(
                                "Обработка задачи анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) прервана из-за остановки сервиса ({ElapsedMs} мс).",
                                acquired.Id,
                                executionToken,
                                stopwatch.ElapsedMilliseconds);
                            break;
                        }
                        catch (Exception taskEx)
                        {
                            stopwatch.Stop();
                            logger.LogError(
                                taskEx,
                                "Непредвиденная ошибка при обработке задачи анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) через {ElapsedMs} мс.",
                                acquired.Id,
                                executionToken,
                                stopwatch.ElapsedMilliseconds);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка в основном цикле фонового обработчика очереди. Ожидание {Delay} перед повтором...", ErrorRetryDelay);
                try
                {
                    await Task.Delay(ErrorRetryDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }

            if (!processedAnyTask && !stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(PollingDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        logger.LogInformation("Фоновый сервис обработки очереди анализов остановлен.");
    }
}
