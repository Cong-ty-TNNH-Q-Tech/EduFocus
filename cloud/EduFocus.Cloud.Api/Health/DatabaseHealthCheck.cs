using EduFocus.Cloud.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EduFocus.Cloud.Api.Health;

public sealed class DatabaseHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        probeCts.CancelAfter(ProbeTimeout);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();

            var pendingMigrations = await db.Database.GetPendingMigrationsAsync(probeCts.Token);
            if (pendingMigrations.Any())
            {
                return HealthCheckResult.Unhealthy("SQLite schema has pending migrations.");
            }

            _ = await db.Families
                .AsNoTracking()
                .Select(f => f.Id)
                .Take(1)
                .ToListAsync(probeCts.Token);

            return HealthCheckResult.Healthy("SQLite schema and query probe healthy.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("SQLite check failed.", exception);
        }
    }
}
