using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Services;

public sealed class SelfLearningWorker : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<SelfLearningWorker> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromHours(12);

    public SelfLearningWorker(IServiceProvider sp, ILogger<SelfLearningWorker> logger)
    {
        _sp = sp;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SelfLearningWorker started (interval={Interval})", _interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var tenantIds = await db.Tenants
                    .Where(t => t.IsActive)
                    .Select(t => t.Id)
                    .ToListAsync(stoppingToken);

                foreach (var tenantId in tenantIds)
                {
                    try
                    {
                        // Each tenant needs its own scope so AppDbContext captures
                        // the correct _tenantId for global query filters.
                        using var tenantScope = _sp.CreateScope();
                        var tenantAccessor = tenantScope.ServiceProvider.GetRequiredService<TenantAccessor>();
                        tenantAccessor.Set(tenantId);
                        var service = tenantScope.ServiceProvider.GetRequiredService<SelfLearningService>();

                        var suggestions = await service.AnalyzeAsync(tenantId, stoppingToken);
                        if (suggestions.Count > 0)
                        {
                            _logger.LogInformation("Generated {Count} suggestions for tenant {TenantId}", suggestions.Count, tenantId);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Analysis failed for tenant {TenantId}", tenantId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SelfLearningWorker iteration failed");
            }

            await Task.Delay(_interval, stoppingToken);
        }
    }
}
