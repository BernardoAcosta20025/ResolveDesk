using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;

namespace ResolveDesk.Infrastructure.BackgroundServices;

public sealed class SlaMonitorBackgroundService : BackgroundService
{
    private const int DefaultIntervalSeconds = 60;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<SlaMonitorOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SlaMonitorBackgroundService> _logger;

    public SlaMonitorBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<SlaMonitorOptions> options,
        TimeProvider timeProvider,
        ILogger<SlaMonitorBackgroundService> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = _options.Value;
        if (!settings.Enabled)
        {
            _logger.LogInformation("El servicio de monitoreo SLA en segundo plano está deshabilitado por configuración.");
            return;
        }

        var intervalSeconds = settings.IntervalSeconds > 0
            ? settings.IntervalSeconds
            : DefaultIntervalSeconds;

        if (settings.IntervalSeconds <= 0)
        {
            _logger.LogWarning(
                "IntervalSeconds configurado ({ConfiguredIntervalSeconds}) no es válido; se utilizará el valor por defecto de {DefaultIntervalSeconds} segundos.",
                settings.IntervalSeconds,
                DefaultIntervalSeconds);
        }

        _logger.LogInformation(
            "Iniciando SlaMonitorBackgroundService con intervalo de {IntervalSeconds} s y umbral de advertencia de {WarningThresholdPercent}%.",
            intervalSeconds,
            settings.WarningThresholdPercent);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds), _timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunCycleAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("SlaMonitorBackgroundService detenido correctamente por solicitud de apagado.");
        }
    }

    private async Task RunCycleAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var monitorService = scope.ServiceProvider.GetRequiredService<ISlaMonitorService>();
            var result = await monitorService.EvaluateActiveTicketsAsync(stoppingToken);

            if (result.WarningsTriggered > 0
                || result.BreachesTriggered > 0
                || result.ConcurrencyConflicts > 0
                || result.Errors > 0)
            {
                _logger.LogInformation(
                    "Ciclo de monitoreo SLA completado: Evaluados={EvaluatedCount}, Advertencias={WarningsTriggered}, Incumplimientos={BreachesTriggered}, ConflictosConcurrencia={ConcurrencyConflicts}, Errores={Errors}.",
                    result.EvaluatedCount,
                    result.WarningsTriggered,
                    result.BreachesTriggered,
                    result.ConcurrencyConflicts,
                    result.Errors);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error no controlado durante el ciclo de monitoreo SLA. El servicio continuará ejecutándose en el siguiente intervalo.");
        }
    }
}
